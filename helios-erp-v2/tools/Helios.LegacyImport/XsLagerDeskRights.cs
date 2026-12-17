using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Bericht der Rechte aus XS:Lager (Befehl <c>xslager-desk-rights</c>; Entwurf WMS Teil 2, 7.4; Paket OW). Schreibt nie:
/// bildet je Rolle des Programms die Benutzer (über die Personal-Nr. auf die Helios-Benutzer, sonst über den
/// Benutzernamen wie <c>wms-clients</c>) und ihre Rechte auf den WMS-Contexts auf die Helios-Masken ab. Der Administrator
/// vergibt danach die Rechte in «Zugriffsberechtigung» (Frage F-WM-6).
/// </summary>
public static class XsLagerDeskRights
{
    public const string Command = "xslager-desk-rights";

    public const string RoleFile = "WMS_RightsRole.json";

    public const string ContextAccessFile = "WMS_RightsContextAccess.json";

    public const string UserCompanyFile = "WMS_RightsUserCompany.json";

    public const string UserFile = "WMS_RightsUser.json";

    /// <summary>Liest die vier Exporte und die Helios-Benutzer, schreibt den Bericht. 0 = in Ordnung, 1 = Abbruch.</summary>
    /// <param name="dryRun">Ohne Wirkung: der Befehl schreibt nie in die Datenbank.</param>
    public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        _ = dryRun;
        return RunCoreAsync(services, exportDirectory, tenantId, reportPath, ct);
    }

    private static async Task<int> RunCoreAsync(IServiceProvider services, string exportDirectory, Guid tenantId, string? reportPath, CancellationToken ct)
    {
        XsLagerDeskRightsReport report;
        try
        {
            OrderImportRunner.RequireTenant(tenantId);
            var exports = await XsLagerDeskRightsFlow.ReadAsync(exportDirectory, ct);
            var users = await WmsImportLookups.UsersAsync(services.GetRequiredService<SystemAdminDbContext>(), ct);
            report = XsLagerDeskRightsFlow.Build(exports, users);
        }
        catch (InvalidDataException exception)
        {
            await Console.Error.WriteLineAsync("Abbruch: " + exception.Message);
            return 1;
        }
        catch (JsonException exception)
        {
            await Console.Error.WriteLineAsync("Abbruch: Ein Export ist kein gültiges JSON: " + exception.Message);
            return 1;
        }

        await XsLagerDeskRightsFlow.WriteAsync(report, reportPath, ct);
        return 0;
    }
}

/// <summary>Die vier Exporte des Befehls, gelesen und auf ihre Herkunft geprüft.</summary>
internal sealed record XsLagerDeskRightsExports(
    IReadOnlyList<XsLagerRoleRow> Roles,
    IReadOnlyList<XsLagerContextAccessRow> Access,
    IReadOnlyList<XsLagerUserCompanyRow> Memberships,
    IReadOnlyList<XsLagerUserRow> Users);

/// <summary>Ablauf von <c>xslager-desk-rights</c> ohne Datenbank (die Helios-Benutzer kommen von aussen).</summary>
public static class XsLagerDeskRightsFlow
{
    /// <summary>Liest die Exporte aus <paramref name="directory"/> und bildet den Bericht.</summary>
    /// <param name="heliosUsers">Helios-Benutzer (Id, Personal-Nr., Benutzername), nicht gelöscht.</param>
    public static async Task<XsLagerDeskRightsReport> BuildAsync(
        string directory,
        IEnumerable<(Guid Id, int? AbacusNumber, string UserName)> heliosUsers,
        CancellationToken cancellationToken)
    {
        var exports = await ReadAsync(directory, cancellationToken);
        return Build(exports, heliosUsers);
    }

    /// <summary>Gibt die Zusammenfassung aus und schreibt den Bericht (ohne Pfad nur die Ausgabe).</summary>
    public static async Task WriteAsync(XsLagerDeskRightsReport report, string? reportPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        Console.WriteLine(report.Summary());
        foreach (var issue in report.Issues)
        {
            Console.WriteLine("  ! " + issue);
        }

        if (reportPath is null)
        {
            return;
        }

        var options = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };
        var fullPath = Path.GetFullPath(reportPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllTextAsync(fullPath, JsonSerializer.Serialize(report, options), cancellationToken);
        Console.WriteLine($"Bericht: {fullPath}");
    }

