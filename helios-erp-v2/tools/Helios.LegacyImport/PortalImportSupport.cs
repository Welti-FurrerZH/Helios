using System.Globalization;
using System.Text.Json;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

// Gemeinsame Teile der Übernahme des Kundenportals (Paket WP6; Entwurf «Kundenportal» 7): Zeilen der Exporte
// (exports/portal-*.sql), Schutz gegen Spalten mit Zugangsdaten, Nachschlagen der Lagerkunden und die reinen Regeln
// der Zuordnung (7.3). Die Befehle stehen in Portal*Import.cs. Die Übernahme sendet nie Mails und übernimmt keine
// Passwörter oder deren Hashes: die Konten werden nach dem Stichtag eingeladen (7.4 W-P2).

/// <summary>Dateien der Exporte des Kundenportals (Entwurf 7.2).</summary>
public static class PortalImportFiles
{
    public const string Roles = "WMS_PortalRoles.json";

    public const string Functions = "WMS_PortalFunctions.json";

    public const string Permissions = "WMS_PortalPermissions.json";

    public const string Accounts = "WMS_PortalAccounts.json";

    public const string IdentityRoles = "WMS_PortalIdentityRoles.json";

    public const string Addresses = "WMS_PortalAddresses.json";

    public const string ClientSettings = "WMS_PortalClientSettings.json";

    public const string ClientTexts = "WMS_PortalClientTexts.json";
}

/// <summary>Rolle aus <c>WMS_PortalRoles.json</c> (<c>tblRole</c>).</summary>
public sealed record PortalRoleRow : WmsLegacyRow
{
    public const string IdColumn = "intRoleID";

    public string? Name { get; init; }
    public string? Description { get; init; }

    /// <summary><c>IsWebAPI = 1</c>: Rolle des Portals.</summary>
    public bool IsWebApi { get; init; }

    public static PortalRoleRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        Name = OrderJson.Text(row, "strRoleName"),
        Description = OrderJson.Text(row, "strRoleDesc"),
        IsWebApi = OrderJson.Flag(row, "IsWebAPI"),
    };
}

/// <summary>Funktion aus <c>WMS_PortalFunctions.json</c> (<c>xst_WMSContext</c>).</summary>
public sealed record PortalFunctionRow : WmsLegacyRow
{
    public const string IdColumn = "intWMSContextID";

    public string? Name { get; init; }
    public string? Method { get; init; }

    public static PortalFunctionRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        IsDeleted = OrderJson.IsDeleted(row),
        SourceDb = Source(row),
        Name = OrderJson.Text(row, "strName"),
        Method = OrderJson.Text(row, "strMethod"),
    };
}

/// <summary>Recht aus <c>WMS_PortalPermissions.json</c> (<c>xst_WMSContextAccess</c>).</summary>
public sealed record PortalPermissionRow : WmsLegacyRow
{
    public const string IdColumn = "intWMSContextAccessID";

    public int FunctionId { get; init; }
    public int RoleId { get; init; }
    public int ClientId { get; init; }
    public bool IsEnabled { get; init; }
    public bool IsReadOnly { get; init; }
    public bool IsDelete { get; init; }

    /// <summary>Wirksam: berechtigt und nicht gelöscht (7.1).</summary>
    public bool IsEffective => IsEnabled && !IsDeleted;

    public static PortalPermissionRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        FunctionId = OrderJson.Key(row, "intWMSContextID"),
        RoleId = OrderJson.Key(row, "intRoleID"),
        ClientId = OrderJson.Key(row, "intCompDepID"),
        IsEnabled = OrderJson.Flag(row, "IsEnabled"),
        IsReadOnly = OrderJson.Flag(row, "IsReadOnly"),
        IsDelete = OrderJson.Flag(row, "IsDelete"),
    };
}

