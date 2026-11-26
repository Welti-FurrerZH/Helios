using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblTypeMaster</c>, wie <c>exports/types.tblTypeMaster.sql</c> sie liefert.</summary>
public sealed record LegacyTypeRow(
    int Id,
    int ParentId,
    int? TextKey,
    int? Number,
    string? Abbreviation,
    int? CompanyId,
    bool IsDeleted,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy);

/// <summary>Eine Zeile aus <c>tblTypeMasterTextDetail</c>, wie <c>exports/types.tblTypeMasterTextDetail.sql</c> sie liefert.</summary>
/// <param name="IsCompanyLanguage">Die Sprache der Zeile ist die Sprache der Firma (<c>tblCompany.intLanguageID</c>).</param>
public sealed record LegacyTypeText(
    int Id,
    int TextKey,
    int LanguageId,
    string? LanguageCode,
    string? Text,
    bool IsDeleted,
    bool IsCompanyLanguage);

/// <summary>Ergebnis eines Übernahmelaufs der Typen. Enthält nur Schlüssel des Altsystems, keine Inhalte.</summary>
public sealed class TypeMasterImportReport
{
    public string Table { get; init; } = "tblTypeMaster";

    public bool DryRun { get; init; }

    public int SourceRows { get; set; }

    public int SourceTexts { get; set; }

    public int GroupsImported { get; set; }

    public int GroupsAlreadyPresent { get; set; }

    public int GroupsFailed { get; set; }

    public int ValuesImported { get; set; }

    public int ValuesAlreadyPresent { get; set; }

    public int ValuesFailed { get; set; }

    /// <summary>Davon als gelöscht übernommen (Altsystem: <c>dbStatus = 'D'</c>), Typen und Werte zusammen.</summary>
    public int ImportedAsDeleted { get; set; }

    /// <summary>Übernommene Texte weiterer Sprachen je Sprachcode (nur Werte).</summary>
    public SortedDictionary<string, int> TranslationsByLanguage { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Texte weiterer Sprachen, die dem deutschen Text gleichen und deshalb nicht übernommen wurden.</summary>
    public int TranslationsSameAsGerman { get; set; }

    /// <summary>Alt-Ids der Typen, deren Texte weiterer Sprachen nicht übernommen wurden (Typen erscheinen auf keinem Dokument).</summary>
    public List<int> GroupTranslationsDropped { get; } = [];

    /// <summary>Alt-Ids der Zeilen, deren Beschreibung Leerraum am Rand trug; er wurde entfernt.</summary>
    public List<int> TextsTrimmed { get; } = [];

    /// <summary>Alt-Ids der Zeilen ohne Text in der Sprache der Firma; verwendet wurde der Text einer anderen Sprache.</summary>
    public List<int> NameFromOtherLanguage { get; } = [];

    public List<string> Issues { get; } = [];

    public int Failed => GroupsFailed + ValuesFailed;

    public string Summary() =>
        $"{Table}: {SourceRows} Quellzeilen, {SourceTexts} Texte. " +
        $"Typen: {GroupsImported} übernommen, {GroupsAlreadyPresent} bereits vorhanden, {GroupsFailed} fehlgeschlagen. " +
        $"Werte: {ValuesImported} übernommen, {ValuesAlreadyPresent} bereits vorhanden, {ValuesFailed} fehlgeschlagen. " +
        $"Als gelöscht übernommen: {ImportedAsDeleted}. " +
        $"Texte weiterer Sprachen: {TranslationsByLanguage.Values.Sum()} übernommen" +
        $"{(TranslationsByLanguage.Count > 0 ? " (" + string.Join(", ", TranslationsByLanguage.Select(entry => $"{entry.Key}: {entry.Value}")) + ")" : string.Empty)}, " +
        $"{TranslationsSameAsGerman} gleich wie Deutsch und weggelassen, bei {GroupTranslationsDropped.Count} Typen nicht übernommen" +
        $"{(DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty)}";
}

/// <summary>
/// Übernimmt Typen und ihre Werte aus <c>tblTypeMaster</c> mit den Texten aus
/// <c>tblTypeMasterTextDetail</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Zeilen mit <c>intParentID = -1</c> werden Typen, die übrigen Werte ihres Typs.</item>
/// <item>Der feste Schlüssel eines Typs ist seine Id im Altsystem; die Nummer eines Werts ist
/// <c>intValue</c>. Beides wird unverändert übernommen, nichts wird neu nummeriert.</item>
/// <item>Die Beschreibung ist der Text in der Sprache der Firma. Texte weiterer Sprachen werden
/// bei Werten übernommen (sie erscheinen auf Dokumenten), bei Typen nicht.</item>
/// <item>Gelöschte Zeilen des Altsystems (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen,
/// damit ihre Nummern belegt bleiben.</item>
/// <item>Wiederholbar: Typen und Werte, deren Alt-Id schon vorhanden ist, werden übersprungen;
/// ein neuer Wert eines bereits übernommenen Typs wird ergänzt.</item>
/// </list>
/// <c>tblTypeMasterTextKey</c> wird nicht gebraucht: <c>tblTypeMaster.intText1_tx_key</c> verweist
/// unmittelbar auf <c>tblTypeMasterTextDetail.intTxtID</c>.
/// </remarks>
public static class TypeMasterImport
{
    /// <summary>Name des Befehls auf der Kommandozeile.</summary>
    public const string Command = "types";

