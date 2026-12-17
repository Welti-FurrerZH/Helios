using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;

/// <summary>Konten des Lagerkunden des angemeldeten Kontos (WR-P23): eine fremde oder unbekannte Id ergibt 404.</summary>
internal static class PortalOwnAccounts
{
    public static async Task<PortalAccount?> LoadAsync(IPortalAccountStore store, PortalPrincipal principal, Guid id, CancellationToken ct)
    {
        if (id == Guid.Empty)
        {
            return null;
        }

        var account = await store.GetAccountAsync(principal.TenantId, new PortalAccountId(id), ct).ConfigureAwait(false);
        return account is not null && account.WmsClientId == principal.WmsClientId ? account : null;
    }

    public static async Task<string> RoleNameAsync(IPortalAccountStore store, Guid tenantId, PortalRoleId roleId, CancellationToken ct)
    {
        var role = await store.GetRoleAsync(tenantId, roleId, ct).ConfigureAwait(false);
        return role?.Name ?? string.Empty;
    }

    /// <summary>
    /// Prüft eine Rolle für das Einladen oder Ändern im Portal (WR-P03): sie besteht, ist aktiv, und ihre Funktionen beim
    /// Lagerkunden sind eine Teilmenge der eigenen.
    /// </summary>
    public static async Task<Result> EnsureAssignableAsync(IPortalAccountStore store, PortalPrincipal principal, PortalRoleId roleId, CancellationToken ct)
    {
        var role = await store.GetRoleAsync(principal.TenantId, roleId, ct).ConfigureAwait(false);
        if (role is null)
        {
            return Result.Fail(PortalAccountErrors.RoleNotFound(roleId.Value));
        }

        if (!role.IsActive)
        {
            return Result.Fail(PortalAccountErrors.RoleInactive());
        }

        var target = await store.GetFunctionsAsync(principal.TenantId, principal.WmsClientId, roleId, ct).ConfigureAwait(false);
        return PortalPermissionRules.CanAssignRole(principal.Functions, target)
            ? Result.Ok()
            : Result.Fail(PortalAccountErrors.RoleNotAssignable());
    }

    /// <summary>
    /// Prüft das Zielkonto vor jeder Änderung im Portal (WR-P03, WR-P09): die Funktionen seiner heutigen Rolle beim
    /// Lagerkunden sind eine Teilmenge der eigenen. Sonst könnte ein schwächeres Konto die E-Mail eines mächtigeren
    /// ändern, dessen Einladung annehmen und so dessen Rolle übernehmen, oder es sperren und entsperren. Auch eine
    /// deaktivierte Rolle zählt mit ihren Funktionen: sie kann intern wieder gelten.
    /// </summary>
    public static async Task<Result> EnsureManageableAsync(IPortalAccountStore store, PortalPrincipal principal, PortalAccount account, CancellationToken ct)
    {
        var target = await store.GetFunctionsAsync(principal.TenantId, principal.WmsClientId, account.RoleId, ct).ConfigureAwait(false);
        return PortalPermissionRules.CanAssignRole(principal.Functions, target)
            ? Result.Ok()
            : Result.Fail(PortalAccountErrors.AccountNotManageable());
    }
}

// ---------------------------------------------------------------------------
// «Mein Konto» (ohne Funktion)
// ---------------------------------------------------------------------------

public sealed class GetMyPortalAccountHandler(IPortalAccessGuard guard, IPortalAccountStore store)
    : IQueryHandler<GetMyPortalAccount, PortalUserDto>
{
    public async Task<Result<PortalUserDto>> Handle(GetMyPortalAccount query, CancellationToken cancellationToken)
    {
        var signedIn = guard.RequireSignedIn();
        if (signedIn.IsFailed)
        {
            return signedIn.ToResult<PortalUserDto>();
        }

        var principal = signedIn.Value;
        var account = await store.GetAccountAsync(principal.TenantId, principal.AccountId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Result.Fail<PortalUserDto>(new UnauthorizedError());
        }

        var roleName = await PortalOwnAccounts.RoleNameAsync(store, principal.TenantId, account.RoleId, cancellationToken).ConfigureAwait(false);
        return Result.Ok(PortalAccountSupport.ToUserDto(account, roleName));
    }
}