/// <summary>
/// Konto aus <c>WMS_PortalAccounts.json</c>: eine Zeile je Identity-Konto, WMS-Benutzer und Zuordnung zu einem Lagerkunden.
/// <see cref="WmsLegacyRow.Id"/> ist <c>intUserCompanyID</c> (0 ohne Zuordnung), <see cref="WmsLegacyRow.IsDeleted"/> der
/// Status des WMS-Benutzers. Ohne Zugangsdaten.
/// </summary>
public sealed record PortalAccountRow : WmsLegacyRow
{
    public const string IdentityColumn = "strIdentityId";

    public const string UserColumn = "intUserID";

    public string IdentityId { get; init; } = string.Empty;
    public string? UserName { get; init; }
    public string? IdentityEmail { get; init; }
    public bool EmailConfirmed { get; init; }
    public string? IdentityRole { get; init; }
    public int IdentityRoleCount { get; init; }

    /// <summary><c>tblUser.intUserID</c>; <c>null</c>, wenn zum Konto kein WMS-Benutzer gehört.</summary>
    public int? UserId { get; init; }
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? Street { get; init; }
    public string? Zip { get; init; }
    public string? City { get; init; }
    public string? State { get; init; }
    public string? Phone { get; init; }

    /// <summary><c>strFax</c>: im Portal die Mobile-Nummer (WR-P11).</summary>
    public string? Fax { get; init; }
    public string? UserEmail { get; init; }
    public int LanguageId { get; init; }
    public bool IsUserLocked { get; init; }

    /// <summary><c>IsUserOnline</c>: im Portal «aktiv» (0 = gesperrt).</summary>
    public bool IsUserOnline { get; init; }

    /// <summary>Zeitpunkt der Erfassung des WMS-Benutzers (Reihenfolge bei doppelter E-Mail).</summary>
    public DateTime? CreatedAt { get; init; }
    public int ClientId { get; init; }
    public int RoleId { get; init; }
    public bool IsAssignmentDeleted { get; init; }

