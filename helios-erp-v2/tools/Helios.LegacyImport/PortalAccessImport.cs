using System.Globalization;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Portalrollen und die Rechte je Lagerkunde, Rolle und Funktion (Befehl <c>portal-access</c>; Entwurf
/// «Kundenportal» 7.1, 7.3). Vorher: <c>wms-clients</c>. Danach: <c>portal-accounts</c>, <c>portal-addresses</c>,
/// <c>portal-settings</c>.
/// </summary>
/// <remarks>
/// Rollen: nur <c>IsWebAPI = 1</c>; gelöschte nur, wenn berechtigte Rechte oder Konten auf sie zeigen, dann inaktiv. Rechte:
/// nur «berechtigt» und nicht gelöscht, mit bekannter Funktion, Rolle und Lagerkunde; dazu «Hersteller lesen», wo «Hersteller
/// bearbeiten» berechtigt ist (WR-P17). <c>IsReadOnly</c> und <c>IsDelete</c> werden nur gezählt (WR-P15).
/// Ein späterer Lauf führt Name und Status einer Rolle nur nach, wenn sie seit der Übernahme in Helios unberührt ist. Ebenso
/// die Rechte eines Lagerkunden: ist sein Kopf unberührt, schaltet der Lauf entzogene oder gelöschte ab und berechtigte ein;
/// hat jemand die Rechte in Helios geändert, gehören sie Helios (wie Rollen, Konten und Adressen). Erkennbar ist das am Kopf:
/// jede wirksame Änderung erhöht seine <c>Revision</c>, das Speichern schreibt ihn mit und setzt die Änderungs-Angaben.
/// </remarks>
public static class PortalAccessImport
{
    public const string Command = "portal-access";

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var rolePath = OrderImportRunner.RequireFile(exportDirectory, PortalImportFiles.Roles);
        var functionPath = OrderImportRunner.RequireFile(exportDirectory, PortalImportFiles.Functions);
        var permissionPath = OrderImportRunner.RequireFile(exportDirectory, PortalImportFiles.Permissions);
        var accountPath = Path.Combine(Path.GetFullPath(exportDirectory), PortalImportFiles.Accounts);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblRole, xst_WMSContext, xst_WMSContextAccess des WMS",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var clients = await PortalImportLookups.ClientsAsync(warehouse, tenantId, cancellationToken);
        var clientIds = clients.Values.Select(client => client.Id).ToList();

        // Rollen über den Index (tenant_id, number) bzw. (tenant_id, legacy_id); Köpfe der Rechte über den eindeutigen
        // Index wms_client_id (höchstens ein Kopf je Lagerkunde).
        var roles = await warehouse.Set<PortalRole>().IgnoreQueryFilters()
            .Where(role => role.TenantId == tenantId)
            .Take(WmsImportLookups.MaxMasterRows + 1)
            .ToListAsync(cancellationToken);
        PortalImportLookups.Limit(roles.Count, "Portalrollen");
        var profiles = await warehouse.Set<PortalAccessProfile>().IgnoreQueryFilters()
            .Include(profile => profile.Permissions)
            .Where(profile => profile.TenantId == tenantId && !profile.IsDeleted && clientIds.Contains(profile.WmsClientId))
            .Take(WmsImportLookups.MaxMasterRows + 1)
            .ToListAsync(cancellationToken);
        PortalImportLookups.Limit(profiles.Count, "Rechte-Köpfe");

        var flow = new PortalAccessImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Clients = clients,
            Roles = roles.Where(role => role.LegacyId is not null).GroupBy(role => role.LegacyId!.Value).ToDictionary(group => group.Key, group => group.First()),
            RoleNumbers = roles.Where(role => !role.IsDeleted).GroupBy(role => role.Number).ToDictionary(group => group.Key, group => group.First().LegacyId),
            Profiles = profiles.GroupBy(profile => profile.WmsClientId).ToDictionary(group => group.Key, group => group.First()),
            HasActiveAccountsAsync = (roleId, token) => warehouse.Set<PortalAccount>().IgnoreQueryFilters()
                .AnyAsync(account => account.TenantId == tenantId && account.RoleId == roleId && !account.IsDeleted && account.Status != PortalAccountStatus.Deactivated, token),
            Persist = async (added, token) =>
            {
                warehouse.AddRange(added);
                await warehouse.SaveChangesAsync(token);
            },
        };

        await flow.RunAsync(rolePath, functionPath, permissionPath, File.Exists(accountPath) ? accountPath : null, cancellationToken);
        return report;
    }
}