    public const string TypeFile = "tblTypeMaster.json";
    public const string TextFile = "tblTypeMasterTextDetail.json";

    private const int UserNameMaxLength = 100;
    private const string LegacyUserPrefix = "altsystem";

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>
    /// Liest die exportierten Dateien aus <paramref name="exportDirectory"/> und übernimmt sie in
    /// die Firma <paramref name="tenantId"/>.
    /// </summary>
    /// <returns>0: alles übernommen; 2: einzelne Zeilen fehlgeschlagen; 1: Abbruch, nichts gespeichert.</returns>
    public static async Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);

        IReadOnlyList<LegacyTypeRow> rows;
        IReadOnlyList<LegacyTypeText> texts;
        try
        {
            rows = ReadRows(Path.Combine(exportDirectory, TypeFile), ParseRow);
            texts = ReadRows(Path.Combine(exportDirectory, TextFile), ParseText);
            EnsureSingleCompany(rows);
        }
        catch (Exception exception) when (exception is IOException or JsonException or FormatException or InvalidDataException)
        {
            // Abbruch, bevor etwas gespeichert wurde: Datei fehlt, ist unlesbar oder enthält mehrere Firmen.
            Console.Error.WriteLine("Abbruch: " + exception.Message);
            return 1;
        }

        var context = services.GetRequiredService<SystemAdminDbContext>();
        var report = await ImportAsync(context, rows, texts, tenantId, dryRun, cancellationToken);

        Console.WriteLine(report.Summary());
        foreach (var issue in report.Issues)
        {
            Console.WriteLine("  ! " + issue);
        }

        if (reportPath is not null)
        {
            var jsonOptions = new JsonSerializerOptions
            {
                WriteIndented = true,

                // Umlaute lesbar statt als Escape-Folge; der Bericht wird von Menschen geprüft.
                Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            };

            var fullPath = Path.GetFullPath(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllTextAsync(fullPath, JsonSerializer.Serialize(report, jsonOptions), cancellationToken);
            Console.WriteLine($"Bericht: {fullPath}");
        }

        return report.Failed > 0 ? 2 : 0;
    }