    public static PortalAccountRow Parse(JsonElement row)
    {
        var userId = OrderJson.NullableInt(row, UserColumn);
        return new PortalAccountRow
        {
            Id = OrderJson.Key(row, "intUserCompanyID"),
            IsDeleted = string.Equals(OrderJson.Text(row, "strUserDbStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase),
            Stamp = OrderJson.Stamp(row),
            SourceDb = Source(row),
            IdentityId = (OrderJson.Text(row, IdentityColumn) ?? string.Empty).Trim(),
            UserName = OrderJson.Text(row, "UserName"),
            IdentityEmail = OrderJson.Text(row, "Email"),
            EmailConfirmed = OrderJson.Flag(row, "EmailConfirmed"),
            IdentityRole = OrderJson.Text(row, "strIdentityRole")?.Trim(),
            IdentityRoleCount = OrderJson.Int(row, "intIdentityRoleCount"),
            UserId = userId is > 0 ? userId : null,
            FirstName = OrderJson.Text(row, "strUserFirstName"),
            LastName = OrderJson.Text(row, "strUserLastName"),
            Street = OrderJson.Text(row, "strAddress1"),
            Zip = OrderJson.Text(row, "strZip"),
            City = OrderJson.Text(row, "strCity"),
            State = OrderJson.Text(row, "strState"),
            Phone = OrderJson.Text(row, "strPhone"),
            Fax = OrderJson.Text(row, "strFax"),
            UserEmail = OrderJson.Text(row, "strEMail"),
            LanguageId = OrderJson.Int(row, "intLanguageID"),
            IsUserLocked = OrderJson.Flag(row, "IsUserLocked"),
            IsUserOnline = OrderJson.Flag(row, "IsUserOnline"),
            CreatedAt = OrderJson.Moment(row, "dtmCreatedDate"),
            ClientId = OrderJson.Key(row, "intCompDepID"),
            RoleId = OrderJson.Key(row, "intRoleID"),
            IsAssignmentDeleted = string.Equals(OrderJson.Text(row, "strUserCompanyDbStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase),
        };
    }
}

/// <summary>Identity-Rolle aus <c>WMS_PortalIdentityRoles.json</c> (<c>AspNetRoles</c>); Name = Nummer des Lagerkunden.</summary>
public sealed record PortalIdentityRoleRow : WmsLegacyRow
{
    public string? Name { get; init; }

    public static PortalIdentityRoleRow Parse(JsonElement row) => new()
    {
        SourceDb = Source(row),
        Name = OrderJson.Text(row, "Name")?.Trim(),
    };
}

/// <summary>Adresse aus <c>WMS_PortalAddresses.json</c> (<c>tblAddress</c> mit Lagerkunde).</summary>
public sealed record PortalAddressRow : WmsLegacyRow
{
    public const string IdColumn = "intAddrID";

    public int Number { get; init; }
    public int? BuildingNumber { get; init; }
    public string? ShortName { get; init; }
    public string? Name { get; init; }
    public string? FirstName { get; init; }
    public string? Line1 { get; init; }
    public string? Line2 { get; init; }
    public string? Line3 { get; init; }
    public string? Line4 { get; init; }
    public int CountryId { get; init; }
    public string? Zip { get; init; }
    public string? City { get; init; }
    public string? Phone1 { get; init; }
    public string? Phone2 { get; init; }
    public string? Email { get; init; }
    public string? Web { get; init; }
    public bool IsActive { get; init; }
    public int ClientId { get; init; }

    public static PortalAddressRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        Number = OrderJson.Int(row, "intAddrNo"),
        BuildingNumber = OrderJson.NullableInt(row, "intBuildingNo"),
        ShortName = OrderJson.Text(row, "strShortName"),
        Name = OrderJson.Text(row, "strName"),
        FirstName = OrderJson.Text(row, "strFirstName"),
        Line1 = OrderJson.Text(row, "strAddress1"),
        Line2 = OrderJson.Text(row, "strAddress2"),
        Line3 = OrderJson.Text(row, "strAddress3"),
        Line4 = OrderJson.Text(row, "strAddress4"),
        CountryId = OrderJson.Key(row, "intCountryID"),
        Zip = OrderJson.Text(row, "strZip"),
        City = OrderJson.Text(row, "strCity"),
        Phone1 = OrderJson.Text(row, "strPhone1"),
        Phone2 = OrderJson.Text(row, "strPhone2"),
        Email = OrderJson.Text(row, "strEMail"),
        Web = OrderJson.Text(row, "strWeb"),
        IsActive = OrderJson.Flag(row, "IsActive"),
        ClientId = OrderJson.Key(row, "intCompDepID"),
    };
}

/// <summary>Portal-Einstellungen eines Lagerkunden aus <c>WMS_PortalClientSettings.json</c> (<c>tblCompanyDepartment</c>).</summary>
public sealed record PortalClientSettingsRow : WmsLegacyRow
{
    public const string IdColumn = "intCompDepID";

    public int Number { get; init; }

    /// <summary><c>strOtherPagesTray</c>: Empfänger der Bestätigung (fremder Spaltenname des Originals).</summary>
    public string? Recipients { get; init; }
    public int PriceId { get; init; }
    public int TextKey { get; init; }
    public string? Notes { get; init; }

    public static PortalClientSettingsRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        SourceDb = Source(row),
        Number = OrderJson.Int(row, "intDepNumber"),
        Recipients = OrderJson.Text(row, "strOtherPagesTray"),
        PriceId = OrderJson.Int(row, "intPriceID"),
        TextKey = OrderJson.Key(row, "intText6_tx_key"),
        Notes = OrderJson.Text(row, "strNotes"),
    };
}

/// <summary>Ein Text aus <c>WMS_PortalClientTexts.json</c> (<c>tblTextDetail</c>, nur Text 6).</summary>
public sealed record PortalClientTextRow : WmsLegacyRow
{
    public const string IdColumn = "intTxtDID";

    public int TextId { get; init; }
    public int LanguageId { get; init; }
    public string? Text { get; init; }

    public static PortalClientTextRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        IsDeleted = OrderJson.IsDeleted(row),
        SourceDb = Source(row),
        TextId = OrderJson.Key(row, "intTxtID"),
        LanguageId = OrderJson.Int(row, "intLanguageID"),
        Text = OrderJson.Text(row, "strText"),
    };
}

/// <summary>Ein übernommener Lagerkunde, wie die Befehle des Portals ihn brauchen.</summary>
/// <param name="Id">Id des Lagerkunden (<c>wms_clients</c>).</param>
/// <param name="Number">Nummer (<c>intDepNumber</c>); Name der Identity-Rolle.</param>
/// <param name="Email">E-Mail des Lagerkunden; Anmeldename des Master-Kontos.</param>
internal sealed record PortalClientRef(Guid Id, int Number, string Email);

/// <summary>Lesen der Exporte des Portals: Herkunft wie die übrigen WMS-Exporte, dazu Schutz vor Zugangsdaten.</summary>
internal static class PortalImportSource
{
    /// <summary>Teile von Spaltennamen, die nie in einem Export des Portals stehen dürfen (7.5; Teil 4 W-P2).</summary>
    public static IReadOnlyList<string> SecretColumnParts { get; } =
        ["password", "passwort", "securitystamp", "psw", "picsignature", "strtoken"];