/// <summary>Ablauf von <c>portal-access</c> ohne Datenbank (Nachschlagen und Speichern kommen von aussen).</summary>
internal sealed class PortalAccessImportFlow
{
    public const string NotWebApi = "Rollen ohne IsWebAPI (interne Rollen, Teil 1 und 3); nicht übernommen";

    public const string DeletedUnused = "gelöschte Portalrollen ohne Rechte und Konten; nicht übernommen";

    public const string NumberTaken = "Nummer der Portalrolle in Helios schon vergeben (Rolle ohne diesen alten Schlüssel); nicht übernommen";

    public const string ChangedInHelios = "Portalrollen in Helios geändert; Name und Status nicht nachgeführt";

    public const string StillInUse ="Portalrolle im Altsystem gelöscht, hat in Helios aber Konten, die nicht deaktiviert sind; bleibt aktiv (WR-P20)";

    public const string MethodUnknown = "Methode ohne Funktion im Katalog (3.5); ihre Rechte werden nicht übernommen";

    public const string FunctionMissing = "Recht verweist auf eine Funktion (intWMSContextID), die xst_WMSContext nicht liefert; nicht übernommen";

    public const string Rejected = "von der Regel abgelehnt; nicht übernommen";

    public const string Disabled = "Rechte im Altsystem inzwischen entzogen oder gelöscht; in Helios abgeschaltet";

    public const string RightsChangedInHelios = "Rechte eines Lagerkunden in Helios geändert; nicht nachgeführt";

    public const string ManufacturersRead = "«Hersteller lesen» gesetzt, wo «Hersteller bearbeiten» berechtigt ist (WR-P17)";

    public const string AccountsFileMissing = PortalImportFiles.Accounts + " fehlt: gelöschte Portalrollen werden nur übernommen, wenn Rechte auf sie zeigen.";

    public required OrderImportRun Run { get; init; }

    /// <summary>Übernommene Lagerkunden nach altem Schlüssel.</summary>
    public required IReadOnlyDictionary<int, PortalClientRef> Clients { get; init; }

    /// <summary>Vorhandene Portalrollen nach altem Schlüssel (verfolgt).</summary>
    public required Dictionary<int, PortalRole> Roles { get; init; }

    /// <summary>Vergebene Nummern der Portalrollen mit ihrem alten Schlüssel (<c>null</c>: in Helios angelegt).</summary>
    public required Dictionary<int, int?> RoleNumbers { get; init; }

    /// <summary>Vorhandene Köpfe der Rechte nach Lagerkunde (verfolgt, mit Zeilen).</summary>
    public required Dictionary<Guid, PortalAccessProfile> Profiles { get; init; }

    public required Func<PortalRoleId, CancellationToken, Task<bool>> HasActiveAccountsAsync { get; init; }

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    private OrderImportReport Report => Run.Report;

    /// <summary>Lagerkunden, deren Rechte seit der Übernahme in Helios geändert wurden (Kopf mit fremden Änderungs-Angaben).</summary>
    private readonly HashSet<Guid> _changedInHelios = [];

