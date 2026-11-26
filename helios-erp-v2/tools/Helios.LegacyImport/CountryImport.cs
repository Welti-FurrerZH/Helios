using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Address.Domain.Countries;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Ergebnis der Übernahme der Länder. Der Bericht nennt nur Schlüssel und Codes des Altsystems, keine Namen.</summary>
public sealed class CountryImportReport
{
    public string Table { get; init; } = string.Empty;

    public bool DryRun { get; init; }

    public int SourceRows { get; set; }

    public int Imported { get; set; }

    public int ImportedAsDeleted { get; set; }

    /// <summary>Bereits bei einem früheren Lauf übernommen.</summary>
    public int Skipped { get; set; }

    public int Failed { get; set; }

    /// <summary>Alte Ids der in diesem Lauf übernommenen Länder.</summary>
    public List<int> ImportedLegacyIds { get; } = [];

    /// <summary>Alte Ids ohne Alpha-2-Code (<c>strISOCode2</c>). Unverändert übernommen.</summary>
    public List<int> MissingIsoAlpha2LegacyIds { get; } = [];

    /// <summary>Alte Ids, deren Alpha-2-Code nicht aus zwei Buchstaben besteht. Unverändert übernommen.</summary>
    public List<int> InvalidIsoAlpha2LegacyIds { get; } = [];

    /// <summary>Alpha-2-Codes, die mehrere Länder tragen, mit deren alten Ids. Unverändert übernommen.</summary>
    public SortedDictionary<string, List<int>> DuplicateIsoAlpha2 { get; } = new(StringComparer.Ordinal);

    /// <summary>Alte Ids ohne Alpha-3-Code (<c>strISOCode</c>). Unverändert übernommen.</summary>
    public List<int> MissingIsoAlpha3LegacyIds { get; } = [];

    /// <summary>Alpha-3-Codes, die mehrere Länder tragen, mit deren alten Ids. Unverändert übernommen.</summary>
    public SortedDictionary<string, List<int>> DuplicateIsoAlpha3 { get; } = new(StringComparer.Ordinal);

    /// <summary>Alte Ids ohne Namen. Unverändert übernommen.</summary>
    public List<int> MissingNameLegacyIds { get; } = [];

    /// <summary>
    /// Alte Ids ohne Status (<c>dbStatus</c> leer). Die Auswahlliste des Altsystems zeigt sie
    /// nicht (<c>dbStatus &lt;&gt; 'D'</c> ist für NULL nicht erfüllt), Verweise lösen sie aber auf.
    /// Sie werden als nicht gelöscht übernommen.
    /// </summary>
    public List<int> MissingStatusLegacyIds { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Table}: {SourceRows} Quellzeilen, {Imported} übernommen (davon {ImportedAsDeleted} als gelöscht), " +
        $"{Skipped} übersprungen (bereits vorhanden), {Failed} fehlgeschlagen; " +
        $"ISO-Code (2) fehlt bei {MissingIsoAlpha2LegacyIds.Count}, ungültig bei {InvalidIsoAlpha2LegacyIds.Count}, " +
        $"mehrfach vergeben: {DuplicateIsoAlpha2.Count}" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>Zeile aus <c>tblCountry.json</c> (Export: <c>exports/countries.tblCountry.sql</c>).</summary>
public sealed record LegacyCountryRow(
    int Id,
    string Name,
    string IsoAlpha3,
    string IsoAlpha2,
    string AddressCode,
    int? IsoNumeric,
    string PhonePrefix,
    string Status,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    public bool IsDeleted => string.Equals(Status, "D", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<LegacyCountryRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    public static LegacyCountryRow Parse(JsonElement row) =>
        new(
            ReadInt(row, "intCountryID") ?? throw new FormatException("intCountryID fehlt."),
            ReadText(row, "strCountryName")?.Trim() ?? string.Empty,
            ReadText(row, "strISOCode")?.Trim() ?? string.Empty,
            ReadText(row, "strISOCode2")?.Trim() ?? string.Empty,
            ReadText(row, "strAddrCode")?.Trim() ?? string.Empty,
            ReadInt(row, "intISONo"),
            ReadText(row, "strCountryCode")?.Trim() ?? string.Empty,
            ReadText(row, "dbStatus")?.Trim() ?? string.Empty,
            ReadDateTime(row, "dtmCreatedDate"),
            ReadText(row, "strCreatedByName") ?? $"altsystem:{ReadInt(row, "intCreatedBy")}",
            ReadDateTime(row, "dtmUpdatedDate"),
            ReadText(row, "strUpdatedByName") ?? $"altsystem:{ReadInt(row, "intUpdatedBy")}");

    private static string? ReadText(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Zahlen kommen je nach Export als Zahl oder als Text.</summary>
    private static int? ReadInt(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => (int)value.GetDecimal(),
            JsonValueKind.String when int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };
    }

    private static DateTime? ReadDateTime(JsonElement row, string name) =>
        ReadText(row, name) is { Length: > 0 } text
            ? DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.None)
            : null;
}

/// <summary>
/// Übernimmt die Länder aus der exportierten <c>tblCountry.json</c> (samt gelöschter Zeilen).
/// Liest keine Altdatenbank. Wiederholbar: Bereits übernommene Zeilen werden an der alten Id
/// erkannt und übersprungen.
/// </summary>
/// <remarks>
/// <c>tblCountry</c> hat keine Firmenspalte: Alle Zeilen des Exports gehören zum Mandanten, eine
/// Auswahl nach Firma gibt es hier nicht. Länder mit fehlendem oder mehrfach vergebenem ISO-Code
/// werden unverändert übernommen und im Bericht mit ihrer alten Id genannt.
/// </remarks>
public static class CountryImport
{
    public const string Command = "countries";