    /// <summary>Liest eine Datei ganz und prüft jede Zeile (Herkunft, keine Spalten mit Zugangsdaten).</summary>
    public static async Task<List<TRow>> ReadAsync<TRow>(string path, Func<JsonElement, TRow> parse, bool allowEmpty, CancellationToken cancellationToken)
        where TRow : WmsLegacyRow
    {
        await RejectSecretColumnsAsync(path, cancellationToken);
        return await WmsImportSource.ReadAllAsync(path, parse, WmsImportSource.WmsDatabase, allowEmpty, cancellationToken);
    }

    /// <summary>
    /// Bricht ab, bevor Daten gelesen werden, wenn eine Spalte Zugangsdaten tragen könnte (Hash, Sicherheitsstempel,
    /// Mastertoken). Passwörter und deren Hashes werden nie übernommen.
    /// </summary>
    /// <exception cref="InvalidDataException">Die Datei enthält eine gesperrte Spalte.</exception>
    public static async Task RejectSecretColumnsAsync(string path, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        if (FindSecretColumn(bytes) is { } column)
        {
            throw new InvalidDataException(
                $"Die Datei '{Path.GetFileName(path)}' enthält die Spalte '{column}'. Zugangsdaten werden nicht übernommen; die " +
                "Übernahme wurde abgebrochen, bevor Daten gelesen wurden. Bitte den Export mit der Abfrage unter exports/ wiederholen " +
                "und die Datei löschen.");
        }
    }

    /// <summary>Die erste gesperrte Spalte der Datei (UTF-8, mit oder ohne BOM), sonst <c>null</c>.</summary>
    public static string? FindSecretColumn(byte[] json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var start = json.Length >= 3 && json[0] == 0xEF && json[1] == 0xBB && json[2] == 0xBF ? 3 : 0;
        var reader = new Utf8JsonReader(json.AsSpan(start));
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.PropertyName
                    && reader.GetString() is { } property
                    && SecretColumnParts.Any(part => property.Contains(part, StringComparison.OrdinalIgnoreCase)))
                {
                    return property;
                }
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Ein Export ist kein gültiges JSON: {exception.Message}", exception);
        }

        return null;
    }
}

/// <summary>Nachschlagen in Helios für die Befehle des Portals; jede Abfrage begrenzt und über einen Index.</summary>
internal static class PortalImportLookups
{
    /// <summary>
    /// Übernommene, nicht gelöschte Lagerkunden nach altem Schlüssel (<c>intCompDepID</c>; Befehl <c>wms-clients</c>).
    /// Klein (11 im Altsystem); über den Index (tenant_id, legacy_id) von <c>wms_clients</c>.
    /// </summary>
    public static async Task<Dictionary<int, PortalClientRef>> ClientsAsync(WarehouseDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var rows = await context.Set<WmsClient>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(client => client.TenantId == tenantId && client.LegacyId != null && !client.IsDeleted)
            .OrderBy(client => client.LegacyId)
            .Take(WmsImportLookups.MaxMasterRows + 1)
            .Select(client => new { client.Id, client.LegacyId, client.Number, client.Email })
            .ToListAsync(cancellationToken);
        Limit(rows.Count, "Lagerkunden");
        var map = new Dictionary<int, PortalClientRef>(rows.Count);
        foreach (var row in rows)
        {
            map.TryAdd(row.LegacyId!.Value, new PortalClientRef(row.Id.Value, row.Number, row.Email));
        }

        return map;
    }

