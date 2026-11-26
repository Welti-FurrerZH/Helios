using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Modules.Document.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Zeile aus <c>tblTextDocumentGroup.json</c> (Export: <c>exports/text-documents.tblTextDocumentGroup.sql</c>).</summary>
public sealed record LegacyTextDocumentGroupRow(
    int Id,
    int? SortOrder,
    string? Name,
    int? DepartmentId,
    int? CompanyId,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static LegacyTextDocumentGroupRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intTextDocGroupID"),
            LegacyJson.ReadInt(row, "intSort"),
            LegacyJson.ReadText(row, "strDescription"),
            LegacyJson.ReadInt(row, "intCompDepID"),
            LegacyJson.ReadInt(row, "intCompanyID"),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
}

/// <summary>Zeile aus <c>tblTextDocument.json</c> (Export: <c>exports/text-documents.tblTextDocument.sql</c>).</summary>
/// <param name="LanguageId">Sprache als Id des Altsystems; 0 oder leer heisst «keine Sprache».</param>
/// <param name="LanguageCode">Code der Sprache aus <c>xst_Language</c> (z. B. <c>de-DE</c>); leer, wenn die Id unbekannt ist.</param>
public sealed record LegacyTextDocumentRow(
    int Id,
    int? GroupId,
    int? LanguageId,
    string? LanguageCode,
    int? SortOrder,
    string? Description,
    string? Directory,
    string? PathPart,
    string? FileName,
    string? FirstPageTray,
    string? OtherPagesTray,
    int? CompanyId,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static LegacyTextDocumentRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intTextDocumentID"),
            LegacyJson.ReadInt(row, "intTextDocGroupID"),
            LegacyJson.ReadInt(row, "intLanguageID"),
            LegacyJson.ReadText(row, "strLangCode"),
            LegacyJson.ReadInt(row, "intSort"),
            LegacyJson.ReadText(row, "strDescription"),
            LegacyJson.ReadText(row, "strPath"),
            LegacyJson.ReadText(row, "strPathPart"),
            LegacyJson.ReadText(row, "strFilename"),
            LegacyJson.ReadText(row, "strFirstPageTray"),
            LegacyJson.ReadText(row, "strOtherPagesTray"),
            LegacyJson.ReadInt(row, "intCompanyID"),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
}