    public async Task RunAsync(string rolePath, string functionPath, string permissionPath, string? accountPath, CancellationToken cancellationToken)
    {
        var roles = await PortalImportSource.ReadAsync(rolePath, PortalRoleRow.Parse, allowEmpty: false, cancellationToken);
        var functions = await PortalImportSource.ReadAsync(functionPath, PortalFunctionRow.Parse, allowEmpty: false, cancellationToken);
        var permissions = await PortalImportSource.ReadAsync(permissionPath, PortalPermissionRow.Parse, allowEmpty: true, cancellationToken);
        var accountRoles = new HashSet<int>();
        if (accountPath is null)
        {
            Report.Issues.Add(AccountsFileMissing);
        }
        else
        {
            var accounts = await PortalImportSource.ReadAsync(accountPath, PortalAccountRow.Parse, allowEmpty: true, cancellationToken);
            accountRoles.UnionWith(accounts.Where(row => row.Id > 0 && !row.IsAssignmentDeleted && row.RoleId > 0).Select(row => row.RoleId));
        }

        var added = new List<object>();
        // Nur berechtigte Rechte halten eine gelöschte Rolle (7.1): das Original legt beim Öffnen der Maske für jede Rolle mit
        // IsWebAPI = 1 Zeilen «nicht berechtigt» an, auch für gelöschte (xsp_WMS_SYST_GetWMSContextAccess.sql:31-63).
        var permissionRoles = permissions.Where(row => row.IsEffective && row.RoleId > 0).Select(row => row.RoleId).ToHashSet();
        await ImportRolesAsync(roles, permissionRoles, accountRoles, added, cancellationToken);
        var functionKeys = Functions(functions);
        _changedInHelios.UnionWith(Profiles
            .Where(entry => !OrderImportRun.IsUntouchedSinceImport(entry.Value, DossierJson.EmptyStamp))
            .Select(entry => entry.Key));
        ImportPermissions(permissions, functionKeys, added);
        if (_changedInHelios.Count > 0)
        {
            Report.Count(RightsChangedInHelios, _changedInHelios.Count);
        }
        foreach (var permission in Profiles.Values.SelectMany(profile => profile.Permissions).Where(permission => permission.TenantId == Guid.Empty))
        {
            permission.SetTenant(Run.TenantId);
        }

        Run.Finish();
        if (!Run.DryRun)
        {
            await Persist(added, cancellationToken);
        }
    }

    private async Task ImportRolesAsync(
        List<PortalRoleRow> rows,
        HashSet<int> permissionRoles,
        HashSet<int> accountRoles,
        List<object> added,
        CancellationToken cancellationToken)
    {
        foreach (var row in rows.OrderBy(row => row.Id))
        {
            if (!row.IsWebApi)
            {
                Report.Count(NotWebApi);
                continue;
            }

            Roles.TryGetValue(row.Id, out var existing);
            if (row.IsDeleted && existing is null && !permissionRoles.Contains(row.Id) && !accountRoles.Contains(row.Id))
            {
                Report.Count(DeletedUnused);
                continue;
            }

            var fitter = new PortalFieldFitter(text => Run.Findings.Add(text, PortalRoleRow.IdColumn, row.Id));
            var name = fitter.Fit(row.Name, PortalLimits.RoleNameMaxLength, "Name der Rolle (strRoleName)");
            if (name.Length == 0)
            {
                name = row.Id.ToString(CultureInfo.InvariantCulture);
                Run.Findings.Add("Portalrolle ohne Namen; die Nummer gilt als Name", PortalRoleRow.IdColumn, row.Id);
            }

            try
            {
                if (existing is null)
                {
                    if (RoleNumbers.TryGetValue(row.Id, out var owner) && owner != row.Id)
                    {
                        Run.Findings.Add(NumberTaken, PortalRoleRow.IdColumn, row.Id);
                        continue;
                    }

                    var role = PortalRole.Create(row.Id, name, row.Description ?? string.Empty, row.Id);
                    Run.Stamp(role, row.Stamp);
                    if (row.IsDeleted)
                    {
                        role.Deactivate(hasActiveAccounts: false);
                        Report.Count("Portalrollen im Altsystem gelöscht, mit Rechten oder Konten; inaktiv übernommen");
                    }

                    Roles[row.Id] = role;
                    RoleNumbers[row.Id] = row.Id;
                    added.Add(role);
                    Report.Count("Portalrollen übernommen");
                    continue;
                }

                if (existing.IsDeleted)
                {
                    existing.RestoreDeleted();
                    Report.Count("Portalrollen in Helios gelöscht; wiederhergestellt");
                }

                if (!OrderImportRun.IsUntouchedSinceImport(existing, row.Stamp))
                {
                    // Name und Status (aktiv/inaktiv) gehören dann Helios, wie bei Konten und Adressen.
                    Report.Count(ChangedInHelios);
                    continue;
                }

                existing.Update(name, row.Description ?? string.Empty);
                if (row.IsDeleted && existing.IsActive)
                {
                    var result = existing.Deactivate(await HasActiveAccountsAsync(existing.Id, cancellationToken));
                    if (result.IsSuccess)
                    {
                        Report.Count("Portalrollen im Altsystem gelöscht; inaktiv gesetzt");
                    }
                    else
                    {
                        Run.Findings.Add(StillInUse, PortalRoleRow.IdColumn, row.Id);
                    }
                }
                else if (!row.IsDeleted && !existing.IsActive)
                {
                    existing.Activate();
                    Report.Count("Portalrollen im Altsystem nicht mehr gelöscht; wieder aktiv");
                }

                Report.Count("Portalrollen nachgeführt");
            }
            catch (BusinessRuleViolationException exception)
            {
                Run.Findings.Add($"{Rejected} ({exception.Rule})", PortalRoleRow.IdColumn, row.Id);
                Report.Failed++;
            }
        }
    }