public sealed class UpdateMyPortalAccountHandler(IPortalAccessGuard guard, IPortalAccountStore store, IDateTimeProvider clock)
    : ICommandHandler<UpdateMyPortalAccount>
{
    public async Task<Result> Handle(UpdateMyPortalAccount command, CancellationToken cancellationToken)
    {
        var signedIn = guard.RequireSignedIn();
        if (signedIn.IsFailed)
        {
            return signedIn.ToResult();
        }

        var principal = signedIn.Value;
        var account = await store.GetAccountAsync(principal.TenantId, principal.AccountId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Result.Fail(new UnauthorizedError());
        }

        if (account.Version != command.Version)
        {
            return Result.Fail(PortalAccountErrors.VersionConflict());
        }

        var changed = account.ChangeContact(PortalAccountSupport.Clean(command.Contact));
        if (changed.IsFailed)
        {
            return PortalAccountSupport.ToResult(changed);
        }

        store.AddEvent(PortalAccountSupport.Event(
            principal.TenantId, principal.WmsClientId, account.Id, PortalEventKinds.AccountChanged, clock.UtcNow,
            PortalActors.ForAccount(principal.AccountId), account.Id.Value, "contact"));
        return Result.Ok();
    }
}

public sealed class GetMyPortalPermissionsHandler(IPortalAccessGuard guard) : IQueryHandler<GetMyPortalPermissions, IReadOnlyList<string>>
{
    public Task<Result<IReadOnlyList<string>>> Handle(GetMyPortalPermissions query, CancellationToken cancellationToken)
    {
        var signedIn = guard.RequireSignedIn();
        return Task.FromResult(signedIn.IsFailed
            ? signedIn.ToResult<IReadOnlyList<string>>()
            : Result.Ok(PortalAccountSupport.Sorted(signedIn.Value.Functions)));
    }
}

// ---------------------------------------------------------------------------
// Benutzer verwalten (Funktionen users.*, roles.read)
// ---------------------------------------------------------------------------

