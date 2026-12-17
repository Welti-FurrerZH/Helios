using System.Globalization;
using System.Text;
using System.Text.Json;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

/// <summary>Audit-Angaben einer Zeile des Altsystems.</summary>
public sealed record LegacyStamp(DateTime? CreatedAt, string CreatedBy, DateTime? UpdatedAt, string UpdatedBy);

/// <summary>Eine Zeile aus <c>tblCompany</c>.</summary>
public sealed record LegacyCompanyRow(int Id, string? Name, bool IsLoginAllowed, bool IsDeleted);

/// <summary>Eine Zeile aus <c>tblUser</c>. Ein Passwort gehört bewusst nicht dazu.</summary>
public sealed record LegacyUserRow(
    int Id,
    string? UserName,
    string? FirstName,
    string? LastName,
    string? Email,
    bool IsLocked,
    int LanguageId,
    int WorkLanguageId,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    /// <summary>
    /// Die Felder der Maske «Benutzer»; <c>null</c>, wenn der Export sie noch nicht enthält
    /// (Export älter als das Werkzeug).
    /// </summary>
    public LegacyUserDetails? Details { get; init; }
}

/// <summary>
/// Die Felder der Maske «Benutzer» aus <c>tblUser</c>, die über die Anmeldung hinausgehen.
/// Passwort und Unterschriftsbild gehören bewusst nicht dazu.
/// </summary>
/// <param name="AbacusId"><c>intAbacusID</c>; 0 oder leer bedeutet «keine».</param>
/// <param name="Initials"><c>strState</c>, in der Maske «Initiale».</param>
/// <param name="Phone"><c>strPhone</c>.</param>
/// <param name="Fax"><c>strFax</c>.</param>
/// <param name="Url"><c>strURL</c>.</param>
/// <param name="Address1"><c>strAddress1</c>, in der Maske «Strasse».</param>
/// <param name="Zip"><c>strZip</c>.</param>
/// <param name="City"><c>strCity</c>.</param>
/// <param name="Function"><c>strFunction</c>, in der Maske «Funktion».</param>
/// <param name="Occupation"><c>strOccupation</c>, in der Maske «Kaderstufe».</param>
/// <param name="IsUserAway"><c>IsUserAway</c>, in der Maske «Aussendienst».</param>
/// <param name="IsUserOnline"><c>IsUserOnline</c>, in der Maske «Auftragstransfer».</param>
/// <param name="IsMiddleman"><c>IsMiddleman</c>, in der Maske «Vermittler».</param>
/// <param name="IsCanLockCustomer"><c>IsCanLockCustomer</c>, in der Maske «Kann Kunde sperren».</param>
/// <param name="EditToolbar"><c>intEditToolbar</c>, in der Maske «Valutadatum (Rechnung) mutierbar».</param>
public sealed record LegacyUserDetails(
    int? AbacusId,
    string? Initials,
    string? Phone,
    string? Fax,
    string? Url,
    string? Address1,
    string? Zip,
    string? City,
    string? Function,
    string? Occupation,
    bool IsUserAway,
    bool IsUserOnline,
    bool IsMiddleman,
    bool IsCanLockCustomer,
    bool EditToolbar)
{
    /// <summary>Die Spalten, an denen ein vollständiger Export erkannt wird.</summary>
    public static IReadOnlyList<string> Columns { get; } =
    [
        "intAbacusID", "strState", "strPhone", "strFax", "strURL", "strAddress1", "strZip", "strCity",
        "strFunction", "strOccupation", "IsUserAway", "IsUserOnline", "IsMiddleman", "IsCanLockCustomer", "intEditToolbar",
    ];
}

/// <summary>Die drei Drucker einer Zeile aus <c>tblUserCompany</c> (<c>strPrinter1</c> bis <c>strPrinter3</c>).</summary>
public sealed record LegacyPrinters(string? Printer1, string? Printer2, string? Printer3)
{
    /// <summary>Die Spalten, an denen ein vollständiger Export erkannt wird.</summary>
    public static IReadOnlyList<string> Columns { get; } = ["strPrinter1", "strPrinter2", "strPrinter3"];
}

/// <summary>Eine Zeile aus <c>tblRole</c>.</summary>
public sealed record LegacyRoleRow(int Id, string? Name, string? Description, int CompanyId, bool IsDeleted, LegacyStamp Stamp);

/// <summary>Eine Zeile aus <c>tblUserCompany</c>.</summary>
public sealed record LegacyUserCompanyRow(
    int Id,
    int CompanyId,
    int UserId,
    int RoleId,
    bool IsAdministrator,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    /// <summary>
    /// Die Drucker der Maske «Firmenbenutzer»; <c>null</c>, wenn der Export sie noch nicht enthält
    /// (Export älter als das Werkzeug).
    /// </summary>
    public LegacyPrinters? Printers { get; init; }

    /// <summary>Name der Spalte mit dem Bereich der Zuordnung.</summary>
    public const string DepartmentColumn = "intCompDepID";

    /// <summary>
    /// Die Zeile enthält die Spalte <c>intCompDepID</c>. <c>false</c> bedeutet: der Export ist
    /// älter als das Werkzeug.
    /// </summary>
    public bool HasDepartmentColumn { get; init; }

    /// <summary>
    /// Bereich der Zuordnung als Schlüssel des Altsystems (<c>tblCompanyDepartment.intCompDepID</c>);
    /// <c>null</c>, wenn keiner eingetragen ist (NULL, 0 oder negativ).
    /// </summary>
    public int? DepartmentId { get; init; }
}

/// <summary>Eine Zeile aus <c>xst_ContextAccess</c>.</summary>
/// <param name="RowId">Schlüssel der Zeile als Text (Zahl oder GUID, je nach Export).</param>
/// <param name="RoleId">Rolle der Zeile; 0, wenn keine eingetragen ist.</param>
/// <param name="ContextId">GUID des Contexts oder <c>null</c>, wenn der Wert keine GUID ist.</param>
/// <param name="ContextText">Der Wert von <c>ContextID</c>, wie er in der Datei steht.</param>
public sealed record LegacyContextAccessRow(
    string RowId,
    int RoleId,
    Guid? ContextId,
    string ContextText,
    bool IsEnabled,
    bool IsVisible,
    bool IsReadOnly,
    bool CanDelete,
    int CompanyId,
    bool IsDeleted);

/// <summary>
/// Liest einzelne Werte aus den exportierten Zeilen. Zahlen kommen als Zahl oder als Text,
/// Schalter als 0/1 oder true/false, Datumswerte als Text ohne Zeitzone.
/// </summary>
internal static class LegacyJson
{
    /// <summary>Beginn des Namens, den die Übernahme für einen Benutzer des Altsystems in die Audit-Felder schreibt.</summary>
    public const string LegacyUserPrefix = "altsystem:";

    /// <summary>Die Zeile enthält alle genannten Spalten (auch mit leerem Wert).</summary>
    public static bool HasAll(JsonElement row, IReadOnlyList<string> names)
    {
        foreach (var name in names)
        {
            if (!row.TryGetProperty(name, out _))
            {
                return false;
            }
        }

        return true;
    }

    public static string? ReadText(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            // Ein Nullzeichen im Text (kommt in den Altdaten vereinzelt vor) kann PostgreSQL nicht speichern.
            JsonValueKind.String => value.GetString()?.Replace("\0", string.Empty, StringComparison.Ordinal),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }

