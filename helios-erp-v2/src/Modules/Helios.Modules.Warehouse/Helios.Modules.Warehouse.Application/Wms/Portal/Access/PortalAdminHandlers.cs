using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Access;

/// <summary>Gemeinsame Prüfungen der internen Verwaltung: Recht, Mandant, Lagerkunde.</summary>
internal static class PortalAdminSupport
{
    /// <summary>Recht und Mandant des angemeldeten Benutzers.</summary>
    public static Result<Guid> Ensure(ICurrentUser currentUser, string permission)
    {
        var allowed = WarehousePermissions.EnsurePermission(currentUser, permission);
        if (allowed.IsFailed)
        {
            return allowed.ToResult<Guid>();
        }

        return currentUser.TenantId is { } tenant && tenant.Value != Guid.Empty
            ? Result.Ok(tenant.Value)
            : Result.Fail<Guid>(UnauthorizedError.TenantMissing());
    }

    /// <summary>Handelnder in Protokoll und «eingeladen von».</summary>
    public static string Actor(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? "system" : currentUser.UserName;

    /// <summary>Der Lagerkunde besteht und ist nicht gelöscht.</summary>
    public static async Task<Result<WmsClientInfo>> ClientAsync(IWmsClientDirectory clients, Guid clientId, CancellationToken ct)
    {
        var client = await clients.GetAsync(clientId, ct).ConfigureAwait(false);
        return client is null || client.IsDeleted
            ? Result.Fail<WmsClientInfo>(PortalAccountErrors.ClientNotFound(clientId))
            : Result.Ok(client);
    }
}

// ---------------------------------------------------------------------------
// Maske «Zugriffsberechtigung Web» (WCTX/ContextAccessWeb; WR-P14 bis WR-P16, WR-P20)
// ---------------------------------------------------------------------------

public sealed class GetPortalAccessMatrixHandler(
    ICurrentUser currentUser,
    IWmsClientDirectory clients,
    IPortalRoleRepository roles,
    IPortalAccessRepository access)
    : IQueryHandler<GetPortalAccessMatrix, PortalAccessMatrixDto>
{
    public async Task<Result<PortalAccessMatrixDto>> Handle(GetPortalAccessMatrix query, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.View);
        if (tenant.IsFailed)
        {
            return tenant.ToResult<PortalAccessMatrixDto>();
        }

        var client = await PortalAdminSupport.ClientAsync(clients, query.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return client.ToResult<PortalAccessMatrixDto>();
        }

        var activeRoles = (await roles.ListAsync(false, cancellationToken).ConfigureAwait(false))
            .Where(role => role.IsActive)
            .OrderBy(role => role.Number)
            .ToList();

        // WR-P16: Lesen schreibt nie; ohne Rechte-Kopf ist jede Zelle «nicht berechtigt».
        var profile = await access.GetByClientAsync(query.ClientId, cancellationToken).ConfigureAwait(false);
        var order = activeRoles.Select((role, index) => (role.Id, index)).ToDictionary(entry => entry.Id, entry => entry.index);
        IReadOnlyList<PortalAccessCell> cells = profile is null
            ? []
            : profile.Permissions
                .Where(permission => order.ContainsKey(permission.RoleId) && PortalFunctions.IsKnown(permission.Function))
                .OrderBy(permission => order[permission.RoleId])
                .ThenBy(permission => PortalFunctions.Find(permission.Function)!.SortOrder)
                .Select(permission => new PortalAccessCell(permission.RoleId.Value, permission.Function, permission.IsEnabled))
                .ToList();

        return Result.Ok(new PortalAccessMatrixDto(
            query.ClientId,
            profile?.Version ?? 0,
            activeRoles.Select(PortalAccountSupport.ToRoleDto).ToList(),
            PortalFunctions.All,
            cells));
    }
}

