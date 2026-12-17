using System.Globalization;
using System.Text.Json;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Bericht über die Benutzer der Handscanner (Befehl <c>wms-scanner-users</c>; Entwurf «WMS-Scanner» 7.1, 7.2, Schritt
/// 6.1). Schreibt nichts: den Standort übernimmt <c>wms-clients</c> (Teil 1), die Rolle und die Start-PIN vergibt der
/// Administrator. Vorher: <c>identity</c>, <c>wms-clients</c>.
/// </summary>
/// <remarks>
/// Am Handgerät meldet sich ein Benutzer mit Personal-Nr. und PIN an (C-095, WR-S01); die Personal-Nr. muss deshalb
/// genau einem nicht gesperrten Helios-Benutzer gehören, der in der Firma Mitglied ist (wie <c>SignInWithPinHandler</c>),
/// und er braucht das Recht <see cref="ScannerPermission"/> (WR-S06).
/// </remarks>
public static class WmsScannerUserCheck
{
    public const string Command = "wms-scanner-users";

    public const string UserFile = "WMS_ScannerUsers.json";

    public const string UsageFile = "WMS_ScannerUsage.json";

    /// <summary>Recht für die Anmeldung am Handgerät (Vorgabe von <c>DeviceSignInPermission</c>, WR-S06).</summary>
    public const string ScannerPermission = "warehouse.wms.scanner.view";

    public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(reportPath, () => CheckAsync(services, exportDirectory, tenantId, cancellationToken), cancellationToken);
    }

    private static async Task<OrderImportReport> CheckAsync(IServiceProvider services, string exportDirectory, Guid tenantId, CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var userPath = OrderImportRunner.RequireFile(exportDirectory, UserFile);
        var usagePath = Path.Combine(Path.GetFullPath(exportDirectory), UsageFile);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblUser, tblUserCompany, tblItemSerialNoJournal («von Scanner») des WMS (nur Bericht)",
            DryRun = true,
            LegacyCompanyId = legacyCompanyId,
        };
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var memberships = await MembershipsAsync(systemAdmin, tenantId, cancellationToken);
        var flow = new WmsScannerUserCheckFlow
        {
            Run = new OrderImportRun(tenantId, true, legacyCompanyId, report),
            HeliosUsers = await HeliosUsersAsync(systemAdmin, memberships, cancellationToken),
            UserKeys = await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.User, cancellationToken),
            PermittedUsers = await PermittedUsersAsync(systemAdmin, tenantId, memberships, cancellationToken),
        };

        await flow.RunAsync(userPath, File.Exists(usagePath) ? usagePath : null, cancellationToken);
        return report;
    }

    /// <summary>Nicht gelöschte Mitgliedschaften in dieser Firma (Benutzer und Rolle).</summary>
    private static async Task<List<(Guid UserId, RoleId RoleId)>> MembershipsAsync(SystemAdminDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var memberships = WmsImportLookups.Limit(
            await context.Memberships
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(membership => !membership.IsDeleted && membership.TenantId == tenantId)
                .OrderBy(membership => membership.Id)
                .Take(WmsImportLookups.MaxMasterRows + 1)
                .Select(membership => new { membership.UserId, membership.RoleId })
                .ToListAsync(cancellationToken),
            WmsImportLookups.MaxMasterRows,
            "Firmenzuordnungen");
        return [.. memberships.Select(membership => (membership.UserId.Value, membership.RoleId))];
    }

    /// <summary>
    /// Nicht gelöschte Helios-Benutzer mit Personal-Nr., mit Sperre und Mitgliedschaft in dieser Firma: dieselben Merkmale,
    /// nach denen die Anmeldung am Gerät die Personal-Nr. auflöst (<c>SignInWithPinHandler</c>, WR-S01).
    /// </summary>
    private static async Task<List<WmsScannerHeliosUser>> HeliosUsersAsync(
        SystemAdminDbContext context,
        IReadOnlyCollection<(Guid UserId, RoleId RoleId)> memberships,
        CancellationToken cancellationToken)
    {
        var members = memberships.Select(membership => membership.UserId).ToHashSet();
        var users = WmsImportLookups.Limit(
            await context.Users
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(user => !user.IsDeleted && user.AbacusNumber != null && user.AbacusNumber > 0)
                .OrderBy(user => user.Id)
                .Take(WmsImportLookups.MaxMasterRows + 1)
                .Select(user => new { user.Id, user.AbacusNumber, user.IsLocked })
                .ToListAsync(cancellationToken),
            WmsImportLookups.MaxMasterRows,
            "Benutzer");
        return [.. users.Select(user => new WmsScannerHeliosUser(user.Id.Value, user.AbacusNumber, user.IsLocked, members.Contains(user.Id.Value)))];
    }

    /// <summary>Benutzer, deren Rolle in dieser Firma das Recht <see cref="ScannerPermission"/> gibt.</summary>
    private static async Task<HashSet<Guid>> PermittedUsersAsync(
        SystemAdminDbContext context,
        Guid tenantId,
        IReadOnlyCollection<(Guid UserId, RoleId RoleId)> memberships,
        CancellationToken cancellationToken)
    {
        var roles = WmsImportLookups.Limit(
            await context.Roles
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(role => role.Access)
                .Where(role => !role.IsDeleted && role.TenantId == tenantId)
                .OrderBy(role => role.Id)
                .Take(WmsImportLookups.MaxMasterRows + 1)
                .ToListAsync(cancellationToken),
            WmsImportLookups.MaxMasterRows,
            "Rollen");

        // Wie die Anmeldung am Gerät: das Kennzeichen «Administrator» ersetzt das Recht nicht.
        var permittedRoles = roles
            .Where(role => MenuCatalog.Default.PermissionsFor(role, isAdministrator: false).Contains(ScannerPermission))
            .Select(role => role.Id)
            .ToHashSet();
        return memberships.Where(membership => permittedRoles.Contains(membership.RoleId)).Select(membership => membership.UserId).ToHashSet();
    }
}