    private static async Task<TypeMasterImportReport> ImportAsync(
        SystemAdminDbContext context,
        IReadOnlyList<LegacyTypeRow> rows,
        IReadOnlyList<LegacyTypeText> texts,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        var report = new TypeMasterImportReport { DryRun = dryRun, SourceRows = rows.Count, SourceTexts = texts.Count };

        // Alle Typen der Firma, auch gelöschte, jeweils mit allen Werten: daran erkennt die
        // Übernahme, was schon vorhanden ist und welche Schlüssel belegt sind.
        var present = await context.Set<TypeGroup>()
            .IgnoreQueryFilters()
            .Where(group => group.TenantId == tenantId)
            .ToListAsync(cancellationToken);
        var presentByLegacyId = present
            .Where(group => group.LegacyId is not null)
            .ToDictionary(group => group.LegacyId!.Value);
        var usedKeys = present.Select(group => group.Key).ToHashSet();

        // Die Beschreibung ist unter den nicht gelöschten Typen einer Firma eindeutig (Index).
        var usedNames = present.Where(group => !group.IsDeleted).Select(group => group.Name).ToHashSet(StringComparer.Ordinal);

        // Gültig sind wie im Altsystem nur nicht gelöschte Texte mit Inhalt.
        var textsByKey = texts
            .Where(text => !text.IsDeleted && !string.IsNullOrWhiteSpace(text.Text))
            .ToLookup(text => text.TextKey);

        var parents = rows.Where(row => row.ParentId < 0).OrderBy(row => row.Id).ToList();
        var parentIds = parents.Select(row => row.Id).ToHashSet();
        var children = rows.Where(row => row.ParentId >= 0).ToLookup(row => row.ParentId);

        foreach (var orphan in rows.Where(row => row.ParentId >= 0 && !parentIds.Contains(row.ParentId)).OrderBy(row => row.Id))
        {
            report.ValuesFailed++;
            report.Issues.Add($"Wert {orphan.Id}: Typ {orphan.ParentId} fehlt in den Quelldaten; nicht übernommen.");
        }

        foreach (var parent in parents)
        {
            var values = children[parent.Id].OrderBy(row => row.Id).ToList();
            var parentTexts = Resolve(parent, textsByKey, report);

            TypeGroup group;
            var isNew = !presentByLegacyId.TryGetValue(parent.Id, out var existing);
            if (existing is not null)
            {
                group = existing;
                report.GroupsAlreadyPresent++;
            }
            else
            {
                if (usedKeys.Contains(parent.Id))
                {
                    report.GroupsFailed++;
                    report.ValuesFailed += values.Count;
                    report.Issues.Add($"Typ {parent.Id} und seine {values.Count} Werte: der Schlüssel {parent.Id} ist im neuen System bereits an einen anderen Typ vergeben.");
                    continue;
                }

                try
                {
                    group = TypeGroup.Create(TypeGroupId.New(), parent.Id, parentTexts.Name, parent.Id);
                }
                catch (DomainException exception)
                {
                    report.GroupsFailed++;
                    report.ValuesFailed += values.Count;
                    report.Issues.Add($"Typ {parent.Id} und seine {values.Count} Werte: {exception.Message}");
                    continue;
                }

                if (!parent.IsDeleted && !usedNames.Add(group.Name))
                {
                    report.GroupsFailed++;
                    report.ValuesFailed += values.Count;
                    report.Issues.Add($"Typ {parent.Id} und seine {values.Count} Werte: ein anderer Typ trägt bereits dieselbe Beschreibung.");
                    continue;
                }

                group.SetTenant(tenantId);
                group.SetCreated(ToOffset(parent.CreatedAt), Limit(parent.CreatedBy));
                if (parent.UpdatedAt is not null)
                {
                    group.SetModified(ToOffset(parent.UpdatedAt), Limit(parent.UpdatedBy));
                }

                if (parentTexts.Translations.Count > 0)
                {
                    report.GroupTranslationsDropped.Add(parent.Id);
                }
            }

            var presentValues = group.Values
                .Where(value => value.LegacyId is not null)
                .Select(value => value.LegacyId!.Value)
                .ToHashSet();

            foreach (var row in values)
            {
                if (presentValues.Contains(row.Id))
                {
                    report.ValuesAlreadyPresent++;
                    continue;
                }

                if (row.Number is not { } number)
                {
                    report.ValuesFailed++;
                    report.Issues.Add($"Wert {row.Id} des Typs {parent.Id}: intValue fehlt; nicht übernommen.");
                    continue;
                }

                var valueTexts = Resolve(row, textsByKey, report);
                try
                {
                    var value = group.AddValue(TypeValueId.New(), number, valueTexts.Name, row.Abbreviation, row.Id);
                    foreach (var (language, text) in valueTexts.Translations)
                    {
                        group.SetValueTranslation(value.Id, language, text);
                        report.TranslationsByLanguage.TryGetValue(language, out var count);
                        report.TranslationsByLanguage[language] = count + 1;
                    }

                    value.SetCreated(ToOffset(row.CreatedAt), Limit(row.CreatedBy));
                    if (row.UpdatedAt is not null)
                    {
                        value.SetModified(ToOffset(row.UpdatedAt), Limit(row.UpdatedBy));
                    }

                    if (row.IsDeleted)
                    {
                        group.RemoveValue(value.Id, ToOffset(row.UpdatedAt ?? row.CreatedAt), Limit(row.UpdatedBy));
                        report.ImportedAsDeleted++;
                    }

                    report.ValuesImported++;
                }
                catch (DomainException exception)
                {
                    report.ValuesFailed++;
                    report.Issues.Add($"Wert {row.Id} des Typs {parent.Id}: {exception.Message}");
                }
            }

            if (isNew)
            {
                if (parent.IsDeleted)
                {
                    group.MarkDeleted(ToOffset(parent.UpdatedAt ?? parent.CreatedAt), Limit(parent.UpdatedBy));
                    report.ImportedAsDeleted++;
                }

                report.GroupsImported++;
                usedKeys.Add(group.Key);
                await context.Set<TypeGroup>().AddAsync(group, cancellationToken);
            }
        }

        report.TextsTrimmed.Sort();
        report.NameFromOtherLanguage.Sort();

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>
    /// Bestimmt Beschreibung und Texte weiterer Sprachen einer Zeile. Die Beschreibung ist der Text
    /// in der Sprache der Firma; fehlt er, ein deutscher Text, sonst der Text der Sprache mit der
    /// kleinsten Id. Texte weiterer Sprachen, die der Beschreibung gleichen, bringen nichts und
    /// entfallen (ohne Text gilt beim Lesen ohnehin die Beschreibung).
    /// </summary>
    private static (string? Name, IReadOnlyDictionary<string, string> Translations) Resolve(
        LegacyTypeRow row,
        ILookup<int, LegacyTypeText> textsByKey,
        TypeMasterImportReport report)
    {
        var translations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (row.TextKey is not { } textKey)
        {
            return (null, translations);
        }

        // Je Sprache gilt die jüngste Zeile.
        var perLanguage = textsByKey[textKey]
            .GroupBy(text => text.LanguageId)
            .Select(group => group.OrderBy(text => text.Id).Last())
            .OrderBy(text => text.LanguageId)
            .ToList();
        if (perLanguage.Count == 0)
        {
            return (null, translations);
        }

        var main = perLanguage.FirstOrDefault(text => text.IsCompanyLanguage);
        if (main is null)
        {
            main = perLanguage.FirstOrDefault(text => (text.LanguageCode ?? string.Empty).TrimStart().StartsWith("de", StringComparison.OrdinalIgnoreCase))
                ?? perLanguage[0];
            report.NameFromOtherLanguage.Add(row.Id);
        }

        var name = main.Text!.Trim();
        if (!string.Equals(name, main.Text, StringComparison.Ordinal))
        {
            report.TextsTrimmed.Add(row.Id);
        }

        foreach (var other in perLanguage.Where(text => text.LanguageId != main.LanguageId))
        {
            var text = other.Text!.Trim();
            if (string.Equals(text, name, StringComparison.Ordinal))
            {
                if (row.ParentId >= 0)
                {
                    report.TranslationsSameAsGerman++;
                }

                continue;
            }

            var language = string.IsNullOrWhiteSpace(other.LanguageCode)
                ? "x-" + other.LanguageId.ToString(CultureInfo.InvariantCulture)
                : other.LanguageCode.Trim();
            translations[language] = text;
        }

        return (name, translations);
    }

    /// <summary>
    /// Die Typen des Altsystems gehören zu einer Firma (<c>intCompanyID</c>). Enthält der Export
    /// mehrere Firmen, wäre unklar, welche in die Zielfirma gehört.
    /// </summary>
    private static void EnsureSingleCompany(IReadOnlyList<LegacyTypeRow> rows)
    {
        var companies = rows.Select(row => row.CompanyId).Distinct().OrderBy(id => id).ToList();
        if (companies.Count > 1)
        {
            throw new InvalidDataException(
                $"{TypeFile} enthält Zeilen mehrerer Firmen (intCompanyID: {string.Join(", ", companies.Select(id => id?.ToString(CultureInfo.InvariantCulture) ?? "leer"))}). " +
                "Die Übernahme erwartet die Typen genau einer Firma.");
        }
    }

    // ---- Dateien lesen ---------------------------------------------------

    private static IReadOnlyList<T> ReadRows<T>(string path, Func<JsonElement, T> parse)
    {
        if (!File.Exists(path))
        {
            throw new InvalidDataException($"Die Datei {path} fehlt.");
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"Die Datei {path} enthält keine Liste von Zeilen.");
        }

        return document.RootElement.EnumerateArray().Select(parse).ToList();
    }