public sealed class SavePortalAccessMatrixHandler(
    ICurrentUser currentUser,
    IWmsClientDirectory clients,
    IPortalRoleRepository roles,
    IPortalAccessRepository access,
    IPortalAccountStore store,
    IDateTimeProvider clock)
    : ICommandHandler<SavePortalAccessMatrix, uint>
{
    public async Task<Result<uint>> Handle(SavePortalAccessMatrix command, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.Edit);
        if (tenant.IsFailed)
        {
            return tenant.ToResult<uint>();
        }

        var client = await PortalAdminSupport.ClientAsync(clients, command.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return client.ToResult<uint>();
        }

        var profile = await access.GetByClientAsync(command.ClientId, cancellationToken).ConfigureAwait(false);
        if (profile is null)
        {
            if (command.Version is > 0)
            {
                return Result.Fail<uint>(PortalAccountErrors.VersionConflict());
            }

            profile = PortalAccessProfile.Create(command.ClientId);
            access.Add(profile);
        }
        else if (command.Version != profile.Version)
        {
            return Result.Fail<uint>(PortalAccountErrors.VersionConflict());
        }

        // Nur aktive Rollen stehen in der Maske; eine Zelle einer fremden, gelöschten oder deaktivierten Rolle ist ein Fehler.
        foreach (var roleId in command.Changes.Select(change => change.RoleId).Distinct())
        {
            var role = await roles.GetAsync(new PortalRoleId(roleId), cancellationToken).ConfigureAwait(false);
            if (role is null)
            {
                return Result.Fail<uint>(PortalAccountErrors.RoleNotFound(roleId));
            }

            if (!role.IsActive)
            {
                return Result.Fail<uint>(PortalAccountErrors.RoleInactive());
            }
        }

        // WR-P16: nur geänderte Zellen; eine fehlende Zeile gilt als «nicht berechtigt».
        var changed = 0;
        foreach (var change in command.Changes)
        {
            var roleId = new PortalRoleId(change.RoleId);
            if (profile.EnabledFunctions(roleId).Contains(change.Function) == change.IsEnabled)
            {
                continue;
            }

            var set = profile.Set(roleId, change.Function, change.IsEnabled);
            if (set.IsFailed)
            {
                return PortalAccountSupport.ToResult(set).ToResult<uint>();
            }

            changed++;
        }

        if (changed == 0)
        {
            return Result.Ok(profile.Version);
        }

        store.AddEvent(PortalAccountSupport.Event(
            tenant.Value, command.ClientId, null, PortalEventKinds.PermissionsChanged, clock.UtcNow, PortalAdminSupport.Actor(currentUser),
            command.ClientId, changed.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        // Speichern hier, damit die neue Versionsmarke zurückgeht; ein gleichzeitiges Speichern ergibt 409.
        await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Ok(profile.Version);
    }
}

public sealed class ListPortalRolesAdminHandler(ICurrentUser currentUser, IPortalRoleRepository roles)
    : IQueryHandler<ListPortalRolesAdmin, IReadOnlyList<PortalRoleDto>>
{
    public async Task<Result<IReadOnlyList<PortalRoleDto>>> Handle(ListPortalRolesAdmin query, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.View);
        if (tenant.IsFailed)
        {
            return tenant.ToResult<IReadOnlyList<PortalRoleDto>>();
        }

        var list = await roles.ListAsync(query.IncludeInactive, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<PortalRoleDto> result = list
            .Where(role => query.IncludeInactive || role.IsActive)
            .OrderBy(role => role.Number)
            .Select(PortalAccountSupport.ToRoleDto)
            .ToList();
        return Result.Ok(result);
    }
}

public sealed class SavePortalRoleHandler(
    ICurrentUser currentUser,
    IPortalRoleRepository roles,
    IPortalAccountRepository accounts)
    : ICommandHandler<SavePortalRole, Guid>
{
    public async Task<Result<Guid>> Handle(SavePortalRole command, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.Edit);
        if (tenant.IsFailed)
        {
            return tenant.ToResult<Guid>();
        }

        if (command.Id is null)
        {
            var existing = await roles.ListAsync(true, cancellationToken).ConfigureAwait(false);
            if (existing.Any(role => role.Number == command.Number))
            {
                return Result.Fail<Guid>(ConflictError.AlreadyExists("Portalrolle", command.Number));
            }

            var created = PortalRole.Create(command.Number, command.Name, command.Description ?? string.Empty, null);
            roles.Add(created);
            if (!command.IsActive)
            {
                var deactivated = created.Deactivate(false);
                if (deactivated.IsFailed)
                {
                    return PortalAccountSupport.ToResult(deactivated).ToResult<Guid>();
                }
            }

            return Result.Ok(created.Id.Value);
        }

        var role = await roles.GetAsync(new PortalRoleId(command.Id.Value), cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            return Result.Fail<Guid>(PortalAccountErrors.RoleNotFound(command.Id.Value));
        }

        if (command.Version != role.Version)
        {
            return Result.Fail<Guid>(PortalAccountErrors.VersionConflict());
        }

        if (command.Number != role.Number)
        {
            return Result.Fail<Guid>(new ValidationError(nameof(SavePortalRole.Number), "Die Nummer einer Rolle bleibt fest; sie nennt die Rolle in Übernahme und Bericht."));
        }

        role.Update(command.Name, command.Description ?? string.Empty);

        if (role.IsActive && !command.IsActive)
        {
            // WR-P20: eine Rolle mit aktiven Konten wird nicht deaktiviert.
            var inUse = await accounts.AnyActiveWithRoleAsync(role.Id, cancellationToken).ConfigureAwait(false);
            var deactivated = role.Deactivate(inUse);
            if (deactivated.IsFailed)
            {
                return PortalAccountSupport.ToResult(deactivated).ToResult<Guid>();
            }
        }
        else if (!role.IsActive && command.IsActive)
        {
            role.Activate();
        }

        return Result.Ok(role.Id.Value);
    }
}