    /// <summary>Bricht ab, wenn eine Abfrage mehr als <see cref="WmsImportLookups.MaxMasterRows"/> Zeilen liefert.</summary>
    public static void Limit(int count, string what)
    {
        if (count > WmsImportLookups.MaxMasterRows)
        {
            throw new InvalidDataException(string.Create(
                CultureInfo.InvariantCulture,
                $"Mehr als {WmsImportLookups.MaxMasterRows} {what} im Mandanten; die Übernahme des Portals bricht ab, bevor etwas gespeichert wird."));
        }
    }
}

/// <summary>Befunde mit Schlüsseln als Text (Identity-Konten haben eine Zeichenfolge als Schlüssel).</summary>
internal sealed class PortalKeyFindings
{
    private readonly List<string> _texts = [];
    private readonly Dictionary<string, (string Column, List<string> Keys)> _entries = new(StringComparer.Ordinal);

    public void Add(string text, string column, string key)
    {
        if (!_entries.TryGetValue(text, out var entry))
        {
            entry = (column, []);
            _entries[text] = entry;
            _texts.Add(text);
        }

        entry.Keys.Add(key);
    }

    public int CountOf(string text) => _entries.TryGetValue(text, out var entry) ? entry.Keys.Distinct(StringComparer.Ordinal).Count() : 0;

    /// <summary>Schreibt die Befunde in den Bericht (höchstens <see cref="OrderFindings.MaxIdsPerIssue"/> Schlüssel je Zeile).</summary>
    public void WriteTo(OrderImportReport report)
    {
        foreach (var text in _texts)
        {
            var (column, keys) = _entries[text];
            var distinct = keys.Distinct(StringComparer.Ordinal).ToList();
            var shown = string.Join(", ", distinct.Take(OrderFindings.MaxIdsPerIssue));
            var rest = distinct.Count > OrderFindings.MaxIdsPerIssue
                ? string.Create(CultureInfo.InvariantCulture, $" … und {distinct.Count - OrderFindings.MaxIdsPerIssue} weitere")
                : string.Empty;
            report.Issues.Add(string.Create(CultureInfo.InvariantCulture, $"{distinct.Count} × {text} ({column}: {shown}{rest})."));
        }
    }
}

/// <summary>Ergebnis der Wahl des Lagerkunden und der Rolle eines Kontos (7.3).</summary>
/// <param name="ClientLegacyId">Gewählter Lagerkunde (<c>intCompDepID</c>), 0 ohne Treffer.</param>
/// <param name="RoleLegacyId">Gewählte Fachrolle (<c>intRoleID</c>), 0 ohne Treffer.</param>
/// <param name="Problem">Grund, warum das Konto nicht übernommen wird; <c>null</c>, wenn Lagerkunde und Rolle feststehen.</param>
/// <param name="ByIdentityRole">Lagerkunde über die Identity-Rolle (ohne Zuordnung in <c>tblUserCompany</c>).</param>
internal sealed record PortalAccountAssignment(int ClientLegacyId, int RoleLegacyId, string? Problem, bool ByIdentityRole);

/// <summary>Die reinen Regeln der Übernahme des Portals (Entwurf 7.3), ohne Datenbank.</summary>
internal static class PortalImportRules
{
    public const string NoClient = "Konto ohne Zuordnung zu einem Lagerkunden und ohne Lagerkunden-Nr. als Identity-Rolle; nicht übernommen";

    public const string NoClient303 = "Konto mit Identity-Rolle «303» ohne Zuordnung zu einem Lagerkunden (Sonderfall des Originals entfällt, WR-P21); nicht übernommen";

    public const string AmbiguousClient = "Konto mit mehreren Lagerkunden, keiner passt zur Identity-Rolle; nicht übernommen";