/// <summary>Ablauf von <c>wms-scanner-users</c> ohne Datenbank (Helios-Benutzer, Altschlüssel und Rechte kommen von aussen).</summary>
internal sealed class WmsScannerUserCheckFlow
{
    public const string NoPersonnelNumber = "aktiver WMS-Benutzer ohne Personal-Nr. (intAbacusID): keine Anmeldung am Handgerät möglich (WR-S01)";

    public const string NoHeliosUser = "aktiver WMS-Benutzer: Personal-Nr. gehört keinem Helios-Benutzer (Administrator trägt sie ein oder legt das Konto an, Q-WK-6)";

    public const string SharedNumber = "Personal-Nr. gehört mehreren nicht gesperrten Helios-Benutzern der Firma: keine eindeutige Anmeldung am Handgerät (WR-S01)";

    /// <summary>Wie die Anmeldung am Gerät: nur gesperrte Mitglieder der Firma tragen die Nummer («Benutzer gesperrt»).</summary>
    public const string LockedOnly = "aktiver WMS-Benutzer: Personal-Nr. gehört nur gesperrten Helios-Benutzern der Firma, Anmeldung am Handgerät «Benutzer gesperrt» (Konto entsperren oder Nummer auf das aktive Konto setzen, WR-S01)";

    /// <summary>Wie die Anmeldung am Gerät: die Nummer tragen nur Benutzer ohne Mitgliedschaft («Personal-Nr. in der Firma unbekannt»).</summary>
    public const string NotMember = "aktiver WMS-Benutzer: Personal-Nr. gehört nur Helios-Benutzern ohne Mitgliedschaft in der Firma, Anmeldung am Handgerät «Personal-Nr. in der Firma unbekannt» (Rolle in der Firma vergeben, WR-S01)";

    public const string OtherPerson = "Personal-Nr. und Zuordnung von wms-clients (Altschlüssel) zeigen auf verschiedene Helios-Benutzer";

    public const string ActiveWithoutUser = "Scanner-Benutzer mit Buchungen «von Scanner», aber ohne eindeutigen Helios-Benutzer";