    /// <summary>Datei im Export-Ordner, die verarbeitet wird.</summary>
    public const string SourceFile = "tblCountry.json";

    private const string Table = "tblCountry";
    private const int UserNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>
    /// Führt die Übernahme aus. Exit-Code: 0 = in Ordnung, 1 = Abbruch vor dem Speichern
    /// (Datei fehlt oder ist unlesbar), 2 = mindestens eine Zeile ist fehlgeschlagen.
    /// </summary>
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

        var sourcePath = Path.Combine(Path.GetFullPath(exportDirectory), SourceFile);
        if (!File.Exists(sourcePath))
        {
            await Console.Error.WriteLineAsync($"Abbruch: {sourcePath} fehlt.");
            return 1;
        }

        IReadOnlyList<LegacyCountryRow> rows;
        try
        {
            rows = LegacyCountryRow.ReadFile(sourcePath);
        }
        catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException)
        {
            await Console.Error.WriteLineAsync($"Abbruch: {sourcePath} ist nicht lesbar ({exception.Message}).");
            return 1;
        }

        var context = services.GetRequiredService<AddressDbContext>();
        var report = await ImportAsync(context, rows, tenantId, dryRun, cancellationToken);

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

                // Umlaute lesbar statt als ü; der Bericht wird von Menschen geprüft.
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
    public static async Task<CountryImportReport> ImportAsync(
        AddressDbContext context,
        IReadOnlyList<LegacyCountryRow> rows,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);

        var report = new CountryImportReport
        {
            Table = Table,
            DryRun = dryRun,
            SourceRows = rows.Count,
        };