    public const string NoRole = "Konto ohne Fachrolle (tblUserCompany.intRoleID); nicht übernommen";

    public const string AmbiguousRole = "Konto mit mehreren Fachrollen beim gewählten Lagerkunden; nicht übernommen";

    /// <summary>Fachrolle des Master-Kontos (<c>AC:618</c>).</summary>
    public const int MainAccountRole = 6;

    /// <summary>Nachname des Master-Kontos (<c>AC:618</c>: «Admin »).</summary>
    public const string MainAccountLastName = "Admin";

    /// <summary>Sprache des Kontos: 2 → de, 1 → en, 3 → fr, sonst de (7.3).</summary>
    public static string Language(int languageId) => languageId switch
    {
        1 => "en",
        3 => "fr",
        _ => "de",
    };

    /// <summary>
    /// Zustand eines übernommenen Kontos (7.3): Hauptkonten «deaktiviert»; «gesperrt», wenn der WMS-Benutzer gesperrt,
    /// nicht aktiv (<c>IsUserOnline = 0</c>) oder gelöscht ist; sonst «eingeladen». Nie «aktiv»: ohne Passwort kann sich
    /// niemand anmelden, bis die Einladung angenommen ist.
    /// </summary>
    public static PortalAccountStatus Status(bool isMainAccount, bool isUserLocked, bool isUserOnline, bool isUserDeleted)
    {
        if (isMainAccount)
        {
            return PortalAccountStatus.Deactivated;
        }

        return isUserLocked || !isUserOnline || isUserDeleted ? PortalAccountStatus.Locked : PortalAccountStatus.Invited;
    }

