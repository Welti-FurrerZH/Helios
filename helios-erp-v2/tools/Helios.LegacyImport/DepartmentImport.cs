using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Notices;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Eine Zeile aus dem Export <c>exports/departments.tblCompanyDepartment.sql</c>: ein Bereich mit
/// seinen sechs Texten je Sprache.
/// </summary>
/// <param name="Texts">Je Sprache («de», «fr», «it», «en») die sechs Texte in der Reihenfolge Text 1 bis Text 6, unverändert.</param>
/// <param name="TextRows">Anzahl Textzeilen im Altsystem je Text (Text 1 bis Text 6), über alle Sprachen.</param>
public sealed record LegacyDepartmentRow(
    int Id,
    int? CompanyId,
    int? Number,
    string? Abbreviation,
    string? Name,
    string? Notes,
    int? PriceId,
    string? DocumentPath,
    string? TemplatePath,
    string? SavePath,
    string? FirstPageTray,
    string? OtherPagesTray,
    bool IsForScheduling,
    string? Email,
    IReadOnlyDictionary<string, IReadOnlyList<string?>> Texts,
    IReadOnlyList<int> TextRows,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public const int TextCount = 6;

    public static readonly IReadOnlyList<string> Languages = ["de", "fr", "it", "en"];

    public static LegacyDepartmentRow Parse(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intCompDepID"),
        LegacyJson.ReadInt(row, "intCompanyID"),
        LegacyJson.ReadInt(row, "intDepNumber"),
        LegacyJson.ReadText(row, "strAbbr"),
        LegacyJson.ReadText(row, "strName"),
        LegacyJson.ReadText(row, "strNotes"),
        LegacyJson.ReadInt(row, "intPriceID"),
        LegacyJson.ReadText(row, "strQuotationDocumentPath"),
        LegacyJson.ReadText(row, "strQuotationTemplatePath"),
        LegacyJson.ReadText(row, "strQuotationSavePath"),
        LegacyJson.ReadText(row, "strFirstPageTray"),
        LegacyJson.ReadText(row, "strOtherPagesTray"),
        LegacyJson.ReadFlag(row, "IsForScheduling"),
        LegacyJson.ReadText(row, "strEMail"),
        Languages.ToDictionary(
            language => language,
            language => (IReadOnlyList<string?>)Enumerable.Range(1, TextCount)
                .Select(number => LegacyJson.ReadText(row, $"strText{number}_{language}"))
                .ToList(),
            StringComparer.Ordinal),
        Enumerable.Range(1, TextCount).Select(number => LegacyJson.ReadInt(row, $"intText{number}Rows") ?? 0).ToList(),
        LegacyJson.ReadIsDeleted(row),
        LegacyJson.ReadStamp(row));
}

/// <summary>Eine Zeile aus <c>exports/departments.tblCompanyDepartmentBranch.sql</c>: eine Sparte.</summary>
public sealed record LegacyDepartmentBranchRow(
    int Id,
    int DepartmentId,
    int? CompanyId,
    int? Number,
    string? Abbreviation,
    string? Name,
    string? Notes,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static LegacyDepartmentBranchRow Parse(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intCompDepBraID"),
        LegacyJson.ReadRequiredInt(row, "intCompDepID"),
        LegacyJson.ReadInt(row, "intCompanyID"),
        LegacyJson.ReadInt(row, "intDepBraNumber"),
        LegacyJson.ReadText(row, "strAbbr"),
        LegacyJson.ReadText(row, "strName"),
        LegacyJson.ReadText(row, "strNotes"),
        LegacyJson.ReadIsDeleted(row),
        LegacyJson.ReadStamp(row));
}

/// <summary>Eine Zeile aus <c>exports/departments.tblCompanyDepartmentLocation.sql</c>: ein Standort.</summary>
public sealed record LegacyDepartmentLocationRow(
    int Id,
    int DepartmentId,
    int? CompanyId,
    int? Number,
    string? Abbreviation,
    string? Name,
    string? Notes,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static LegacyDepartmentLocationRow Parse(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intCompDepLocID"),
        LegacyJson.ReadRequiredInt(row, "intCompDepID"),
        LegacyJson.ReadInt(row, "intCompanyID"),
        LegacyJson.ReadInt(row, "intLocationNumber"),
        LegacyJson.ReadText(row, "strAbbr"),
        LegacyJson.ReadText(row, "strName"),
        LegacyJson.ReadText(row, "strNotes"),
        LegacyJson.ReadIsDeleted(row),
        LegacyJson.ReadStamp(row));
}

