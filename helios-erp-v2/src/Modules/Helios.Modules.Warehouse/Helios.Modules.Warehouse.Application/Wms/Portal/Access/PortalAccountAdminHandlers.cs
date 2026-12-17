using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Access;

// ---------------------------------------------------------------------------
// Konten intern verwalten (5.6): ohne Einschränkung auf das Hauptkonto, Deaktivieren mit «.delete» (WR-P22)
// ---------------------------------------------------------------------------

public sealed class ListPortalAccountsAdminHandler(
    ICurrentUser currentUser,
    IWmsClientDirectory clients,
    IPortalAccountRepository accounts,
    IPortalRoleRepository roles,
    IPortalAccountStore store,
    IDateTimeProvider clock)
    : IQueryHandler<ListPortalAccountsAdmin, IReadOnlyList<PortalAccountAdminDto>>
{
    public async Task<Result<IReadOnlyList<PortalAccountAdminDto>>> Handle(ListPortalAccountsAdmin query, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.View);
        if (tenant.IsFailed)
        {
            return tenant.ToResult<IReadOnlyList<PortalAccountAdminDto>>();
        }

        var client = await PortalAdminSupport.ClientAsync(clients, query.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return client.ToResult<IReadOnlyList<PortalAccountAdminDto>>();
        }

        var list = await accounts.ListByClientAsync(query.ClientId, query.IncludeDeactivated, cancellationToken).ConfigureAwait(false);
        var roleNames = (await roles.ListAsync(true, cancellationToken).ConfigureAwait(false)).ToDictionary(role => role.Id, role => role.Name);
        var open = await store.ListAccountsWithOpenInvitationAsync(
            tenant.Value, list.Select(account => account.Id).ToList(), clock.UtcNow, cancellationToken).ConfigureAwait(false);

        IReadOnlyList<PortalAccountAdminDto> result = list
            .Where(account => query.IncludeDeactivated || account.Status != PortalAccountStatus.Deactivated)
            .OrderByDescending(account => account.IsMainAccount)
            .ThenBy(account => account.LastName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(account => account.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(account => account.Email, StringComparer.OrdinalIgnoreCase)
            .Select(account => new PortalAccountAdminDto(
                account.Id.Value,
                account.Version,
                account.Email,
                account.Contact,
                account.RoleId.Value,
                roleNames.GetValueOrDefault(account.RoleId, string.Empty),
                account.Status,
                account.LastSignInAt,
                account.InvitedAt,
                open.Contains(account.Id),
                account.IsMainAccount))
            .ToList();
        return Result.Ok(result);
    }
}

public sealed class InvitePortalAccountAdminHandler(
    ICurrentUser currentUser,
    IWmsClientDirectory clients,
    IPortalAccountRepository accounts,
    IPortalRoleRepository roles,
    IPortalAccountStore store,
    IDateTimeProvider clock)
    : ICommandHandler<InvitePortalAccountAdmin, Guid>
{
    public async Task<Result<Guid>> Handle(InvitePortalAccountAdmin command, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.Edit);
        if (tenant.IsFailed)
        {
            return tenant.ToResult<Guid>();
        }

        var client = await PortalAdminSupport.ClientAsync(clients, command.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return client.ToResult<Guid>();
        }

        var input = command.Input;
        var email = PortalText.Clean(input.Email);
        if (await store.IsEmailTakenAsync(PortalAccount.Normalize(email), null, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail<Guid>(PortalAccountErrors.EmailTaken());
        }

        var role = await roles.GetAsync(new PortalRoleId(input.RoleId), cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            return Result.Fail<Guid>(PortalAccountErrors.RoleNotFound(input.RoleId));
        }

        if (!role.IsActive)
        {
            return Result.Fail<Guid>(PortalAccountErrors.RoleInactive());
        }

        if (command.IsMainAccount)
        {
            var existing = await accounts.ListByClientAsync(command.ClientId, false, cancellationToken).ConfigureAwait(false);
            if (existing.Any(account => account.IsMainAccount && account.Status != PortalAccountStatus.Deactivated))
            {
                return Result.Fail<Guid>(PortalAccountErrors.StatusInvalid("Der Lagerkunde hat bereits ein Hauptkonto."));
            }
        }

        var now = clock.UtcNow;
        var actor = PortalAdminSupport.Actor(currentUser);
        var account = PortalAccount.Invite(
            command.ClientId, role.Id, email, PortalAccountSupport.Clean(input.Contact), command.IsMainAccount, now, actor);
        accounts.Add(account);
        store.AddNotification(PortalNotification.ForAccount(tenant.Value, command.ClientId, PortalNotificationKind.Invitation, account.Id, now));
        store.AddEvent(PortalAccountSupport.Event(
            tenant.Value, command.ClientId, account.Id, PortalEventKinds.Invited, now, actor, account.Id.Value, command.IsMainAccount ? "main" : null));
        return Result.Ok(account.Id.Value);
    }
}

public sealed class UpdatePortalAccountAdminHandler(
    ICurrentUser currentUser,
    IPortalAccountRepository accounts,
    IPortalRoleRepository roles,
    IPortalAccountStore store,
    IDateTimeProvider clock)
    : ICommandHandler<UpdatePortalAccountAdmin>
{
    public async Task<Result> Handle(UpdatePortalAccountAdmin command, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.Edit);
        if (tenant.IsFailed)
        {
            return tenant.ToResult();
        }

        var loaded = await PortalAccountAdminSupport.LoadAsync(accounts, command.Id, command.Version, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var account = loaded.Value;
        var input = command.Input;
        var email = PortalText.Clean(input.Email);
        var roleId = new PortalRoleId(input.RoleId);
        if (roleId != account.RoleId)
        {
            var role = await roles.GetAsync(roleId, cancellationToken).ConfigureAwait(false);
            if (role is null)
            {
                return Result.Fail(PortalAccountErrors.RoleNotFound(input.RoleId));
            }

            if (!role.IsActive)
            {
                return Result.Fail(PortalAccountErrors.RoleInactive());
            }
        }

        var normalized = PortalAccount.Normalize(email);
        if (normalized != account.NormalizedEmail && await store.IsEmailTakenAsync(normalized, account.Id, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(PortalAccountErrors.EmailTaken());
        }

        return await PortalAccountChanges.ApplyAsync(
            store, account, tenant.Value, email, PortalAccountSupport.Clean(input.Contact), roleId, clock.UtcNow,
            PortalAdminSupport.Actor(currentUser), cancellationToken).ConfigureAwait(false);
    }
}

public sealed class LockPortalAccountAdminHandler(ICurrentUser currentUser, IPortalAccountRepository accounts, IPortalAccountStore store, IDateTimeProvider clock)
    : ICommandHandler<LockPortalAccountAdmin>
{
    public async Task<Result> Handle(LockPortalAccountAdmin command, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.Edit);
        if (tenant.IsFailed)
        {
            return tenant.ToResult();
        }

        var loaded = await PortalAccountAdminSupport.LoadAsync(accounts, command.Id, command.Version, cancellationToken).ConfigureAwait(false);
        return loaded.IsFailed
            ? loaded.ToResult()
            : await PortalAccountChanges.LockAsync(store, loaded.Value, tenant.Value, clock.UtcNow, PortalAdminSupport.Actor(currentUser), cancellationToken).ConfigureAwait(false);
    }
}

public sealed class UnlockPortalAccountAdminHandler(ICurrentUser currentUser, IPortalAccountRepository accounts, IPortalAccountStore store, IDateTimeProvider clock)
    : ICommandHandler<UnlockPortalAccountAdmin>
{
    public async Task<Result> Handle(UnlockPortalAccountAdmin command, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.Edit);
        if (tenant.IsFailed)
        {
            return tenant.ToResult();
        }

        var loaded = await PortalAccountAdminSupport.LoadAsync(accounts, command.Id, command.Version, cancellationToken).ConfigureAwait(false);
        return loaded.IsFailed
            ? loaded.ToResult()
            : PortalAccountChanges.Unlock(store, loaded.Value, tenant.Value, clock.UtcNow, PortalAdminSupport.Actor(currentUser));
    }
}