    /// <summary>
    /// Merkmal des Master-Kontos: Anmeldename = E-Mail des Lagerkunden (<c>WP/usp_COMM_SaveCompanyDepartment.sql:342-344</c>)
    /// oder Nachname «Admin » mit Fachrolle 6 (<c>AC:618</c>).
    /// </summary>
    public static bool LooksLikeMainAccount(string? userName, string? clientEmail, string? lastName, int roleLegacyId)
    {
        var login = PortalAccount.Normalize(userName);
        if (login.Length > 0 && login == PortalAccount.Normalize(clientEmail))
        {
            return true;
        }

        return roleLegacyId == MainAccountRole
            && string.Equals(PortalText.Clean(lastName), MainAccountLastName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Lagerkunde und Fachrolle eines Kontos (7.3): die nicht gelöschte Zuordnung in <c>tblUserCompany</c>; bei mehreren die
    /// zur Identity-Rolle passende; ohne Zuordnung der Lagerkunde mit der Nummer der Identity-Rolle. Die Rolle kommt immer
    /// aus <c>tblUserCompany.intRoleID</c>.
    /// </summary>
    /// <param name="rows">Die Zeilen des Kontos (eine je Zuordnung).</param>
    /// <param name="identityRole">Name der Identity-Rolle (= Nummer des Lagerkunden).</param>
    /// <param name="clients">Übernommene Lagerkunden nach altem Schlüssel.</param>
    public static PortalAccountAssignment Assign(
        IReadOnlyList<PortalAccountRow> rows,
        string? identityRole,
        IReadOnlyDictionary<int, PortalClientRef> clients)
    {
        var active = rows.Where(row => row.Id > 0 && !row.IsAssignmentDeleted).ToList();
        var withClient = active.Where(row => row.ClientId > 0).GroupBy(row => row.ClientId).ToList();
        var roleNumber = int.TryParse(identityRole, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : (int?)null;
        bool Matches(int clientLegacyId) =>
            roleNumber is { } number && clients.TryGetValue(clientLegacyId, out var client) && client.Number == number;

        if (withClient.Count > 1)
        {
            var matching = withClient.Where(group => Matches(group.Key)).ToList();
            return matching.Count == 1
                ? WithRole(matching[0].Key, matching[0].ToList(), byIdentityRole: false)
                : new PortalAccountAssignment(0, 0, AmbiguousClient, false);
        }

        if (withClient.Count == 1)
        {
            return WithRole(withClient[0].Key, withClient[0].ToList(), byIdentityRole: false);
        }

        // Ohne Zuordnung zu einem Lagerkunden: der Lagerkunde mit der Nummer der Identity-Rolle; die Rolle aus einer
        // Zuordnung ohne Lagerkunden.
        var byNumber = roleNumber is { } wanted
            ? clients.Where(pair => pair.Value.Number == wanted).Select(pair => pair.Key).ToList()
            : [];
        if (byNumber.Count != 1)
        {
            return new PortalAccountAssignment(0, 0, string.Equals(identityRole, "303", StringComparison.Ordinal) ? NoClient303 : NoClient, false);
        }

        return WithRole(byNumber[0], active, byIdentityRole: true);
    }

    private static PortalAccountAssignment WithRole(int clientLegacyId, IReadOnlyList<PortalAccountRow> rows, bool byIdentityRole)
    {
        var roles = rows.Where(row => row.RoleId > 0).Select(row => row.RoleId).Distinct().ToList();
        return roles.Count switch
        {
            0 => new PortalAccountAssignment(clientLegacyId, 0, NoRole, byIdentityRole),
            1 => new PortalAccountAssignment(clientLegacyId, roles[0], null, byIdentityRole),
            _ => new PortalAccountAssignment(clientLegacyId, 0, AmbiguousRole, byIdentityRole),
        };
    }

    /// <summary>
    /// Empfänger der Bestätigung aus <c>strOtherPagesTray</c> (7.3): gültige Adressen ohne Doppel, höchstens 5; ungültige
    /// und überzählige werden weggelassen und gezählt.
    /// </summary>
    public static (IReadOnlyList<string> Valid, int Invalid, int OverLimit) Recipients(string? value)
    {
        var valid = new List<string>();
        var invalid = 0;
        var overLimit = 0;
        foreach (var entry in PortalClientSettings.SplitRecipients(value))
        {
            if (!PortalText.IsEmail(entry))
            {
                invalid++;
                continue;
            }

            if (valid.Contains(entry, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (valid.Count >= PortalLimits.MaxRecipients
                || string.Join(PortalClientSettings.RecipientSeparator, valid.Append(entry)).Length > PortalLimits.RecipientsMaxLength)
            {
                overLimit++;
                continue;
            }

            valid.Add(entry);
        }

        return (valid, invalid, overLimit);
    }

    /// <summary>
    /// Nummer einer übernommenen Adresse: die alte (<c>intAddrNo</c>), wenn sie ab 1 und beim Lagerkunden frei ist, sonst die
    /// nächste freie (grösste + 1).
    /// </summary>
    /// <returns>Die Nummer und ob die alte Nummer beibehalten wurde.</returns>
    public static (int Number, bool Kept) AddressNumber(int legacyNumber, IReadOnlySet<int> taken)
    {
        if (legacyNumber >= 1 && !taken.Contains(legacyNumber))
        {
            return (legacyNumber, true);
        }

        return ((taken.Count == 0 ? 0 : taken.Max()) + 1, false);
    }

    /// <summary>Getrimmter Text, auf die Länge des Feldes gekürzt.</summary>
    /// <returns>Der Text und ob gekürzt wurde.</returns>
    public static (string Text, bool Shortened) Fit(string? value, int maxLength)
    {
        var text = PortalText.Clean(value);
        return text.Length <= maxLength ? (text, false) : (text[..maxLength].TrimEnd(), true);
    }
}

/// <summary>Kürzt Texte auf die Länge ihres Feldes und vermerkt es mit dem alten Schlüssel (nie mit dem Inhalt).</summary>
internal sealed class PortalFieldFitter(Action<string> recordFinding)
{
    public string Fit(string? value, int maxLength, string field)
    {
        var (text, shortened) = PortalImportRules.Fit(value, maxLength);
        if (shortened)
        {
            recordFinding(string.Create(CultureInfo.InvariantCulture, $"{field}: länger als {maxLength} Zeichen; gekürzt"));
        }

        return text;
    }
}
