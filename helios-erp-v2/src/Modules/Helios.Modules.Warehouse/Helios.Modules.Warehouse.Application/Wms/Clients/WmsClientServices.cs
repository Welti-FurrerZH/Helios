using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Clients;

/// <summary>Lagerkunden für die anderen Teile (Kern 6.6): ohne Verfolgung, ohne Rechteprüfung (prüft der Aufrufer).</summary>
public sealed class WmsClientDirectory(IWmsClientReadStore store, IWarehouseNames names, ICurrentUser currentUser) : IWmsClientDirectory
{
    /// <summary>Höchstens so viele Lagerkunden zeigt die Auswahl am Gerät (heute rund 70).</summary>
    public const int MaxDeviceClients = 2_000;

    public async Task<WmsClientInfo?> GetAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var client = await store.FindAsync(clientId, cancellationToken).ConfigureAwait(false);
        return client is null ? null : WmsClientSupport.Info(client);
    }

    public async Task<IReadOnlyList<WmsClientInfo>> GetManyAsync(IReadOnlyCollection<Guid> clientIds, CancellationToken cancellationToken)
    {
        var clients = await store.ListByIdsAsync(clientIds, cancellationToken).ConfigureAwait(false);
        return [.. clients.Select(WmsClientSupport.Info)];
    }

    public async Task<WmsClientInfo?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken)
    {
        var client = await store.FindByLegacyIdAsync(legacyId, cancellationToken).ConfigureAwait(false);
        return client is null ? null : WmsClientSupport.Info(client);
    }

    public async Task<IReadOnlyList<WmsClientOption>> ListForDevicesAsync(CancellationToken cancellationToken)
    {
        var clients = await store.ListForDevicesAsync(MaxDeviceClients, cancellationToken).ConfigureAwait(false);
        return [.. clients.Select(client => new WmsClientOption(client.Id.Value, client.Abbreviation, client.Name))];
    }

    public async Task<IReadOnlySet<Guid>?> GetVisibleClientIdsAsync(CancellationToken cancellationToken)
    {
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        if (scope.SeesAll)
        {
            return null;
        }

        var ids = await store.ListIdsOfDepartmentAsync(scope.DepartmentId!.Value, cancellationToken).ConfigureAwait(false);
        return ids.ToHashSet();
    }

    public async Task<WmsClientPaperFacts?> GetPaperFactsAsync(Guid clientId, string language, CancellationToken cancellationToken)
    {
        var client = await store.FindAsync(clientId, cancellationToken).ConfigureAwait(false);
        if (client is null)
        {
            return null;
        }

        var texts = client.Texts.For(language);
        return new WmsClientPaperFacts(
            client.Id.Value,
            client.Number,
            string.IsNullOrWhiteSpace(texts.DisplayName) ? client.Name : texts.DisplayName,
            client.DepartmentId == Guid.Empty ? null : client.DepartmentId,
            texts.DocumentHeader,
            texts.DocumentFooter);
    }
}

/// <summary>Standort (Auftragsgruppe) der Scanner-Benutzer für die Geräteliste (WR-52).</summary>
public sealed class WmsUserSettings(IWmsUserSettingRepository settings) : IWmsUserSettings
{
    public async Task<WmsUserSettingInfo?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var setting = await settings.FindAsync(userId, cancellationToken).ConfigureAwait(false);
        return setting is null ? null : new WmsUserSettingInfo(setting.UserId, setting.OrderGroup);
    }

    public async Task<IReadOnlyList<WmsUserSettingInfo>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await settings.ListAsync(WmsClientLimits.MaxUserSettings, cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(setting => new WmsUserSettingInfo(setting.UserId, setting.OrderGroup))];
    }
}

/// <summary>
/// Setzt den Standort eines Scanner-Benutzers (Reiter «Scanner-Benutzer» von Teil 3). Der Benutzer muss bekannt sein,
/// sofern die Benutzerliste erreichbar ist; ein leerer Standort bleibt als leere Einstellung stehen.
/// </summary>
public sealed class SetWmsUserOrderGroupHandler(IWmsUserSettingRepository settings, IWarehouseNames names, ICurrentUser currentUser)
    : ICommandHandler<SetWmsUserOrderGroup>
{
    public async Task<Result> Handle(SetWmsUserOrderGroup command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ScannerSetupEdit);
        if (access.IsFailed)
        {
            return access;
        }

        if (names.IsAvailable)
        {
            var users = await names.GetUsersAsync([command.UserId], cancellationToken).ConfigureAwait(false);
            if (!users.Any(user => user.Id == command.UserId))
            {
                return Result.Fail(WarehouseErrors.Rule(WmsClientRuleNames.UserUnknown, "Der Benutzer ist unbekannt."));
            }
        }

        try
        {
            var setting = await settings.FindAsync(command.UserId, cancellationToken).ConfigureAwait(false);
            if (setting is null)
            {
                settings.Add(WmsUserSetting.Create(Guid.CreateVersion7(), command.UserId, command.OrderGroup ?? string.Empty));
            }
            else
            {
                setting.SetOrderGroup(command.OrderGroup ?? string.Empty);
            }

            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }
    }
}

/// <summary>Standorte der Scanner-Benutzer mit Namen und Kürzel.</summary>
public sealed class ListWmsUserSettingsHandler(IWmsUserSettingRepository settings, IWarehouseNames names, ICurrentUser currentUser)
    : IQueryHandler<ListWmsUserSettings, IReadOnlyList<WmsUserSettingDto>>
{
    public async Task<Result<IReadOnlyList<WmsUserSettingDto>>> Handle(ListWmsUserSettings query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ScannerSetupView);
        if (access.IsFailed)
        {
            return Result.Fail<IReadOnlyList<WmsUserSettingDto>>(access.Errors);
        }

        var rows = await settings.ListAsync(WmsClientLimits.MaxUserSettings, cancellationToken).ConfigureAwait(false);
        var users = new Dictionary<Guid, WarehouseUserName>();
        if (names.IsAvailable && rows.Count > 0)
        {
            foreach (var chunk in rows.Select(row => row.UserId).Distinct().Chunk(WmsClientLimits.MaxChunk))
            {
                foreach (var user in await names.GetUsersAsync(chunk, cancellationToken).ConfigureAwait(false))
                {
                    users[user.Id] = user;
                }
            }
        }

        var result = rows
            .Select(row => new WmsUserSettingDto(
                row.UserId,
                users.TryGetValue(row.UserId, out var user) ? user.DisplayName : string.Empty,
                user?.Initials ?? string.Empty,
                row.OrderGroup))
            .OrderBy(row => row.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.UserId)
            .ToList();
        return Result.Ok<IReadOnlyList<WmsUserSettingDto>>(result);
    }
}