public sealed class ReactivatePortalAccountHandler(ICurrentUser currentUser, IPortalAccountRepository accounts, IPortalAccountStore store, IDateTimeProvider clock)
    : ICommandHandler<ReactivatePortalAccount>
{
    public async Task<Result> Handle(ReactivatePortalAccount command, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.Edit);
        if (tenant.IsFailed)
        {
            return tenant.ToResult();
        }

        var loaded = await PortalAccountAdminSupport.LoadAsync(accounts, command.Id, command.Version, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var account = loaded.Value;
        if (account.IsMainAccount)
        {
            var others = await accounts.ListByClientAsync(account.WmsClientId, false, cancellationToken).ConfigureAwait(false);
            if (others.Any(other => other.Id != account.Id && other.IsMainAccount && other.Status != PortalAccountStatus.Deactivated))
            {
                return Result.Fail(PortalAccountErrors.StatusInvalid("Der Lagerkunde hat bereits ein anderes Hauptkonto."));
            }
        }

        var now = clock.UtcNow;
        var reactivated = account.Reactivate(now);
        if (reactivated.IsFailed)
        {
            return PortalAccountSupport.ToResult(reactivated);
        }

        // 3.6: wieder «eingeladen» ohne Passwort; die Einladung geht in derselben Speicherung in die Ausgangsliste.
        var actor = PortalAdminSupport.Actor(currentUser);
        store.AddNotification(PortalNotification.ForAccount(tenant.Value, account.WmsClientId, PortalNotificationKind.Invitation, account.Id, now));
        store.AddEvent(PortalAccountSupport.Event(tenant.Value, account.WmsClientId, account.Id, PortalEventKinds.AccountChanged, now, actor, account.Id.Value, "reactivated"));
        return Result.Ok();
    }
}