    public const string ActiveWithoutRight = "Scanner-Benutzer mit Buchungen «von Scanner» ohne Recht " + WmsScannerUserCheck.ScannerPermission + " (Rolle und Start-PIN vergeben)";

    /// <summary>Standortwert, der die Datumsgrenze der Auftragsliste aufhebt (WK WR-52, F-S7).</summary>
    public const string UnboundedSite = "IET";

    public required OrderImportRun Run { get; init; }

    /// <summary>Nicht gelöschte Helios-Benutzer mit Sperre und Mitgliedschaft in der Firma des Laufs.</summary>
    public required IReadOnlyList<WmsScannerHeliosUser> HeliosUsers { get; init; }

    /// <summary>Zuordnung der WMS-Benutzer aus <c>wms-clients</c> (alter Schlüssel → Helios-Benutzer).</summary>
    public required IReadOnlyDictionary<int, Guid> UserKeys { get; init; }

    /// <summary>Helios-Benutzer mit dem Recht für die Anmeldung am Handgerät.</summary>
    public required IReadOnlySet<Guid> PermittedUsers { get; init; }

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string userPath, string? usagePath, CancellationToken cancellationToken)
    {
        var users = await WmsImportSource.ReadAllAsync(userPath, WmsScannerUserRow.Parse, WmsImportSource.WmsDatabase, false, cancellationToken);
        var usage = usagePath is null
            ? null
            : await WmsImportSource.ReadAllAsync(usagePath, WmsScannerUsageRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        if (usage is null)
        {
            Report.Issues.Add(WmsScannerUserCheck.UsageFile + " fehlt: die aktiven Scanner-Benutzer und ihre Rechte werden nicht geprüft.");
        }

        var byNumber = HeliosUsers.Where(user => user.AbacusNumber is > 0)
            .GroupBy(user => user.AbacusNumber!.Value)
            .ToDictionary(group => group.Key, group => group.DistinctBy(user => user.Id).ToList());
        var heliosOf = new Dictionary<int, Guid>();
        Report.SourceRows = users.Count;
        Report.Count("WMS-Benutzer gesamt", users.Count);
        foreach (var user in users)
        {
            if (user.IsDeleted)
            {
                Report.SkippedDeleted++;
                Report.Count("WMS-Benutzer gelöscht");
                continue;
            }

            Report.Count("WMS-Benutzer aktiv");
            if (user.CompanyLinks <= 0)
            {
                Report.Count("aktiv ohne Firmenzuordnung (tblUserCompany)");
            }

            var site = (user.Occupation ?? string.Empty).Trim();
            Report.Count(site.Length == 0
                ? "Standort (leer): Auftragsliste zeigt nur eigene Etappen"
                : string.Equals(site, UnboundedSite, StringComparison.OrdinalIgnoreCase)
                    ? $"Standort «{site}» (alle Daten, ohne Datumsgrenze)"
                    : $"Standort «{site}»");

            var byKey = UserKeys.TryGetValue(user.Id, out var keyed) ? keyed : (Guid?)null;
            if (byKey is not null)
            {
                Report.Count("aktiv und von wms-clients zugeordnet (Altschlüssel)");
            }

            if (user.AbacusNumber <= 0)
            {
                Run.Findings.Add(NoPersonnelNumber, WmsScannerUserRow.IdColumn, user.Id);
                continue;
            }

            Report.Count("aktiv mit Personal-Nr.");
            if (!byNumber.TryGetValue(user.AbacusNumber, out var matches))
            {
                Run.Findings.Add(NoHeliosUser, WmsScannerUserRow.IdColumn, user.Id);
                continue;
            }

            // Wie SignInWithPinHandler (WR-S01): nur nicht gesperrte Mitglieder der Firma zählen; gesperrte Mitglieder
            // (z. B. übernommene Altkonten) und Benutzer anderer Firmen werden getrennt gezählt und gemeldet.
            var candidates = matches.Where(match => match.IsMember && !match.IsLocked).Select(match => match.Id).ToList();
            var locked = matches.Count(match => match.IsMember && match.IsLocked);
            var foreign = matches.Count(match => !match.IsMember);
            if (locked > 0)
            {
                Report.Count("aktiv: Personal-Nr. auch bei gesperrten Helios-Benutzern der Firma (zählen bei der Anmeldung nicht)");
            }

            if (foreign > 0)
            {
                Report.Count("aktiv: Personal-Nr. auch bei Helios-Benutzern ohne Mitgliedschaft in der Firma (zählen bei der Anmeldung nicht)");
            }

            if (candidates.Count == 0)
            {
                Run.Findings.Add(locked > 0 ? LockedOnly : NotMember, WmsScannerUserRow.IdColumn, user.Id);
                continue;
            }

            if (candidates.Count > 1)
            {
                Run.Findings.Add(SharedNumber, WmsScannerUserRow.IdColumn, user.Id);
                continue;
            }

            Report.Count("aktiv und über die Personal-Nr. eindeutig zugeordnet");
            heliosOf[user.Id] = candidates[0];
            if (byKey is { } key && key != candidates[0])
            {
                Run.Findings.Add(OtherPerson, WmsScannerUserRow.IdColumn, user.Id);
            }
        }

        if (usage is not null)
        {
            CheckUsage(usage, heliosOf);
        }

        Run.Finish();
    }

    private void CheckUsage(List<WmsScannerUsageRow> usage, Dictionary<int, Guid> heliosOf)
    {
        Report.Count("Scanner-Benutzer mit Buchungen «von Scanner»", usage.Count(row => row.Id > 0));
        foreach (var row in usage.Where(row => row.Id > 0))
        {
            var year = row.Last?.Year.ToString(CultureInfo.InvariantCulture) ?? "ohne Datum";
            Report.Count($"Scanner-Benutzer, letzte Buchung «von Scanner» im Jahr {year}");
            if (!heliosOf.TryGetValue(row.Id, out var heliosId))
            {
                Run.Findings.Add(ActiveWithoutUser, WmsScannerUsageRow.IdColumn, row.Id);
            }
            else if (!PermittedUsers.Contains(heliosId))
            {
                Run.Findings.Add(ActiveWithoutRight, WmsScannerUsageRow.IdColumn, row.Id);
            }
        }
    }
}