        // Je alte Id zählt die erste Zeile; weitere Zeilen derselben Id sind ein Fehler der Quelle.
        var distinct = new List<LegacyCountryRow>();
        var seen = new HashSet<int>();
        foreach (var row in rows.OrderBy(row => row.Id))
        {
            if (seen.Add(row.Id))
            {
                distinct.Add(row);
            }
            else
            {
                report.Failed++;
                report.Issues.Add($"Land {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
            }
        }

        // Die Auffälligkeiten der Codes gelten für den ganzen Export, nicht nur für die in diesem
        // Lauf neu übernommenen Zeilen: So nennt jeder Lauf dieselben Länder.
        DescribeCodes(distinct, report);

        var countries = context.Set<Country>();
        var alreadyImported = (await countries
                .IgnoreQueryFilters()
                .Where(country => country.TenantId == tenantId && country.LegacyId != null)
                .Select(country => country.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        foreach (var row in distinct)
        {
            if (alreadyImported.Contains(row.Id))
            {
                report.Skipped++;
                continue;
            }

            Country country;
            try
            {
                country = Country.Create(
                    CountryId.New(),
                    row.Name,
                    row.IsoAlpha2,
                    row.IsoAlpha3,
                    row.AddressCode,
                    row.IsoNumeric,
                    row.PhonePrefix,
                    translations: null,
                    legacyId: row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Land {row.Id}: {exception.Message}");
                continue;
            }

            country.SetTenant(tenantId);
            country.SetCreated(ToOffset(row.CreatedAt), Limit(row.CreatedBy));
            if (row.UpdatedAt is not null)
            {
                country.SetModified(ToOffset(row.UpdatedAt), Limit(row.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                country.MarkDeleted(ToOffset(row.UpdatedAt ?? row.CreatedAt), Limit(row.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            report.Imported++;
            report.ImportedLegacyIds.Add(row.Id);
            await countries.AddAsync(country, cancellationToken);
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>
    /// Zuordnung alte Id (<c>intCountryID</c>) → neue Id für die Übernahmen anderer Masken
    /// (Firma, Adresse, Lager, Mitarbeiter, Kundenware). Enthält auch gelöschte Länder, weil alte
    /// Datensätze weiterhin auf sie verweisen. Die alte Id 0 heisst «kein Land» und fehlt hier.
    /// </summary>
    public static async Task<IReadOnlyDictionary<int, CountryId>> LoadIdMapAsync(
        AddressDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var pairs = await context.Set<Country>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(country => country.TenantId == tenantId && country.LegacyId != null)
            .Select(country => new { LegacyId = country.LegacyId!.Value, country.Id })
            .ToListAsync(cancellationToken);

        return pairs.ToDictionary(pair => pair.LegacyId, pair => pair.Id);
    }

    private static void DescribeCodes(IReadOnlyList<LegacyCountryRow> rows, CountryImportReport report)
    {
        foreach (var row in rows)
        {
            if (row.Name.Length == 0)
            {
                report.MissingNameLegacyIds.Add(row.Id);
            }

            if (row.Status.Length == 0)
            {
                report.MissingStatusLegacyIds.Add(row.Id);
            }

            if (row.IsoAlpha2.Length == 0)
            {
                report.MissingIsoAlpha2LegacyIds.Add(row.Id);
            }
            else if (!CountryCode.TryParse(row.IsoAlpha2, out _))
            {
                report.InvalidIsoAlpha2LegacyIds.Add(row.Id);
            }

            if (row.IsoAlpha3.Length == 0)
            {
                report.MissingIsoAlpha3LegacyIds.Add(row.Id);
            }
        }

        AddDuplicates(rows, row => row.IsoAlpha2, report.DuplicateIsoAlpha2);
        AddDuplicates(rows, row => row.IsoAlpha3, report.DuplicateIsoAlpha3);

        AddIssue(report, report.MissingIsoAlpha2LegacyIds, "ohne ISO-Code (2 Buchstaben), unverändert übernommen");
        AddIssue(report, report.InvalidIsoAlpha2LegacyIds, "mit einem ISO-Code (2 Buchstaben), der nicht aus zwei Buchstaben besteht, unverändert übernommen");
        AddIssue(report, report.MissingIsoAlpha3LegacyIds, "ohne ISO-Code (3 Buchstaben), unverändert übernommen");
        AddIssue(report, report.MissingNameLegacyIds, "ohne Namen, unverändert übernommen");
        AddIssue(report, report.MissingStatusLegacyIds, "ohne Status (im Altsystem nicht in der Auswahlliste), als nicht gelöscht übernommen");

        foreach (var (code, ids) in report.DuplicateIsoAlpha2)
        {
            report.Issues.Add($"ISO-Code {code} tragen mehrere Länder: {Join(ids)}; unverändert übernommen.");
        }

        foreach (var (code, ids) in report.DuplicateIsoAlpha3)
        {
            report.Issues.Add($"ISO-Code {code} tragen mehrere Länder: {Join(ids)}; unverändert übernommen.");
        }
    }

    /// <summary>Gruppiert ohne Rücksicht auf Gross- und Kleinschreibung, wie die Sortierfolge des Altsystems.</summary>
    private static void AddDuplicates(
        IReadOnlyList<LegacyCountryRow> rows,
        Func<LegacyCountryRow, string> code,
        SortedDictionary<string, List<int>> target)
    {
        var groups = rows
            .Where(row => code(row).Length > 0)
            .GroupBy(row => code(row).ToUpperInvariant(), StringComparer.Ordinal)
            .Where(group => group.Count() > 1);

        foreach (var group in groups)
        {
            target[group.Key] = group.Select(row => row.Id).Order().ToList();
        }
    }

    private static void AddIssue(CountryImportReport report, List<int> legacyIds, string text)
    {
        if (legacyIds.Count > 0)
        {
            report.Issues.Add($"Länder {text}: {Join(legacyIds)}.");
        }
    }

    private static string Join(IEnumerable<int> legacyIds) =>
        string.Join(", ", legacyIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