    internal static async Task<XsLagerDeskRightsExports> ReadAsync(string directory, CancellationToken cancellationToken)
    {
        // Zuerst prüfen, dass alle vier Dateien da sind: ein fehlender Export bricht ab, bevor etwas gelesen wird.
        var folder = Path.GetFullPath(directory);
        var rolePath = OrderImportRunner.RequireFile(folder, XsLagerDeskRights.RoleFile);
        var accessPath = OrderImportRunner.RequireFile(folder, XsLagerDeskRights.ContextAccessFile);
        var membershipPath = OrderImportRunner.RequireFile(folder, XsLagerDeskRights.UserCompanyFile);
        var userPath = OrderImportRunner.RequireFile(folder, XsLagerDeskRights.UserFile);
        const string database = WmsImportSource.WmsDatabase;
        return new XsLagerDeskRightsExports(
            await WmsImportSource.ReadAllAsync(rolePath, XsLagerRoleRow.Parse, database, false, cancellationToken),
            await WmsImportSource.ReadAllAsync(accessPath, XsLagerContextAccessRow.Parse, database, false, cancellationToken),
            await WmsImportSource.ReadAllAsync(membershipPath, XsLagerUserCompanyRow.Parse, database, false, cancellationToken),
            await WmsImportSource.ReadAllAsync(userPath, XsLagerUserRow.Parse, database, false, cancellationToken));
    }

    internal static XsLagerDeskRightsReport Build(XsLagerDeskRightsExports exports, IEnumerable<(Guid Id, int? AbacusNumber, string UserName)> heliosUsers)
    {
        ArgumentNullException.ThrowIfNull(exports);
        var report = new XsLagerDeskRightsReport();
        report.Count("Export tblRole", exports.Roles.Count);
        report.Count("Export xst_ContextAccess", exports.Access.Count);
        report.Count("Export tblUserCompany", exports.Memberships.Count);
        report.Count("Export tblUser", exports.Users.Count);

        // Rollen des Programms: nicht gelöscht, keine Portalrolle (wie xsp_SYST_InitContextAccess: ISNULL(IsWebAPI, 0) = 0).
        var deskRoleNames = exports.Roles.Where(role => !role.IsDeleted && !role.IsPortalRole)
            .GroupBy(role => role.Id)
            .ToDictionary(group => group.Key, group => group.Last().Name);
        var deskRoles = deskRoleNames.Keys.Order().ToList();
        var deskRoleIds = deskRoles.ToHashSet();
        var portalRoleIds = exports.Roles.Where(role => !role.IsDeleted && role.IsPortalRole).Select(role => role.Id).ToHashSet();
        report.Count("Rollen des Programms", deskRoles.Count);
        report.Count("Rollen des Kundenportals (IsWebAPI, Teil 4; nicht abgebildet)", portalRoleIds.Count);
        report.Count("Rollen gelöscht", exports.Roles.Count(role => role.IsDeleted));

        var access = MapAccess(exports.Access, deskRoleIds, report);
        var usersByRole = MapUsers(exports, deskRoleIds, portalRoleIds, new WmsUserMatcher(heliosUsers), report);

        foreach (var roleId in deskRoles)
        {
            var masks = new List<XsLagerMaskRights>();
            foreach (var mapping in XsLagerContextMappings.All)
            {
                var fromEntry = access.TryGetValue((roleId, mapping.ContextId), out var row);

                // Ohne Eintrag voller Zugriff: so legt ihn das Programm beim Öffnen der Zugriffsberechtigung an
                // (xsp_SYST_InitContextAccess: IsEnabled 1, IsVisible 1, IsReadonly 0, IsDelete 1).
                var rights = fromEntry ? row!.Rights : AccessRights.Full;
                if (!fromEntry)
                {
                    report.Count("Contexts ohne Eintrag (voller Zugriff)");
                }

                masks.AddRange(mapping.Targets.Select(target => new XsLagerMaskRights(
                    mapping.Context,
                    target.ScreenKey,
                    fromEntry,
                    rights.IsEnabled,
                    rights.IsVisible,
                    rights.IsReadOnly,
                    rights.CanDelete,
                    target.PermissionsFor(rights))));
            }

            report.Roles.Add(new XsLagerRoleRights(roleId, deskRoleNames[roleId], usersByRole.GetValueOrDefault(roleId) ?? [], masks));
        }

        report.Issues.Add("«Warehouse»: Die Zusatzrechte .wmsbins, .wmsbinsdelete und .wmsclosetask folgen in Helios aus den Rechten der Rolle auf der Maske «Lager»; die Maske «Lager: Kundenartikel buchen» (WmsDeskBooking) gilt nur zusammen mit ihnen.");
        report.Issues.Add("«Order»: Die Rechte der WMS-Maske «Auftrag» gelten in Helios für die gemeinsame Maske «Auftrag» (Reiter «Möbel» mit .edit, Lieferschein WMS mit .view).");
        report.Issues.Add("«WmsReports»: Die Maske «Lager-Auswertungen» hat keinen Context in XS:Lager (die Excel-Mappen kannten keine Rechte); sie wird von Hand vergeben und braucht nur ihr eigenes Recht (die Lagerkunden der Auswahl liefert die Route der Listen).");
        report.Issues.Add("«WmsClient»: «Kundenartikel», «Kundenartikel-Gruppe», «Kundenartikel-Kategorie», «Artikel-Preismodell» und «Auftrag Schnellerfassung» lesen ihre Lagerkunden über die Maske «Lagerkunde»; wer sie benutzt, braucht dort zusätzlich «Anzeigen».");
        return report;
    }