/// <summary>Ergebnis der Übernahme der Bereiche. Enthält nur Schlüssel des Altsystems, keine Namen und keine Texte.</summary>
public sealed class DepartmentImportReport
{
    public string Table { get; init; } = "tblCompanyDepartment";

    public bool DryRun { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Bereiche übernommen werden.</summary>
    public int LegacyCompanyId { get; set; }

    /// <summary>Die Firma des Mandanten trägt keinen Schlüssel des Altsystems; es gilt Firma 1.</summary>
    public bool LegacyCompanyIdAssumed { get; set; }

    public int SourceDepartments { get; set; }

    public int SourceBranches { get; set; }

    public int SourceLocations { get; set; }

    public int ImportedDepartments { get; set; }

    public int ImportedDepartmentsAsDeleted { get; set; }

    public int ImportedBranches { get; set; }

    public int ImportedBranchesAsDeleted { get; set; }

    public int ImportedLocations { get; set; }

    public int ImportedLocationsAsDeleted { get; set; }

    /// <summary>Bereiche, die ein früherer Lauf bereits übernommen hat (samt ihren Sparten und Standorten).</summary>
    public int SkippedDepartments { get; set; }

    /// <summary>Bereiche, Sparten oder Standorte, die nicht übernommen werden konnten.</summary>
    public int Failed { get; set; }

    /// <summary>Alte Ids der in diesem Lauf übernommenen Bereiche.</summary>
    public List<int> ImportedLegacyIds { get; } = [];

    /// <summary>Bereiche anderer Firmen des Altsystems; sie gehören nicht zu diesem Mandanten.</summary>
    public List<int> OtherCompany { get; } = [];

    /// <summary>Bereiche ohne Nummer im Altsystem; übernommen mit der Nummer 0, wie das Altsystem sie liest.</summary>
    public List<int> NumberMissing { get; } = [];

    /// <summary>Bereiche ohne Namen; unverändert übernommen, in der Maske zu ergänzen.</summary>
    public List<int> NameMissing { get; } = [];

    /// <summary>
    /// Bereiche mit einer Nummer über 9: Das Altsystem kann für sie keine Rechnungsnummer bilden
    /// (<c>usp_INVO_NO_GetInvoiceNo</c> nimmt genau eine Ziffer).
    /// </summary>
    public List<int> NumberAboveNine { get; } = [];

    /// <summary>Nummern, die mehrere nicht gelöschte Bereiche tragen (sie teilen sich den Nummernkreis der Aufträge).</summary>
    public List<int> SharedNumbers { get; } = [];

    /// <summary>In diesem Lauf übernommene Bereiche mit einer Preisliste im Altsystem (<c>intPriceID</c>).</summary>
    public List<int> WithPriceList { get; } = [];

    /// <summary>
    /// Bereiche, denen in diesem Lauf die Preisliste zugeordnet wurde (Verweis auf die Maske
    /// «Artikelpreise»): neu übernommene und bereits früher übernommene, bei denen sie nachgetragen wurde.
    /// </summary>
    public List<int> PriceListLinked { get; } = [];

    /// <summary>Bereiche, deren Preisliste es im neuen System (noch) nicht gibt; der alte Schlüssel bleibt erhalten.</summary>
    public List<int> PriceListNotFound { get; } = [];

    /// <summary>
    /// Bereits übernommene Bereiche, die im neuen System seit der Übernahme geändert wurden: Die
    /// Preisliste wurde nicht nachgetragen.
    /// </summary>
    public List<int> PriceListNotAfterChange { get; } = [];

    /// <summary>Bereiche, bei denen ein Text aus RTF oder HTML in reinen Text gewandelt wurde.</summary>
    public List<int> ConvertedToPlainText { get; } = [];

    /// <summary>Bereiche, bei denen das Altsystem zu einem Textschlüssel mehr Zeilen als Sprachen führt; die Texte bitte prüfen.</summary>
    public List<int> AmbiguousTexts { get; } = [];

    /// <summary>Bereiche mit Texten in einer weiteren Sprache als Deutsch.</summary>
    public List<int> WithTranslations { get; } = [];

    /// <summary>Sparten, deren Abkürzung im Altsystem belegt ist; sie wird nicht übernommen (niemand liest sie).</summary>
    public List<int> BranchAbbreviationDropped { get; } = [];

    /// <summary>Sparten, deren Bereich fehlt, zu einer anderen Firma gehört oder nicht übernommen wurde.</summary>
    public List<int> BranchesWithoutDepartment { get; } = [];

    /// <summary>Standorte, deren Bereich fehlt, zu einer anderen Firma gehört oder nicht übernommen wurde.</summary>
    public List<int> LocationsWithoutDepartment { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Table}: {SourceDepartments} Bereiche, {SourceBranches} Sparten, {SourceLocations} Standorte in der Quelle " +
        $"(Firma {LegacyCompanyId} des Altsystems{(LegacyCompanyIdAssumed ? ", angenommen" : string.Empty)}); übernommen " +
        $"{ImportedDepartments} Bereiche (davon {ImportedDepartmentsAsDeleted} als gelöscht), " +
        $"{ImportedBranches} Sparten (davon {ImportedBranchesAsDeleted} als gelöscht), " +
        $"{ImportedLocations} Standorte (davon {ImportedLocationsAsDeleted} als gelöscht); " +
        $"{SkippedDepartments} Bereiche übersprungen (bereits vorhanden), {OtherCompany.Count} anderer Firmen ausgelassen, " +
        $"{Failed} fehlgeschlagen" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>
/// Übernimmt die Bereiche mit ihren Sparten und Standorten (Befehl <c>departments</c>).
/// </summary>
/// <remarks>
/// <para>
/// Gelesen werden <c>tblCompanyDepartment.json</c>, <c>tblCompanyDepartmentBranch.json</c> und
/// <c>tblCompanyDepartmentLocation.json</c> aus dem Export-Ordner, nie eine Datenbank des
/// Altsystems. Der Lauf ist wiederholbar: Ein bereits übernommener Bereich (erkannt an
/// <c>intCompDepID</c>) wird samt seinen Sparten und Standorten übersprungen. Im Altsystem
/// gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen, weil Projekte,
/// Aufträge und Rechnungen weiterhin darauf verweisen.
/// </para>
/// <para>
/// Übernommen werden nur die Bereiche der Firma des Altsystems, deren Schlüssel an der Firma
/// des Mandanten steht (Befehl <c>identity</c>); fehlt er, gilt Firma 1.
/// </para>
/// <para>
/// Die Texte des Bereichs bleiben je Sprache erhalten. Texte, die im Altsystem RTF oder HTML
/// sind («Bemerkungen» und «Text wenn Offerte &gt; CHF 50000.00» stammen aus einem
/// RichTextBox-Feld), werden in reinen Text gewandelt: Absätze werden zu Zeilenumbrüchen,
/// Schrift, Farbe und Bilder entfallen.
/// </para>
/// <para>
/// Die Preisliste des Bereichs (<c>intPriceID</c>) wird als Schlüssel des Altsystems übernommen
/// und, sobald die Preislisten übernommen sind (Befehl <c>item-prices</c>), als Verweis auf die
/// Maske «Artikelpreise» eingetragen. Das geschieht auch nachträglich bei einem bereits
/// übernommenen Bereich, sofern er im neuen System seit der Übernahme nicht geändert wurde.
/// </para>
/// </remarks>
public static class DepartmentImport
{
    public const string Command = "departments";

    public const string DepartmentFile = "tblCompanyDepartment.json";

    public const string BranchFile = "tblCompanyDepartmentBranch.json";

    public const string LocationFile = "tblCompanyDepartmentLocation.json";

    /// <summary>Firma des Altsystems, wenn an der Firma des Mandanten kein Schlüssel steht.</summary>
    public const int DefaultLegacyCompanyId = 1;

    private const int AuditNameMaxLength = 100;

    private const int ExitOk = 0;
    private const int ExitAborted = 1;
    private const int ExitWithFailures = 2;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>Führt die Übernahme aus und liefert den Rückgabewert des Programms (0 gut, 1 Abbruch, 2 mit Fehlern).</summary>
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

        DepartmentImportReport report;
        try
        {
            var directory = Path.GetFullPath(exportDirectory);
            var departments = ReadFile(Path.Combine(directory, DepartmentFile), LegacyDepartmentRow.Parse);
            var branches = ReadFile(Path.Combine(directory, BranchFile), LegacyDepartmentBranchRow.Parse);
            var locations = ReadFile(Path.Combine(directory, LocationFile), LegacyDepartmentLocationRow.Parse);

            var context = services.GetRequiredService<SystemAdminDbContext>();
            var priceLists = await LegacyPriceLists.LoadAsync(services.GetRequiredService<ItemDbContext>(), tenantId, cancellationToken);
            report = await ImportAsync(context, departments, branches, locations, priceLists, tenantId, dryRun, cancellationToken);
        }
        catch (InvalidDataException exception)
        {
            // Abbruch, bevor etwas gespeichert wurde: Datei fehlt oder ist unlesbar.
            await Console.Error.WriteLineAsync("Abbruch: " + exception.Message);
            return ExitAborted;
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

                // Umlaute lesbar statt als ü; der Bericht wird von Menschen geprüft.
                Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            };

            var fullPath = Path.GetFullPath(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllTextAsync(fullPath, JsonSerializer.Serialize(report, jsonOptions), cancellationToken);
            Console.WriteLine($"Bericht: {fullPath}");
        }

        return report.Failed > 0 ? ExitWithFailures : ExitOk;
    }

    /// <summary>Liest eine Export-Datei: ein JSON-Array flacher Objekte.</summary>
    /// <exception cref="InvalidDataException">Die Datei fehlt oder hat nicht die erwartete Form.</exception>
    public static IReadOnlyList<TRow> ReadFile<TRow>(string path, Func<JsonElement, TRow> parse)
    {
        ArgumentNullException.ThrowIfNull(parse);

        var fileName = Path.GetFileName(path);
        if (!File.Exists(path))
        {
            throw new InvalidDataException($"Die Datei '{path}' fehlt.");
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException($"Die Datei '{fileName}' muss ein JSON-Array enthalten.");
            }

            var rows = new List<TRow>();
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
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Die Datei '{fileName}' ist kein gültiges JSON: {exception.Message}", exception);
        }
    }

