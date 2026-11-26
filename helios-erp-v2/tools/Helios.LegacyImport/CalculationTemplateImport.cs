using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Ergebnis der Übernahme der Kalkulationsschemas. Der Bericht nennt nur Schlüssel des Altsystems, keine Texte.</summary>
public sealed class CalculationTemplateImportReport
{
    public string Tables { get; init; } = string.Empty;

    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Schemas übernommen werden.</summary>
    public int LegacyCompanyId { get; init; }

    /// <summary>Zeilen in <c>tblCalculation.json</c>.</summary>
    public int SourceTemplates { get; set; }

    /// <summary>Zeilen in <c>tblCalculationDetail.json</c>.</summary>
    public int SourceLines { get; set; }

    public int ImportedTemplates { get; set; }

    public int ImportedTemplatesAsDeleted { get; set; }

    public int ImportedLines { get; set; }

    public int ImportedLinesAsDeleted { get; set; }

    /// <summary>Schemas, die bereits bei einem früheren Lauf übernommen wurden (samt ihren Zeilen).</summary>
    public int Skipped { get; set; }

    /// <summary>Schemas anderer Firmen des Altsystems; sie werden nicht übernommen.</summary>
    public int SkippedOtherCompany { get; set; }

    /// <summary>Schemas, die nicht übernommen werden konnten (samt ihren Zeilen).</summary>
    public int Failed { get; set; }

    /// <summary>Alte Ids (<c>intCalculationID</c>) der in diesem Lauf übernommenen Schemas.</summary>
    public List<int> ImportedLegacyIds { get; } = [];

    /// <summary>
    /// Alte Ids (<c>intCalculationDID</c>) der Zeilen, deren Sortierung ausserhalb von 0 bis 997 lag
    /// und begrenzt wurde. Im Altsystem geriet eine solche inkludierte Zeile in der Offerte hinter
    /// «Profit» und «Total».
    /// </summary>
    public List<int> SortOrderLimitedLineLegacyIds { get; } = [];

    /// <summary>Alte Ids der Zeilen, bei denen «Dienstleistung» und «Verkauf» beide gesetzt sind; in der Offerte gilt «Verkauf».</summary>
    public List<int> ServiceAndSalesLineLegacyIds { get; } = [];