    /// <summary>Rechte-Zeilen der Rollen des Programms je Rolle und abgebildetem Context; zählt den Rest.</summary>
    private static Dictionary<(int RoleId, Guid ContextId), XsLagerContextAccessRow> MapAccess(
        IReadOnlyList<XsLagerContextAccessRow> rows,
        HashSet<int> deskRoleIds,
        XsLagerDeskRightsReport report)
    {
        var notDeleted = rows.Where(row => !row.IsDeleted).ToList();
        report.Count("Rechte-Zeilen gelöscht", rows.Count - notDeleted.Count);

        // Das Programm liest nur die Zeilen seiner eigenen AppID (xsp_SYST_GetContextAccessList, AuthenticationUtil.cs:121-125).
        var appId = ProgramAppId(notDeleted, report);
        var active = notDeleted.Where(row => string.Equals(row.AppId, appId, StringComparison.Ordinal)).ToList();
        report.Count("Rechte-Zeilen anderer AppID (vom Programm nie gelesen)", notDeleted.Count - active.Count);

        var companies = active.Select(row => row.CompanyId).Distinct().Count();
        report.Count("Rechte-Zeilen: verschiedene Firmen (intCompanyID)", companies);
        if (companies > 1)
        {
            report.Issues.Add($"Die Rechte-Zeilen des Programms tragen {companies} Firmen; der Bericht wertet sie zusammen (je Rolle und Context gilt die letzte Zeile).");
        }

        var desk = active.Where(row => deskRoleIds.Contains(row.RoleId)).ToList();
        report.Count("Rechte-Zeilen anderer Rollen (gelöscht, Portal, unbekannt)", active.Count - desk.Count);

        var mapped = XsLagerContextMappings.All.Select(mapping => mapping.ContextId).ToHashSet();
        var result = new Dictionary<(int RoleId, Guid ContextId), XsLagerContextAccessRow>();
        foreach (var row in desk.Where(row => row.ContextId is { } id && mapped.Contains(id)))
        {
            var key = (row.RoleId, row.ContextId!.Value);
            if (result.ContainsKey(key))
            {
                report.Count("Rechte-Zeilen doppelt je Rolle und Context (die letzte gilt)");
            }

            result[key] = row;
        }

        report.Count("Rechte-Zeilen abgebildet", result.Count);
        var unmapped = desk.Where(row => row.ContextId is not { } id || !mapped.Contains(id)).ToList();
        report.Count("Rechte-Zeilen ohne Abbildung (ERP-Kopien in XS:Lager)", unmapped.Count);
        foreach (var group in unmapped.GroupBy(row => row.ContextId?.ToString() ?? "(keine GUID)", StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            report.UnmappedContexts.Add(new XsLagerUnmappedContext(group.Key, group.Count()));
        }

        return result;
    }

    /// <summary>
    /// AppID des Programms XS:Lager: die AppID der Rechte-Zeilen auf den Contexts, die es nur in XS:Lager gibt
    /// (<see cref="XsLagerContextMappings.WmsOnlyContextIds"/>). Tragen alle Zeilen dieselbe AppID, gilt sie auch ohne
    /// solche Zeilen. Zeilen ohne AppID liest das Programm nie. Sonst bricht der Befehl ab.
    /// </summary>
    private static string ProgramAppId(IReadOnlyList<XsLagerContextAccessRow> rows, XsLagerDeskRightsReport report)
    {
        var withAppId = rows.Where(row => row.AppId.Length > 0).ToList();
        report.Count("Rechte-Zeilen ohne AppID (vom Programm nie gelesen)", rows.Count - withAppId.Count);
        var all = withAppId.Select(row => row.AppId).Distinct(StringComparer.Ordinal).ToList();
        var own = withAppId.Where(row => row.ContextId is { } id && XsLagerContextMappings.WmsOnlyContextIds.Contains(id))
            .Select(row => row.AppId).Distinct(StringComparer.Ordinal).ToList();
        report.Count("Rechte-Zeilen: verschiedene AppID", all.Count);

        if (own.Count == 1)
        {
            return own[0];
        }

        if (own.Count == 0 && all.Count <= 1)
        {
            if (all.Count == 1)
            {
                report.Issues.Add("Keine Rechte-Zeile auf einem Context, den es nur in XS:Lager gibt; der Bericht wertet die einzige AppID der Zeilen.");
            }

            return all.Count == 1 ? all[0] : string.Empty;
        }

        throw new InvalidDataException(own.Count > 1
            ? $"Die Rechte-Zeilen der Contexts, die es nur in XS:Lager gibt (Artikel-Preismodell, Auftrag Schnellerfassung, Zugriffsberechtigung Web), tragen {own.Count} verschiedene AppID; die AppID des Programms ist nicht eindeutig. Export prüfen."
            : $"Die Rechte-Zeilen tragen {all.Count} verschiedene AppID, aber keine Zeile auf einem Context, den es nur in XS:Lager gibt (Artikel-Preismodell, Auftrag Schnellerfassung, Zugriffsberechtigung Web); die AppID des Programms lässt sich nicht bestimmen. Export prüfen.");
    }

    /// <summary>Benutzer je Rolle des Programms mit ihrem Helios-Konto; zählt Zuordnungen, die nicht zählen.</summary>
    private static Dictionary<int, IReadOnlyList<XsLagerRoleUser>> MapUsers(
        XsLagerDeskRightsExports exports,
        HashSet<int> deskRoleIds,
        HashSet<int> portalRoleIds,
        WmsUserMatcher matcher,
        XsLagerDeskRightsReport report)
    {
        var users = exports.Users.Where(user => !user.IsDeleted).GroupBy(user => user.Id).ToDictionary(group => group.Key, group => group.First());
        report.Count("Benutzer gelöscht", exports.Users.Count(user => user.IsDeleted));

        var memberships = new List<XsLagerUserCompanyRow>();
        foreach (var membership in exports.Memberships)
        {
            if (membership.IsDeleted)
            {
                report.Count("Zuordnungen gelöscht");
            }
            else if (portalRoleIds.Contains(membership.RoleId))
            {
                report.Count("Zuordnungen zu Rollen des Kundenportals (Teil 4)");
            }
            else if (!deskRoleIds.Contains(membership.RoleId))
            {
                report.Count("Zuordnungen zu gelöschten oder unbekannten Rollen");
            }
            else if (!users.ContainsKey(membership.UserId))
            {
                report.Count("Zuordnungen zu gelöschten oder unbekannten Benutzern");
            }
            else
            {
                memberships.Add(membership);
            }
        }

        report.Count("Zuordnungen zu Rollen des Programms", memberships.Count);

        var matches = memberships.Select(membership => membership.UserId).Distinct()
            .ToDictionary(userId => userId, userId => matcher.Match(users[userId].PersonnelNumber, users[userId].UserName));
        report.Count("Benutzer über Personal-Nr. zugeordnet", matches.Values.Count(match => match?.Way == "Personal-Nr."));
        report.Count("Benutzer über Benutzernamen zugeordnet", matches.Values.Count(match => match?.Way == "Benutzername"));
        report.Count("Benutzer ohne Helios-Konto", matches.Values.Count(match => match is null));

        var rolesOfUser = memberships.GroupBy(membership => membership.UserId)
            .ToDictionary(group => group.Key, group => group.Select(membership => membership.RoleId).Distinct().Order().ToList());
        var severalRoles = rolesOfUser.Count(entry => entry.Value.Count > 1);
        report.Count("Benutzer mit mehreren Rollen des Programms", severalRoles);
        if (severalRoles > 0)
        {
            report.Issues.Add($"{severalRoles} Benutzer haben je Lagerkunde verschiedene Rollen; in Helios hat ein Benutzer je Firma eine Rolle (Liste unter «Roles»).");
        }

        foreach (var (userId, roleIds) in rolesOfUser.Where(entry => matches[entry.Key] is null).OrderBy(entry => entry.Key))
        {
            report.UsersWithoutHeliosAccount.Add(new XsLagerUnmatchedUser(userId, users[userId].PersonnelNumber, roleIds));
        }

        return memberships.GroupBy(membership => membership.RoleId).ToDictionary(
            group => group.Key,
            group => (IReadOnlyList<XsLagerRoleUser>)group.GroupBy(membership => membership.UserId).OrderBy(byUser => byUser.Key).Select(byUser =>
            {
                var match = matches[byUser.Key];
                return new XsLagerRoleUser(
                    byUser.Key,
                    users[byUser.Key].PersonnelNumber,
                    match?.Way ?? "keine",
                    match?.Id,
                    byUser.Any(membership => membership.IsAdministrator),
                    byUser.Select(membership => membership.ClientId).Where(clientId => clientId > 0).Distinct().Order().ToList());
            }).ToList());
    }
}