    private static LegacyTypeRow ParseRow(JsonElement row) =>
        new(
            ReadInt(row, "intTypeID") ?? throw new FormatException("intTypeID fehlt."),
            ReadInt(row, "intParentID") ?? throw new FormatException("intParentID fehlt."),
            ReadInt(row, "intText1_tx_key"),
            ReadInt(row, "intValue"),
            ReadText(row, "strAbbr"),
            ReadInt(row, "intCompanyID"),
            IsDeletedStatus(row),
            ReadDateTime(row, "dtmCreatedDate"),
            UserName(row, "strCreatedByName", "intCreatedBy"),
            ReadDateTime(row, "dtmUpdatedDate"),
            UserName(row, "strUpdatedByName", "intUpdatedBy"));

    private static LegacyTypeText ParseText(JsonElement row) =>
        new(
            ReadInt(row, "intTxtDID") ?? throw new FormatException("intTxtDID fehlt."),
            ReadInt(row, "intTxtID") ?? throw new FormatException("intTxtID fehlt."),
            ReadInt(row, "intLanguageID") ?? throw new FormatException("intLanguageID fehlt."),
            ReadText(row, "strLangCode"),
            ReadText(row, "strText"),
            IsDeletedStatus(row),
            (ReadInt(row, "IsCompanyLanguage") ?? 0) != 0);