    /// <summary>Alte Ids der Zeilen, deren Schema im Export fehlt; sie sind nicht übernommen.</summary>
    public List<int> OrphanLineLegacyIds { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Tables}: {SourceTemplates} Schemas und {SourceLines} Zeilen in der Quelle (Firma {LegacyCompanyId} des Altsystems); " +
        $"{ImportedTemplates} Schemas übernommen (davon {ImportedTemplatesAsDeleted} als gelöscht) mit {ImportedLines} Zeilen " +
        $"(davon {ImportedLinesAsDeleted} als gelöscht, {SortOrderLimitedLineLegacyIds.Count} mit begrenzter Sortierung); " +
        $"{Skipped} Schemas übersprungen (bereits vorhanden), {SkippedOtherCompany} übersprungen (andere Firma), " +
        $"{OrphanLineLegacyIds.Count} Zeilen ohne Schema, {Failed} Schemas fehlgeschlagen" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>Zeile aus <c>tblCalculation.json</c> (Export: <c>exports/calculation-templates.tblCalculation.sql</c>).</summary>
public sealed record LegacyCalculationTemplateRow(
    int Id,
    int? CarrierType,
    string? Description,
    int? CompanyId,
    bool IsDeleted,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    public static IReadOnlyList<LegacyCalculationTemplateRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    private static LegacyCalculationTemplateRow Parse(JsonElement row) =>
        new(
            CalculationTemplateImportJson.ReadInt(row, "intCalculationID") ?? throw new FormatException("intCalculationID fehlt."),
            CalculationTemplateImportJson.ReadInt(row, "intCarrierType"),
            CalculationTemplateImportJson.ReadText(row, "strDescription"),
            CalculationTemplateImportJson.ReadInt(row, "intCompanyID"),
            CalculationTemplateImportJson.IsDeleted(row),
            CalculationTemplateImportJson.ReadDateTime(row, "dtmCreatedDate"),
            CalculationTemplateImportJson.ReadUser(row, "strCreatedByName", "intCreatedBy"),
            CalculationTemplateImportJson.ReadDateTime(row, "dtmUpdatedDate"),
            CalculationTemplateImportJson.ReadUser(row, "strUpdatedByName", "intUpdatedBy"));
}

/// <summary>Zeile aus <c>tblCalculationDetail.json</c> (Export: <c>exports/calculation-templates.tblCalculationDetail.sql</c>).</summary>
public sealed record LegacyCalculationTemplateLineRow(
    int Id,
    int? TemplateId,
    int? SortOrder,
    string? Description,
    bool IsServiceItem,
    bool IsSellItem,
    bool IsOption,
    decimal Price,
    decimal PriceSell,
    string? Calc,
    bool IsDeleted,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    public static IReadOnlyList<LegacyCalculationTemplateLineRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    private static LegacyCalculationTemplateLineRow Parse(JsonElement row) =>
        new(
            CalculationTemplateImportJson.ReadInt(row, "intCalculationDID") ?? throw new FormatException("intCalculationDID fehlt."),
            CalculationTemplateImportJson.ReadInt(row, "intCalculationID"),
            CalculationTemplateImportJson.ReadInt(row, "intSort"),
            CalculationTemplateImportJson.ReadText(row, "strDescription"),
            CalculationTemplateImportJson.ReadInt(row, "IsServiceItem") == 1,
            CalculationTemplateImportJson.ReadInt(row, "IsSellItem") == 1,
            CalculationTemplateImportJson.ReadInt(row, "IsOption") == 1,
            CalculationTemplateImportJson.ReadDecimal(row, "decPrice") ?? 0m,
            CalculationTemplateImportJson.ReadDecimal(row, "decPriceSell") ?? 0m,
            CalculationTemplateImportJson.ReadText(row, "strCalc"),
            CalculationTemplateImportJson.IsDeleted(row),
            CalculationTemplateImportJson.ReadDateTime(row, "dtmCreatedDate"),
            CalculationTemplateImportJson.ReadUser(row, "strCreatedByName", "intCreatedBy"),
            CalculationTemplateImportJson.ReadDateTime(row, "dtmUpdatedDate"),
            CalculationTemplateImportJson.ReadUser(row, "strUpdatedByName", "intUpdatedBy"));
}

/// <summary>Liest die Felder der exportierten JSON-Zeilen der Kalkulationsschemas.</summary>
internal static class CalculationTemplateImportJson
{
    public static string? ReadText(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Zahlen kommen je nach Export als Zahl oder als Text.</summary>
    public static int? ReadInt(JsonElement row, string name)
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

    /// <summary>Beträge kommen je nach Export als Zahl oder als Text mit Dezimalpunkt.</summary>
    public static decimal? ReadDecimal(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDecimal(),
            JsonValueKind.String when value.GetString() is { Length: > 0 } text =>
                decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : throw new FormatException($"{name} ist keine Zahl."),
            _ => null,
        };
    }

    public static DateTime? ReadDateTime(JsonElement row, string name) =>
        ReadText(row, name) is { Length: > 0 } text
            ? DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.None)
            : null;