/// <summary>Helios-Benutzer mit Personal-Nr. für <c>wms-scanner-users</c>.</summary>
/// <param name="IsLocked">Konto gesperrt (<c>User.IsLocked</c>); zählt bei der Anmeldung am Gerät nicht.</param>
/// <param name="IsMember">Nicht gelöschte Mitgliedschaft in der Firma des Laufs.</param>
internal sealed record WmsScannerHeliosUser(Guid Id, int? AbacusNumber, bool IsLocked, bool IsMember);

/// <summary>WMS-Benutzer aus <c>WMS_ScannerUsers.json</c>.</summary>
internal sealed record WmsScannerUserRow : WmsLegacyRow
{
    public const string IdColumn = "intUserID";

    public int AbacusNumber { get; init; }

    /// <summary><c>strOccupation</c>: Standort (Auftragsgruppe) des Scanner-Benutzers.</summary>
    public string? Occupation { get; init; }

    /// <summary>Aktive Zeilen in <c>tblUserCompany</c>.</summary>
    public int CompanyLinks { get; init; }

    public static WmsScannerUserRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        IsDeleted = OrderJson.IsDeleted(row),
        SourceDb = Source(row),
        AbacusNumber = OrderJson.Key(row, "intAbacusID"),
        Occupation = OrderJson.Text(row, "strOccupation"),
        CompanyLinks = OrderJson.Int(row, "intCompanyLinks"),
    };
}

/// <summary>Buchungen «von Scanner» je Benutzer aus <c>WMS_ScannerUsage.json</c>.</summary>
internal sealed record WmsScannerUsageRow : WmsLegacyRow
{
    public const string IdColumn = "intUserID";

    public int Rows { get; init; }

    public DateTime? Last { get; init; }

    public static WmsScannerUsageRow Parse(JsonElement row) => new()
    {
        Id = OrderJson.Key(row, IdColumn),
        SourceDb = Source(row),
        Rows = OrderJson.Int(row, "intRows"),
        Last = OrderJson.Moment(row, "dtmLast"),
    };
}