public sealed class ListPortalUsersHandler(IPortalAccessGuard guard, IPortalAccountStore store)
    : IQueryHandler<ListPortalUsers, PagedResult<PortalUserDto>>
{
    public async Task<Result<PagedResult<PortalUserDto>>> Handle(ListPortalUsers query, CancellationToken cancellationToken)
    {
        var allowed = guard.Require(PortalFunctions.UsersList);
        if (allowed.IsFailed)
        {
            return allowed.ToResult<PagedResult<PortalUserDto>>();
        }

        var principal = allowed.Value;
        var accounts = await store.ListAccountsAsync(principal.TenantId, principal.WmsClientId, includeDeactivated: false, cancellationToken)
            .ConfigureAwait(false);
        var term = (query.Search ?? string.Empty).Trim();

        // WR-P12: ohne Hauptkonto und ohne deaktivierte (Original: fest Benutzer 178 und nur IsUserOnline = 1).
        var visible = accounts
            .Where(account => !account.IsMainAccount && account.Status != PortalAccountStatus.Deactivated)
            .Where(account => term.Length == 0 || Matches(account, term))
            .OrderBy(account => account.Contact.LastName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(account => account.Contact.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(account => account.Email, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, PortalAccountLimits.MaxPageSize);
        var roles = (await store.ListRolesAsync(principal.TenantId, includeInactive: true, cancellationToken).ConfigureAwait(false))
            .ToDictionary(role => role.Id, role => role.Name);
        IReadOnlyList<PortalUserDto> items = visible
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(account => PortalAccountSupport.ToUserDto(account, roles.GetValueOrDefault(account.RoleId, string.Empty)))
            .ToList();
        return Result.Ok(PagedResult<PortalUserDto>.Create(items, page, pageSize, visible.Count));
    }

    private static bool Matches(PortalAccount account, string term) =>
        account.Email.Contains(term, StringComparison.OrdinalIgnoreCase)
        || account.Contact.FirstName.Contains(term, StringComparison.CurrentCultureIgnoreCase)
        || account.Contact.LastName.Contains(term, StringComparison.CurrentCultureIgnoreCase);
}

public sealed class GetPortalUserHandler(IPortalAccessGuard guard, IPortalAccountStore store) : IQueryHandler<GetPortalUser, PortalUserDto>
{
    public async Task<Result<PortalUserDto>> Handle(GetPortalUser query, CancellationToken cancellationToken)
    {
        var allowed = guard.Require(PortalFunctions.UsersRead);
        if (allowed.IsFailed)
        {
            return allowed.ToResult<PortalUserDto>();
        }

        var principal = allowed.Value;
        var account = await PortalOwnAccounts.LoadAsync(store, principal, query.Id, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Result.Fail<PortalUserDto>(PortalAccountErrors.AccountNotFound(query.Id));
        }

        var roleName = await PortalOwnAccounts.RoleNameAsync(store, principal.TenantId, account.RoleId, cancellationToken).ConfigureAwait(false);
        return Result.Ok(PortalAccountSupport.ToUserDto(account, roleName));
    }
}

public sealed class InvitePortalUserHandler(IPortalAccessGuard guard, IPortalAccountStore store, IDateTimeProvider clock)
    : ICommandHandler<InvitePortalUser, Guid>
{
    public async Task<Result<Guid>> Handle(InvitePortalUser command, CancellationToken cancellationToken)
    {
        var allowed = guard.Require(PortalFunctions.UsersCreate);
        if (allowed.IsFailed)
        {
            return allowed.ToResult<Guid>();
        }

        var principal = allowed.Value;
        var now = clock.UtcNow;
        var input = command.Input;
        var email = (input.Email ?? string.Empty).Trim();
        if (await store.IsEmailTakenAsync(PortalAccount.Normalize(email), null, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<Guid>(PortalAccountErrors.EmailTaken());
        }

        var roleId = new PortalRoleId(input.RoleId);
        var assignable = await PortalOwnAccounts.EnsureAssignableAsync(store, principal, roleId, cancellationToken).ConfigureAwait(false);
        if (assignable.IsFailed)
        {
            return assignable.ToResult<Guid>();
        }

        // WR-P02: das Konto entsteht «eingeladen», ohne Passwort; wer einlädt, kennt nie ein Passwort.
        var account = PortalAccount.Invite(
            principal.WmsClientId,
            roleId,
            email,
            PortalAccountSupport.Clean(input.Contact),
            isMainAccount: false,
            now,
            PortalActors.ForAccount(principal.AccountId));
        store.AddAccount(principal.TenantId, account);
        store.AddNotification(PortalNotification.ForAccount(principal.TenantId, principal.WmsClientId, PortalNotificationKind.Invitation, account.Id, now));
        // Am eingeladenen Konto wie intern (Protokoll des Kontos, Grenze WR-P08); wer einlud, steht im Handelnden.
        store.AddEvent(PortalAccountSupport.Event(
            principal.TenantId, principal.WmsClientId, account.Id, PortalEventKinds.Invited, now,
            PortalActors.ForAccount(principal.AccountId), account.Id.Value));
        return Result.Ok(account.Id.Value);
    }
}

public sealed class UpdatePortalUserHandler(IPortalAccessGuard guard, IPortalAccountStore store, IDateTimeProvider clock)
    : ICommandHandler<UpdatePortalUser>
{
    public async Task<Result> Handle(UpdatePortalUser command, CancellationToken cancellationToken)
    {
        var allowed = guard.Require(PortalFunctions.UsersEdit);
        if (allowed.IsFailed)
        {
            return allowed.ToResult();
        }

        var principal = allowed.Value;
        var account = await PortalOwnAccounts.LoadAsync(store, principal, command.Id, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Result.Fail(PortalAccountErrors.AccountNotFound(command.Id));
        }

        if (account.IsMainAccount)
        {
            return Result.Fail(PortalAccountErrors.MainAccountProtected());
        }

        // WR-P03 auch ohne Wechsel der Rolle: Kontaktdaten und vor allem die E-Mail (neue Einladung) eines mächtigeren
        // Kontos ändert nur, wer dessen Rolle selbst vergeben dürfte.
        var manageable = await PortalOwnAccounts.EnsureManageableAsync(store, principal, account, cancellationToken).ConfigureAwait(false);
        if (manageable.IsFailed)
        {
            return manageable;
        }

        if (account.Status == PortalAccountStatus.Deactivated)
        {
            return Result.Fail(PortalAccountErrors.StatusInvalid("Ein deaktiviertes Konto kann nur intern wieder aktiviert werden."));
        }

        if (account.Version != command.Version)
        {
            return Result.Fail(PortalAccountErrors.VersionConflict());
        }

        var input = command.Input;
        var email = (input.Email ?? string.Empty).Trim();
        var roleId = new PortalRoleId(input.RoleId);
        var emailChanged = !string.Equals(PortalAccount.Normalize(email), account.NormalizedEmail, StringComparison.Ordinal);
        var roleChanged = roleId != account.RoleId;
        var own = account.Id == principal.AccountId;

        // WR-P03: das eigene Konto ändert seine Rolle nicht; die eigene E-Mail (Anmeldename) wechselt nur intern.
        if (own && roleChanged)
        {
            return Result.Fail(PortalAccountErrors.OwnAccount());
        }

        if (own && emailChanged)
        {
            return Result.Fail(PortalAccountErrors.OwnAccount());
        }

        if (roleChanged)
        {
            var assignable = await PortalOwnAccounts.EnsureAssignableAsync(store, principal, roleId, cancellationToken).ConfigureAwait(false);
            if (assignable.IsFailed)
            {
                return assignable;
            }
        }

        if (emailChanged && await store.IsEmailTakenAsync(PortalAccount.Normalize(email), account.Id, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(PortalAccountErrors.EmailTaken());
        }

        return await PortalAccountChanges.ApplyAsync(
            store, account, principal.TenantId, email, PortalAccountSupport.Clean(input.Contact), roleId, clock.UtcNow,
            PortalActors.ForAccount(principal.AccountId), cancellationToken).ConfigureAwait(false);
    }
}

public sealed class LockPortalUserHandler(IPortalAccessGuard guard, IPortalAccountStore store, IDateTimeProvider clock)
    : ICommandHandler<LockPortalUser>
{
    public async Task<Result> Handle(LockPortalUser command, CancellationToken cancellationToken)
    {
        var allowed = guard.Require(PortalFunctions.UsersEdit);
        if (allowed.IsFailed)
        {
            return allowed.ToResult();
        }

        var principal = allowed.Value;
        var checkedAccount = await PortalUserGuards.LoadForStatusChangeAsync(store, principal, command.Id, command.Version, cancellationToken)
            .ConfigureAwait(false);
        if (checkedAccount.IsFailed)
        {
            return checkedAccount.ToResult();
        }

        return await PortalAccountChanges.LockAsync(
            store, checkedAccount.Value, principal.TenantId, clock.UtcNow, PortalActors.ForAccount(principal.AccountId), cancellationToken).ConfigureAwait(false);
    }
}

public sealed class UnlockPortalUserHandler(IPortalAccessGuard guard, IPortalAccountStore store, IDateTimeProvider clock)
    : ICommandHandler<UnlockPortalUser>
{
    public async Task<Result> Handle(UnlockPortalUser command, CancellationToken cancellationToken)
    {
        var allowed = guard.Require(PortalFunctions.UsersEdit);
        if (allowed.IsFailed)
        {
            return allowed.ToResult();
        }

        var principal = allowed.Value;
        var checkedAccount = await PortalUserGuards.LoadForStatusChangeAsync(store, principal, command.Id, command.Version, cancellationToken)
            .ConfigureAwait(false);
        if (checkedAccount.IsFailed)
        {
            return checkedAccount.ToResult();
        }

        return PortalAccountChanges.Unlock(store, checkedAccount.Value, principal.TenantId, clock.UtcNow, PortalActors.ForAccount(principal.AccountId));
    }
}

public sealed class ResendPortalInvitationHandler(IPortalAccessGuard guard, IPortalAccountStore store, IDateTimeProvider clock)
    : ICommandHandler<ResendPortalInvitation>
{
    public async Task<Result> Handle(ResendPortalInvitation command, CancellationToken cancellationToken)
    {
        var allowed = guard.Require(PortalFunctions.UsersEdit);
        if (allowed.IsFailed)
        {
            return allowed.ToResult();
        }

        var principal = allowed.Value;
        var now = clock.UtcNow;
        var account = await PortalOwnAccounts.LoadAsync(store, principal, command.Id, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Result.Fail(PortalAccountErrors.AccountNotFound(command.Id));
        }

        var manageable = await PortalOwnAccounts.EnsureManageableAsync(store, principal, account, cancellationToken).ConfigureAwait(false);
        if (manageable.IsFailed)
        {
            return manageable;
        }

        // WR-P08: jede Einladung ist eine Mail und widerruft den vorherigen Link; die Ausgangsliste ist kein Werkzeug,
        // um ein Postfach zu fluten.
        var recent = await store.CountEventsSinceAsync(
            principal.TenantId, account.Id, PortalEventKinds.Invited, now.AddHours(-1), cancellationToken).ConfigureAwait(false);
        if (recent >= PortalAccountLimits.InvitationsPerHour)
        {
            return Result.Fail(PortalAccountErrors.InvitationLimitReached());
        }

        return await PortalAccountChanges.ResendInvitationAsync(
            store, account, principal.TenantId, now, PortalActors.ForAccount(principal.AccountId), cancellationToken).ConfigureAwait(false);
    }
}

public sealed class ListPortalRolesHandler(IPortalAccessGuard guard, IPortalAccountStore store) : IQueryHandler<ListPortalRoles, IReadOnlyList<PortalRoleDto>>
{
    public async Task<Result<IReadOnlyList<PortalRoleDto>>> Handle(ListPortalRoles query, CancellationToken cancellationToken)
    {
        var allowed = guard.Require(PortalFunctions.RolesRead);
        if (allowed.IsFailed)
        {
            return allowed.ToResult<IReadOnlyList<PortalRoleDto>>();
        }

        var roles = await store.ListRolesAsync(allowed.Value.TenantId, includeInactive: false, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<PortalRoleDto> result = roles.OrderBy(role => role.Number).Select(PortalAccountSupport.ToRoleDto).ToList();
        return Result.Ok(result);
    }
}

/// <summary>Prüfungen vor Sperren und Entsperren im Portal (WR-P09).</summary>
internal static class PortalUserGuards
{
    public static async Task<Result<PortalAccount>> LoadForStatusChangeAsync(
        IPortalAccountStore store,
        PortalPrincipal principal,
        Guid id,
        uint version,
        CancellationToken ct)
    {
        var account = await PortalOwnAccounts.LoadAsync(store, principal, id, ct).ConfigureAwait(false);
        if (account is null)
        {
            return Result.Fail<PortalAccount>(PortalAccountErrors.AccountNotFound(id));
        }

        if (account.Id == principal.AccountId)
        {
            return Result.Fail<PortalAccount>(PortalAccountErrors.OwnAccount());
        }

        if (account.IsMainAccount)
        {
            return Result.Fail<PortalAccount>(PortalAccountErrors.MainAccountProtected());
        }

        // WR-P03: ein mächtigeres Konto sperrt oder entsperrt nur, wer dessen Rolle selbst vergeben dürfte.
        var manageable = await PortalOwnAccounts.EnsureManageableAsync(store, principal, account, ct).ConfigureAwait(false);
        if (manageable.IsFailed)
        {
            return manageable.ToResult<PortalAccount>();
        }

        return account.Version != version
            ? Result.Fail<PortalAccount>(PortalAccountErrors.VersionConflict())
            : Result.Ok(account);
    }
}

/// <summary>
/// Änderungen an einem Konto, gleich im Portal und intern (WR-P07, WR-P09, WR-P10): Sitzungen enden, Links verfallen,
/// Mails gehen in die Ausgangsliste, das Protokoll hält fest, wer was geändert hat.
/// </summary>
public static class PortalAccountChanges
{
    /// <summary>Kontaktdaten, Rolle und E-Mail; ein Wechsel der E-Mail verlangt eine neue Einladung (WR-P10, WF-P13).</summary>
    public static async Task<Result> ApplyAsync(
        IPortalAccountStore store,
        PortalAccount account,
        Guid tenantId,
        string email,
        PortalContactData contact,
        PortalRoleId roleId,
        DateTimeOffset now,
        string actor,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(account);
        var parts = new List<string>();

        if (contact != account.Contact)
        {
            var changed = account.ChangeContact(contact);
            if (changed.IsFailed)
            {
                return PortalAccountSupport.ToResult(changed);
            }

            parts.Add("contact");
        }

        var endSessions = false;
        if (roleId != account.RoleId)
        {
            var changed = account.ChangeRole(roleId);
            if (changed.IsFailed)
            {
                return PortalAccountSupport.ToResult(changed);
            }

            parts.Add("role");
            endSessions = true;
        }

        var emailChanged = !string.Equals(PortalAccount.Normalize(email), account.NormalizedEmail, StringComparison.Ordinal);
        if (emailChanged)
        {
            var changed = account.ChangeEmail(email, now);
            if (changed.IsFailed)
            {
                return PortalAccountSupport.ToResult(changed);
            }

            parts.Add("email");
            endSessions = true;
            await PortalAccountSupport.RevokeTokensAsync(store, tenantId, account.Id, null, now, ct).ConfigureAwait(false);
            await PortalAccountSupport.CancelAccountNotificationsAsync(store, tenantId, account.WmsClientId, account.Id, now, ct).ConfigureAwait(false);
            store.AddNotification(PortalNotification.ForAccount(tenantId, account.WmsClientId, PortalNotificationKind.Invitation, account.Id, now));
        }

        else if (!string.Equals(email, account.Email, StringComparison.Ordinal))
        {
            // Nur Gross- und Kleinschreibung: derselbe Anmeldename, die Domäne ändert nur die Schreibweise.
            var changed = account.ChangeEmail(email, now);
            if (changed.IsFailed)
            {
                return PortalAccountSupport.ToResult(changed);
            }
        }

        if (endSessions)
        {
            await PortalAccountSupport.EndSessionsAsync(store, tenantId, account.Id, now, PortalSessionEndReasons.AccountChanged, ct).ConfigureAwait(false);
        }

        if (parts.Count > 0)
        {
            store.AddEvent(PortalAccountSupport.Event(
                tenantId, account.WmsClientId, account.Id, PortalEventKinds.AccountChanged, now, actor, account.Id.Value, string.Join(',', parts)));
        }

        return Result.Ok();
    }

    /// <summary>Sperrt das Konto; alle Sitzungen enden, offene Links verfallen (WR-P09).</summary>
    public static async Task<Result> LockAsync(IPortalAccountStore store, PortalAccount account, Guid tenantId, DateTimeOffset now, string actor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(account);
        var locked = account.Lock();
        if (locked.IsFailed)
        {
            return PortalAccountSupport.ToResult(locked);
        }

        await PortalAccountSupport.EndSessionsAsync(store, tenantId, account.Id, now, PortalSessionEndReasons.AccessRevoked, ct).ConfigureAwait(false);
        await PortalAccountSupport.RevokeTokensAsync(store, tenantId, account.Id, null, now, ct).ConfigureAwait(false);
        store.AddEvent(PortalAccountSupport.Event(tenantId, account.WmsClientId, account.Id, PortalEventKinds.AccountLocked, now, actor, account.Id.Value));
        return Result.Ok();
    }

    /// <summary>Entsperrt das Konto (WR-P09).</summary>
    public static Result Unlock(IPortalAccountStore store, PortalAccount account, Guid tenantId, DateTimeOffset now, string actor)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(account);
        var unlocked = account.Unlock();
        if (unlocked.IsFailed)
        {
            return PortalAccountSupport.ToResult(unlocked);
        }

        store.AddEvent(PortalAccountSupport.Event(tenantId, account.WmsClientId, account.Id, PortalEventKinds.AccountUnlocked, now, actor, account.Id.Value));
        return Result.Ok();
    }

    /// <summary>Sendet die Einladung neu: alte Links und noch nicht gesendete Einladungen verfallen (WR-P04).</summary>
    public static async Task<Result> ResendInvitationAsync(IPortalAccountStore store, PortalAccount account, Guid tenantId, DateTimeOffset now, string actor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(account);
        if (account.Status != PortalAccountStatus.Invited)
        {
            return Result.Fail(PortalAccountErrors.StatusInvalid("Nur ein Konto «eingeladen» erhält eine Einladung."));
        }

        var reset = account.ResetInvitation(now, actor);
        if (reset.IsFailed)
        {
            return PortalAccountSupport.ToResult(reset);
        }

        await PortalAccountSupport.RevokeTokensAsync(store, tenantId, account.Id, PortalTokenPurpose.Invitation, now, ct).ConfigureAwait(false);
        var pending = await store.ListOpenAccountNotificationsAsync(tenantId, account.WmsClientId, account.Id, ct).ConfigureAwait(false);
        foreach (var notification in pending.Where(notification => notification.Kind == PortalNotificationKind.Invitation))
        {
            notification.Cancel(now);
        }

        store.AddNotification(PortalNotification.ForAccount(tenantId, account.WmsClientId, PortalNotificationKind.Invitation, account.Id, now));
        store.AddEvent(PortalAccountSupport.Event(tenantId, account.WmsClientId, account.Id, PortalEventKinds.Invited, now, actor, account.Id.Value, "resend"));
        return Result.Ok();
    }
}