    public static bool IsDeleted(JsonElement row) =>
        string.Equals(ReadText(row, "dbStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase);

    /// <summary>Anmeldename aus dem Export, ersatzweise die alte Benutzernummer.</summary>
    public static string ReadUser(JsonElement row, string nameColumn, string idColumn) =>
        ReadText(row, nameColumn) is { Length: > 0 } name
            ? name
            : $"altsystem:{ReadInt(row, idColumn)?.ToString(CultureInfo.InvariantCulture) ?? "?"}";
}

/// <summary>
/// Übernimmt die Kalkulationsschemas (Altsystem: <c>tblCalculation</c>) mit ihren Zeilen
/// (<c>tblCalculationDetail</c>) aus den exportierten JSON-Dateien, samt gelöschter Zeilen. Liest
/// keine Altdatenbank. Wiederholbar: Bereits übernommene Schemas werden an der alten Id erkannt
/// und samt ihren Zeilen übersprungen.
/// </summary>
/// <remarks>
/// <para>
/// Der Verkehrsträger (<c>intCarrierType</c>) ist die Nummer eines Werts des Typs 1240 und wird
/// unverändert übernommen; die Typen selbst übernimmt der Befehl <c>types</c>. Texte sind im
/// Altsystem reiner Text, es gibt nichts umzuwandeln.
/// </para>
/// <para>
/// Ein Schema wird ganz oder gar nicht übernommen: Scheitert eine seiner Zeilen, bleibt das
/// Schema für einen späteren Lauf offen. Eine Sortierung ausserhalb von 0 bis 997 wird begrenzt
/// und gemeldet; bei gleicher Sortierung entscheidet danach die alte Nummer über die Reihenfolge,
/// die betroffenen Zeilen sind in der Maske zu prüfen.
/// </para>
/// </remarks>
public static class CalculationTemplateImport
{
    public const string Command = "calculation-templates";

    /// <summary>Dateien im Export-Ordner, die verarbeitet werden.</summary>
    public const string TemplateFile = "tblCalculation.json";

    public const string LineFile = "tblCalculationDetail.json";

    /// <summary>Firma des Altsystems, wenn an der Firma des Mandanten keine steht.</summary>
    public const int DefaultLegacyCompanyId = 1;

    private const string Tables = "tblCalculation/tblCalculationDetail";
    private const int UserNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>
    /// Führt die Übernahme aus. Exit-Code: 0 = in Ordnung, 1 = Abbruch vor dem Speichern
    /// (Datei fehlt oder ist unlesbar), 2 = mindestens ein Schema ist fehlgeschlagen.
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

        var directory = Path.GetFullPath(exportDirectory);
        var templatePath = Path.Combine(directory, TemplateFile);
        var linePath = Path.Combine(directory, LineFile);
        foreach (var path in new[] { templatePath, linePath })
        {
            if (!File.Exists(path))
            {
                await Console.Error.WriteLineAsync($"Abbruch: {path} fehlt.");
                return 1;
            }
        }

        IReadOnlyList<LegacyCalculationTemplateRow> templates;
        IReadOnlyList<LegacyCalculationTemplateLineRow> lines;
        var reading = templatePath;
        try
        {
            templates = LegacyCalculationTemplateRow.ReadFile(templatePath);
            reading = linePath;
            lines = LegacyCalculationTemplateLineRow.ReadFile(linePath);
        }
        catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException)
        {
            await Console.Error.WriteLineAsync($"Abbruch: {reading} ist nicht lesbar ({exception.Message}).");
            return 1;
        }

        // Enthält der Export mehrere Firmen, gilt die Firma des Altsystems, die an der Firma des
        // Mandanten steht (seit dem Befehl «identity»), sonst Firma 1.
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var companyKey = Helios.Shared.Domain.Primitives.TenantId.From(tenantId);
        var company = await systemAdmin.Companies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == companyKey, cancellationToken);
        var legacyCompanyId = company?.LegacyId ?? DefaultLegacyCompanyId;