// ---------------------------------------------------------------------------
// Bereich «Portal» der Maske «Lagerkunde» (WCTX/CompanyDepartment:258-262)
// ---------------------------------------------------------------------------

public sealed class GetPortalClientSettingsHandler(
    ICurrentUser currentUser,
    IWmsClientDirectory clients,
    IPortalClientSettingsRepository settings)
    : IQueryHandler<GetPortalClientSettings, PortalClientSettingsDto>
{
    public async Task<Result<PortalClientSettingsDto>> Handle(GetPortalClientSettings query, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.View);
        if (tenant.IsFailed)
        {
            return tenant.ToResult<PortalClientSettingsDto>();
        }

        var client = await PortalAdminSupport.ClientAsync(clients, query.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return client.ToResult<PortalClientSettingsDto>();
        }

        var current = await settings.GetByClientAsync(query.ClientId, cancellationToken).ConfigureAwait(false);
        return Result.Ok(current is null
            ? new PortalClientSettingsDto(query.ClientId, 0, false, [], null, false)
            : new PortalClientSettingsDto(
                query.ClientId,
                current.Version,
                current.IsEnabled,
                current.ConfirmationRecipients,
                current.ConfirmationText,
                current.ShowItemPrices));
    }
}

public sealed class SavePortalClientSettingsHandler(
    ICurrentUser currentUser,
    IWmsClientDirectory clients,
    IPortalClientSettingsRepository settings,
    IPortalAccountStore store,
    IDateTimeProvider clock)
    : ICommandHandler<SavePortalClientSettings, uint>
{
    public async Task<Result<uint>> Handle(SavePortalClientSettings command, CancellationToken cancellationToken)
    {
        var tenant = PortalAdminSupport.Ensure(currentUser, PortalAdminPermissions.Edit);
        if (tenant.IsFailed)
        {
            return tenant.ToResult<uint>();
        }

        var client = await PortalAdminSupport.ClientAsync(clients, command.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return client.ToResult<uint>();
        }

        var current = await settings.GetByClientAsync(command.ClientId, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            if (command.Version is > 0)
            {
                return Result.Fail<uint>(PortalAccountErrors.VersionConflict());
            }

            current = PortalClientSettings.Create(command.ClientId);
            settings.Add(current);
        }
        else if (command.Version != current.Version)
        {
            return Result.Fail<uint>(PortalAccountErrors.VersionConflict());
        }

        var wasEnabled = current.IsEnabled;
        var recipients = (command.ConfirmationRecipients ?? [])
            .Select(PortalText.Clean)
            .Where(address => address.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        // Die Domäne prüft Empfänger und bereinigt den formatierten Text (RichText.Sanitize).
        current.Update(command.IsEnabled, recipients, command.ConfirmationText, command.ShowItemPrices);

        if (wasEnabled && !command.IsEnabled)
        {
            // WR-P07: wird das Portal des Lagerkunden gesperrt, enden alle Sitzungen seiner Konten; noch nicht gesendete
            // Einladungen und Passwort-Mails verfallen (3.6).
            var now = clock.UtcNow;
            foreach (var session in await store.ListOpenSessionsOfClientAsync(tenant.Value, command.ClientId, cancellationToken).ConfigureAwait(false))
            {
                session.End(now, PortalSessionEndReasons.AccessRevoked);
            }

            await PortalAccountSupport.CancelAccountNotificationsAsync(store, tenant.Value, command.ClientId, null, now, cancellationToken).ConfigureAwait(false);
        }

        await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Ok(current.Version);
    }
}