/// <summary>Ergebnis der Übernahme der Dokumente. Der Bericht nennt nur Schlüssel des Altsystems, keine Namen.</summary>
public sealed class TextDocumentImportReport
{
    public bool DryRun { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Dokumente übernommen werden.</summary>
    public int LegacyCompanyId { get; set; }

    public int SourceGroups { get; set; }

    public int SourceDocuments { get; set; }

    public int ImportedGroups { get; set; }

    public int ImportedGroupsAsDeleted { get; set; }

    public int ImportedDocuments { get; set; }

    public int ImportedDocumentsAsDeleted { get; set; }

    /// <summary>Bereits bei einem früheren Lauf übernommen.</summary>
    public int SkippedGroups { get; set; }

    /// <summary>Bereits bei einem früheren Lauf übernommen.</summary>
    public int SkippedDocuments { get; set; }

    public int Failed { get; set; }

    /// <summary>Alte Ids der Gruppen anderer Firmen des Altsystems; sie werden nicht übernommen.</summary>
    public List<int> GroupsOfOtherCompany { get; } = [];

    /// <summary>Alte Ids der Dokumente anderer Firmen des Altsystems; sie werden nicht übernommen.</summary>
    public List<int> DocumentsOfOtherCompany { get; } = [];

    /// <summary>
    /// Alte Ids der Dokumente ohne übernommene Gruppe (Gruppe fehlt, gehört einer anderen Firma
    /// oder ist fehlgeschlagen). Die Maske des Altsystems zeigt sie ebenfalls nicht.
    /// </summary>
    public List<int> DocumentsWithoutGroup { get; } = [];

    /// <summary>
    /// Alte Ids der Dokumente ohne Dateinamen. Sie verweisen auf keine Vorlage und werden nicht
    /// übernommen.
    /// </summary>
    public List<int> DocumentsWithoutFileName { get; } = [];

    /// <summary>Dokumente, deren Teilpfad im Altsystem aus dem Vorlagenpfad hinausführt («..»); ohne Teilpfad übernommen.</summary>
    public List<int> DocumentsWithPathPartOutsideTemplatePath { get; } = [];

    /// <summary>Alte Ids der Gruppen, deren Bereich im neuen System fehlt; sie gelten für alle Bereiche.</summary>
    public List<int> GroupsWithUnknownDepartment { get; } = [];

    /// <summary>Alte Ids der Gruppen, deren Bereich im neuen System gelöscht ist.</summary>
    public List<int> GroupsWithDeletedDepartment { get; } = [];

    /// <summary>Alte Ids der Gruppen ohne Namen; ein Platzhalter steht an seiner Stelle.</summary>
    public List<int> GroupsWithoutName { get; } = [];

    /// <summary>Alte Ids der Dokumente ohne Beschreibung; der Dateiname steht an ihrer Stelle.</summary>
    public List<int> DocumentsWithoutDescription { get; } = [];

    /// <summary>
    /// Alte Ids der Dokumente, deren Sprache im Altsystem unbekannt ist oder nicht zu den vier
    /// Systemsprachen gehört; sie gelten für alle Sprachen.
    /// </summary>
    public List<int> DocumentsWithUnknownLanguage { get; } = [];

    /// <summary>Alte Ids der Gruppen, deren Name gekürzt wurde.</summary>
    public List<int> GroupNamesShortened { get; } = [];

    /// <summary>Alte Ids der Dokumente, bei denen Beschreibung oder Papierschacht gekürzt wurde.</summary>
    public List<int> DocumentTextsShortened { get; } = [];

    /// <summary>Alte Ids der Gruppen, deren Sortierung fehlte oder ausserhalb des Bereichs lag.</summary>
    public List<int> GroupSortOrdersAdjusted { get; } = [];

    /// <summary>Alte Ids der Dokumente, deren Sortierung fehlte oder ausserhalb des Bereichs lag.</summary>
    public List<int> DocumentSortOrdersAdjusted { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"tblTextDocumentGroup: {SourceGroups} Quellzeilen (Firma {LegacyCompanyId} des Altsystems), {ImportedGroups} übernommen " +
        $"(davon {ImportedGroupsAsDeleted} als gelöscht), {SkippedGroups} bereits vorhanden, {GroupsOfOtherCompany.Count} anderer Firmen ausgelassen; " +
        $"tblTextDocument: {SourceDocuments} Quellzeilen, {ImportedDocuments} übernommen (davon {ImportedDocumentsAsDeleted} als gelöscht), " +
        $"{SkippedDocuments} bereits vorhanden, {DocumentsOfOtherCompany.Count} anderer Firmen, {DocumentsWithoutGroup.Count} ohne Gruppe und " +
        $"{DocumentsWithoutFileName.Count} ohne Dateinamen ausgelassen; {Failed} fehlgeschlagen" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>
/// Übernimmt Gruppen und Dokumente aus <c>tblTextDocumentGroup</c> und <c>tblTextDocument</c>
/// (Befehl <c>text-documents</c>).
/// </summary>
/// <remarks>
/// <para>
/// Gelesen werden <c>tblTextDocumentGroup.json</c> und <c>tblTextDocument.json</c> aus dem
/// Export-Ordner, nie eine Datenbank des Altsystems. Der Lauf ist wiederholbar: bereits
/// übernommene Gruppen und Dokumente (erkannt an ihrer alten Id) werden übersprungen; ein neues
/// Dokument einer bereits übernommenen Gruppe wird ihr hinzugefügt. Im Altsystem gelöschte
/// Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen, weil Aufträge und
/// Projekt-Checklisten auf Dokumente verweisen.
/// </para>
/// <para>
/// Ein Dokument enthält keinen Text, nur den Verweis auf eine Word-Vorlage; es gibt nichts aus
/// RTF zu wandeln. Die Vorlagendateien selbst werden nicht übernommen. Der Teilpfad wird auf
/// die Form des neuen Systems gebracht (Trennzeichen <c>\</c>, ohne Trennzeichen am Rand). Die
/// Sprache wird über den Code in <c>xst_Language</c> bestimmt, nicht über eine feste Id.
/// </para>
/// <para>
/// Der Bereich einer Gruppe (<c>intCompDepID</c>) wird über die alte Id der Bereiche zugeordnet
/// (Befehl <c>departments</c> vorher ausführen); 0 oder leer heisst «alle Bereiche». Übernommen
/// werden die Zeilen der Firma des Altsystems, mit der der Mandant verknüpft ist, sonst die der
/// Firma 1.
/// </para>
/// </remarks>
public static class TextDocumentImport
{
    public const string Command = "text-documents";

    public const string GroupFile = "tblTextDocumentGroup.json";

    public const string DocumentFile = "tblTextDocument.json";

    /// <summary>Firma des Altsystems, wenn der Mandant mit keiner verknüpft ist.</summary>
    public const int DefaultLegacyCompanyId = 1;

    /// <summary>Name einer Gruppe, die im Altsystem keinen Namen hat.</summary>
    public const string MissingNamePlaceholder = "(ohne Namen)";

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

        TextDocumentImportReport report;
        try
        {
            var directory = Path.GetFullPath(exportDirectory);
            var groups = ReadFile(Path.Combine(directory, GroupFile), GroupFile, LegacyTextDocumentGroupRow.Parse);
            var documents = ReadFile(Path.Combine(directory, DocumentFile), DocumentFile, LegacyTextDocumentRow.Parse);

            var documentContext = services.GetRequiredService<DocumentDbContext>();
            var systemContext = services.GetRequiredService<SystemAdminDbContext>();
            report = await ImportAsync(documentContext, systemContext, groups, documents, tenantId, dryRun, cancellationToken);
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

                // Umlaute lesbar statt als Escape-Folge; der Bericht wird von Menschen geprüft.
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
    public static IReadOnlyList<TRow> ReadFile<TRow>(string path, string fileName, Func<JsonElement, TRow> parse)
    {
        ArgumentNullException.ThrowIfNull(parse);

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
    public static async Task<TextDocumentImportReport> ImportAsync(
        DocumentDbContext context,
        SystemAdminDbContext systemContext,
        IReadOnlyList<LegacyTextDocumentGroupRow> groupRows,
        IReadOnlyList<LegacyTextDocumentRow> documentRows,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(systemContext);
        ArgumentNullException.ThrowIfNull(groupRows);
        ArgumentNullException.ThrowIfNull(documentRows);

        var report = new TextDocumentImportReport
        {
            DryRun = dryRun,
            TenantId = tenantId,
            SourceGroups = groupRows.Count,
            SourceDocuments = documentRows.Count,
        };

        report.LegacyCompanyId = await FindLegacyCompanyIdAsync(systemContext, tenantId, report, cancellationToken);
        var departments = await LoadDepartmentsAsync(systemContext, tenantId, cancellationToken);

        // Bereits übernommene Gruppen (auch gelöschte) samt ihren Dokumenten; sie werden verfolgt,
        // damit ein neues Dokument einer vorhandenen Gruppe hinzugefügt werden kann.
        var groupSet = context.Set<TextDocumentGroup>();
        var groupsByLegacyId = (await groupSet
                .IgnoreQueryFilters()
                .Where(group => group.TenantId == tenantId && group.LegacyId != null)
                .ToListAsync(cancellationToken))
            .ToDictionary(group => group.LegacyId!.Value);

        var importedDocumentIds = (await context.Set<TextDocument>()
                .IgnoreQueryFilters()
                .Where(entry => entry.TenantId == tenantId && entry.LegacyId != null)
                .Select(entry => entry.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var seenGroups = new HashSet<int>();
        foreach (var row in groupRows.OrderBy(row => row.Id))
        {
            if (!seenGroups.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Gruppe {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (row.CompanyId != report.LegacyCompanyId)
            {
                report.GroupsOfOtherCompany.Add(row.Id);
                continue;
            }

            if (groupsByLegacyId.ContainsKey(row.Id))
            {
                report.SkippedGroups++;
                continue;
            }

            var group = CreateGroup(row, departments, report);
            if (group is null)
            {
                continue;
            }

            group.SetTenant(tenantId);
            group.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                group.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                group.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.ImportedGroupsAsDeleted++;
            }

            report.ImportedGroups++;
            groupsByLegacyId.Add(row.Id, group);
            await groupSet.AddAsync(group, cancellationToken);
        }

        var seenDocuments = new HashSet<int>();
        foreach (var row in documentRows.OrderBy(row => row.Id))
        {
            if (!seenDocuments.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Dokument {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (row.CompanyId != report.LegacyCompanyId)
            {
                report.DocumentsOfOtherCompany.Add(row.Id);
                continue;
            }

            if (importedDocumentIds.Contains(row.Id))
            {
                report.SkippedDocuments++;
                continue;
            }

            if (row.GroupId is not { } legacyGroupId || !groupsByLegacyId.TryGetValue(legacyGroupId, out var group))
            {
                report.DocumentsWithoutGroup.Add(row.Id);
                continue;
            }

            if (string.IsNullOrWhiteSpace(row.FileName))
            {
                report.DocumentsWithoutFileName.Add(row.Id);
                continue;
            }

            var entry = AddDocument(group, row, report);
            if (entry is null)
            {
                continue;
            }

            entry.SetTenant(tenantId);
            entry.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                entry.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            report.ImportedDocuments++;
            if (entry.IsDeleted)
            {
                report.ImportedDocumentsAsDeleted++;
            }

            // Das Dokument wird ausdrücklich als neu gemeldet, auch wenn seine Gruppe schon zur
            // Datenbank gehört oder bereits hinzugefügt ist: So hängt sein Zustand nicht davon ab,
            // wie EF Core einen über die Gruppe entdeckten Eintrag mit gesetzter Id einstuft.
            await context.Set<TextDocument>().AddAsync(entry, cancellationToken);
        }

        AddSummaryIssues(report);

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>
    /// Die Firma des Altsystems, mit der der Mandant verknüpft ist (Befehl <c>identity</c>);
    /// ohne Verknüpfung gilt die Firma <see cref="DefaultLegacyCompanyId"/>.
    /// </summary>
    private static async Task<int> FindLegacyCompanyIdAsync(
        SystemAdminDbContext systemContext,
        Guid tenantId,
        TextDocumentImportReport report,
        CancellationToken cancellationToken)
    {
        var companyKey = Helios.Shared.Domain.Primitives.TenantId.From(tenantId);
        var company = await systemContext.Companies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == companyKey, cancellationToken);

        if (company?.LegacyId is { } legacyCompanyId)
        {
            return legacyCompanyId;
        }

        report.Issues.Add(
            $"Der Mandant {tenantId} ist mit keiner Firma des Altsystems verknüpft; übernommen wird die Firma {DefaultLegacyCompanyId}.");
        return DefaultLegacyCompanyId;
    }

    /// <summary>Die Bereiche des Mandanten nach ihrer alten Id: neue Id und ob der Bereich gelöscht ist.</summary>
    private static async Task<Dictionary<int, (Guid Id, bool IsDeleted)>> LoadDepartmentsAsync(
        SystemAdminDbContext systemContext,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var departments = await systemContext.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId && department.LegacyId != null)
            .ToListAsync(cancellationToken);

        var result = new Dictionary<int, (Guid Id, bool IsDeleted)>();
        foreach (var department in departments)
        {
            // Sollte eine alte Id mehrfach vorkommen, gilt der nicht gelöschte Bereich.
            var legacyId = department.LegacyId!.Value;
            if (!result.TryGetValue(legacyId, out var known) || (known.IsDeleted && !department.IsDeleted))
            {
                result[legacyId] = (department.Id.Value, department.IsDeleted);
            }
        }

        return result;
    }

    private static TextDocumentGroup? CreateGroup(
        LegacyTextDocumentGroupRow row,
        Dictionary<int, (Guid Id, bool IsDeleted)> departments,
        TextDocumentImportReport report)
    {
        Guid? departmentId = null;
        if (row.DepartmentId is > 0)
        {
            if (departments.TryGetValue(row.DepartmentId.Value, out var department))
            {
                departmentId = department.Id;
                if (department.IsDeleted)
                {
                    report.GroupsWithDeletedDepartment.Add(row.Id);
                }
            }
            else
            {
                report.GroupsWithUnknownDepartment.Add(row.Id);
            }
        }

        var shortened = false;
        var name = SingleLine(row.Name, TextDocumentGroup.NameMaxLength, ref shortened);
        if (shortened)
        {
            report.GroupNamesShortened.Add(row.Id);
        }

        if (name.Length == 0)
        {
            report.GroupsWithoutName.Add(row.Id);
            name = MissingNamePlaceholder;
        }

        try
        {
            return TextDocumentGroup.Create(
                TextDocumentGroupId.New(),
                departmentId,
                ToSortOrder(row.SortOrder, () => report.GroupSortOrdersAdjusted.Add(row.Id)),
                name,
                row.Id);
        }
        catch (DomainException exception)
        {
            report.Failed++;
            report.Issues.Add($"Gruppe {row.Id}: {exception.Message}");
            return null;
        }
    }

    private static TextDocument? AddDocument(TextDocumentGroup group, LegacyTextDocumentRow row, TextDocumentImportReport report)
    {
        var shortened = false;
        var fileName = (row.FileName ?? string.Empty).Trim();
        var description = SingleLine(row.Description, TextDocument.DescriptionMaxLength, ref shortened);
        var descriptionMissing = description.Length == 0;
        if (descriptionMissing)
        {
            // Ohne Beschreibung stünde das Dokument namenlos in der Auswahl: Der Dateiname benennt es.
            description = SingleLine(fileName, TextDocument.DescriptionMaxLength, ref shortened);
        }

        var language = ToLanguage(row, out var languageUnknown);

        // Ein Teilpfad mit «..» führt aus dem Vorlagenpfad hinaus; das lässt das neue System nicht zu.
        // Das Dokument bleibt erhalten (Aufträge verweisen darauf), sein Teilpfad wird leer und gemeldet.
        var pathPart = row.PathPart;
        if (pathPart is not null && pathPart.Split('\\', '/').Any(segment => segment.Trim() == ".."))
        {
            report.DocumentsWithPathPartOutsideTemplatePath.Add(row.Id);
            pathPart = null;
        }

        var data = new TextDocumentData(
            ToSortOrder(row.SortOrder, () => report.DocumentSortOrdersAdjusted.Add(row.Id)),
            language,
            description,
            pathPart,
            fileName,
            SingleLine(row.Directory, TextDocument.SourceDirectoryMaxLength, ref shortened),
            SingleLine(row.FirstPageTray, TextDocument.TrayMaxLength, ref shortened),
            SingleLine(row.OtherPagesTray, TextDocument.TrayMaxLength, ref shortened));

        TextDocument entry;
        try
        {
            entry = row.IsDeleted
                ? group.AddRemovedDocument(
                    TextDocumentId.New(),
                    data,
                    row.Id,
                    ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt),
                    Limit(row.Stamp.UpdatedBy))
                : group.AddDocument(TextDocumentId.New(), data, row.Id);
        }
        catch (DomainException exception)
        {
            // Die Meldungen der Domäne nennen die Regel, nie den Inhalt des Feldes.
            report.Failed++;
            report.Issues.Add($"Dokument {row.Id}: {exception.Message}");
            return null;
        }

        // Erst nach dem Gelingen festhalten, damit der Bericht nur übernommene Dokumente nennt.
        if (descriptionMissing)
        {
            report.DocumentsWithoutDescription.Add(row.Id);
        }

        if (languageUnknown)
        {
            report.DocumentsWithUnknownLanguage.Add(row.Id);
        }

        if (shortened)
        {
            report.DocumentTextsShortened.Add(row.Id);
        }

        return entry;
    }

    /// <summary>
    /// Die Sprache des Dokuments als Systemsprache. Massgebend ist der Code aus
    /// <c>xst_Language</c> (<c>de-DE</c>, <c>fr-FR</c>, …); 0 oder leer heisst «alle Sprachen».
    /// </summary>
    private static string? ToLanguage(LegacyTextDocumentRow row, out bool unknown)
    {
        unknown = false;
        if (row.LanguageId is null or 0)
        {
            return null;
        }

        var code = (row.LanguageCode ?? string.Empty).Trim();
        if (code.Length >= 2 && LanguageCode.TryParse(code[..2], out var language))
        {
            return language.Value;
        }

        unknown = true;
        return null;
    }

    /// <summary>
    /// Einzeiliger Text aus dem Altsystem: Zeilenumbrüche und andere Steuerzeichen werden zu
    /// Leerzeichen, Leerraum am Rand entfällt, zu lange Texte werden gekürzt.
    /// </summary>
    private static string SingleLine(string? value, int maxLength, ref bool shortened)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var text = string.Create(value.Length, value, static (target, source) =>
        {
            for (var index = 0; index < source.Length; index++)
            {
                target[index] = char.IsControl(source[index]) ? ' ' : source[index];
            }
        }).Trim();

        if (text.Length > maxLength)
        {
            shortened = true;
            text = text[..maxLength].TrimEnd();
        }

        return text;
    }

    /// <summary>Das Altsystem begrenzt die Sortierung nicht; hier gilt 0 bis <see cref="TextDocumentGroup.SortOrderMax"/>.</summary>
    private static int ToSortOrder(int? value, Action adjusted)
    {
        if (value is { } sortOrder and >= 0 and <= TextDocumentGroup.SortOrderMax)
        {
            return sortOrder;
        }

        adjusted();
        return value is > TextDocumentGroup.SortOrderMax ? TextDocumentGroup.SortOrderMax : 0;
    }

    private static void AddSummaryIssues(TextDocumentImportReport report)
    {
        void Add(string text, IReadOnlyCollection<int> legacyIds)
        {
            if (legacyIds.Count > 0)
            {
                report.Issues.Add($"{text} (Alt-Ids): {string.Join(", ", legacyIds.Select(id => id.ToString(CultureInfo.InvariantCulture)))}.");
            }
        }

        Add("Ohne Dateinamen, nicht übernommen – Dokumente", report.DocumentsWithoutFileName);
        Add("Teilpfad führte aus dem Vorlagenpfad hinaus («..»), ohne Teilpfad übernommen – Dokumente", report.DocumentsWithPathPartOutsideTemplatePath);
        Add("Ohne übernommene Gruppe ausgelassen – Dokumente", report.DocumentsWithoutGroup);
        Add("Bereich im neuen System nicht vorhanden, Gruppe gilt für alle Bereiche – Gruppen", report.GroupsWithUnknownDepartment);
        Add("Bereich im neuen System gelöscht – Gruppen", report.GroupsWithDeletedDepartment);
        Add("Ohne Namen, Platzhalter gesetzt – Gruppen", report.GroupsWithoutName);
        Add("Ohne Beschreibung, Dateiname als Beschreibung gesetzt – Dokumente", report.DocumentsWithoutDescription);
        Add("Sprache unbekannt, Dokument gilt für alle Sprachen – Dokumente", report.DocumentsWithUnknownLanguage);
        Add("Name gekürzt – Gruppen", report.GroupNamesShortened);
        Add("Beschreibung, Verzeichnis oder Papierschacht gekürzt – Dokumente", report.DocumentTextsShortened);
        Add("Sortierung fehlte oder lag ausserhalb des Bereichs – Gruppen", report.GroupSortOrdersAdjusted);
        Add("Sortierung fehlte oder lag ausserhalb des Bereichs – Dokumente", report.DocumentSortOrdersAdjusted);
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= AuditNameMaxLength ? value : value[..AuditNameMaxLength];
}
