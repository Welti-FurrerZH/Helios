using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblItemCategory</c>, wie sie <c>exports/item-categories.tblItemCategory.sql</c> liefert.</summary>
public sealed record LegacyItemCategoryRow(
    int Id,
    string? Number,
    string? TextDe,
    string? TextDefault,
    string? TextEn,
    string? TextFr,
    string? TextIt,
    int? CompanyId,
    bool IsDeleted,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    public static IReadOnlyList<LegacyItemCategoryRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"'{path}' enthält keine Liste von Zeilen.");
        }

        try
        {
            return document.RootElement.EnumerateArray().Select(Parse).ToList();
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException($"'{path}' ist nicht lesbar: {exception.Message}", exception);
        }
    }

    private static LegacyItemCategoryRow Parse(JsonElement row) =>
        new(
            ReadInt(row, "intItemCatID") ?? throw new FormatException("intItemCatID fehlt."),
            ReadText(row, "strNo"),
            ReadText(row, "strTextDe"),
            ReadText(row, "strTextDefault"),
            ReadText(row, "strTextEn"),
            ReadText(row, "strTextFr"),
            ReadText(row, "strTextIt"),
            ReadInt(row, "intCompanyID"),
            string.Equals(ReadText(row, "dbStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase),
            ReadDateTime(row, "dtmCreatedDate"),
            ReadText(row, "strCreatedByName") ?? $"altsystem:{ReadInt(row, "intCreatedBy")}",
            ReadDateTime(row, "dtmUpdatedDate"),
            ReadText(row, "strUpdatedByName") ?? $"altsystem:{ReadInt(row, "intUpdatedBy")}");

    private static string? ReadText(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Zahlen kommen je nach Export als Zahl oder als Text an.</summary>
    private static int? ReadInt(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetInt32(),
            JsonValueKind.String when value.GetString() is { } text && !string.IsNullOrWhiteSpace(text)
                => int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    private static DateTime? ReadDateTime(JsonElement row, string name) =>
        ReadText(row, name) is { } text && !string.IsNullOrWhiteSpace(text)
            ? DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.None)
            : null;
}

/// <summary>
/// Übernimmt Artikelkategorien aus <c>tblItemCategory</c> (Befehl <c>item-categories</c>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Gelesen wird <c>&lt;Export-Ordner&gt;/tblItemCategory.json</c>, nie eine Datenbank.</item>
/// <item>Wiederholbar: bereits übernommene Zeilen (erkannt an <c>intItemCatID</c>) werden übersprungen.</item>
/// <item>
/// Bezeichnung: der deutsche Text, sonst der Text in der Standardsprache der Firma (wie
/// <c>udf_SYST_GetOneText</c> mit Arbeitssprache Deutsch). Texte in weiteren Sprachen werden
/// nicht übernommen; der Bericht nennt die betroffenen Zeilen.
/// </item>
/// <item>Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.</item>
/// <item>
/// Die Bezeichnung ist neu unter den aktiven Kategorien eindeutig. Trägt eine weitere aktive
/// Zeile dieselbe Bezeichnung, erhält sie den Schlüssel des Altsystems angehängt.
/// </item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class ItemCategoryImport
{
    public const string Command = "item-categories";

    /// <summary>Datei im Export-Ordner, die das Export-Script liefert.</summary>
    public const string SourceFileName = "tblItemCategory.json";

    private const string Table = "tblItemCategory";
    private const int UserNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>Führt die Übernahme aus und gibt den Exit-Code zurück (0 = in Ordnung, 1 = Abbruch, 2 = Zeilen fehlgeschlagen).</summary>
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

        ImportReport report;
        try
        {
            if (tenantId == Guid.Empty)
            {
                throw new InvalidDataException("Die Id der Firma im neuen System (--tenant) fehlt.");
            }

            var sourceFile = Path.Combine(exportDirectory, SourceFileName);
            if (!File.Exists(sourceFile))
            {
                throw new InvalidDataException($"Die Datei '{sourceFile}' fehlt.");
            }

            IReadOnlyList<LegacyItemCategoryRow> rows;
            try
            {
                rows = LegacyItemCategoryRow.ReadFile(sourceFile);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"'{sourceFile}' ist kein gültiges JSON: {exception.Message}", exception);
            }

            var context = services.GetRequiredService<ItemDbContext>();
            report = await ImportAsync(context, rows, tenantId, dryRun, cancellationToken);
        }
        catch (InvalidDataException exception)
        {
            // Abbruch, bevor etwas gespeichert wurde.
            Console.Error.WriteLine("Abbruch: " + exception.Message);
            return 1;
        }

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

    /// <summary>Übernimmt die Zeilen in den Kontext und speichert, ausser im Probelauf.</summary>
    public static async Task<ImportReport> ImportAsync(
        ItemDbContext context,
        IReadOnlyList<LegacyItemCategoryRow> rows,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);

        // Die Übernahme ordnet alle Zeilen einer Firma des neuen Systems zu. Enthält der Export
        // mehrere Firmen des Altsystems, lässt sich das nicht entscheiden.
        var companies = rows.Select(row => row.CompanyId).Distinct().OrderBy(id => id).ToList();
        if (companies.Count > 1)
        {
            throw new InvalidDataException(
                $"Der Export enthält Kategorien mehrerer Firmen des Altsystems (intCompanyID: {string.Join(", ", companies)}). " +
                "Bitte den Export auf eine Firma einschränken.");
        }

        var duplicateIds = rows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicateIds.Count > 0)
        {
            throw new InvalidDataException(
                $"Der Export enthält intItemCatID mehrfach: {string.Join(", ", duplicateIds)}.");
        }

        var report = new ImportReport { Table = Table, DryRun = dryRun, SourceRows = rows.Count };
        var categories = context.Set<ItemCategory>();

        var alreadyImported = (await categories
                .IgnoreQueryFilters()
                .Where(category => category.TenantId == tenantId && category.LegacyId != null)
                .Select(category => category.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Bezeichnungen der aktiven Kategorien, die es im neuen System schon gibt.
        var activeNameKeys = (await categories
                .IgnoreQueryFilters()
                .Where(category => category.TenantId == tenantId && !category.IsDeleted && category.NameKey != "")
                .Select(category => category.NameKey)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        var otherLanguages = new List<int>();

        foreach (var row in rows.OrderBy(source => source.Id))
        {
            if (alreadyImported.Contains(row.Id))
            {
                report.Skipped++;
                continue;
            }

            var name = ItemCategory.NormalizeName(FirstNonBlank(row.TextDe, row.TextDefault));
            if (name.Length == 0)
            {
                report.Issues.Add(
                    $"Kategorie {row.Id}: keine Bezeichnung auf Deutsch oder in der Standardsprache der Firma; ohne Bezeichnung übernommen.");
            }

            if (HasOtherLanguageText(row, name))
            {
                otherLanguages.Add(row.Id);
            }

            if (!row.IsDeleted && name.Length > 0 && activeNameKeys.Contains(ItemCategory.NormalizeNameKey(name)))
            {
                name = $"{name} ({row.Id})";
                report.Issues.Add(
                    $"Kategorie {row.Id}: Die Bezeichnung trägt bereits eine andere aktive Kategorie; der Schlüssel des Altsystems wurde angehängt.");
            }

            ItemCategory category;
            try
            {
                category = ItemCategory.Create(ItemCategoryId.New(), row.Number, name, row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Kategorie {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            if (!row.IsDeleted && category.NameKey.Length > 0 && !activeNameKeys.Add(category.NameKey))
            {
                // Auch mit angehängtem Schlüssel nicht eindeutig; kommt in echten Daten praktisch nicht vor.
                report.Failed++;
                report.Issues.Add($"Kategorie {row.Id}: Die Bezeichnung ist auch mit angehängtem Schlüssel nicht eindeutig. Nicht übernommen.");
                continue;
            }

            category.SetTenant(tenantId);
            category.SetCreated(ToOffset(row.CreatedAt), Limit(row.CreatedBy));
            if (row.UpdatedAt is not null)
            {
                category.SetModified(ToOffset(row.UpdatedAt), Limit(row.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                category.MarkDeleted(ToOffset(row.UpdatedAt ?? row.CreatedAt), Limit(row.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            report.Imported++;
            await categories.AddAsync(category, cancellationToken);
        }

        if (otherLanguages.Count > 0)
        {
            report.Issues.Add(
                $"{otherLanguages.Count} Kategorien tragen in Englisch, Französisch oder Italienisch einen Text, der von der übernommenen " +
                $"Bezeichnung abweicht; diese Texte wurden nicht übernommen (intItemCatID: {string.Join(", ", otherLanguages)}).");
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    private static string? FirstNonBlank(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static bool HasOtherLanguageText(LegacyItemCategoryRow row, string name)
    {
        var key = ItemCategory.NormalizeNameKey(name);
        return new[] { row.TextEn, row.TextFr, row.TextIt }
            .Select(ItemCategory.NormalizeNameKey)
            .Any(other => other.Length > 0 && other != key);
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