    /// <summary>Funktion des Katalogs je <c>intWMSContextID</c>; <c>null</c> für Methoden ohne Funktion.</summary>
    private Dictionary<int, string?> Functions(List<PortalFunctionRow> rows)
    {
        var map = new Dictionary<int, string?>();
        foreach (var row in rows.OrderBy(row => row.Id))
        {
            var key = PortalFunctions.FromLegacyMethod(row.Method);
            map[row.Id] = key;
            if (key is null)
            {
                // Methode und Beschriftung sind Namen von Funktionen, keine Personendaten (7.1: «strName als Beschriftung im Bericht»).
                var label = PortalText.Shorten(row.Method, PortalLimits.FunctionMaxLength) + " / " + PortalText.Shorten(row.Name, 60);
                Run.Findings.Add($"{MethodUnknown}: {label}", PortalFunctionRow.IdColumn, row.Id);
            }
            else if (row.IsDeleted)
            {
                Report.Count("Funktionen im Altsystem gelöscht (ihre Rechte gelten trotzdem nach Zeile)");
            }
        }

        return map;
    }

    private void ImportPermissions(List<PortalPermissionRow> rows, Dictionary<int, string?> functions, List<object> added)
    {
        var groups = new Dictionary<(Guid ClientId, PortalRoleId RoleId, string Function), List<PortalPermissionRow>>();
        foreach (var row in rows.OrderBy(row => row.Id))
        {
            Report.SourceRows++;
            if (row.IsReadOnly && !row.IsDeleted)
            {
                Report.Count("IsReadOnly gesetzt; entfällt (WR-P15)");
            }

            if (row.IsDelete && !row.IsDeleted)
            {
                Report.Count("IsDelete gesetzt; entfällt (WR-P15)");
            }

            if (Resolve(row, functions, record: row.IsEffective) is not { } key)
            {
                if (row.IsDeleted)
                {
                    Report.SkippedDeleted++;
                }
                else
                {
                    Report.NotImported++;
                    if (!row.IsEnabled)
                    {
                        Report.Count("Zeilen «nicht berechtigt»; nicht nötig (WR-P14)");
                    }
                }

                continue;
            }

            if (!groups.TryGetValue(key, out var list))
            {
                list = [];
                groups[key] = list;
            }

            list.Add(row);
        }

        var manufacturerPairs = new Dictionary<(Guid ClientId, PortalRoleId RoleId), bool>();
        foreach (var ((clientId, roleId, function), list) in groups)
        {
            if (list.Count > 1)
            {
                Report.Count("mehrere Zeilen für denselben Lagerkunden, dieselbe Rolle und Funktion; zusammengefasst (berechtigt, wenn eine berechtigt)");
            }

            if (_changedInHelios.Contains(clientId))
            {
                // Die Rechte dieses Lagerkunden gehören Helios; auch «Hersteller lesen» bleibt, wie es ist.
                continue;
            }

            var effective = list.FirstOrDefault(row => row.IsEffective);
            if (function == PortalFunctions.ManufacturersEdit)
            {
                manufacturerPairs[(clientId, roleId)] = manufacturerPairs.GetValueOrDefault((clientId, roleId)) || effective is not null;
            }

            Apply(clientId, roleId, function, effective, list[0], added);
        }

        foreach (var ((clientId, roleId), enabled) in manufacturerPairs)
        {
            if (!Profiles.TryGetValue(clientId, out var profile))
            {
                continue;
            }

            var before = profile.EnabledFunctions(roleId).Contains(PortalFunctions.ManufacturersRead);
            profile.Set(roleId, PortalFunctions.ManufacturersRead, enabled);
            if (enabled && !before)
            {
                Report.Count(ManufacturersRead);
            }
            else if (!enabled && before)
            {
                Report.Count(Disabled);
            }
        }
    }