    private static bool IsDeletedStatus(JsonElement row) =>
        string.Equals(ReadText(row, "dbStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase);

    /// <summary>Name für die Audit-Felder: der Benutzername, sonst «altsystem:Id», sonst «altsystem».</summary>
    private static string UserName(JsonElement row, string nameColumn, string idColumn)
    {
        if (ReadText(row, nameColumn) is { } name && !string.IsNullOrWhiteSpace(name))
        {
            return name.Trim();
        }

        return ReadInt(row, idColumn) is { } id
            ? $"{LegacyUserPrefix}:{id.ToString(CultureInfo.InvariantCulture)}"
            : LegacyUserPrefix;
    }

    private static string? ReadText(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }

    /// <summary>Liest eine ganze Zahl, gleich ob sie als Zahl, als Text oder als Wahrheitswert geliefert wird.</summary>
    private static int? ReadInt(JsonElement row, string name)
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

                if (value.TryGetDecimal(out var fraction) && fraction == decimal.Truncate(fraction)
                    && fraction >= int.MinValue && fraction <= int.MaxValue)
                {
                    return (int)fraction;
                }

                throw new FormatException($"{name} ist keine ganze Zahl.");

            case JsonValueKind.String:
                var text = value.GetString()!.Trim();
                if (text.Length == 0)
                {
                    return null;
                }

                return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : throw new FormatException($"{name} ist keine ganze Zahl.");

            case JsonValueKind.True:
                return 1;

            case JsonValueKind.False:
                return 0;

            default:
                return null;
        }
    }

    private static DateTime? ReadDateTime(JsonElement row, string name) =>
        ReadText(row, name) is { Length: > 0 } text
            ? DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.None)
            : null;

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