    /// <summary>Übernimmt die gelesenen Zeilen in den Mandanten. Speichert nur, wenn es kein Probelauf ist.</summary>
    /// <param name="priceLists">
    /// Übernommene, nicht gelöschte Preislisten des Mandanten: alter Schlüssel (<c>intPriceID</c>)
    /// → neue Id (<see cref="LegacyPriceLists.LoadAsync"/>). Leer, solange «item-prices» nicht lief.
    /// </param>
    public static async Task<DepartmentImportReport> ImportAsync(
        SystemAdminDbContext context,
        IReadOnlyList<LegacyDepartmentRow> departmentRows,
        IReadOnlyList<LegacyDepartmentBranchRow> branchRows,
        IReadOnlyList<LegacyDepartmentLocationRow> locationRows,
        IReadOnlyDictionary<int, Guid> priceLists,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(departmentRows);
        ArgumentNullException.ThrowIfNull(branchRows);
        ArgumentNullException.ThrowIfNull(locationRows);
        ArgumentNullException.ThrowIfNull(priceLists);

        var report = new DepartmentImportReport
        {
            DryRun = dryRun,
            TenantId = tenantId,
            SourceDepartments = departmentRows.Count,
            SourceBranches = branchRows.Count,
            SourceLocations = locationRows.Count,
        };

        // Die Firma des Altsystems, zu der der Mandant gehört, steht seit dem Befehl «identity» an der Firma.
        var companyKey = Helios.Shared.Domain.Primitives.TenantId.From(tenantId);
        var company = await context.Companies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == companyKey, cancellationToken);
        if (company?.LegacyId is { } legacyCompanyId)
        {
            report.LegacyCompanyId = legacyCompanyId;
        }
        else
        {
            report.LegacyCompanyId = DefaultLegacyCompanyId;
            report.LegacyCompanyIdAssumed = true;
            report.Issues.Add(
                $"Die Firma des Mandanten trägt keinen Schlüssel des Altsystems; übernommen wird die Firma {DefaultLegacyCompanyId}.");
        }