public sealed class DeactivatePortalAccountHandler(ICurrentUser currentUser, IPortalAccountRepository accounts, IPortalAccountStore store, IDateTimeProvider clock)
    : ICommandHandler<DeactivatePortalAccount>
{
    public async Task<Result> Handle(DeactivatePortalAccount command, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.Delete);
        if (tenant.IsFailed)
        {
            return tenant.ToResult();
        }

        var loaded = await PortalAccountAdminSupport.LoadAsync(accounts, command.Id, command.Version, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var account = loaded.Value;
        var now = clock.UtcNow;
        var deactivated = account.Deactivate();
        if (deactivated.IsFailed)
        {
            return PortalAccountSupport.ToResult(deactivated);
        }

        // WR-P09, WR-P13, E-P8: nie gelöscht; Sitzungen enden, Links und noch nicht gesendete Mails verfallen.
        await PortalAccountSupport.EndSessionsAsync(store, tenant.Value, account.Id, now, PortalSessionEndReasons.AccessRevoked, cancellationToken).ConfigureAwait(false);
        await PortalAccountSupport.RevokeTokensAsync(store, tenant.Value, account.Id, null, now, cancellationToken).ConfigureAwait(false);
        await PortalAccountSupport.CancelAccountNotificationsAsync(store, tenant.Value, account.WmsClientId, account.Id, now, cancellationToken).ConfigureAwait(false);
        store.AddEvent(PortalAccountSupport.Event(
            tenant.Value, account.WmsClientId, account.Id, PortalEventKinds.AccountDeactivated, now, PortalAdminSupport.Actor(currentUser), account.Id.Value));
        return Result.Ok();
    }
}

public sealed class ResendPortalInvitationAdminHandler(ICurrentUser currentUser, IPortalAccountRepository accounts, IPortalAccountStore store, IDateTimeProvider clock)
    : ICommandHandler<ResendPortalInvitationAdmin>
{
    public async Task<Result> Handle(ResendPortalInvitationAdmin command, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.Edit);
        if (tenant.IsFailed)
        {
            return tenant.ToResult();
        }

        var account = await accounts.GetAsync(new PortalAccountId(command.Id), cancellationToken).ConfigureAwait(false);
        return account is null
            ? Result.Fail(PortalAccountErrors.AccountNotFound(command.Id))
            : await PortalAccountChanges.ResendInvitationAsync(store, account, tenant.Value, clock.UtcNow, PortalAdminSupport.Actor(currentUser), cancellationToken).ConfigureAwait(false);
    }
}