    public static int? ReadInt(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                if (value.TryGetInt32(out var number))
                {
                    return number;
                }

                if (value.TryGetDecimal(out var fraction) && IsWholeInt(fraction))
                {
                    return (int)fraction;
                }

                throw new FormatException($"{name} ist keine ganze Zahl.");

            case JsonValueKind.True:
                return 1;

            case JsonValueKind.False:
                return 0;

            case JsonValueKind.String:
                var text = (value.GetString() ?? string.Empty).Trim();
                if (text.Length == 0)
                {
                    return null;
                }

                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                {
                    return parsed;
                }

                if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedFraction)
                    && IsWholeInt(parsedFraction))
                {
                    return (int)parsedFraction;
                }

                if (bool.TryParse(text, out var flag))
                {
                    return flag ? 1 : 0;
                }

                throw new FormatException($"{name} ist keine ganze Zahl.");

            default:
                return null;
        }
    }

    public static int ReadRequiredInt(JsonElement row, string name) =>
        ReadInt(row, name) ?? throw new FormatException($"{name} fehlt.");

    /// <summary>Schalter des Altsystems: alles ausser 0 und leer gilt als gesetzt.</summary>
    public static bool ReadFlag(JsonElement row, string name) => (ReadInt(row, name) ?? 0) != 0;

    public static DateTime? ReadDateTime(JsonElement row, string name)
    {
        if (ReadText(row, name) is not { } text || string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? value
            : throw new FormatException($"{name} ist kein gültiges Datum.");
    }

    public static bool ReadIsDeleted(JsonElement row) =>
        string.Equals(ReadText(row, "dbStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase);

    /// <summary>Audit-Angaben wie bei den Währungen: Name aus dem Export, ersatzweise die alte Benutzer-Id.</summary>
    public static LegacyStamp ReadStamp(JsonElement row) => new(
        ReadDateTime(row, "dtmCreatedDate"),
        ReadText(row, "strCreatedByName") ?? $"{LegacyUserPrefix}{ReadInt(row, "intCreatedBy")}",
        ReadDateTime(row, "dtmUpdatedDate"),
        ReadText(row, "strUpdatedByName") ?? $"{LegacyUserPrefix}{ReadInt(row, "intUpdatedBy")}");

    private static bool IsWholeInt(decimal value) =>
        value == decimal.Truncate(value) && value >= int.MinValue && value <= int.MaxValue;
}

/// <summary>Die exportierten Dateien eines Übernahmelaufs der Identität.</summary>
public sealed class LegacyIdentityData
{
    public const string CompanyFile = "tblCompany.json";
    public const string LanguageFile = "xst_Language.json";
    public const string UserFile = "tblUser.json";
    public const string RoleFile = "tblRole.json";
    public const string UserCompanyFile = "tblUserCompany.json";
    public const string ContextAccessFile = "xst_ContextAccess.json";

    private static readonly string[] FileNames =
        [CompanyFile, LanguageFile, UserFile, RoleFile, UserCompanyFile, ContextAccessFile];

    private LegacyIdentityData(
        IReadOnlyList<LegacyCompanyRow> companies,
        IReadOnlyDictionary<int, string> languageCodes,
        IReadOnlyList<LegacyUserRow> users,
        IReadOnlyList<LegacyRoleRow> roles,
        IReadOnlyList<LegacyUserCompanyRow> userCompanies,
        IReadOnlyList<LegacyContextAccessRow> contextAccess)
    {
        Companies = companies;
        LanguageCodes = languageCodes;
        Users = users;
        Roles = roles;
        UserCompanies = userCompanies;
        ContextAccess = contextAccess;
    }

    public IReadOnlyList<LegacyCompanyRow> Companies { get; }

    /// <summary>Sprachcode je <c>intLanguageID</c> aus <c>xst_Language</c>.</summary>
    public IReadOnlyDictionary<int, string> LanguageCodes { get; }

    public IReadOnlyList<LegacyUserRow> Users { get; }

    public IReadOnlyList<LegacyRoleRow> Roles { get; }

    public IReadOnlyList<LegacyUserCompanyRow> UserCompanies { get; }

    /// <summary>Rechte-Zeilen in der Reihenfolge der Datei.</summary>
    public IReadOnlyList<LegacyContextAccessRow> ContextAccess { get; }

    /// <summary>
    /// Jede Zeile aus <c>tblUser</c> enthält die Spalten der Maske «Benutzer». <c>false</c>
    /// bedeutet: der Export ist älter als das Werkzeug.
    /// </summary>
    public bool UserDetailsExported => Users.All(row => row.Details is not null);

    /// <summary>
    /// Jede Zeile aus <c>tblUserCompany</c> enthält die drei Drucker-Spalten. <c>false</c>
    /// bedeutet: der Export ist älter als das Werkzeug.
    /// </summary>
    public bool PrintersExported => UserCompanies.All(row => row.Printers is not null);

    /// <summary>
    /// Jede Zeile aus <c>tblUserCompany</c> enthält die Spalte <c>intCompDepID</c>. <c>false</c>
    /// bedeutet: der Export ist älter als das Werkzeug.
    /// </summary>
    public bool DepartmentsExported => UserCompanies.All(row => row.HasDepartmentColumn);

    /// <summary>Liest die sechs Dateien aus dem Export-Ordner.</summary>
    /// <exception cref="InvalidDataException">
    /// Eine Datei fehlt, ist kein JSON-Array flacher Objekte oder enthält eine Passwort-Spalte.
    /// </exception>
    public static LegacyIdentityData ReadDirectory(string directory)
    {
        var folder = Path.GetFullPath(directory);
        if (!Directory.Exists(folder))
        {
            throw new InvalidDataException($"Der Ordner '{folder}' fehlt.");
        }

        var contents = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
        foreach (var name in FileNames)
        {
            var path = Path.Combine(folder, name);
            if (!File.Exists(path))
            {
                throw new InvalidDataException($"Die Datei '{name}' fehlt im Ordner '{folder}'.");
            }

            contents[name] = WithoutByteOrderMark(File.ReadAllBytes(path));
        }

        // Passwörter werden NICHT übernommen. Bevor irgendein Wert gelesen wird, prüft dieser
        // Durchgang nur die Spaltennamen aller Dateien; die Werte selbst bleiben ungelesen.
        foreach (var name in FileNames)
        {
            RejectPasswordColumns(name, contents[name].Span);
        }

        var companies = ReadRows(CompanyFile, contents[CompanyFile], ParseCompany);
        var languages = ReadRows(LanguageFile, contents[LanguageFile], ParseLanguage);
        var users = ReadRows(UserFile, contents[UserFile], ParseUser);
        var roles = ReadRows(RoleFile, contents[RoleFile], ParseRole);
        var userCompanies = ReadRows(UserCompanyFile, contents[UserCompanyFile], ParseUserCompany);
        var contextAccess = ReadRows(ContextAccessFile, contents[ContextAccessFile], ParseContextAccess);

        EnsureUniqueIds(CompanyFile, companies.Select(row => row.Id));
        EnsureUniqueIds(UserFile, users.Select(row => row.Id));
        EnsureUniqueIds(RoleFile, roles.Select(row => row.Id));
        EnsureUniqueIds(UserCompanyFile, userCompanies.Select(row => row.Id));

        var languageCodes = new Dictionary<int, string>();
        foreach (var (id, code) in languages)
        {
            if (!string.IsNullOrWhiteSpace(code))
            {
                languageCodes[id] = code.Trim();
            }
        }

        return new LegacyIdentityData(companies, languageCodes, users, roles, userCompanies, contextAccess);
    }

    private static ReadOnlyMemory<byte> WithoutByteOrderMark(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
            ? bytes.AsMemory(3)
            : bytes.AsMemory();

    private static void RejectPasswordColumns(string fileName, ReadOnlySpan<byte> json)
    {
        try
        {
            var reader = new Utf8JsonReader(json);
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.PropertyName
                    && reader.GetString() is { } property
                    && property.Contains("password", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        $"Die Datei '{fileName}' enthält die Spalte '{property}'. Passwörter werden nicht übernommen; " +
                        "die Übernahme wurde abgebrochen, bevor Daten gelesen wurden. Bitte den Export ohne diese Spalte wiederholen " +
                        "und die Datei löschen.");
                }

                if (reader.TokenType == JsonTokenType.PropertyName
                    && reader.GetString() is { } picture
                    && picture.Contains("picSignature", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        $"Die Datei '{fileName}' enthält die Spalte '{picture}'. Das Unterschriftsbild wird nicht übernommen; " +
                        "die Übernahme wurde abgebrochen, bevor Daten gelesen wurden. Bitte den Export ohne diese Spalte wiederholen " +
                        "und die Datei löschen.");
                }
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Die Datei '{fileName}' ist kein gültiges JSON: {exception.Message}", exception);
        }
    }

    private static List<T> ReadRows<T>(string fileName, ReadOnlyMemory<byte> json, Func<JsonElement, T> parse)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"Die Datei '{fileName}' muss ein JSON-Array enthalten.");
        }

        var rows = new List<T>();
        var index = 0;
        foreach (var element in document.RootElement.EnumerateArray())
        {
            index++;
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException($"Die Datei '{fileName}', Eintrag {index}: erwartet wird ein Objekt.");
            }

            try
            {
                rows.Add(parse(element));
            }
            catch (FormatException exception)
            {
                throw new InvalidDataException($"Die Datei '{fileName}', Eintrag {index}: {exception.Message}", exception);
            }
        }

        return rows;
    }

    private static void EnsureUniqueIds(string fileName, IEnumerable<int> ids)
    {
        var seen = new HashSet<int>();
        foreach (var id in ids)
        {
            if (!seen.Add(id))
            {
                throw new InvalidDataException($"Die Datei '{fileName}' enthält den Schlüssel {id} mehrfach.");
            }
        }
    }

    private static LegacyCompanyRow ParseCompany(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intCompanyID"),
        LegacyJson.ReadText(row, "strCompanyName"),
        LegacyJson.ReadFlag(row, "IsLoginAllowed"),
        LegacyJson.ReadIsDeleted(row));

    private static (int Id, string? Code) ParseLanguage(JsonElement row) =>
        (LegacyJson.ReadRequiredInt(row, "intLanguageID"), LegacyJson.ReadText(row, "strLangCode"));

    private static LegacyUserRow ParseUser(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intUserID"),
        LegacyJson.ReadText(row, "strUserName"),
        LegacyJson.ReadText(row, "strUserFirstName"),
        LegacyJson.ReadText(row, "strUserLastName"),
        LegacyJson.ReadText(row, "strEMail"),
        LegacyJson.ReadFlag(row, "IsUserLocked"),
        LegacyJson.ReadInt(row, "intLanguageID") ?? 0,
        LegacyJson.ReadInt(row, "intWorkLangID") ?? 0,
        LegacyJson.ReadIsDeleted(row),
        LegacyJson.ReadStamp(row))
    {
        // Fehlt auch nur eine der Spalten, gilt der Export als älter als das Werkzeug.
        Details = LegacyJson.HasAll(row, LegacyUserDetails.Columns)
            ? new LegacyUserDetails(
                LegacyJson.ReadInt(row, "intAbacusID"),
                LegacyJson.ReadText(row, "strState"),
                LegacyJson.ReadText(row, "strPhone"),
                LegacyJson.ReadText(row, "strFax"),
                LegacyJson.ReadText(row, "strURL"),
                LegacyJson.ReadText(row, "strAddress1"),
                LegacyJson.ReadText(row, "strZip"),
                LegacyJson.ReadText(row, "strCity"),
                LegacyJson.ReadText(row, "strFunction"),
                LegacyJson.ReadText(row, "strOccupation"),
                LegacyJson.ReadFlag(row, "IsUserAway"),
                LegacyJson.ReadFlag(row, "IsUserOnline"),
                LegacyJson.ReadFlag(row, "IsMiddleman"),
                LegacyJson.ReadFlag(row, "IsCanLockCustomer"),
                LegacyJson.ReadFlag(row, "intEditToolbar"))
            : null,
    };

    private static LegacyRoleRow ParseRole(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intRoleID"),
        LegacyJson.ReadText(row, "strRoleName"),
        LegacyJson.ReadText(row, "strRoleDesc"),
        LegacyJson.ReadInt(row, "intCompanyID") ?? 0,
        LegacyJson.ReadIsDeleted(row),
        LegacyJson.ReadStamp(row));

    private static LegacyUserCompanyRow ParseUserCompany(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intUserCompanyID"),
        LegacyJson.ReadInt(row, "intCompanyID") ?? 0,
        LegacyJson.ReadInt(row, "intUserID") ?? 0,
        LegacyJson.ReadInt(row, "intRoleID") ?? 0,
        LegacyJson.ReadFlag(row, "IsAdministrator"),
        LegacyJson.ReadIsDeleted(row),
        LegacyJson.ReadStamp(row))
    {
        Printers = LegacyJson.HasAll(row, LegacyPrinters.Columns)
            ? new LegacyPrinters(
                LegacyJson.ReadText(row, "strPrinter1"),
                LegacyJson.ReadText(row, "strPrinter2"),
                LegacyJson.ReadText(row, "strPrinter3"))
            : null,
        HasDepartmentColumn = LegacyJson.HasAll(row, [LegacyUserCompanyRow.DepartmentColumn]),
        DepartmentId = PositiveOrNull(LegacyJson.ReadInt(row, LegacyUserCompanyRow.DepartmentColumn)),
    };

    /// <summary>Im Altsystem bedeuten NULL, 0 und negative Werte «kein Verweis».</summary>
    private static int? PositiveOrNull(int? value) => value is > 0 ? value : null;

    private static LegacyContextAccessRow ParseContextAccess(JsonElement row)
    {
        var contextText = (LegacyJson.ReadText(row, "ContextID") ?? string.Empty).Trim();
        return new LegacyContextAccessRow(
            (LegacyJson.ReadText(row, "RowID") ?? string.Empty).Trim() is { Length: > 0 } rowId ? rowId : "?",
            LegacyJson.ReadInt(row, "intRoleID") ?? 0,
            Guid.TryParse(contextText, out var contextId) ? contextId : null,
            contextText,
            LegacyJson.ReadFlag(row, "IsEnabled"),
            LegacyJson.ReadFlag(row, "IsVisible"),
            LegacyJson.ReadFlag(row, "IsReadonly"),
            LegacyJson.ReadFlag(row, "IsDelete"),
            LegacyJson.ReadInt(row, "intCompanyID") ?? 0,
            LegacyJson.ReadIsDeleted(row));
    }
}

/// <summary>Alt-Schlüssel der Zeilen, die aus demselben Grund übersprungen oder angepasst wurden.</summary>
public sealed class LegacyIdList
{
    public int Count => LegacyIds.Count;

    public List<string> LegacyIds { get; } = [];
}

/// <summary>Zähler einer Quelltabelle. Der Bericht nennt nur Alt-Schlüssel, nie Namen oder Adressen.</summary>
public sealed class IdentityEntityReport
{
    public int Read { get; set; }

    public int Imported { get; set; }

    public int AlreadyPresent { get; set; }

    public int Skipped => SkippedByReason.Values.Sum(list => list.Count);

    public int Failed { get; set; }

    /// <summary>Nicht übernommene Zeilen je Grund.</summary>
    public SortedDictionary<string, LegacyIdList> SkippedByReason { get; } = new(StringComparer.Ordinal);

    /// <summary>Übernommene, aber gegenüber dem Altsystem veränderte Zeilen je Grund.</summary>
    public SortedDictionary<string, LegacyIdList> AdjustedByReason { get; } = new(StringComparer.Ordinal);

    public void Skip(string reason, int legacyId) =>
        Add(SkippedByReason, reason, legacyId.ToString(CultureInfo.InvariantCulture));

    public void Skip(string reason, string legacyId) => Add(SkippedByReason, reason, legacyId);

    public void Adjust(string reason, int legacyId) =>
        Add(AdjustedByReason, reason, legacyId.ToString(CultureInfo.InvariantCulture));

    private static void Add(SortedDictionary<string, LegacyIdList> target, string reason, string legacyId)
    {
        if (!target.TryGetValue(reason, out var list))
        {
            list = new LegacyIdList();
            target[reason] = list;
        }

        list.LegacyIds.Add(legacyId);
    }
}

/// <summary>
/// Felder, die nach dem ersten Übernahmelauf zu einer Maske hinzugekommen sind: was bei bereits
/// übernommenen Zeilen nachgetragen wurde und welche Werte nicht übernommen werden konnten.
/// Der Bericht nennt nur Alt-Schlüssel und Feldnamen, nie die Werte.
/// </summary>
public sealed class EnrichmentReport
{
    /// <summary><c>false</c>: der Export enthält die Spalten nicht; nichts wurde nachgetragen.</summary>
    public bool ExportHasColumns { get; set; } = true;

    /// <summary>
    /// <c>true</c>: eine Voraussetzung fehlt (z. B. sind die Bereiche noch nicht übernommen);
    /// nichts wurde gefüllt oder nachgetragen. Der Grund steht in <see cref="Note"/>.
    /// </summary>
    public bool PrerequisiteMissing { get; set; }

    /// <summary>Hinweis, wenn der Export älter ist als das Werkzeug oder eine Voraussetzung fehlt.</summary>
    public string? Note { get; set; }

    /// <summary>Bereits übernommene Zeilen, bei denen mindestens ein Feld nachgetragen wurde.</summary>
    public int Enriched { get; set; }

    /// <summary>Anzahl nachgetragener Feldwerte in bereits übernommenen Zeilen.</summary>
    public int FieldsFilled { get; set; }