        var departments = context.Set<Department>();
        var alreadyImported = (await departments
                .IgnoreQueryFilters()
                .Where(department => department.TenantId == tenantId && department.LegacyId != null)
                .Select(department => department.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var branchesByDepartment = branchRows.ToLookup(row => row.DepartmentId);
        var locationsByDepartment = locationRows.ToLookup(row => row.DepartmentId);

        // Alte Ids der Bereiche, deren Sparten und Standorte damit erledigt sind (übernommen oder übersprungen).
        var handledDepartments = new HashSet<int>();
        var seen = new HashSet<int>();
        var activeNumbers = new Dictionary<int, int>();

        foreach (var row in departmentRows.OrderBy(row => row.Id))
        {
            if (!seen.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Bereich {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (row.CompanyId != report.LegacyCompanyId)
            {
                report.OtherCompany.Add(row.Id);
                continue;
            }

            if (alreadyImported.Contains(row.Id))
            {
                report.SkippedDepartments++;
                handledDepartments.Add(row.Id);
                continue;
            }

            Department department;
            bool converted;
            int importedBranches;
            int deletedBranches;
            int importedLocations;
            int deletedLocations;
            var abbreviationsDropped = new List<int>();
            try
            {
                (department, converted) = Build(row);
                (importedBranches, deletedBranches) = AddBranches(department, branchesByDepartment[row.Id], abbreviationsDropped);
                (importedLocations, deletedLocations) = AddLocations(department, locationsByDepartment[row.Id]);
            }
            catch (DomainException exception)
            {
                // Der Bereich wird als Ganzes übernommen oder gar nicht: mit ihm entfallen seine Sparten und Standorte.
                report.Failed++;
                report.Issues.Add($"Bereich {row.Id}: {exception.Message} Nicht übernommen, auch seine Sparten und Standorte nicht.");
                continue;
            }

            // Erst jetzt vermerken: Ein abgelehnter Bereich soll in keiner Liste des Berichts stehen.
            Note(report, row, department, converted);
            report.BranchAbbreviationDropped.AddRange(abbreviationsDropped);

            // Die Preisliste als Verweis eintragen, wenn die Preislisten schon übernommen sind.
            if (department.PriceListLegacyId is { } legacyPriceListId)
            {
                if (priceLists.TryGetValue(legacyPriceListId, out var priceListId) && department.AdoptLegacyPriceList(priceListId))
                {
                    report.PriceListLinked.Add(row.Id);
                }
                else
                {
                    report.PriceListNotFound.Add(row.Id);
                }
            }

            department.SetTenant(tenantId);
            department.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                department.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                department.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.ImportedDepartmentsAsDeleted++;
            }
            else
            {
                activeNumbers[department.Number] = activeNumbers.GetValueOrDefault(department.Number) + 1;
                if (!DepartmentNumberRanges.SupportsInvoiceNumbers(department.Number))
                {
                    report.NumberAboveNine.Add(row.Id);
                }
            }

            report.ImportedDepartments++;
            report.ImportedBranches += importedBranches;
            report.ImportedBranchesAsDeleted += deletedBranches;
            report.ImportedLocations += importedLocations;
            report.ImportedLocationsAsDeleted += deletedLocations;
            report.ImportedLegacyIds.Add(row.Id);
            handledDepartments.Add(row.Id);
            await departments.AddAsync(department, cancellationToken);
        }

        report.BranchesWithoutDepartment.AddRange(
            branchRows.Where(row => !handledDepartments.Contains(row.DepartmentId)).Select(row => row.Id).Order());
        report.LocationsWithoutDepartment.AddRange(
            locationRows.Where(row => !handledDepartments.Contains(row.DepartmentId)).Select(row => row.Id).Order());
        report.SharedNumbers.AddRange(activeNumbers.Where(entry => entry.Value > 1).Select(entry => entry.Key).Order());

        await LinkEarlierPriceListsAsync(context, departmentRows, priceLists, tenantId, report, cancellationToken);

        AddSummaryIssues(report);

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>
    /// Trägt bei früher übernommenen Bereichen die Preisliste nach, sobald es sie im neuen System
    /// gibt. Betroffen sind Bereiche, die den Schlüssel des Altsystems führen und noch keine
    /// Preisliste tragen. Wurde der Bereich im neuen System seit der Übernahme geändert, bleibt er
    /// unberührt: Der Benutzer hat das Feld gesehen und vielleicht bewusst leer gelassen.
    /// </summary>
    private static async Task LinkEarlierPriceListsAsync(
        SystemAdminDbContext context,
        IReadOnlyList<LegacyDepartmentRow> departmentRows,
        IReadOnlyDictionary<int, Guid> priceLists,
        Guid tenantId,
        DepartmentImportReport report,
        CancellationToken cancellationToken)
    {
        // Verfolgt geladen, damit das Nachtragen gespeichert wird. Die in diesem Lauf angelegten
        // Bereiche sind noch nicht gespeichert und erscheinen hier nicht.
        var pending = await context.Set<Department>()
            .IgnoreQueryFilters()
            .AsTracking()
            .Where(department => department.TenantId == tenantId
                && department.LegacyId != null
                && department.PriceListLegacyId != null
                && department.PriceListId == null)
            .ToListAsync(cancellationToken);

        var stamps = departmentRows
            .GroupBy(row => row.Id)
            .ToDictionary(group => group.Key, group => group.First().Stamp);

        foreach (var department in pending.OrderBy(entry => entry.LegacyId))
        {
            var legacyId = department.LegacyId!.Value;
            if (!priceLists.TryGetValue(department.PriceListLegacyId!.Value, out var priceListId))
            {
                report.PriceListNotFound.Add(legacyId);
            }
            else if (!IsUntouchedSinceImport(department, stamps.GetValueOrDefault(legacyId)))
            {
                report.PriceListNotAfterChange.Add(legacyId);
            }
            else if (department.AdoptLegacyPriceList(priceListId))
            {
                report.PriceListLinked.Add(legacyId);
            }
        }
    }

    /// <summary>
    /// Der Bereich trägt noch die Änderungs-Angaben der Übernahme: keine, die des Altsystems oder
    /// die eines früheren Laufs dieses Werkzeugs (wie bei der Übernahme der Kunden).
    /// </summary>
    private static bool IsUntouchedSinceImport(Department department, LegacyStamp? stamp)
    {
        if (LegacyPriceLists.IsImportStamp(department.ModifiedBy))
        {
            return true;
        }

        // Ein Export mit Namen statt Ids (strUpdatedByName): unverändert ist der Bereich, wenn er
        // noch genau die Änderungs-Angaben des Altsystems trägt.
        return stamp?.UpdatedAt is not null
            && string.Equals(department.ModifiedBy, Limit(stamp.UpdatedBy), StringComparison.Ordinal)
            && department.ModifiedAt == ToOffset(stamp.UpdatedAt);
    }

    private static (Department Department, bool Converted) Build(LegacyDepartmentRow row)
    {
        var converted = false;
        var texts = new Dictionary<LanguageCode, DepartmentTexts>();
        foreach (var language in LanguageCode.All)
        {
            var source = row.Texts[language.Value];
            var entry = new DepartmentTexts(
                Plain(source[0], ref converted),
                Plain(source[1], ref converted),
                Plain(source[2], ref converted),
                Plain(source[3], ref converted),
                Plain(source[4], ref converted),
                Plain(source[5], ref converted));
            if (!entry.IsEmpty)
            {
                texts[language] = entry;
            }
        }

        var settings = new DepartmentSettings(
            row.Number ?? 0,
            row.Abbreviation,
            row.Name,
            row.IsForScheduling,
            row.Email,
            row.PriceId is > 0 ? row.PriceId : null,
            row.DocumentPath,
            row.TemplatePath,
            row.SavePath,
            row.FirstPageTray,
            row.OtherPagesTray,
            Plain(row.Notes, ref converted));

        return (Department.Create(DepartmentId.New(), settings, texts, row.Id), converted);
    }

    private static void Note(DepartmentImportReport report, LegacyDepartmentRow row, Department department, bool converted)
    {
        if (row.Number is null)
        {
            report.NumberMissing.Add(row.Id);
        }

        if (department.Name.Length == 0)
        {
            report.NameMissing.Add(row.Id);
        }

        if (department.PriceListLegacyId is not null)
        {
            report.WithPriceList.Add(row.Id);
        }

        if (converted)
        {
            report.ConvertedToPlainText.Add(row.Id);
        }

        if (row.TextRows.Any(count => count > LanguageCode.All.Count))
        {
            report.AmbiguousTexts.Add(row.Id);
        }

        if (department.TextTranslations.Count > 0)
        {
            report.WithTranslations.Add(row.Id);
        }
    }

    private static (int Imported, int Deleted) AddBranches(
        Department department,
        IEnumerable<LegacyDepartmentBranchRow> rows,
        List<int> abbreviationsDropped)
    {
        var imported = 0;
        var deleted = 0;
        var seen = new HashSet<int>();
        foreach (var row in rows.OrderBy(row => row.Id))
        {
            if (!seen.Add(row.Id))
            {
                continue;
            }

            var branch = department.AddBranch(DepartmentBranchId.New(), row.Number ?? 0, row.Name, row.Notes, row.Id);
            branch.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                branch.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                department.RemoveBranch(branch.Id, ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                deleted++;
            }

            if (!string.IsNullOrWhiteSpace(row.Abbreviation))
            {
                abbreviationsDropped.Add(row.Id);
            }

            imported++;
        }

        return (imported, deleted);
    }

    private static (int Imported, int Deleted) AddLocations(Department department, IEnumerable<LegacyDepartmentLocationRow> rows)
    {
        var imported = 0;
        var deleted = 0;
        var seen = new HashSet<int>();
        foreach (var row in rows.OrderBy(row => row.Id))
        {
            if (!seen.Add(row.Id))
            {
                continue;
            }

            var location = department.AddLocation(DepartmentLocationId.New(), row.Number ?? 0, row.Abbreviation, row.Name, row.Notes, row.Id);
            location.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                location.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                department.RemoveLocation(location.Id, ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                deleted++;
            }

            imported++;
        }

        return (imported, deleted);
    }

    private static void AddSummaryIssues(DepartmentImportReport report)
    {
        AddList(report, report.NumberMissing, "Ohne Nummer im Altsystem, mit Nummer 0 übernommen (Bereiche, Alt-Ids)");
        AddList(report, report.NameMissing, "Ohne Namen übernommen, in der Maske bitte ergänzen (Bereiche, Alt-Ids)");
        // Kein Hinweis für Nummern über 9: Die Prozedur usp_INVO_NO_GetInvoiceNo, die eine einstellige Nummer
        // voraussetzt, ist bei dieser Firma nicht im Einsatz. Die Rechnungsnummern von 2026 sind fortlaufend
        // siebenstellig und alle Bereiche tragen dreistellige Nummern (an den Daten geprüft am 12.11.2026).
        AddList(report, report.SharedNumbers, "Nummern, die mehrere aktive Bereiche tragen (gemeinsamer Nummernkreis der Aufträge)");
        AddList(report, report.WithPriceList, "Mit Preisliste im Altsystem übernommen (Bereiche, Alt-Ids)");
        AddList(report, report.PriceListLinked, "Preisliste zugeordnet, Verweis auf die Maske «Artikelpreise» (Bereiche, Alt-Ids)");
        AddList(
            report,
            report.PriceListNotFound,
            "Preisliste im neuen System nicht vorhanden oder gelöscht; der alte Schlüssel bleibt erhalten. " +
            "Zuerst den Befehl «item-prices» ausführen, dann diesen Befehl wiederholen (Bereiche, Alt-Ids)");
        AddList(
            report,
            report.PriceListNotAfterChange,
            "Im neuen System seit der Übernahme geändert, Preisliste nicht nachgetragen; bitte in der Maske «Bereich» wählen (Bereiche, Alt-Ids)");
        AddList(report, report.ConvertedToPlainText, "Text aus RTF oder HTML in reinen Text gewandelt (Bereiche, Alt-Ids)");
        AddList(report, report.AmbiguousTexts, "Mehr Textzeilen als Sprachen im Altsystem; die Texte bitte prüfen (Bereiche, Alt-Ids)");
        AddList(report, report.BranchAbbreviationDropped, "Abkürzung der Sparte nicht übernommen, niemand liest sie (Sparten, Alt-Ids)");
        AddList(report, report.BranchesWithoutDepartment, "Sparten ohne übernommenen Bereich, nicht übernommen (Alt-Ids)");
        AddList(report, report.LocationsWithoutDepartment, "Standorte ohne übernommenen Bereich, nicht übernommen (Alt-Ids)");
    }

    private static void AddList(DepartmentImportReport report, List<int> ids, string what)
    {
        if (ids.Count > 0)
        {
            report.Issues.Add($"{what}: {string.Join(", ", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)))}.");
        }
    }

    /// <summary>Reiner Text eines Feldes des Altsystems; vermerkt, wenn dafür RTF oder HTML entfernt wurde.</summary>
    private static string Plain(string? source, ref bool converted)
    {
        if (string.IsNullOrEmpty(source))
        {
            return string.Empty;
        }

        if (LegacyNoticeText.Detect(source) == LegacyTextFormat.Plain)
        {
            // Reiner Text bleibt, wie er ist (auch seine Zeilenumbrüche).
            return source;
        }

        converted = true;
        return LegacyNoticeText.ToPlainText(source);
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= AuditNameMaxLength ? value : value[..AuditNameMaxLength];
}