public sealed class ListPortalAccountEventsHandler(ICurrentUser currentUser, IPortalAccountRepository accounts, IPortalAccountStore store)
    : IQueryHandler<ListPortalAccountEvents, IReadOnlyList<PortalEventDto>>
{
    public async Task<Result<IReadOnlyList<PortalEventDto>>> Handle(ListPortalAccountEvents query, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.View);
        if (tenant.IsFailed)
        {
            return tenant.ToResult<IReadOnlyList<PortalEventDto>>();
        }

        var account = await accounts.GetAsync(new PortalAccountId(query.Id), cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Result.Fail<IReadOnlyList<PortalEventDto>>(PortalAccountErrors.AccountNotFound(query.Id));
        }

        var take = Math.Clamp(query.Take, 1, PortalAccountLimits.MaxEventsTake);
        var events = await store.ListEventsAsync(tenant.Value, account.Id, take, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<PortalEventDto> result = events.Select(entry => new PortalEventDto(entry.At, entry.Kind, entry.Actor, entry.Detail)).ToList();
        return Result.Ok(result);
    }
}

/// <summary>
/// Stichtag (5.12, F-10): eine Einladung je Konto «eingeladen» ohne offene Einladung, nur bei freigegebenem Portal.
/// </summary>
public sealed class SendPendingPortalInvitationsHandler(
    ICurrentUser currentUser,
    IPortalAccountRepository accounts,
    IPortalAccountStore store,
    IDateTimeProvider clock)
    : ICommandHandler<SendPendingPortalInvitations, int>
{
    public async Task<Result<int>> Handle(SendPendingPortalInvitations command, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.Edit);
        if (tenant.IsFailed)
        {
            return tenant.ToResult<int>();
        }

        var now = clock.UtcNow;
        var actor = PortalAdminSupport.Actor(currentUser);
        var candidates = (await accounts.ListPendingInvitationsAsync(command.ClientId, cancellationToken).ConfigureAwait(false))
            .Where(account => account.Status == PortalAccountStatus.Invited)
            .Take(PortalAccountLimits.MaxPendingInvitations)
            .ToList();
        var open = await store.ListAccountsWithOpenInvitationAsync(tenant.Value, candidates.Select(account => account.Id).ToList(), now, cancellationToken)
            .ConfigureAwait(false);

        var sent = 0;
        foreach (var group in candidates.Where(account => !open.Contains(account.Id)).GroupBy(account => account.WmsClientId))
        {
            var gate = await store.GetClientGateAsync(tenant.Value, group.Key, cancellationToken).ConfigureAwait(false);
            if (gate is null || !gate.AllowsSignIn)
            {
                continue;
            }

            foreach (var account in group)
            {
                if (account.ResetInvitation(now, actor).IsFailed)
                {
                    continue;
                }

                store.AddNotification(PortalNotification.ForAccount(tenant.Value, account.WmsClientId, PortalNotificationKind.Invitation, account.Id, now));
                store.AddEvent(PortalAccountSupport.Event(tenant.Value, account.WmsClientId, account.Id, PortalEventKinds.Invited, now, actor, account.Id.Value, "cutover"));
                sent++;
            }
        }

        return Result.Ok(sent);
    }
}

/// <summary>Laden eines Kontos für die interne Verwaltung (Mandant aus dem Repository, Versionsprüfung).</summary>
internal static class PortalAccountAdminSupport
{
    public static async Task<Result<PortalAccount>> LoadAsync(IPortalAccountRepository accounts, Guid id, uint version, CancellationToken ct)
    {
        var account = await accounts.GetAsync(new PortalAccountId(id), ct).ConfigureAwait(false);
        if (account is null)
        {
            return Result.Fail<PortalAccount>(PortalAccountErrors.AccountNotFound(id));
        }

        return account.Version != version
            ? Result.Fail<PortalAccount>(PortalAccountErrors.VersionConflict())
            : Result.Ok(account);
    }
}