    /// <summary>
    /// Bereits übernommene Zeilen, bei denen nichts nachzutragen war: die Felder sind im neuen
    /// System schon gefüllt oder im Altsystem leer.
    /// </summary>
    public int AlreadyFilled { get; set; }

    /// <summary>
    /// Bereits übernommene Zeilen, für die das Altsystem Werte hätte, die aber im neuen System
    /// seit der Übernahme geändert wurden und deshalb unberührt bleiben.
    /// </summary>
    public LegacyIdList SkippedChangedInNewSystem { get; } = new();

    /// <summary>Bereits übernommene Zeilen, die im neuen System gelöscht sind.</summary>
    public LegacyIdList SkippedDeletedInNewSystem { get; } = new();

    /// <summary>
    /// Einzelne Feldwerte (neuer wie bereits übernommener Zeilen), die gegen eine Regel des
    /// neuen Systems verstossen und deshalb leer bleiben, je Feld und Grund.
    /// </summary>
    public SortedDictionary<string, LegacyIdList> FieldsNotTakenOver { get; } = new(StringComparer.Ordinal);

    public int FieldsNotTakenOverCount => FieldsNotTakenOver.Values.Sum(list => list.Count);

    public void NotTakenOver(string fieldAndReason, int legacyId)
    {
        if (!FieldsNotTakenOver.TryGetValue(fieldAndReason, out var list))
        {
            list = new LegacyIdList();
            FieldsNotTakenOver[fieldAndReason] = list;
        }

        list.LegacyIds.Add(legacyId.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>Gesamtzahlen eines Laufs.</summary>
public sealed class IdentityTotals
{
    public int UsersImported { get; set; }

    public int UsersImportedLocked { get; set; }

    /// <summary>Übernommene (auch früher übernommene) Benutzer ohne Zuordnung zu dieser Firma.</summary>
    public int UsersWithoutMembership { get; set; }

    /// <summary>Übernommene Rollen aus <c>tblRole</c>, ohne die Sonderrolle «Ohne Rolle (Altsystem)».</summary>
    public int RolesImported { get; set; }

    public int AccessEntriesTakenOver { get; set; }

    public int AccessEntriesAddedAsFull { get; set; }

    public int MembershipsImported { get; set; }
}

/// <summary>Benutzer des Altsystems mit demselben Anmeldenamen.</summary>
/// <param name="WinnerLegacyId">Dieser Benutzer behält den Namen.</param>
/// <param name="OtherLegacyIds">Diese Benutzer heissen neu «Name-AltId».</param>
public sealed record DuplicateUserNameGroup(int WinnerLegacyId, IReadOnlyList<int> OtherLegacyIds);

/// <summary>Masken, für die eine Rolle im Altsystem keinen Eintrag hatte und die als Vollzugriff ergänzt wurden.</summary>
public sealed record RoleAccessAdded(int RoleLegacyId, int Count, IReadOnlyList<string> ScreenKeys);

/// <summary>Rechte-Zeilen zu einem Context, der im Menükatalog nicht vorkommt.</summary>
public sealed record UnknownContextGroup(string ContextId, int Rows, IReadOnlyList<int> RoleLegacyIds);

/// <summary>Zwei Rechte-Zeilen derselben Rolle für dieselbe Maske; die spätere gilt.</summary>
public sealed record AccessOverride(int RoleLegacyId, string ScreenKey, string OverriddenRowId, string WinningRowId);

/// <summary>Rechte-Zeilen, deren Rolle nicht übernommen wird.</summary>
public sealed record AccessRowsWithoutRole(int RoleLegacyId, int Rows, string Reason);

/// <summary>Benutzer mit mehreren Zuordnungen zu verschiedenen Rollen; keine davon wird übernommen.</summary>
public sealed record ConflictingMembership(int UserLegacyId, IReadOnlyList<int> MembershipLegacyIds, IReadOnlyList<int> RoleLegacyIds);

/// <summary>
/// Zuordnungen ohne gültige Rolle, die der Sonderrolle «Ohne Rolle (Altsystem)» zugewiesen wurden.
/// Die Sonderrolle hat keinen Zugriff (Entscheid des Auftraggebers, C-007).
/// </summary>
public sealed class NoRoleReport
{
    /// <summary>Die Sonderrolle wurde in diesem Lauf angelegt (ohne Rechte-Einträge).</summary>
    public bool Created { get; set; }

    /// <summary>In diesem Lauf der Sonderrolle zugewiesene Zuordnungen (Alt-Schlüssel aus <c>tblUserCompany</c>).</summary>
    public List<int> MembershipLegacyIds { get; } = [];

    /// <summary>
    /// Rechte-Einträge, die ein früherer Lauf der Sonderrolle als Vollzugriff ergänzt hatte und
    /// die dieser Lauf entfernt hat. Ein zweiter Lauf entfernt nichts mehr.
    /// </summary>
    public int AccessEntriesRemoved { get; set; }

    /// <summary>
    /// Rechte-Einträge der Sonderrolle, die stehen bleiben, weil die Rolle im neuen System seit
    /// der Übernahme geändert wurde; 0, wenn nichts stehen blieb.
    /// </summary>
    public int AccessEntriesKeptChangedInNewSystem { get; set; }

    /// <summary>
    /// Alt-Schlüssel (<c>tblUser.intUserID</c>) aller Benutzer, die der Sonderrolle zugeordnet
    /// sind: aus diesem und aus früheren Läufen. Sie haben keinen Zugriff, bis sie einer
    /// richtigen Rolle zugeordnet werden.
    /// </summary>
    public List<int> UserLegacyIds { get; } = [];
}

/// <summary>Ergebnis eines Übernahmelaufs der Identität.</summary>
public sealed class IdentityImportReport
{
    private const int MaxIdsOnConsole = 30;

    public string Table { get; init; } = "identity";

    public bool DryRun { get; init; }

    public Guid TenantId { get; init; }

    public int LegacyCompanyId { get; init; }

    /// <summary>Herkunft des Menükatalogs, gegen den die Rechte übernommen wurden.</summary>
    public string MenuCatalogSource { get; init; } = string.Empty;

    /// <summary>«angelegt» oder «aktualisiert».</summary>
    public string CompanyAction { get; set; } = string.Empty;

    public IdentityTotals Totals { get; } = new();

    public IdentityEntityReport Companies { get; } = new();

    public IdentityEntityReport Users { get; } = new();

    public IdentityEntityReport Roles { get; } = new();

    /// <summary>Zeilen aus <c>xst_ContextAccess</c>.</summary>
    public IdentityEntityReport AccessRows { get; } = new();

    public IdentityEntityReport Memberships { get; } = new();

    /// <summary>Nachgetragene Felder der Maske «Benutzer» (Kürzel, Mitarbeiter-Nummer, Erreichbarkeit, Adresse, Kennzeichen).</summary>
    public EnrichmentReport UserDetails { get; } = new();

    /// <summary>Nachgetragene Felder der Maske «Firmenbenutzer» (1. bis 3. Drucker).</summary>
    public EnrichmentReport MembershipPrinters { get; } = new();

    /// <summary>
    /// Bereich der Firmenzuordnungen (<c>intCompDepID</c>): nachgetragene Zeilen und, je Grund,
    /// die Alt-Schlüssel der Zuordnungen, deren Bereich leer blieb.
    /// </summary>
    public EnrichmentReport MembershipDepartments { get; } = new();

    public List<DuplicateUserNameGroup> DuplicateUserNames { get; } = [];

    /// <summary>Alt-Schlüssel der Benutzer ohne Zuordnung zu dieser Firma.</summary>
    public List<int> UsersWithoutMembership { get; } = [];

    /// <summary>Wichtig für die Prüfung durch den Kunden: je Rolle die als Vollzugriff ergänzten Masken.</summary>
    public List<RoleAccessAdded> AccessAddedAsFull { get; } = [];

    public List<UnknownContextGroup> UnknownContexts { get; } = [];

    public List<AccessOverride> AccessOverridden { get; } = [];

    public List<AccessRowsWithoutRole> AccessRowsWithoutRole { get; } = [];

    public List<ConflictingMembership> ConflictingMemberships { get; } = [];

    public NoRoleReport NoRole { get; } = new();

    public int Failed => Users.Failed + Roles.Failed + AccessRows.Failed + Memberships.Failed;

    public List<string> Issues { get; } = [];

    public string Summary()
    {
        var text = new StringBuilder();
        text.AppendLine(
            $"Identität: Firma {LegacyCompanyId} des Altsystems -> Mandant {TenantId}" +
            (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty));
        text.AppendLine($"  Firma: {CompanyAction}");
        AppendEntity(text, "Benutzer (tblUser)", Users);
        AppendEntity(text, "Rollen (tblRole)", Roles);
        AppendEntity(text, "Rechte-Zeilen (xst_ContextAccess)", AccessRows);
        AppendEntity(text, "Firmenzuordnungen (tblUserCompany)", Memberships);
        AppendEnrichment(text, "Neue Felder der Maske «Benutzer»", UserDetails);
        AppendEnrichment(text, "Neue Felder der Maske «Firmenbenutzer» (Drucker)", MembershipPrinters);
        AppendEnrichment(text, "Neues Feld der Maske «Firmenbenutzer» (Bereich)", MembershipDepartments);
        text.AppendLine("  Gesamt:");
        text.AppendLine($"    Benutzer übernommen: {Totals.UsersImported}, davon gesperrt: {Totals.UsersImportedLocked}");
        text.AppendLine($"    Benutzer ohne Firmenzuordnung: {Totals.UsersWithoutMembership}");
        text.AppendLine(
            $"    Rollen übernommen: {Totals.RolesImported}" +
            (NoRole.Created ? $" (zusätzlich die Sonderrolle «{IdentityImporter.NoRoleName}»)" : string.Empty));
        text.AppendLine($"    Rechte-Einträge übernommen: {Totals.AccessEntriesTakenOver}");
        text.AppendLine($"    Rechte-Einträge als Vollzugriff ergänzt: {Totals.AccessEntriesAddedAsFull}");
        text.AppendLine(
            $"    Sonderrolle «{IdentityImporter.NoRoleName}» (ohne Zugriff): {NoRole.AccessEntriesRemoved} Rechte-Einträge entfernt, " +
            $"{NoRole.AccessEntriesKeptChangedInNewSystem} belassen (Rolle im neuen System geändert), " +
            $"{NoRole.UserLegacyIds.Count} Benutzer zugeordnet" +
            (NoRole.UserLegacyIds.Count > 0
                ? $" (Alt-Ids: {FormatIds(NoRole.UserLegacyIds.Select(id => id.ToString(CultureInfo.InvariantCulture)).ToList())})"
                : string.Empty));
        text.AppendLine($"    Firmenzuordnungen übernommen: {Totals.MembershipsImported}");
        text.Append("  Passwörter werden nicht übernommen: kein Benutzer kann sich anmelden, bis ein Administrator ein Passwort setzt.");
        return text.ToString();
    }

    private static void AppendEntity(StringBuilder text, string label, IdentityEntityReport entity)
    {
        text.AppendLine(
            $"  {label}: {entity.Read} gelesen, {entity.Imported} übernommen, {entity.AlreadyPresent} bereits vorhanden, " +
            $"{entity.Skipped} übersprungen, {entity.Failed} fehlgeschlagen");
        foreach (var (reason, list) in entity.SkippedByReason)
        {
            text.AppendLine($"      - übersprungen, {reason}: {list.Count} (Alt-Ids: {FormatIds(list.LegacyIds)})");
        }

        foreach (var (reason, list) in entity.AdjustedByReason)
        {
            text.AppendLine($"      ~ angepasst, {reason}: {list.Count} (Alt-Ids: {FormatIds(list.LegacyIds)})");
        }
    }

    private static void AppendEnrichment(StringBuilder text, string label, EnrichmentReport enrichment)
    {
        if (!enrichment.ExportHasColumns || enrichment.PrerequisiteMissing)
        {
            text.AppendLine($"  {label}: nicht nachgetragen. {enrichment.Note}");
            return;
        }

        text.AppendLine(
            $"  {label}, bereits übernommene Zeilen: {enrichment.Enriched} ergänzt ({enrichment.FieldsFilled} Feldwerte), " +
            $"{enrichment.AlreadyFilled} bereits gefüllt oder im Altsystem leer, " +
            $"{enrichment.SkippedChangedInNewSystem.Count} im neuen System geändert und deshalb unberührt, " +
            $"{enrichment.SkippedDeletedInNewSystem.Count} im neuen System gelöscht");
        if (enrichment.SkippedChangedInNewSystem.Count > 0)
        {
            text.AppendLine(
                $"      - im neuen System geändert (Alt-Ids: {FormatIds(enrichment.SkippedChangedInNewSystem.LegacyIds)})");
        }

        foreach (var (field, list) in enrichment.FieldsNotTakenOver)
        {
            text.AppendLine($"      - Feld nicht übernommen, {field}: {list.Count} (Alt-Ids: {FormatIds(list.LegacyIds)})");
        }
    }

    private static string FormatIds(List<string> ids) =>
        ids.Count <= MaxIdsOnConsole
            ? string.Join(", ", ids)
            : string.Join(", ", ids.Take(MaxIdsOnConsole)) + ", … (vollständig im Bericht)";
}

/// <summary>
/// Übernimmt Firma, Benutzer, Rollen, Rechte und Firmenzuordnungen aus den exportierten Tabellen
/// <c>tblCompany</c>, <c>tblUser</c>, <c>tblRole</c>, <c>xst_ContextAccess</c> und <c>tblUserCompany</c>.
/// Der Bereich einer Firmenzuordnung (<c>intCompDepID</c>) wird über den Alt-Schlüssel der bereits
/// übernommenen Bereiche aufgelöst; die Bereiche selbst übernimmt ein eigener Befehl.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Passwörter werden nicht übernommen. Niemand kann sich anmelden, bis ein Administrator ein Passwort setzt.</item>
/// <item>Gelöschte Zeilen des Altsystems (<c>dbStatus = 'D'</c>) werden nicht übernommen.</item>
/// <item>
/// Wiederholbar: bereits übernommene Zeilen (erkannt am Schlüssel des Altsystems) bleiben unverändert.
/// Einzige Ausnahme sind Felder, die nach dem ersten Lauf zu den Masken «Benutzer» und «Firmenbenutzer»
/// hinzugekommen sind: sie werden nachgetragen, solange die Zeile im neuen System seit der Übernahme
/// von niemandem geändert wurde und das Feld dort noch leer ist. Ein zweiter Lauf trägt nichts mehr nach.
/// </item>
/// <item>
/// Im Altsystem bedeutete ein fehlender Rechte-Eintrag vollen Zugriff, hier keinen. Damit die heute
/// wirksamen Rechte erhalten bleiben, werden fehlende Einträge als Vollzugriff ergänzt und im Bericht genannt.
/// </item>
/// <item>
/// Ausnahme (Entscheid des Auftraggebers, C-007): Zuordnungen ohne gültige Rolle («Rolle 0») hatten im
/// Altsystem ebenfalls vollen Zugriff. Das ist nicht gewollt: ihre Sonderrolle «Ohne Rolle (Altsystem)»
/// erhält keinen Rechte-Eintrag und damit keinen Zugriff. Hat ein früherer Lauf ihr Einträge als
/// Vollzugriff ergänzt, entfernt ein erneuter Lauf sie, solange die Rolle im neuen System seit der
/// Übernahme von niemandem geändert wurde. Der Bericht nennt die Alt-Schlüssel der betroffenen Benutzer.
/// </item>
/// <item>Der Bericht nennt nur Schlüssel des Altsystems, nie Namen oder E-Mail-Adressen.</item>
/// </list>
/// </remarks>
public sealed class IdentityImporter(SystemAdminDbContext context)
{
    public const string NoRoleName = "Ohne Rolle (Altsystem)";

    public const string NoRoleDescription =
        "Im Altsystem ohne gültige Rolle. Diese Rolle hat keinen Zugriff: bitte Benutzer einer richtigen Rolle zuordnen.";

    /// <summary>Beschreibung, mit der frühere Läufe die Sonderrolle angelegt haben (damals mit vollem Zugriff).</summary>
    private const string NoRoleDescriptionWithFullAccess =
        "Im Altsystem ohne gültige Rolle und damit mit vollem Zugriff. Bitte Benutzer einer richtigen Rolle zuordnen.";

    /// <summary>Schlüssel der Sonderrolle; im Altsystem beginnen die Rollen bei 1.</summary>
    private const int NoRoleLegacyId = 0;

    private const int AuditNameMaxLength = 100;

    private const string DeletedInLegacy = "im Altsystem gelöscht (dbStatus = D)";
    private const string OtherCompany = "gehört zu einer anderen Firma";

    private const string UserNameEmpty = "Anmeldename leer: als benutzer-<Alt-Id> übernommen und gesperrt";
    private const string UserNameDuplicate = "Anmeldename im Altsystem mehrfach vergeben: als <Name>-<Alt-Id> übernommen";
    private const string UserNameTaken = "Anmeldename im neuen System bereits vergeben: als <Name>-<Alt-Id> übernommen";
    private const string UserLanguageUnknown = "Sprache unbekannt: Vorgabe de-CH verwendet";

    private const string RoleIdReserved = "Rollen-Id 0 ist für die Sonderrolle «Ohne Rolle (Altsystem)» reserviert";
    private const string RoleNameTaken = "Rollenname in der Firma bereits vergeben: als <Name>-<Alt-Id> übernommen";

    private const string AccessUnknownContext = "Context kommt im Menükatalog nicht vor";
    private const string AccessOverridden = "weitere Zeile derselben Rolle für dieselbe Maske: die spätere gilt";
    private const string AccessRoleMissing = "Rolle fehlt in tblRole";
    private const string AccessRoleDeleted = "Rolle im Altsystem gelöscht";
    private const string AccessRoleOtherCompany = "Rolle gehört zu einer anderen Firma";
    private const string AccessRoleNone = "keine Rolle eingetragen";
    private const string AccessRoleFailed = "Rolle konnte nicht übernommen werden";

    private const string MembershipUserMissing = "Benutzer fehlt in tblUser";
    private const string MembershipUserDeleted = "Benutzer im Altsystem gelöscht";
    private const string MembershipUserFailed = "Benutzer konnte nicht übernommen werden";
    private const string MembershipUserDeletedHere = "Benutzer im neuen System gelöscht";
    private const string MembershipUserHasOne = "Benutzer hat in dieser Firma bereits eine Zuordnung";
    private const string MembershipConflictingRoles = "mehrere Zuordnungen mit verschiedenen Rollen: keine übernommen";
    private const string MembershipOlderDuplicate = "mehrere Zuordnungen mit derselben Rolle: die zuletzt geänderte übernommen";
    private const string MembershipRoleFailed = "Rolle konnte nicht übernommen werden";
    private const string MembershipRoleDeletedHere = "Rolle im neuen System gelöscht";
    private const string MembershipNoRole = "ohne gültige Rolle: der Sonderrolle «Ohne Rolle (Altsystem)» zugeordnet";

    private const string ExportOlderThanTool = "Export ist älter als das Werkzeug, bitte neu exportieren";

    private const string DepartmentField = "intCompDepID (Bereich)";
    private const string DepartmentMissingHere = "Bereich im neuen System nicht vorhanden";
    private const string DepartmentDeletedHere = "Bereich im neuen System gelöscht";

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    // Das Altsystem führt die Sprachen mit dem Land des Herstellers; hier gelten die Schweizer Varianten.
    private static readonly Dictionary<string, string> LanguageMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["de-DE"] = "de-CH",
        ["fr-FR"] = "fr-CH",
        ["it-IT"] = "it-CH",
    };

    public async Task<IdentityImportReport> RunAsync(
        LegacyIdentityData data,
        Guid tenantId,
        int legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);

        var report = new IdentityImportReport
        {
            DryRun = dryRun,
            TenantId = tenantId,
            LegacyCompanyId = legacyCompanyId,
            MenuCatalogSource = MenuCatalog.Default.Source,
        };

        // Fehlen die neuen Spalten, läuft die Übernahme wie bisher; nur die neuen Felder bleiben leer.
        if (!data.UserDetailsExported)
        {
            report.UserDetails.ExportHasColumns = false;
            report.UserDetails.Note =
                $"{ExportOlderThanTool}: in {LegacyIdentityData.UserFile} fehlen Spalten der Maske «Benutzer» " +
                $"({string.Join(", ", LegacyUserDetails.Columns)}).";
            report.Issues.Add(
                $"{report.UserDetails.Note} Die neuen Felder wurden weder bei neuen noch bei bereits übernommenen Benutzern gefüllt.");
        }

        if (!data.PrintersExported)
        {
            report.MembershipPrinters.ExportHasColumns = false;
            report.MembershipPrinters.Note =
                $"{ExportOlderThanTool}: in {LegacyIdentityData.UserCompanyFile} fehlen Spalten der Maske «Firmenbenutzer» " +
                $"({string.Join(", ", LegacyPrinters.Columns)}).";
            report.Issues.Add(
                $"{report.MembershipPrinters.Note} Die Drucker wurden weder bei neuen noch bei bereits übernommenen Firmenzuordnungen gefüllt.");
        }

        if (!data.DepartmentsExported)
        {
            report.MembershipDepartments.ExportHasColumns = false;
            report.MembershipDepartments.Note =
                $"{ExportOlderThanTool}: in {LegacyIdentityData.UserCompanyFile} fehlt die Spalte " +
                $"{LegacyUserCompanyRow.DepartmentColumn} (Bereich der Maske «Firmenbenutzer»).";
            report.Issues.Add(
                $"{report.MembershipDepartments.Note} Der Bereich wurde weder bei neuen noch bei bereits übernommenen Firmenzuordnungen gefüllt.");
        }

        await ImportCompanyAsync(data, tenantId, legacyCompanyId, report, cancellationToken);

        // Die bereits übernommenen Zeilen werden vor den neuen ergänzt: so liest die Abfrage nur,
        // was vor diesem Lauf in der Datenbank stand.
        await EnrichExistingUsersAsync(data, report, cancellationToken);
        var users = await ImportUsersAsync(data, legacyCompanyId, report, cancellationToken);
        var roles = await ImportRolesAsync(data, tenantId, legacyCompanyId, report, cancellationToken);
        await RevokeNoRoleAccessAsync(tenantId, report, cancellationToken);
        var departments = await LoadDepartmentsAsync(data, tenantId, legacyCompanyId, report, cancellationToken);
        await EnrichExistingMembershipsAsync(data, tenantId, legacyCompanyId, departments, report, cancellationToken);
        await ImportMembershipsAsync(data, tenantId, legacyCompanyId, users, roles, departments, report, cancellationToken);

        AddFieldIssue(report, "Benutzer", report.UserDetails);
        AddFieldIssue(report, "Firmenzuordnungen", report.MembershipPrinters);
        if (report.MembershipDepartments.FieldsNotTakenOverCount > 0)
        {
            report.Issues.Add(
                $"Firmenzuordnungen: bei {report.MembershipDepartments.FieldsNotTakenOverCount} Zuordnungen blieb der Bereich leer, " +
                "weil er im neuen System fehlt oder gelöscht ist; der Rest der Zeile wurde übernommen (Alt-Ids je Grund im Bericht).");
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    // ---------------------------------------------------------------------------------------
    // Firma
    // ---------------------------------------------------------------------------------------

    private async Task ImportCompanyAsync(
        LegacyIdentityData data,
        Guid tenantId,
        int legacyCompanyId,
        IdentityImportReport report,
        CancellationToken cancellationToken)
    {
        report.Companies.Read = data.Companies.Count;

        var row = data.Companies.FirstOrDefault(company => company.Id == legacyCompanyId)
            ?? throw new InvalidDataException($"Die Firma {legacyCompanyId} fehlt in {LegacyIdentityData.CompanyFile}.");
        if (row.IsDeleted)
        {
            throw new InvalidDataException($"Die Firma {legacyCompanyId} ist im Altsystem gelöscht (dbStatus = D).");
        }

        foreach (var other in data.Companies.Where(company => company.Id != legacyCompanyId).OrderBy(company => company.Id))
        {
            report.Companies.Skip(other.IsDeleted ? DeletedInLegacy : "andere Firma (nicht mit --company gewählt)", other.Id);
        }

        // Firmen stehen über allen Mandanten; es sind wenige. Gelöschte werden mitgelesen, damit
        // weder der Schlüssel der Firma noch der des Altsystems ein zweites Mal vergeben wird.
        var companies = await context.Companies.IgnoreQueryFilters().AsTracking().ToListAsync(cancellationToken);
        var key = TenantId.From(tenantId);

        if (companies.Any(company => company.LegacyId == legacyCompanyId && company.Id != key))
        {
            throw new InvalidDataException(
                $"Die Firma {legacyCompanyId} des Altsystems ist im neuen System bereits einer anderen Firma zugeordnet als dem Mandanten {tenantId}.");
        }

        var existing = companies.FirstOrDefault(company => company.Id == key);
        try
        {
            if (existing is null)
            {
                var created = Company.Create(key, row.Name, row.IsLoginAllowed, legacyCompanyId);
                await context.Companies.AddAsync(created, cancellationToken);
                report.Companies.Imported++;
                report.CompanyAction = "angelegt";
                return;
            }

            if (existing.IsDeleted)
            {
                throw new InvalidDataException($"Die Firma mit der Id {tenantId} ist im neuen System gelöscht.");
            }

            if (existing.LegacyId is { } linked && linked != legacyCompanyId)
            {
                throw new InvalidDataException(
                    $"Der Mandant {tenantId} ist bereits der Firma {linked} des Altsystems zugeordnet, nicht der Firma {legacyCompanyId}.");
            }

            existing.Change(row.Name, row.IsLoginAllowed);
            existing.LinkLegacy(legacyCompanyId);
            report.Companies.AlreadyPresent++;
            report.CompanyAction = "aktualisiert";
        }
        catch (DomainException exception)
        {
            throw new InvalidDataException($"Die Firma {legacyCompanyId} kann nicht übernommen werden: {exception.Message}", exception);
        }
    }

    // ---------------------------------------------------------------------------------------
    // Benutzer
    // ---------------------------------------------------------------------------------------

    private async Task<UserState> ImportUsersAsync(
        LegacyIdentityData data,
        int legacyCompanyId,
        IdentityImportReport report,
        CancellationToken cancellationToken)
    {
        var section = report.Users;
        section.Read = data.Users.Count;

        // Benutzer stehen über allen Firmen. Gelöschte werden mitgelesen: ihr Alt-Schlüssel bleibt vergeben.
        var existing = await context.Users
            .IgnoreQueryFilters()
            .Select(user => new { user.Id, user.LegacyId, user.NormalizedUserName, user.IsDeleted })
            .ToListAsync(cancellationToken);

        var state = new UserState();
        foreach (var user in existing)
        {
            if (user.LegacyId is { } legacyId)
            {
                state.Known[legacyId] = new UserRef(user.Id, user.IsDeleted);
            }
        }

        // Eindeutig sein muss der Anmeldename unter den nicht gelöschten Benutzern, auch gegenüber
        // solchen ohne Alt-Schlüssel (z. B. dem Entwicklungsbenutzer).
        var takenNames = existing
            .Where(user => !user.IsDeleted)
            .Select(user => user.NormalizedUserName)
            .ToHashSet(StringComparer.Ordinal);

        var usersWithLegacyMembership = data.UserCompanies
            .Where(row => !row.IsDeleted && row.CompanyId == legacyCompanyId)
            .Select(row => row.UserId)
            .ToHashSet();

        var candidates = new List<UserCandidate>();
        foreach (var row in data.Users.OrderBy(row => row.Id))
        {
            if (row.IsDeleted)
            {
                section.Skip(DeletedInLegacy, row.Id);
                continue;
            }

            var name = (row.UserName ?? string.Empty).Trim();
            // «system:» ist den Systembenutzern der Hintergrunddienste vorbehalten (V-09).
            if (name.StartsWith("system:", StringComparison.OrdinalIgnoreCase))
            {
                name = "alt-" + name.Replace(':', '-');
            }

            candidates.Add(name.Length == 0
                ? new UserCandidate(row, $"benutzer-{row.Id}", HasEmptyName: true)
                : new UserCandidate(row, name, HasEmptyName: false));
        }

        // Gleiche Anmeldenamen: das Altsystem liess sie zu, hier sind sie eindeutig. Der Name
        // bleibt beim Benutzer, der am ehesten damit arbeitet: nicht gesperrt und der Firma
        // zugeordnet, dann zuletzt geändert, dann höchste Id.
        var winners = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var group in candidates.GroupBy(candidate => candidate.NormalizedName, StringComparer.Ordinal))
        {
            var winner = group
                .OrderByDescending(candidate => !candidate.IsLocked && usersWithLegacyMembership.Contains(candidate.Row.Id))
                .ThenByDescending(candidate => candidate.Row.Stamp.UpdatedAt ?? DateTime.MinValue)
                .ThenByDescending(candidate => candidate.Row.Id)
                .First();
            winners[group.Key] = winner.Row.Id;

            if (group.Count() > 1)
            {
                report.DuplicateUserNames.Add(new DuplicateUserNameGroup(
                    winner.Row.Id,
                    group.Where(candidate => candidate.Row.Id != winner.Row.Id).Select(candidate => candidate.Row.Id).Order().ToList()));
            }
        }

        // Zuerst die Benutzer, die ihren Namen behalten; danach die umbenannten, damit ein
        // «Name-AltId» nie einem echten Anmeldenamen den Platz nimmt.
        foreach (var candidate in candidates
                     .OrderBy(candidate => winners[candidate.NormalizedName] == candidate.Row.Id ? 0 : 1)
                     .ThenBy(candidate => candidate.Row.Id))
        {
            var row = candidate.Row;
            if (state.Known.ContainsKey(row.Id))
            {
                section.AlreadyPresent++;
                continue;
            }

            var name = candidate.Name;
            string? renameReason = null;
            if (winners[candidate.NormalizedName] != row.Id)
            {
                name = UniqueName(candidate.Name, row.Id, User.UserNameMaxLength, takenNames, User.Normalize);
                renameReason = UserNameDuplicate;
            }
            else if (takenNames.Contains(candidate.NormalizedName))
            {
                name = UniqueName(candidate.Name, row.Id, User.UserNameMaxLength, takenNames, User.Normalize);
                renameReason = UserNameTaken;
            }

            var languageUnknown = false;
            var languageCode = MapLanguage(data.LanguageCodes, row.LanguageId, ref languageUnknown);
            var workLanguageCode = MapLanguage(data.LanguageCodes, row.WorkLanguageId, ref languageUnknown);

            User user;
            try
            {
                // Kein Passwort: der Benutzer kann sich erst anmelden, wenn ein Administrator eines setzt.
                user = User.Create(
                    UserId.New(),
                    name,
                    row.FirstName,
                    row.LastName,
                    row.Email,
                    languageCode,
                    workLanguageCode,
                    row.Id);
            }
            catch (DomainException exception)
            {
                section.Failed++;
                report.Issues.Add($"Benutzer {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            if (candidate.IsLocked)
            {
                user.Lock();
            }

            // Felder der Maske «Benutzer». Ein unzulässiger Wert lässt nur dieses eine Feld leer.
            if (data.UserDetailsExported && row.Details is { } details)
            {
                Execute(PlanUserDetails(user, details), row.Id, "Benutzer", report.UserDetails, report);
            }

            ApplyStamp(user, row.Stamp);
            await context.Users.AddAsync(user, cancellationToken);

            takenNames.Add(user.NormalizedUserName);
            state.Known[row.Id] = new UserRef(user.Id, IsDeleted: false);

            section.Imported++;
            report.Totals.UsersImported++;
            if (user.IsLocked)
            {
                report.Totals.UsersImportedLocked++;
            }

            if (candidate.HasEmptyName)
            {
                section.Adjust(UserNameEmpty, row.Id);
            }

            if (renameReason is not null)
            {
                section.Adjust(renameReason, row.Id);
            }

            if (languageUnknown)
            {
                section.Adjust(UserLanguageUnknown, row.Id);
            }
        }

        return state;
    }

    // ---------------------------------------------------------------------------------------
    // Rollen und Rechte
    // ---------------------------------------------------------------------------------------

    private async Task<RoleState> ImportRolesAsync(
        LegacyIdentityData data,
        Guid tenantId,
        int legacyCompanyId,
        IdentityImportReport report,
        CancellationToken cancellationToken)
    {
        var section = report.Roles;
        var access = report.AccessRows;
        section.Read = data.Roles.Count;
        access.Read = data.ContextAccess.Count;

        var catalog = MenuCatalog.Default;

        // Alle Rollen der Firma, auch gelöschte: ihr Alt-Schlüssel bleibt vergeben.
        var existing = await context.Roles
            .IgnoreQueryFilters()
            .Where(role => role.TenantId == tenantId)
            .Select(role => new { role.Id, role.LegacyId, role.Name, role.IsDeleted })
            .ToListAsync(cancellationToken);

        var state = new RoleState();
        foreach (var role in existing)
        {
            if (role.LegacyId is { } legacyId)
            {
                state.Known[legacyId] = new RoleRef(role.Id, role.IsDeleted);
            }

            // Ein Rollenname kommt unter den nicht gelöschten Rollen einer Firma nur einmal vor.
            if (!role.IsDeleted)
            {
                state.TakenNames.Add(role.Name);
            }
        }

        // Rechte-Zeilen dieser Firma je Rolle, in der Reihenfolge der Datei.
        foreach (var row in data.ContextAccess)
        {
            if (row.IsDeleted)
            {
                access.Skip(DeletedInLegacy, row.RowId);
            }
            else if (row.CompanyId != legacyCompanyId)
            {
                access.Skip(OtherCompany, row.RowId);
            }
        }

        var accessByRole = data.ContextAccess
            .Where(row => !row.IsDeleted && row.CompanyId == legacyCompanyId)
            .ToLookup(row => row.RoleId);

        var unknownContexts = new SortedDictionary<string, (int Rows, SortedSet<int> Roles)>(StringComparer.Ordinal);

        foreach (var row in data.Roles.OrderBy(row => row.Id))
        {
            if (row.CompanyId != legacyCompanyId)
            {
                section.Skip(OtherCompany, row.Id);
                continue;
            }

            if (row.IsDeleted)
            {
                section.Skip(DeletedInLegacy, row.Id);
                continue;
            }

            if (row.Id == NoRoleLegacyId)
            {
                section.Skip(RoleIdReserved, row.Id);
                continue;
            }

            state.ValidLegacyIds.Add(row.Id);

            if (state.Known.ContainsKey(row.Id))
            {
                // Bereits übernommen: Rolle und Rechte bleiben, wie sie im neuen System stehen.
                section.AlreadyPresent++;
                access.AlreadyPresent += accessByRole[row.Id].Count();
                continue;
            }

            var name = (row.Name ?? string.Empty).Trim();
            var renamed = false;
            if (name.Length > 0 && state.TakenNames.Contains(name))
            {
                name = UniqueName(name, row.Id, Role.NameMaxLength, state.TakenNames, text => text);
                renamed = true;
            }

            Role role;
            try
            {
                role = Role.Create(RoleId.New(), name, row.Description, row.Id);
            }
            catch (DomainException exception)
            {
                // Die Rolle bleibt in ValidLegacyIds, fehlt aber in Known: ihre Zuordnungen werden
                // übersprungen und nicht etwa der Sonderrolle mit vollem Zugriff zugewiesen.
                section.Failed++;
                report.Issues.Add($"Rolle {row.Id}: {exception.Message} Nicht übernommen.");
                foreach (var entry in accessByRole[row.Id])
                {
                    access.Skip(AccessRoleFailed, entry.RowId);
                }

                continue;
            }

            role.SetTenant(tenantId);
            ApplyStamp(role, row.Stamp);

            // Rechte der Rolle. Zeigen zwei Zeilen auf dieselbe Maske, gilt die spätere.
            var sourceRows = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in accessByRole[row.Id])
            {
                var screen = entry.ContextId is { } contextId ? catalog.FindByLegacyContext(contextId) : null;
                if (screen is null)
                {
                    access.Skip(AccessUnknownContext, entry.RowId);
                    var contextKey = entry.ContextText.Length > 0 ? entry.ContextText : "(leer)";
                    var group = unknownContexts.TryGetValue(contextKey, out var found) ? found : (Rows: 0, Roles: new SortedSet<int>());
                    group.Roles.Add(row.Id);
                    unknownContexts[contextKey] = (group.Rows + 1, group.Roles);
                    continue;
                }

                if (sourceRows.TryGetValue(screen.Key, out var overridden))
                {
                    access.Skip(AccessOverridden, overridden);
                    report.AccessOverridden.Add(new AccessOverride(row.Id, screen.Key, overridden, entry.RowId));
                }

                role.SetAccess(screen.Key, new AccessRights(entry.IsEnabled, entry.IsVisible, entry.IsReadOnly, entry.CanDelete));
                sourceRows[screen.Key] = entry.RowId;
            }

            access.Imported += sourceRows.Count;
            report.Totals.AccessEntriesTakenOver += sourceRows.Count;

            // Fehlende Einträge: im Altsystem voller Zugriff, hier kein Zugriff. Damit die heute
            // wirksamen Rechte erhalten bleiben, werden sie ausdrücklich als Vollzugriff angelegt.
            // Masken, die das ERP nicht kannte (WMS, Handgeräte), bleiben ohne Eintrag (F-WM-6, F-13).
            var added = catalog.Screens
                .Where(screen => !sourceRows.ContainsKey(screen.Key) && !XsLagerDeskRightsScreens.IsUnknownToErp(screen))
                .Select(screen => screen.Key)
                .ToList();
            foreach (var screenKey in added)
            {
                role.SetAccess(screenKey, AccessRights.Full);
            }

            if (added.Count > 0)
            {
                report.AccessAddedAsFull.Add(new RoleAccessAdded(row.Id, added.Count, added));
                report.Totals.AccessEntriesAddedAsFull += added.Count;
                report.Issues.Add(
                    $"Rolle {row.Id}: {added.Count} Masken ohne Eintrag im Altsystem als Vollzugriff ergänzt (Liste im Bericht).");
            }

            await context.Roles.AddAsync(role, cancellationToken);
            state.TakenNames.Add(role.Name);
            state.Known[row.Id] = new RoleRef(role.Id, IsDeleted: false);

            section.Imported++;
            report.Totals.RolesImported++;
            if (renamed)
            {
                section.Adjust(RoleNameTaken, row.Id);
            }
        }

        // Rechte-Zeilen, deren Rolle nicht übernommen wird.
        var legacyRoles = data.Roles.ToDictionary(row => row.Id);
        foreach (var group in accessByRole.Where(group => !state.ValidLegacyIds.Contains(group.Key)).OrderBy(group => group.Key))
        {
            string reason;
            if (group.Key == NoRoleLegacyId)
            {
                reason = AccessRoleNone;
            }
            else if (!legacyRoles.TryGetValue(group.Key, out var legacyRole))
            {
                reason = AccessRoleMissing;
            }
            else if (legacyRole.IsDeleted)
            {
                reason = AccessRoleDeleted;
            }
            else
            {
                reason = AccessRoleOtherCompany;
            }

            var rows = 0;
            foreach (var entry in group)
            {
                access.Skip(reason, entry.RowId);
                rows++;
            }

            report.AccessRowsWithoutRole.Add(new AccessRowsWithoutRole(group.Key, rows, reason));
        }

        foreach (var (contextKey, group) in unknownContexts)
        {
            report.UnknownContexts.Add(new UnknownContextGroup(contextKey, group.Rows, group.Roles.ToList()));
        }

        if (unknownContexts.Count > 0)
        {
            report.Issues.Add(
                $"{unknownContexts.Values.Sum(group => group.Rows)} Rechte-Zeilen zu {unknownContexts.Count} Contexts, " +
                "die im Menükatalog nicht vorkommen, wurden nicht übernommen (Liste im Bericht).");
        }

        return state;
    }

    /// <summary>
    /// Zieht den Entscheid C-007 bei bereits übernommenen Daten nach: Hat ein früherer Lauf der
    /// Sonderrolle «Ohne Rolle (Altsystem)» Rechte-Einträge als Vollzugriff ergänzt, werden sie
    /// entfernt. Echte Rollen bleiben unberührt, auch wenn ihnen Einträge ergänzt wurden.
    /// </summary>
    /// <remarks>
    /// Entfernt wird nur, solange die Rolle im neuen System seit der Übernahme von niemandem
    /// geändert wurde: «geändert von» ist leer oder stammt von der Übernahme, und jeder Eintrag
    /// ist noch der ergänzte Vollzugriff. Sonst bleibt die Rolle, wie sie ist, und der Bericht
    /// nennt das. Wiederholbar: nach dem ersten Lauf gibt es nichts mehr zu entfernen.
    /// </remarks>
    private async Task RevokeNoRoleAccessAsync(
        Guid tenantId,
        IdentityImportReport report,
        CancellationToken cancellationToken)
    {
        // Die Rechte-Einträge lädt das Modell mit der Rolle (AutoInclude).
        var role = await context.Roles
            .IgnoreQueryFilters()
            .AsTracking()
            .FirstOrDefaultAsync(
                candidate => candidate.TenantId == tenantId && candidate.LegacyId == NoRoleLegacyId,
                cancellationToken);

        if (role is null || role.IsDeleted || role.Access.Count == 0)
        {
            return;
        }

        var untouched =
            IsUntouchedSinceImport(role.ModifiedBy, role.ModifiedAt, new LegacyStamp(null, string.Empty, null, string.Empty))
            && role.Access.All(entry => entry.Rights == AccessRights.Full);
        if (!untouched)
        {
            report.NoRole.AccessEntriesKeptChangedInNewSystem = role.Access.Count;
            report.Issues.Add(
                $"Sonderrolle «{NoRoleName}»: {role.Access.Count} Rechte-Einträge bleiben stehen, weil die Rolle im neuen System " +
                "seit der Übernahme geändert wurde. Bitte in der Maske «Zugriffsberechtigung» prüfen.");
            return;
        }

        var removed = role.RemoveAllAccess();

        // Die alte Beschreibung nannte den vollen Zugriff.
        if (string.Equals(role.Description, NoRoleDescriptionWithFullAccess, StringComparison.Ordinal))
        {
            role.Change(role.Name, NoRoleDescription);
        }

        // Ändern sich nur die Rechte-Einträge, schriebe EF Core die Zeile der Rolle nicht. Sie
        // wird als geändert vorgemerkt: so steigt ihre Versionsmarke, und «geändert von» nennt
        // die Übernahme (wie AccessAdminRepository.MarkAccessChanged).
        context.Entry(role).Property(tracked => tracked.ModifiedAt).IsModified = true;

        report.NoRole.AccessEntriesRemoved = removed.Count;
        report.Issues.Add(
            $"Sonderrolle «{NoRoleName}»: {removed.Count} früher als Vollzugriff ergänzte Rechte-Einträge entfernt; " +
            "die Rolle hat keinen Zugriff mehr.");
    }

    /// <summary>
    /// Liefert die Sonderrolle für Zuordnungen ohne gültige Rolle und legt sie bei Bedarf an:
    /// ohne Rechte-Einträge und damit ohne Zugriff. <c>null</c>, wenn sie im neuen System
    /// gelöscht wurde.
    /// </summary>
    private async Task<RoleId?> EnsureNoRoleAsync(
        Guid tenantId,
        RoleState roles,
        IdentityImportReport report,
        CancellationToken cancellationToken)
    {
        if (roles.Known.TryGetValue(NoRoleLegacyId, out var known))
        {
            return known.IsDeleted ? (RoleId?)null : known.Id;
        }

        var name = roles.TakenNames.Contains(NoRoleName)
            ? UniqueName(NoRoleName, NoRoleLegacyId, Role.NameMaxLength, roles.TakenNames, text => text)
            : NoRoleName;

        var role = Role.Create(RoleId.New(), name, NoRoleDescription, NoRoleLegacyId);
        role.SetTenant(tenantId);

        // Keine Rechte-Einträge: im Altsystem bedeutete «keine Rolle» vollen Zugriff, hier
        // bewusst keinen (Entscheid des Auftraggebers, C-007).
        await context.Roles.AddAsync(role, cancellationToken);
        roles.TakenNames.Add(role.Name);
        roles.Known[NoRoleLegacyId] = new RoleRef(role.Id, IsDeleted: false);

        report.NoRole.Created = true;
        return role.Id;
    }

    // ---------------------------------------------------------------------------------------
    // Firmenzuordnungen
    // ---------------------------------------------------------------------------------------

    private async Task ImportMembershipsAsync(
        LegacyIdentityData data,
        Guid tenantId,
        int legacyCompanyId,
        UserState users,
        RoleState roles,
        IReadOnlyDictionary<int, DepartmentRef>? departments,
        IdentityImportReport report,
        CancellationToken cancellationToken)
    {
        var section = report.Memberships;
        section.Read = data.UserCompanies.Count;

        // Alle Zuordnungen der Firma, auch gelöschte: ihr Alt-Schlüssel bleibt vergeben.
        var existing = await context.Memberships
            .IgnoreQueryFilters()
            .Where(membership => membership.TenantId == tenantId)
            .Select(membership => new { membership.UserId, membership.LegacyId, membership.IsDeleted })
            .ToListAsync(cancellationToken);

        var importedLegacyIds = new HashSet<int>();
        var usersWithMembership = new HashSet<UserId>();
        foreach (var membership in existing)
        {
            if (membership.LegacyId is { } legacyId)
            {
                importedLegacyIds.Add(legacyId);
            }

            // Ein Benutzer hat je Firma höchstens eine nicht gelöschte Zuordnung.
            if (!membership.IsDeleted)
            {
                usersWithMembership.Add(membership.UserId);
            }
        }

        var legacyUsers = data.Users.ToDictionary(row => row.Id);
        var eligible = new List<LegacyUserCompanyRow>();
        foreach (var row in data.UserCompanies.OrderBy(row => row.Id))
        {
            if (row.CompanyId != legacyCompanyId)
            {
                section.Skip(OtherCompany, row.Id);
                continue;
            }

            if (row.IsDeleted)
            {
                section.Skip(DeletedInLegacy, row.Id);
                continue;
            }

            if (importedLegacyIds.Contains(row.Id))
            {
                section.AlreadyPresent++;
                continue;
            }

            if (!users.Known.TryGetValue(row.UserId, out var user))
            {
                string reason;
                if (!legacyUsers.TryGetValue(row.UserId, out var legacyUser))
                {
                    reason = MembershipUserMissing;
                }
                else if (legacyUser.IsDeleted)
                {
                    reason = MembershipUserDeleted;
                }
                else
                {
                    reason = MembershipUserFailed;
                }

                section.Skip(reason, row.Id);
                continue;
            }

            if (user.IsDeleted)
            {
                section.Skip(MembershipUserDeletedHere, row.Id);
                continue;
            }

            eligible.Add(row);
        }

        var withoutRole = new List<int>();

        // Alt-Schlüssel der Benutzer, die in diesem Lauf der Sonderrolle zugeordnet werden.
        var newNoRoleUsers = new List<int>();
        foreach (var group in eligible.GroupBy(row => row.UserId).OrderBy(group => group.Key))
        {
            var user = users.Known[group.Key];
            var rows = group.ToList();

            if (usersWithMembership.Contains(user.Id))
            {
                foreach (var row in rows)
                {
                    section.Skip(MembershipUserHasOne, row.Id);
                }

                continue;
            }

            // Mehrere Zuordnungen eines Benutzers: mit verschiedenen Rollen konnte er sich im
            // Altsystem nicht anmelden; welche gelten soll, entscheidet der Kunde.
            var legacyRoleIds = rows.Select(row => row.RoleId).Distinct().Order().ToList();
            if (legacyRoleIds.Count > 1)
            {
                foreach (var row in rows)
                {
                    section.Skip(MembershipConflictingRoles, row.Id);
                }

                var membershipIds = rows.Select(row => row.Id).ToList();
                report.ConflictingMemberships.Add(new ConflictingMembership(group.Key, membershipIds, legacyRoleIds));
                report.Issues.Add(
                    $"Benutzer {group.Key}: {rows.Count} Firmenzuordnungen ({string.Join(", ", membershipIds)}) mit verschiedenen Rollen " +
                    $"({string.Join(", ", legacyRoleIds)}); keine übernommen.");
                continue;
            }

            var chosen = rows
                .OrderByDescending(row => row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt ?? DateTime.MinValue)
                .ThenByDescending(row => row.Id)
                .First();
            foreach (var row in rows.Where(row => row.Id != chosen.Id))
            {
                section.Skip(MembershipOlderDuplicate, row.Id);
            }

            RoleId roleId;
            var hasNoRole = false;
            if (roles.ValidLegacyIds.Contains(chosen.RoleId))
            {
                if (!roles.Known.TryGetValue(chosen.RoleId, out var role))
                {
                    section.Skip(MembershipRoleFailed, chosen.Id);
                    continue;
                }

                if (role.IsDeleted)
                {
                    section.Skip(MembershipRoleDeletedHere, chosen.Id);
                    continue;
                }

                roleId = role.Id;
            }
            else
            {
                // Keine oder keine gültige Rolle: im Altsystem gab es dann keine Rechte-Einträge
                // und damit überall vollen Zugriff. Hier erhält die Sonderrolle keinen Zugriff.
                if (await EnsureNoRoleAsync(tenantId, roles, report, cancellationToken) is not { } noRoleId)
                {
                    section.Skip(MembershipRoleDeletedHere, chosen.Id);
                    continue;
                }

                roleId = noRoleId;
                hasNoRole = true;
            }

            var created = Membership.Create(MembershipId.New(), user.Id, roleId, chosen.IsAdministrator, chosen.Id);
            created.SetTenant(tenantId);

            // Drucker der Maske «Firmenbenutzer». Ein unzulässiger Wert lässt nur diesen einen Drucker leer.
            if (data.PrintersExported && chosen.Printers is { } printers)
            {
                Execute(PlanPrinters(created, printers), chosen.Id, "Firmenzuordnung", report.MembershipPrinters, report);
            }

            // Bereich der Maske «Firmenbenutzer». Fehlt er im neuen System oder ist er dort gelöscht,
            // bleibt er leer; die Zuordnung wird trotzdem übernommen.
            if (departments is not null)
            {
                Execute(
                    PlanDepartment(created, chosen.DepartmentId, departments),
                    chosen.Id,
                    "Firmenzuordnung",
                    report.MembershipDepartments,
                    report);
            }

            ApplyStamp(created, chosen.Stamp);
            await context.Memberships.AddAsync(created, cancellationToken);

            usersWithMembership.Add(user.Id);
            section.Imported++;
            report.Totals.MembershipsImported++;

            if (hasNoRole)
            {
                withoutRole.Add(chosen.Id);
                newNoRoleUsers.Add(group.Key);
                report.NoRole.MembershipLegacyIds.Add(chosen.Id);
                section.Adjust(MembershipNoRole, chosen.Id);
            }
        }

        if (withoutRole.Count > 0)
        {
            report.Issues.Add(
                $"{withoutRole.Count} Firmenzuordnungen ohne gültige Rolle ({string.Join(", ", withoutRole)}) wurden der Sonderrolle " +
                $"«{NoRoleName}» zugeordnet. Sie hat keinen Zugriff: bitte diese Benutzer einer richtigen Rolle zuordnen.");
        }

        // Alle Benutzer der Sonderrolle, auch aus früheren Läufen: sie haben keinen Zugriff.
        if (roles.Known.TryGetValue(NoRoleLegacyId, out var noRole) && !noRole.IsDeleted)
        {
            var noRoleId = noRole.Id;
            var assigned = await context.Memberships
                .IgnoreQueryFilters()
                .Where(membership => membership.TenantId == tenantId && !membership.IsDeleted && membership.RoleId == noRoleId)
                .Select(membership => membership.UserId)
                .ToListAsync(cancellationToken);

            var legacyIdByUser = new Dictionary<UserId, int>();
            foreach (var (legacyId, known) in users.Known)
            {
                legacyIdByUser.TryAdd(known.Id, legacyId);
            }

            var affected = new SortedSet<int>(newNoRoleUsers);
            foreach (var userId in assigned)
            {
                if (legacyIdByUser.TryGetValue(userId, out var legacyId))
                {
                    affected.Add(legacyId);
                }
            }

            report.NoRole.UserLegacyIds.AddRange(affected);
            if (affected.Count > 0)
            {
                report.Issues.Add(
                    $"{affected.Count} Benutzer sind der Sonderrolle «{NoRoleName}» zugeordnet und haben keinen Zugriff " +
                    $"(Alt-Ids der Benutzer: {string.Join(", ", affected)}).");
            }
        }

        // Übernommene Benutzer (auch aus einem früheren Lauf), die in dieser Firma keine Zuordnung haben.
        foreach (var row in data.Users.Where(row => !row.IsDeleted).OrderBy(row => row.Id))
        {
            if (users.Known.TryGetValue(row.Id, out var user) && !user.IsDeleted && !usersWithMembership.Contains(user.Id))
            {
                report.UsersWithoutMembership.Add(row.Id);
            }
        }

        report.Totals.UsersWithoutMembership = report.UsersWithoutMembership.Count;
    }

    // ---------------------------------------------------------------------------------------
    // Neue Felder bei bereits übernommenen Zeilen nachtragen
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Trägt die Felder der Maske «Benutzer» bei Benutzern nach, die ein früherer Lauf übernommen hat.
    /// </summary>
    private async Task EnrichExistingUsersAsync(
        LegacyIdentityData data,
        IdentityImportReport report,
        CancellationToken cancellationToken)
    {
        if (!data.UserDetailsExported)
        {
            return;
        }

        // Benutzer stehen über allen Firmen. Gelöschte werden mitgelesen und im Bericht genannt.
        var existing = await context.Users
            .IgnoreQueryFilters()
            .AsTracking()
            .Where(user => user.LegacyId != null)
            .ToListAsync(cancellationToken);

        var legacyRows = data.Users.Where(row => !row.IsDeleted).ToDictionary(row => row.Id);
        var enrichment = report.UserDetails;

        foreach (var user in existing.OrderBy(user => user.LegacyId))
        {
            if (user.LegacyId is not { } legacyId
                || !legacyRows.TryGetValue(legacyId, out var row)
                || row.Details is not { } details)
            {
                continue;
            }

            if (user.IsDeleted)
            {
                enrichment.SkippedDeletedInNewSystem.LegacyIds.Add(legacyId.ToString(CultureInfo.InvariantCulture));
                continue;
            }

            EnrichExisting(
                PlanUserDetails(user, details),
                legacyId,
                "Benutzer",
                IsUntouchedSinceImport(user.ModifiedBy, user.ModifiedAt, row.Stamp),
                enrichment,
                report);
        }
    }

    /// <summary>
    /// Liest die Bereiche des Mandanten je Alt-Schlüssel, auch die gelöschten. Liefert <c>null</c>,
    /// wenn der Bereich der Zuordnungen in diesem Lauf nicht gefüllt werden kann: der Export
    /// enthält die Spalte nicht, oder die Bereiche sind noch nicht übernommen.
    /// </summary>
    private async Task<IReadOnlyDictionary<int, DepartmentRef>?> LoadDepartmentsAsync(
        LegacyIdentityData data,
        Guid tenantId,
        int legacyCompanyId,
        IdentityImportReport report,
        CancellationToken cancellationToken)
    {
        if (!data.DepartmentsExported)
        {
            return null;
        }

        // Nur drei Spalten: Sparten und Standorte werden bei einer Projektion nicht mitgeladen.
        var rows = await context.Set<Department>()
            .IgnoreQueryFilters()
            .Where(department => department.TenantId == tenantId && department.LegacyId != null)
            .Select(department => new { department.Id, department.LegacyId, department.IsDeleted })
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            // Ohne übernommene Bereiche lässt sich kein Alt-Schlüssel auflösen. Gemeldet wird das
            // nur, wenn es etwas aufzulösen gäbe.
            var needed = data.UserCompanies.Count(legacy =>
                !legacy.IsDeleted && legacy.CompanyId == legacyCompanyId && legacy.DepartmentId is not null);
            report.MembershipDepartments.PrerequisiteMissing = true;
            report.MembershipDepartments.Note =
                "Im Mandanten gibt es noch keine übernommenen Bereiche. Bitte zuerst die Bereiche übernehmen " +
                "und danach diesen Befehl wiederholen: der Bereich wird dann bei den bereits übernommenen Firmenzuordnungen nachgetragen.";
            if (needed > 0)
            {
                report.Issues.Add(
                    $"{report.MembershipDepartments.Note} Betroffen sind {needed} Firmenzuordnungen des Altsystems mit Bereich; " +
                    "alles andere wurde übernommen.");
            }

            return null;
        }

        // (tenant_id, legacy_id) ist bei Bereichen eindeutig; ein nicht gelöschter geht einem gelöschten vor.
        var result = new Dictionary<int, DepartmentRef>();
        foreach (var row in rows.OrderBy(entry => entry.IsDeleted))
        {
            result.TryAdd(row.LegacyId!.Value, new DepartmentRef(row.Id, row.IsDeleted));
        }

        return result;
    }

    /// <summary>
    /// Trägt die Drucker und den Bereich der Maske «Firmenbenutzer» bei Zuordnungen nach, die ein
    /// früherer Lauf übernommen hat. Beides je für sich: nur solange die Zeile im neuen System
    /// seit der Übernahme von niemandem geändert wurde und das Feld dort noch leer ist.
    /// </summary>
    private async Task EnrichExistingMembershipsAsync(
        LegacyIdentityData data,
        Guid tenantId,
        int legacyCompanyId,
        IReadOnlyDictionary<int, DepartmentRef>? departments,
        IdentityImportReport report,
        CancellationToken cancellationToken)
    {
        if (!data.PrintersExported && departments is null)
        {
            return;
        }

        var existing = await context.Memberships
            .IgnoreQueryFilters()
            .AsTracking()
            .Where(membership => membership.TenantId == tenantId && membership.LegacyId != null)
            .ToListAsync(cancellationToken);

        var legacyRows = data.UserCompanies
            .Where(row => !row.IsDeleted && row.CompanyId == legacyCompanyId)
            .ToDictionary(row => row.Id);
        foreach (var membership in existing.OrderBy(membership => membership.LegacyId))
        {
            if (membership.LegacyId is not { } legacyId || !legacyRows.TryGetValue(legacyId, out var row))
            {
                continue;
            }

            var printers = data.PrintersExported ? row.Printers : null;
            var id = legacyId.ToString(CultureInfo.InvariantCulture);

            if (membership.IsDeleted)
            {
                if (printers is not null)
                {
                    report.MembershipPrinters.SkippedDeletedInNewSystem.LegacyIds.Add(id);
                }

                if (departments is not null)
                {
                    report.MembershipDepartments.SkippedDeletedInNewSystem.LegacyIds.Add(id);
                }

                continue;
            }

            // Vor der ersten Ergänzung bestimmt: beide Felder beurteilen denselben gespeicherten Stand.
            var untouched = IsUntouchedSinceImport(membership.ModifiedBy, membership.ModifiedAt, row.Stamp);

            if (printers is not null)
            {
                EnrichExisting(
                    PlanPrinters(membership, printers),
                    legacyId,
                    "Firmenzuordnung",
                    untouched,
                    report.MembershipPrinters,
                    report);
            }

            if (departments is not null)
            {
                EnrichExisting(
                    PlanDepartment(membership, row.DepartmentId, departments),
                    legacyId,
                    "Firmenzuordnung",
                    untouched,
                    report.MembershipDepartments,
                    report);
            }
        }
    }

    /// <summary>
    /// Die Zeile wurde im neuen System seit der Übernahme von niemandem geändert: «geändert von»
    /// ist leer oder stammt von der Übernahme selbst.
    /// </summary>
    /// <remarks>
    /// Die Übernahme hinterlässt drei Arten von Einträgen: keinen (im Altsystem nie geändert),
    /// «altsystem:&lt;Id&gt;» (Änderung im Altsystem) und, sobald dieser Lauf eine Zeile ergänzt hat,
    /// den Namen des Übernahme-Benutzers, den der Speicher-Interceptor bei jeder Änderung setzt.
    /// Ohne den dritten Fall hielte ein späterer Lauf die eigene Ergänzung für die Änderung
    /// einer Person. Jeder andere Name (auch «system», z. B. nach einer Anmeldung) gilt als
    /// Änderung im neuen System.
    /// </remarks>
    private static bool IsUntouchedSinceImport(string? modifiedBy, DateTimeOffset? modifiedAt, LegacyStamp stamp)
    {
        if (string.IsNullOrWhiteSpace(modifiedBy)
            || modifiedBy.StartsWith(LegacyJson.LegacyUserPrefix, StringComparison.Ordinal)
            || string.Equals(modifiedBy, ImportUser.Name, StringComparison.Ordinal))
        {
            return true;
        }

        // Ein Export mit Namen statt Ids (strUpdatedByName): unverändert ist die Zeile, wenn sie
        // noch genau die Änderungs-Angaben des Altsystems trägt.
        return stamp.UpdatedAt is not null
            && string.Equals(modifiedBy, Limit(stamp.UpdatedBy), StringComparison.Ordinal)
            && modifiedAt == ToOffset(stamp.UpdatedAt);
    }

    /// <summary>Ergänzt eine bereits übernommene Zeile und zählt, was mit ihr geschehen ist.</summary>
    private static void EnrichExisting(
        DetailPlan plan,
        int legacyId,
        string what,
        bool untouchedSinceImport,
        EnrichmentReport enrichment,
        IdentityImportReport report)
    {
        if (plan.Fills == 0 && plan.Violations.Count == 0)
        {
            enrichment.AlreadyFilled++;
            return;
        }

        // Das Altsystem hätte Werte, aber jemand hat die Zeile im neuen System geändert: sie bleibt unberührt.
        if (!untouchedSinceImport)
        {
            enrichment.SkippedChangedInNewSystem.LegacyIds.Add(legacyId.ToString(CultureInfo.InvariantCulture));
            return;
        }

        if (Execute(plan, legacyId, what, enrichment, report))
        {
            enrichment.Enriched++;
            enrichment.FieldsFilled += plan.Fills;
        }
        else if (plan.Fills == 0)
        {
            enrichment.AlreadyFilled++;
        }
    }

    /// <summary>
    /// Meldet die nicht übernommenen Feldwerte und setzt die übrigen. Liefert <c>true</c>, wenn
    /// mindestens ein Feld gesetzt wurde.
    /// </summary>
    private static bool Execute(
        DetailPlan plan,
        int legacyId,
        string what,
        EnrichmentReport enrichment,
        IdentityImportReport report)
    {
        foreach (var violation in plan.Violations)
        {
            enrichment.NotTakenOver(violation, legacyId);
        }

        if (plan.Fills == 0)
        {
            return false;
        }

        try
        {
            plan.Apply();
            return true;
        }
        catch (DomainException exception)
        {
            // Sollte nicht vorkommen: jeder Wert ist vorher einzeln geprüft. Die Zeile selbst bleibt übernommen.
            report.Issues.Add($"{what} {legacyId}: neue Felder nicht vollständig übernommen. {exception.Message}");
            return false;
        }
    }

    /// <summary>
    /// Bestimmt, welche Felder der Maske «Benutzer» zu setzen sind: nur solche, die im neuen
    /// System noch leer (Kennzeichen: nicht gesetzt) sind und im Altsystem einen zulässigen Wert haben.
    /// </summary>
    private static DetailPlan PlanUserDetails(User user, LegacyUserDetails legacy)
    {
        var plan = new DetailPlan();

        var abacusNumber = plan.Number(user.AbacusNumber, legacy.AbacusId, "intAbacusID (Mitarbeiter-Nummer)");
        var initials = plan.Text(user.Initials, legacy.Initials, User.InitialsMaxLength, "strState (Initiale)");
        var jobFunction = plan.Text(user.JobFunction, legacy.Function, User.JobFunctionMaxLength, "strFunction (Funktion)");
        var managementLevel = plan.Text(
            user.ManagementLevel, legacy.Occupation, User.ManagementLevelMaxLength, "strOccupation (Kaderstufe)");

        var phone = plan.Text(user.Phone, legacy.Phone, User.PhoneMaxLength, "strPhone (Telefon)");
        var fax = plan.Text(user.Fax, legacy.Fax, User.PhoneMaxLength, "strFax (Telefax)");
        var website = plan.Text(user.Website, legacy.Url, User.WebsiteMaxLength, "strURL (URL)");
        var street = plan.Text(user.Street, legacy.Address1, User.StreetMaxLength, "strAddress1 (Strasse)");
        var postalCode = plan.Text(user.PostalCode, legacy.Zip, User.PostalCodeMaxLength, "strZip (Plz.)");
        var city = plan.Text(user.City, legacy.City, User.CityMaxLength, "strCity (Ort)");

        var flags = new UserFlags(
            plan.Flag(user.IsFieldStaff, legacy.IsUserAway),
            plan.Flag(user.CanTransferOrders, legacy.IsUserOnline),
            plan.Flag(user.IsMiddleman, legacy.IsMiddleman),
            plan.Flag(user.CanLockCustomers, legacy.IsCanLockCustomer),
            plan.Flag(user.CanEditInvoiceValueDate, legacy.EditToolbar));

        plan.Apply = () =>
        {
            user.ChangeEmployment(abacusNumber, initials, jobFunction, managementLevel);
            user.ChangeContact(phone, fax, website, street, postalCode, city);
            user.ChangeFlags(flags);
        };

        return plan;
    }

    /// <summary>Bestimmt, welche der drei Drucker einer Zuordnung zu setzen sind.</summary>
    private static DetailPlan PlanPrinters(Membership membership, LegacyPrinters legacy)
    {
        var plan = new DetailPlan();

        var printer1 = plan.Text(membership.Printer1, legacy.Printer1, Membership.PrinterMaxLength, "strPrinter1 (1. Drucker)");
        var printer2 = plan.Text(membership.Printer2, legacy.Printer2, Membership.PrinterMaxLength, "strPrinter2 (2. Drucker)");
        var printer3 = plan.Text(membership.Printer3, legacy.Printer3, Membership.PrinterMaxLength, "strPrinter3 (3. Drucker)");

        plan.Apply = () => membership.ChangePrinters(printer1, printer2, printer3);
        return plan;
    }

    /// <summary>
    /// Bestimmt, ob der Bereich einer Zuordnung zu setzen ist: nur wenn sie im neuen System noch
    /// keinen hat, das Altsystem einen nennt und es diesen Bereich im Mandanten gibt. Ein
    /// fehlender oder gelöschter Bereich wird vermerkt (mit seinem Alt-Schlüssel, nie mit Namen)
    /// und die Zuordnung bleibt ohne Bereich.
    /// </summary>
    private static DetailPlan PlanDepartment(
        Membership membership,
        int? legacyDepartmentId,
        IReadOnlyDictionary<int, DepartmentRef> departments)
    {
        var plan = new DetailPlan();
        if (membership.DepartmentId is not null || legacyDepartmentId is not { } legacyId)
        {
            return plan;
        }

        var field = $"{DepartmentField}, Alt-Bereich {legacyId.ToString(CultureInfo.InvariantCulture)}";
        if (!departments.TryGetValue(legacyId, out var department))
        {
            plan.Violations.Add($"{field}: {DepartmentMissingHere}");
            return plan;
        }

        if (department.IsDeleted)
        {
            plan.Violations.Add($"{field}: {DepartmentDeletedHere}");
            return plan;
        }

        plan.CountFill();
        plan.Apply = () => membership.ChangeDepartment(department.Id);
        return plan;
    }

    /// <summary>Ein Hinweis auf der Konsole, wenn einzelne Feldwerte nicht übernommen wurden.</summary>
    private static void AddFieldIssue(IdentityImportReport report, string what, EnrichmentReport enrichment)
    {
        if (enrichment.FieldsNotTakenOverCount > 0)
        {
            report.Issues.Add(
                $"{what}: {enrichment.FieldsNotTakenOverCount} einzelne Feldwerte verstossen gegen eine Regel des neuen Systems " +
                "(z. B. zu lang) und blieben leer; der Rest der Zeile wurde übernommen (Alt-Ids je Feld im Bericht).");
        }
    }

    // ---------------------------------------------------------------------------------------
    // Hilfen
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Bildet «Name-AltId». Der Name wird so gekürzt, dass das Ergebnis in die Höchstlänge passt.
    /// Ist auch dieser Name vergeben, folgt eine laufende Nummer.
    /// </summary>
    private static string UniqueName(
        string baseName,
        int legacyId,
        int maxLength,
        HashSet<string> taken,
        Func<string, string> normalize)
    {
        var id = legacyId.ToString(CultureInfo.InvariantCulture);
        for (var attempt = 1; ; attempt++)
        {
            var suffix = attempt == 1 ? $"-{id}" : $"-{id}-{attempt.ToString(CultureInfo.InvariantCulture)}";
            var keep = Math.Max(0, maxLength - suffix.Length);
            var head = baseName.Length <= keep ? baseName : baseName[..keep].TrimEnd();
            var candidate = head + suffix;
            if (!taken.Contains(normalize(candidate)))
            {
                return candidate;
            }
        }
    }

    /// <summary>Sprachcode zur Sprach-Id des Altsystems; <c>null</c> ergibt die Vorgabe der Domäne.</summary>
    private static string? MapLanguage(IReadOnlyDictionary<int, string> codes, int languageId, ref bool unknown)
    {
        if (languageId == 0)
        {
            return null;
        }

        if (!codes.TryGetValue(languageId, out var code))
        {
            unknown = true;
            return null;
        }

        return LanguageMap.TryGetValue(code, out var mapped) ? mapped : code;
    }

    private static void ApplyStamp(IAuditStamp entity, LegacyStamp stamp)
    {
        entity.SetCreated(ToOffset(stamp.CreatedAt), Limit(stamp.CreatedBy));
        if (stamp.UpdatedAt is not null)
        {
            entity.SetModified(ToOffset(stamp.UpdatedAt), Limit(stamp.UpdatedBy));
        }
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= AuditNameMaxLength ? value : value[..AuditNameMaxLength];

    private sealed record UserRef(UserId Id, bool IsDeleted);

    private sealed record RoleRef(RoleId Id, bool IsDeleted);

    /// <summary>Bereich im neuen System zu einem Alt-Schlüssel.</summary>
    private sealed record DepartmentRef(DepartmentId Id, bool IsDeleted);

    private sealed record UserCandidate(LegacyUserRow Row, string Name, bool HasEmptyName)
    {
        /// <summary>Im Altsystem gesperrt oder ohne Anmeldenamen.</summary>
        public bool IsLocked => Row.IsLocked || HasEmptyName;

        public string NormalizedName => User.Normalize(Name);
    }

    /// <summary>
    /// Was bei einer Zeile an neuen Feldern zu setzen ist. Jedes Feld wird einzeln geprüft: ein
    /// unzulässiger Wert wird weder gekürzt noch übernommen, sondern mit Feldname und Grund
    /// vermerkt (nie mit dem Wert), und das Feld behält seinen bisherigen Inhalt.
    /// </summary>
    private sealed class DetailPlan
    {
        /// <summary>Anzahl Felder, die einen neuen Wert erhalten.</summary>
        public int Fills { get; private set; }

        /// <summary>Feld und Grund der Werte, die nicht übernommen werden.</summary>
        public List<string> Violations { get; } = [];

        /// <summary>Schreibt die geplanten Werte in die Zeile.</summary>
        public Action Apply { get; set; } = static () => { };

        /// <summary>Zählt ein Feld, dessen Wert ausserhalb dieser Klasse geprüft wurde (Verweis statt Text).</summary>
        public void CountFill() => Fills++;

        /// <summary>Text: nur wenn das Feld im neuen System leer ist und der Wert in die Höchstlänge passt.</summary>
        public string Text(string current, string? legacy, int maxLength, string field)
        {
            var text = (legacy ?? string.Empty).Trim();
            if (text.Length == 0 || current.Length > 0)
            {
                return current;
            }

            if (text.Length > maxLength)
            {
                Violations.Add($"{field}: länger als {maxLength.ToString(CultureInfo.InvariantCulture)} Zeichen");
                return current;
            }

            Fills++;
            return text;
        }

        /// <summary>Kennzeichen: nur von «nicht gesetzt» auf «gesetzt».</summary>
        public bool Flag(bool current, bool legacy)
        {
            if (current || !legacy)
            {
                return current;
            }

            Fills++;
            return true;
        }

        /// <summary>Nummer: nur wenn im neuen System keine steht; 0 bedeutet im Altsystem «keine».</summary>
        public int? Number(int? current, int? legacy, string field)
        {
            if (current is not null || legacy is null or 0)
            {
                return current;
            }

            if (legacy < 0)
            {
                Violations.Add($"{field}: negativ");
                return current;
            }

            Fills++;
            return legacy;
        }
    }

    private sealed class UserState
    {
        /// <summary>Benutzer im neuen System je Alt-Schlüssel: bereits vorhandene und in diesem Lauf angelegte.</summary>
        public Dictionary<int, UserRef> Known { get; } = new();
    }

    private sealed class RoleState
    {
        /// <summary>Rollen im neuen System je Alt-Schlüssel: bereits vorhandene und in diesem Lauf angelegte.</summary>
        public Dictionary<int, RoleRef> Known { get; } = new();

        /// <summary>Nicht gelöschte Rollen der Firma im Altsystem.</summary>
        public HashSet<int> ValidLegacyIds { get; } = new();

        /// <summary>Namen der nicht gelöschten Rollen der Firma im neuen System.</summary>
        public HashSet<string> TakenNames { get; } = new(StringComparer.Ordinal);
    }
}