    private (Guid ClientId, PortalRoleId RoleId, string Function)? Resolve(PortalPermissionRow row, Dictionary<int, string?> functions, bool record)
    {
        if (!functions.TryGetValue(row.FunctionId, out var function))
        {
            if (record)
            {
                Run.Findings.Add(FunctionMissing, PortalPermissionRow.IdColumn, row.Id);
            }

            return null;
        }

        if (function is null)
        {
            if (record)
            {
                Report.Count("Rechte zu Methoden ohne Funktion im Katalog; nicht übernommen");
            }

            return null;
        }

        if (!Roles.TryGetValue(row.RoleId, out var role))
        {
            if (record)
            {
                Run.Findings.Missing("intRoleID", "Portalrolle (IsWebAPI = 1)", OrderImportRun.NotTaken, row.RoleId, PortalPermissionRow.IdColumn, row.Id);
            }

            return null;
        }

        if (!Clients.TryGetValue(row.ClientId, out var client))
        {
            if (record)
            {
                Run.Findings.Missing("intCompDepID", "Lagerkunde", OrderImportRun.NotTaken, row.ClientId, PortalPermissionRow.IdColumn, row.Id);
            }

            return null;
        }

        return (client.Id, role.Id, function);
    }

    private void Apply(Guid clientId, PortalRoleId roleId, string function, PortalPermissionRow? effective, PortalPermissionRow first, List<object> added)
    {
        Profiles.TryGetValue(clientId, out var profile);
        var before = profile?.Permissions.FirstOrDefault(permission => permission.RoleId == roleId && permission.Function == function);
        if (effective is null)
        {
            if (before is { IsEnabled: true })
            {
                profile!.Set(roleId, function, false);
                Report.Count(Disabled);
                Report.Updated++;
            }
            else if (first.IsDeleted)
            {
                Report.SkippedDeleted++;
            }
            else
            {
                Report.NotImported++;
                Report.Count("Zeilen «nicht berechtigt»; nicht nötig (WR-P14)");
            }

            return;
        }

        if (profile is null)
        {
            profile = PortalAccessProfile.Create(clientId);
            Run.Stamp(profile, effective.Stamp);
            Profiles[clientId] = profile;
            added.Add(profile);
            Report.Count("Rechte-Köpfe angelegt (einer je Lagerkunde)");
        }

        var result = profile.Set(roleId, function, true, effective.Id);
        if (!result.IsSuccess)
        {
            Run.Findings.Add($"{Rejected} ({result.Rule})", PortalPermissionRow.IdColumn, effective.Id);
            Report.Failed++;
        }
        else if (before is null)
        {
            Report.Imported++;
        }
        else if (!before.IsEnabled)
        {
            Report.Updated++;
        }
        else
        {
            Report.Unchanged++;
        }
    }
}