        var context = services.GetRequiredService<QuotationDbContext>();
        var report = await ImportAsync(context, templates, lines, tenantId, legacyCompanyId, dryRun, cancellationToken);
        if (company?.LegacyId is null)
        {
            report.Issues.Insert(0, $"An der Firma des Mandanten steht keine Firma des Altsystems; übernommen wurde Firma {DefaultLegacyCompanyId}.");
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
    /// <param name="context">Datenbankkontext des Moduls Offerten.</param>
    /// <param name="templates">Zeilen aus <c>tblCalculation.json</c>.</param>
    /// <param name="lines">Zeilen aus <c>tblCalculationDetail.json</c>.</param>
    /// <param name="tenantId">Mandant, dem die Schemas zugeordnet werden.</param>
    /// <param name="legacyCompanyId">Firma des Altsystems (<c>intCompanyID</c>), deren Schemas zum Mandanten gehören.</param>
    /// <param name="dryRun">Probelauf: nichts speichern.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    public static async Task<CalculationTemplateImportReport> ImportAsync(
        QuotationDbContext context,
        IReadOnlyList<LegacyCalculationTemplateRow> templates,
        IReadOnlyList<LegacyCalculationTemplateLineRow> lines,
        Guid tenantId,
        int legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(templates);
        ArgumentNullException.ThrowIfNull(lines);

        var report = new CalculationTemplateImportReport
        {
            Tables = Tables,
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
            SourceTemplates = templates.Count,
            SourceLines = lines.Count,
        };

        var set = context.Set<CalculationTemplate>();
        var alreadyImported = (await set
                .IgnoreQueryFilters()
                .Where(template => template.TenantId == tenantId && template.LegacyId != null)
                .Select(template => template.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var knownTemplates = templates.Select(row => row.Id).ToHashSet();
        foreach (var orphan in lines.Where(line => line.TemplateId is not { } id || !knownTemplates.Contains(id)).OrderBy(line => line.Id))
        {
            report.OrphanLineLegacyIds.Add(orphan.Id);
            report.Issues.Add(
                $"Zeile {orphan.Id}: ihr Schema {orphan.TemplateId?.ToString(CultureInfo.InvariantCulture) ?? "(leer)"} fehlt im Export; nicht übernommen.");
        }

        var linesByTemplate = lines
            .Where(line => line.TemplateId is not null)
            .GroupBy(line => line.TemplateId!.Value)
            .ToDictionary(group => group.Key, group => group.OrderBy(line => line.Id).ToList());

        var seen = new HashSet<int>();
        foreach (var row in templates.OrderBy(row => row.Id))
        {
            if (!seen.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Schema {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (row.CompanyId != legacyCompanyId)
            {
                report.SkippedOtherCompany++;
                report.Issues.Add(
                    $"Schema {row.Id}: gehört im Altsystem zur Firma {row.CompanyId?.ToString(CultureInfo.InvariantCulture) ?? "(leer)"}, " +
                    $"übernommen wird die Firma {legacyCompanyId}; nicht übernommen.");
                continue;
            }

            if (alreadyImported.Contains(row.Id))
            {
                report.Skipped++;
                continue;
            }

            // Meldungen und Zähler dieses Schemas gelten erst, wenn es ganz übernommen ist.
            var issues = new List<string>();
            var limitedLines = new List<int>();
            var serviceAndSalesLines = new List<int>();
            var deletedLines = 0;

            var carrierType = row.CarrierType ?? CalculationTemplate.AllCarrierTypes;
            if (carrierType < 0)
            {
                issues.Add($"Schema {row.Id}: der Verkehrsträger {carrierType} ist ungültig; übernommen als «für alle» (0).");
                carrierType = CalculationTemplate.AllCarrierTypes;
            }

            if (string.IsNullOrWhiteSpace(row.Description))
            {
                issues.Add($"Schema {row.Id}: hat keine Bezeichnung; unverändert übernommen, in der Maske bitte ergänzen.");
            }

            CalculationTemplate template;
            var lineRows = linesByTemplate.GetValueOrDefault(row.Id) ?? [];
            try
            {
                template = CalculationTemplate.Create(CalculationTemplateId.New(), row.Description, carrierType, row.Id);

                var seenLines = new HashSet<int>();
                foreach (var lineRow in lineRows)
                {
                    if (!seenLines.Add(lineRow.Id))
                    {
                        throw new InvalidDataException($"Zeile {lineRow.Id} kommt in den Quelldaten mehrfach vor.");
                    }

                    AddLine(template, lineRow, issues, limitedLines, serviceAndSalesLines);
                    if (lineRow.IsDeleted)
                    {
                        deletedLines++;
                    }
                }
            }
            catch (Exception exception) when (exception is DomainException or InvalidDataException)
            {
                report.Failed++;
                report.Issues.Add($"Schema {row.Id}: {exception.Message} Das Schema wurde samt seinen Zeilen nicht übernommen.");
                continue;
            }

            template.SetTenant(tenantId);
            template.SetCreated(ToOffset(row.CreatedAt), Limit(row.CreatedBy));
            if (row.UpdatedAt is not null)
            {
                template.SetModified(ToOffset(row.UpdatedAt), Limit(row.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                var deletedAt = ToOffset(row.UpdatedAt ?? row.CreatedAt);
                var deletedBy = Limit(row.UpdatedBy);

                // Ein gelöschtes Schema hat keine aktiven Zeilen mehr.
                deletedLines = lineRows.Count;
                template.RemoveAllLines(deletedAt, deletedBy);
                template.MarkDeleted(deletedAt, deletedBy);
                report.ImportedTemplatesAsDeleted++;
            }

            report.ImportedTemplates++;
            report.ImportedLegacyIds.Add(row.Id);
            report.ImportedLines += lineRows.Count;
            report.ImportedLinesAsDeleted += deletedLines;
            report.SortOrderLimitedLineLegacyIds.AddRange(limitedLines);
            report.ServiceAndSalesLineLegacyIds.AddRange(serviceAndSalesLines);
            report.Issues.AddRange(issues);

            await set.AddAsync(template, cancellationToken);
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    private static void AddLine(
        CalculationTemplate template,
        LegacyCalculationTemplateLineRow row,
        List<string> issues,
        List<int> limitedLines,
        List<int> serviceAndSalesLines)
    {
        var sortOrder = row.SortOrder ?? 0;
        var limited = Math.Clamp(sortOrder, 0, CalculationTemplateLine.SortOrderMax);
        if (limited != sortOrder)
        {
            limitedLines.Add(row.Id);
            issues.Add(
                $"Zeile {row.Id}: die Sortierung {sortOrder} liegt ausserhalb von 0 bis {CalculationTemplateLine.SortOrderMax}; " +
                $"übernommen als {limited}.");
        }

        if (string.IsNullOrWhiteSpace(row.Description) && !row.IsDeleted)
        {
            issues.Add($"Zeile {row.Id}: hat keine Bezeichnung; unverändert übernommen, in der Maske bitte ergänzen.");
        }

        if (row.IsServiceItem && row.IsSellItem && !row.IsDeleted)
        {
            serviceAndSalesLines.Add(row.Id);
            issues.Add($"Zeile {row.Id}: «Dienstleistung» und «Verkauf» sind beide gesetzt; in der Offerte gilt «Verkauf».");
        }

        var line = template.AddLine(
            CalculationTemplateLineId.New(),
            new CalculationTemplateLineData(
                limited,
                row.Description,
                row.IsServiceItem,
                row.IsSellItem,
                row.IsOption,
                row.Price,
                row.PriceSell,
                row.Calc),
            row.Id);
        line.SetCreated(ToOffset(row.CreatedAt), Limit(row.CreatedBy));
        if (row.UpdatedAt is not null)
        {
            line.SetModified(ToOffset(row.UpdatedAt), Limit(row.UpdatedBy));
        }

        if (row.IsDeleted)
        {
            template.RemoveLine(line.Id, ToOffset(row.UpdatedAt ?? row.CreatedAt), Limit(row.UpdatedBy));
        }
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
