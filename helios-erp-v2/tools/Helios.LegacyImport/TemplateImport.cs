using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Document.Domain.Templates;
using Helios.Modules.Document.Domain.TextBlocks;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Modules.Document.Infrastructure.Persistence;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Ein Text einer Druckvorlage, der beim Wandeln in formatierten Text etwas verloren hat.</summary>
/// <param name="TemplateLegacyId">Alte Id der Vorlage (<c>intTemplateID</c>).</param>
/// <param name="Text">Welcher der vier Texte: «Haupttext», «Werbetext», «Fusstext» oder «Grussformel».</param>
/// <param name="Language">Sprache des Textes.</param>
/// <param name="Lost">Was verloren ging, z. B. «Schriftfarbe», «Tabelle», «Bild».</param>
public sealed record TemplateFormattingLoss(int TemplateLegacyId, string Text, string Language, IReadOnlyList<string> Lost);

/// <summary>Zeile aus <c>tblTemplate.json</c> (Export: <c>exports/templates.tblTemplate.sql</c>).</summary>
public sealed record LegacyTemplateRow(
    int Id,
    int? SchemaTableId,
    string? SchemaTableName,
    string? SchemaContextName,
    string? Description,
    int? ContractId,
    int? ContractDetailId,
    int? MailTextId,
    int? MailTextDetailId,
    int? TextDocumentId,
    string? DocumentFileName,
    int? DepartmentId,
    int? CompanyId,
    LegacyTextBlockTexts Body,
    LegacyTextBlockTexts Advertisement,
    LegacyTextBlockTexts Footer,
    LegacyTextBlockTexts Closing,
    int MaxTextRows,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static LegacyTemplateRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intTemplateID"),
            LegacyJson.ReadInt(row, "intSchemaTableID"),
            LegacyJson.ReadText(row, "strSchemaTableName"),
            LegacyJson.ReadText(row, "strSchemaContextName"),
            LegacyJson.ReadText(row, "strDescription"),
            LegacyJson.ReadInt(row, "intContractID"),
            LegacyJson.ReadInt(row, "intContractDetailID"),
            LegacyJson.ReadInt(row, "intMailTextID"),
            LegacyJson.ReadInt(row, "intMailTextDetailID"),
            LegacyJson.ReadInt(row, "intTextDocumentID"),
            LegacyJson.ReadText(row, "strDocumentFilename"),
            LegacyJson.ReadInt(row, "intCompDepID"),
            LegacyJson.ReadInt(row, "intCompanyID"),
            LegacyTextBlockTexts.Read(row, "strBody_"),
            LegacyTextBlockTexts.Read(row, "strAdvertisement_"),
            LegacyTextBlockTexts.Read(row, "strFooter_"),
            LegacyTextBlockTexts.Read(row, "strClosing_"),
            Math.Max(
                Math.Max(LegacyJson.ReadInt(row, "intBodyTextRows") ?? 0, LegacyJson.ReadInt(row, "intAdvertisementTextRows") ?? 0),
                Math.Max(LegacyJson.ReadInt(row, "intFooterTextRows") ?? 0, LegacyJson.ReadInt(row, "intClosingTextRows") ?? 0)),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
}

/// <summary>Eine übernommene Gruppe (Vertrag oder Mailtext) mit ihren Textblöcken: alte Id -> neue Id.</summary>
public sealed record TemplateImportGroup(Guid Id, IReadOnlyDictionary<int, Guid> Blocks);

/// <summary>Was die Übernahme aus den anderen Masken braucht, jeweils nach der alten Id.</summary>
/// <param name="Departments">Bereiche des Mandanten (<c>intCompDepID</c>): neue Id und ob der Bereich gelöscht ist.</param>
/// <param name="Contracts">Verträge (<c>intContractID</c>) mit ihren Textblöcken (<c>intContractDetailID</c>).</param>
/// <param name="MailTexts">Mailtexte (<c>intMailTextID</c>) mit ihren Textblöcken (<c>intMailTextDetailID</c>).</param>
public sealed record TemplateImportLookups(
    IReadOnlyDictionary<int, (Guid Id, bool IsDeleted)> Departments,
    IReadOnlyDictionary<int, TemplateImportGroup> Contracts,
    IReadOnlyDictionary<int, TemplateImportGroup> MailTexts);

/// <summary>Ergebnis der Übernahme der Druckvorlagen. Der Bericht nennt nur Schlüssel des Altsystems, keine Namen und keine Texte.</summary>
public sealed class TemplateImportReport
{
    public bool DryRun { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Druckvorlagen übernommen werden.</summary>
    public int LegacyCompanyId { get; init; }

    public int Source { get; set; }

    public int Imported { get; set; }

    public int ImportedAsDeleted { get; set; }

    /// <summary>Bereits bei einem früheren Lauf übernommen.</summary>
    public int Skipped { get; set; }

    public int Failed { get; set; }

    /// <summary>Alte Ids der in diesem Lauf übernommenen Vorlagen.</summary>
    public List<int> ImportedLegacyIds { get; } = [];

    /// <summary>Alte Ids der Vorlagen anderer Firmen des Altsystems; sie werden nicht übernommen.</summary>
    public List<int> OfOtherCompany { get; } = [];

    /// <summary>Alte Ids der Vorlagen, deren Bereich im neuen System fehlt; sie gelten für alle Bereiche.</summary>
    public List<int> WithUnknownDepartment { get; } = [];

    /// <summary>Alte Ids der Vorlagen, deren Bereich im neuen System gelöscht ist.</summary>
    public List<int> WithDeletedDepartment { get; } = [];

    /// <summary>Alte Ids der Vorlagen, deren «Anwendung» keinem Dokument zugeordnet werden konnte; sie gelten für alle Dokumente.</summary>
    public List<int> WithUnknownUsage { get; } = [];

    /// <summary>Alte Ids der Vorlagen, deren Vertrag nicht übernommen ist; ohne Vertrag übernommen.</summary>
    public List<int> WithUnknownContract { get; } = [];

    /// <summary>Alte Ids der Vorlagen, deren Textblock des Vertrags fehlt; ohne Textblock übernommen.</summary>
    public List<int> WithUnknownContractBlock { get; } = [];

    /// <summary>Alte Ids der Vorlagen, deren Mailtext nicht übernommen ist; ohne Mailtext übernommen.</summary>
    public List<int> WithUnknownMailText { get; } = [];

    /// <summary>Alte Ids der Vorlagen, deren Textblock des Mailtextes fehlt; ohne Textblock übernommen.</summary>
    public List<int> WithUnknownMailTextBlock { get; } = [];

    /// <summary>
    /// Alte Ids der Vorlagen, deren Dokument (<c>intTextDocumentID</c>) im neuen System fehlt
    /// (Befehl <c>text-documents</c>). Die alte Id des Dokuments steht an der Vorlage; ein
    /// späterer Lauf trägt die Verknüpfung nach.
    /// </summary>
    public List<int> WithDocumentNotLinked { get; } = [];

    /// <summary>Alte Ids der in diesem Lauf übernommenen Vorlagen, die mit ihrem Dokument verknüpft wurden.</summary>
    public List<int> DocumentsLinked { get; } = [];

    /// <summary>
    /// Alte Ids der bei einem früheren Lauf übernommenen Vorlagen, deren Dokument in diesem Lauf
    /// nachgetragen wurde.
    /// </summary>
    public List<int> DocumentsLinkedLater { get; } = [];

    /// <summary>
    /// Alte Ids der früher übernommenen Vorlagen ohne Dokument, die im neuen System inzwischen
    /// geändert wurden: Sie bleiben unberührt; das Dokument bitte in der Maske wählen.
    /// </summary>
    public List<int> DocumentsNotLinkedAfterChange { get; } = [];

    /// <summary>Alte Ids der Vorlagen, die mit einem gelöschten Dokument verknüpft wurden; es steht in der Maske nicht zur Auswahl.</summary>
    public List<int> WithDeletedDocument { get; } = [];

    /// <summary>Alte Ids der Vorlagen, deren Dateiname am Dokument unzulässig war und leer übernommen wurde.</summary>
    public List<int> FileNamesDropped { get; } = [];

    /// <summary>Alte Ids der Vorlagen, bei deren Dateinamen ein Pfad entfernt wurde.</summary>
    public List<int> FileNamePathsRemoved { get; } = [];

    /// <summary>
    /// Alte Ids der in diesem Lauf übernommenen Vorlagen, deren Texte (mindestens einer, in
    /// mindestens einer Sprache) RTF waren und in formatierten Text gewandelt wurden. Erhalten
    /// bleiben Zeichen, Absätze, Zeilenumbrüche, Tabulatoren, fett, kursiv, unterstrichen,
    /// Aufzählungen und Nummerierungen; was darüber hinaus verloren ging, steht in
    /// <see cref="FormattingLost"/>.
    /// </summary>
    public List<int> ConvertedFromRtf { get; } = [];

    /// <summary>
    /// Alte Ids der bei einem früheren Lauf übernommenen Vorlagen, deren Texte in diesem Lauf durch
    /// die neu gewandelten formatierten Texte ersetzt wurden (Formatierung nachgetragen).
    /// </summary>
    public List<int> FormattingAdded { get; } = [];

    /// <summary>
    /// Alte Ids der früher übernommenen Vorlagen, deren Texte von den neu gewandelten abweichen,
    /// die aber im neuen System seit der Übernahme geändert oder gelöscht wurden: Sie bleiben
    /// unberührt.
    /// </summary>
    public List<int> FormattingNotAddedAfterChange { get; } = [];

    /// <summary>Anzahl der früher übernommenen Vorlagen, deren Texte den neu gewandelten bereits entsprechen.</summary>
    public int FormattingUpToDate { get; set; }

    /// <summary>
    /// Je Vorlage, Text und Sprache, was beim Wandeln in formatierten Text verloren ging
    /// (Schriftart, Schriftgrösse, Farbe, Ausrichtung, Tabellenraster, Bilder). Genannt werden nur
    /// in diesem Lauf übernommene oder nachgetragene Vorlagen.
    /// </summary>
    public List<TemplateFormattingLoss> FormattingLost { get; } = [];

    /// <summary>
    /// Alte Ids der in diesem Lauf übernommenen oder nachgetragenen Vorlagen, deren Texte Bilder
    /// enthielten (z. B. Logos im Fusstext); die Bilder sind verloren.
    /// </summary>
    public List<int> WithLostPictures { get; } = [];

    /// <summary>Alte Ids der Vorlagen ohne Bezeichnung; ein Platzhalter steht an ihrer Stelle.</summary>
    public List<int> WithoutName { get; } = [];

    /// <summary>Alte Ids der Vorlagen, deren Bezeichnung gekürzt wurde.</summary>
    public List<int> NamesShortened { get; } = [];

    /// <summary>Alte Ids der Vorlagen, deren Bezeichnung um die alte Id ergänzt wurde, weil sie für Verwendung und Bereich schon vorkam.</summary>
    public List<int> NamesMadeUnique { get; } = [];

    /// <summary>Alte Ids der Vorlagen mit mehr Textzeilen als Sprachen; die Texte bitte prüfen.</summary>
    public List<int> AmbiguousTexts { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"tblTemplate: {Source} Quellzeilen (Firma {LegacyCompanyId} des Altsystems), {Imported} übernommen " +
        $"(davon {ImportedAsDeleted} als gelöscht), {Skipped} bereits vorhanden, {OfOtherCompany.Count} anderer Firmen ausgelassen, " +
        $"{DocumentsLinked.Count} mit ihrem Dokument verknüpft, bei {DocumentsLinkedLater.Count} früher übernommenen das Dokument nachgetragen, " +
        $"{WithDocumentNotLinked.Count} mit fehlendem Dokument, " +
        $"{ConvertedFromRtf.Count} mit aus RTF in formatierten Text gewandelten Texten; " +
        $"Formatierung bei früher übernommenen: {FormattingAdded.Count} nachgetragen, {FormattingUpToDate} bereits aktuell, " +
        $"{FormattingNotAddedAfterChange.Count} seither geändert und unberührt gelassen; " +
        $"{FormattingLost.Select(loss => loss.TemplateLegacyId).Distinct().Count()} mit Verlusten beim Wandeln " +
        $"(Schrift, Farbe, Ausrichtung, Tabelle, Bild), {WithLostPictures.Count} mit Bildern; {Failed} fehlgeschlagen" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>
/// Übernimmt die Druckvorlagen aus <c>tblTemplate</c> (Befehl <c>templates</c>).
/// </summary>
/// <remarks>
/// <para>
/// Gelesen wird <c>tblTemplate.json</c> aus dem Export-Ordner, nie eine Datenbank des
/// Altsystems. Der Lauf ist wiederholbar: Eine bereits übernommene Vorlage (erkannt an ihrer
/// alten Id) wird übersprungen; nachgetragen werden bei ihr einzig das Dokument und die
/// Formatierung der Texte (siehe unten). Im Altsystem gelöschte Zeilen (<c>dbStatus = 'D'</c>)
/// werden als gelöscht übernommen.
/// </para>
/// <para>
/// Bereich, Vertrag und Mailtext werden über ihre alte Id zugeordnet; die Befehle
/// <c>departments</c>, <c>contracts</c> und <c>mail-texts</c> müssen deshalb vorher gelaufen
/// sein. Fehlt ein Ziel, bleibt das Feld leer und der Bericht nennt die alte Id der Vorlage.
/// </para>
/// <para>
/// Das Dokument (<c>intTextDocumentID</c>) wird über die alte Id der Dokumente zugeordnet (Befehl
/// <c>text-documents</c>), auch ein gelöschtes. Fehlt es, bleibt seine alte Id an der Vorlage
/// stehen, und ein späterer Lauf trägt die Verknüpfung nach: bei nicht gelöschten Vorlagen ohne
/// Dokument, die seit der Übernahme im neuen System nicht geändert wurden. Eine inzwischen
/// geänderte Vorlage bleibt unberührt; der Bericht nennt ihre alte Id.
/// </para>
/// <para>
/// Die vier Texte sind im Altsystem RTF und werden in formatierten Text gewandelt
/// (<see cref="LegacyRtf.ToRichText"/>): Zeichen, Absätze, Zeilenumbrüche, Tabulatoren, fett,
/// kursiv, unterstrichen, Aufzählungen und Nummerierungen bleiben erhalten; Schriftart,
/// Schriftgrösse, Farbe, Ausrichtung, Tabellenraster und Bilder entfallen. Der Bericht nennt je
/// Vorlage, Text und Sprache, was verloren ging. Die Bezeichnung bleibt reiner Text
/// (<see cref="LegacyTextBlockText"/>).
/// </para>
/// <para>
/// Bei einer früher übernommenen Vorlage wird die Formatierung nachgetragen: Ihre vier Texte
/// werden durch die neu gewandelten ersetzt, wenn sie davon abweichen und die Vorlage im neuen
/// System seit der Übernahme nicht geändert wurde. Eine inzwischen geänderte oder gelöschte
/// Vorlage bleibt unberührt; der Bericht nennt ihre alte Id. Ein zweiter Lauf findet nichts mehr
/// nachzutragen.
/// </para>
/// </remarks>
public static class TemplateImport
{
    public const string Command = "templates";

    public const string SourceFile = "tblTemplate.json";

    /// <summary>Firma des Altsystems, wenn der Mandant mit keiner verknüpft ist.</summary>
    public const int DefaultLegacyCompanyId = 1;

    /// <summary>Bezeichnung einer Vorlage, die im Altsystem keine hat.</summary>
    public const string MissingNamePlaceholder = "(ohne Bezeichnung)";

    private const int AuditNameMaxLength = 100;
    private const int LanguageCount = 4;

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

        IReadOnlyList<LegacyTemplateRow> rows;
        try
        {
            var directory = Path.GetFullPath(exportDirectory);
            rows = TextBlockImport.ReadFile(Path.Combine(directory, SourceFile), SourceFile, LegacyTemplateRow.Parse);
        }
        catch (InvalidDataException exception)
        {
            // Abbruch, bevor etwas gespeichert wurde: Datei fehlt oder ist unlesbar.
            await Console.Error.WriteLineAsync("Abbruch: " + exception.Message);
            return ExitAborted;
        }

        var systemContext = services.GetRequiredService<SystemAdminDbContext>();
        var quotationContext = services.GetRequiredService<QuotationDbContext>();
        var documentContext = services.GetRequiredService<DocumentDbContext>();

        // Enthält der Export mehrere Firmen, gilt die Firma des Altsystems, die an der Firma des
        // Mandanten steht (seit dem Befehl «identity»), sonst Firma 1.
        var companyKey = Helios.Shared.Domain.Primitives.TenantId.From(tenantId);
        var company = await systemContext.Companies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == companyKey, cancellationToken);
        var legacyCompanyId = company?.LegacyId ?? DefaultLegacyCompanyId;

        var lookups = new TemplateImportLookups(
            await LoadDepartmentsAsync(systemContext, tenantId, cancellationToken),
            await LoadContractsAsync(quotationContext, tenantId, cancellationToken),
            await LoadMailTextsAsync(quotationContext, tenantId, cancellationToken));

        var report = await ImportAsync(documentContext, rows, lookups, tenantId, legacyCompanyId, dryRun, cancellationToken);
        if (company?.LegacyId is null)
        {
            report.Issues.Insert(
                0,
                $"Der Mandant {tenantId} ist mit keiner Firma des Altsystems verknüpft; übernommen wurde die Firma {DefaultLegacyCompanyId}.");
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

    /// <summary>Übernimmt die gelesenen Zeilen in den Mandanten. Speichert nur, wenn es kein Probelauf ist.</summary>
    public static async Task<TemplateImportReport> ImportAsync(
        DocumentDbContext context,
        IReadOnlyList<LegacyTemplateRow> rows,
        TemplateImportLookups lookups,
        Guid tenantId,
        int legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(lookups);

        var report = new TemplateImportReport
        {
            DryRun = dryRun,
            TenantId = tenantId,
            LegacyCompanyId = legacyCompanyId,
            Source = rows.Count,
        };

        var templates = context.Set<Template>();
        var existing = await templates
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(template => template.TenantId == tenantId)
            .Select(template => new
            {
                template.LegacyId,
                template.IsDeleted,
                template.Usage,
                template.DepartmentId,
                template.NameKey,
            })
            .ToListAsync(cancellationToken);

        var alreadyImported = existing
            .Where(entry => entry.LegacyId is not null)
            .Select(entry => entry.LegacyId!.Value)
            .ToHashSet();

        // Die Dokumente des Mandanten nach ihrer alten Id (dasselbe Modul, derselbe Kontext).
        var documents = await LoadTextDocumentsAsync(context, tenantId, cancellationToken);

        // Früher übernommene Vorlagen (auch gelöschte), nach ihrer alten Id. Sie werden verfolgt
        // geladen, damit das Nachtragen (Dokument, Formatierung der Texte) gespeichert wird.
        var earlierTemplates = (await templates
                .IgnoreQueryFilters()
                .Where(template => template.TenantId == tenantId && template.LegacyId != null)
                .ToListAsync(cancellationToken))
            .ToDictionary(template => template.LegacyId!.Value);

        // Bezeichnungen der aktiven Vorlagen je Verwendung und Bereich: Sie sind eindeutig.
        var activeNames = existing
            .Where(entry => !entry.IsDeleted)
            .Select(entry => (entry.Usage, entry.DepartmentId, entry.NameKey))
            .ToHashSet();

        var seen = new HashSet<int>();
        foreach (var row in rows.OrderBy(row => row.Id))
        {
            if (!seen.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Vorlage {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (row.CompanyId != legacyCompanyId)
            {
                report.OfOtherCompany.Add(row.Id);
                continue;
            }

            if (alreadyImported.Contains(row.Id))
            {
                report.Skipped++;
                if (earlierTemplates.TryGetValue(row.Id, out var earlier))
                {
                    // Das Dokument: bei nicht gelöschten Vorlagen, bei denen es noch nicht verknüpft ist.
                    if (!earlier.IsDeleted && earlier.TextDocumentId is null && earlier.LegacyTextDocumentId is not null)
                    {
                        LinkLater(earlier, row, documents, report);
                    }

                    AddFormattingLater(earlier, row, report);
                }

                continue;
            }

            // Befunde zu dieser Zeile zählen erst, wenn feststeht, dass sie übernommen wird.
            var findings = new TemplateImportReport();
            var settings = ToSettings(row, lookups, documents, activeNames, findings);

            Template template;
            try
            {
                template = Template.Create(
                    TemplateId.New(),
                    settings,
                    row.Id,
                    row.TextDocumentId is > 0 ? row.TextDocumentId : null);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Vorlage {row.Id}: {exception.Message}");
                continue;
            }

            Merge(report, findings);

            template.SetTenant(tenantId);
            template.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                template.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                template.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.ImportedAsDeleted++;
            }
            else
            {
                activeNames.Add((template.Usage, template.DepartmentId, template.NameKey));
            }

            report.Imported++;
            report.ImportedLegacyIds.Add(row.Id);
            await templates.AddAsync(template, cancellationToken);
        }

        AddSummaryIssues(report);

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>Die Angaben einer Zeile des Altsystems als Angaben der Vorlage; Befunde werden in <paramref name="findings"/> notiert.</summary>
    private static TemplateSettings ToSettings(
        LegacyTemplateRow row,
        TemplateImportLookups lookups,
        Dictionary<int, (Guid Id, bool IsDeleted)> documents,
        HashSet<(TemplateUsage Usage, Guid? DepartmentId, string NameKey)> activeNames,
        TemplateImportReport findings)
    {
        // Bereich: 0 oder leer heisst «alle Bereiche».
        Guid? departmentId = null;
        if (row.DepartmentId is > 0)
        {
            if (lookups.Departments.TryGetValue(row.DepartmentId.Value, out var department))
            {
                departmentId = department.Id;
                if (department.IsDeleted)
                {
                    findings.WithDeletedDepartment.Add(row.Id);
                }
            }
            else
            {
                findings.WithUnknownDepartment.Add(row.Id);
            }
        }

        // Verwendung: 0 oder leer heisst «alle Dokumente».
        var usage = TemplateUsage.General;
        if (row.SchemaTableId is > 0 && !TemplateUsageCodes.TryFromLegacy(row.SchemaTableName, row.SchemaContextName, out usage))
        {
            findings.WithUnknownUsage.Add(row.Id);
            findings.Issues.Add(
                $"Vorlage {row.Id}: «Anwendung» {row.SchemaTableId} (xst_SchemaTable) ist weder Offerte noch Auftrag noch Rechnung; " +
                "als «alle Dokumente» übernommen.");
        }

        var (contractId, contractBlockId) = Resolve(
            row.ContractId,
            row.ContractDetailId,
            lookups.Contracts,
            () => findings.WithUnknownContract.Add(row.Id),
            () => findings.WithUnknownContractBlock.Add(row.Id));
        var (mailTextId, mailTextBlockId) = Resolve(
            row.MailTextId,
            row.MailTextDetailId,
            lookups.MailTexts,
            () => findings.WithUnknownMailText.Add(row.Id),
            () => findings.WithUnknownMailTextBlock.Add(row.Id));

        // Dokument: 0 oder leer heisst «kein Dokument». Fehlt es im neuen System, bleibt seine
        // alte Id an der Vorlage stehen; ein späterer Lauf trägt die Verknüpfung nach.
        Guid? textDocumentId = null;
        if (row.TextDocumentId is > 0)
        {
            if (documents.TryGetValue(row.TextDocumentId.Value, out var document))
            {
                textDocumentId = document.Id;
                findings.DocumentsLinked.Add(row.Id);
                if (document.IsDeleted)
                {
                    findings.WithDeletedDocument.Add(row.Id);
                }
            }
            else
            {
                findings.WithDocumentNotLinked.Add(row.Id);
            }
        }

        // Die vier Texte werden formatierter Text; die Bezeichnung bleibt reiner Text.
        var converted = ConvertedTexts.Of(row);
        if (converted.All().Any(entry => entry.Texts.WasRtf))
        {
            findings.ConvertedFromRtf.Add(row.Id);
        }

        NoteLosses(row, converted, findings);

        if (row.MaxTextRows > LanguageCount)
        {
            findings.AmbiguousTexts.Add(row.Id);
        }

        var name = ToName(row, usage, departmentId, activeNames, findings);

        return new TemplateSettings(
            departmentId,
            name,
            usage,
            ToFileName(row, findings),
            contractId,
            contractBlockId,
            mailTextId,
            mailTextBlockId,
            textDocumentId,
            ToStoredTexts(converted.Body),
            ToStoredTexts(converted.Advertisement),
            ToStoredTexts(converted.Footer),
            ToStoredTexts(converted.Closing));
    }

    /// <summary>
    /// Trägt bei einer früher übernommenen Vorlage die Formatierung nach: Ihre vier Texte werden
    /// durch die neu gewandelten formatierten Texte ersetzt, wenn sie davon abweichen und die
    /// Vorlage im neuen System seit der Übernahme nicht geändert wurde.
    /// </summary>
    /// <remarks>
    /// Vor dem ersten Lauf mit formatierten Texten hat eine Migration den bisherigen reinen Text
    /// in Absätze gestellt, ohne die Änderungs-Angaben zu berühren. Entsprechen die gespeicherten
    /// Texte bereits den neu gewandelten (z. B. weil die Quelle nie formatiert war oder ein
    /// früherer Lauf nachgetragen hat), geschieht nichts: Ein zweiter Lauf ändert nichts.
    /// </remarks>
    private static void AddFormattingLater(Template template, LegacyTemplateRow row, TemplateImportReport report)
    {
        var converted = ConvertedTexts.Of(row);
        var body = ToStoredTexts(converted.Body);
        var advertisement = ToStoredTexts(converted.Advertisement);
        var footer = ToStoredTexts(converted.Footer);
        var closing = ToStoredTexts(converted.Closing);

        if (SameTexts(body, template.GetBody())
            && SameTexts(advertisement, template.GetAdvertisement())
            && SameTexts(footer, template.GetFooter())
            && SameTexts(closing, template.GetClosing()))
        {
            report.FormattingUpToDate++;
            return;
        }

        if (!IsUntouchedSinceImport(template, row.Stamp))
        {
            report.FormattingNotAddedAfterChange.Add(row.Id);
            return;
        }

        try
        {
            template.ReplaceTexts(body, advertisement, footer, closing);
        }
        catch (DomainException exception)
        {
            report.Failed++;
            report.Issues.Add($"Vorlage {row.Id}: Formatierung nicht nachgetragen. {exception.Message}");
            return;
        }

        report.FormattingAdded.Add(row.Id);
        NoteLosses(row, converted, report);
    }

    /// <summary>Die vier Texte einer Zeile des Altsystems, in formatierten Text gewandelt.</summary>
    private sealed record ConvertedTexts(
        LegacyTextBlockRichTexts Body,
        LegacyTextBlockRichTexts Advertisement,
        LegacyTextBlockRichTexts Footer,
        LegacyTextBlockRichTexts Closing)
    {
        public static ConvertedTexts Of(LegacyTemplateRow row) =>
            new(row.Body.ToRichTexts(), row.Advertisement.ToRichTexts(), row.Footer.ToRichTexts(), row.Closing.ToRichTexts());

        /// <summary>Bezeichnung des Textes (wie in der Maske) und seine Sprachen, in fester Reihenfolge.</summary>
        public IEnumerable<(string Name, LegacyTextBlockRichTexts Texts)> All()
        {
            yield return ("Haupttext", Body);
            yield return ("Werbetext", Advertisement);
            yield return ("Fusstext", Footer);
            yield return ("Grussformel", Closing);
        }
    }

    /// <summary>
    /// Die gewandelten Sprachen eines Textes in der Form, in der eine Vorlage sie speichert
    /// (<see cref="Template.NormalizeText"/>). Nur so lassen sich die gespeicherten Texte mit den
    /// neu gewandelten vergleichen.
    /// </summary>
    private static TemplateTexts ToStoredTexts(LegacyTextBlockRichTexts converted) =>
        new(
            Template.NormalizeText(converted.De.RichText),
            Template.NormalizeText(converted.Fr.RichText),
            Template.NormalizeText(converted.It.RichText),
            Template.NormalizeText(converted.En.RichText));

    private static bool SameTexts(TemplateTexts left, TemplateTexts right) =>
        left.De == right.De && left.Fr == right.Fr && left.It == right.It && left.En == right.En;

    /// <summary>
    /// Hält je Text und Sprache fest, was beim Wandeln verloren ging, und ob die Texte Bilder
    /// enthielten.
    /// </summary>
    private static void NoteLosses(LegacyTemplateRow row, ConvertedTexts converted, TemplateImportReport findings)
    {
        foreach (var (name, texts) in converted.All())
        {
            foreach (var (language, text) in texts.ByLanguage())
            {
                if (text.LostFormatting.Count > 0)
                {
                    findings.FormattingLost.Add(new TemplateFormattingLoss(row.Id, name, language, text.LostFormatting));
                }
            }
        }

        // Zusätzlich zur Angabe des Wandlers gilt die bisherige Erkennung am RTF selbst.
        var sources = new[] { row.Body, row.Advertisement, row.Footer, row.Closing };
        if (converted.All().Any(entry => entry.Texts.HadPictures) || sources.Any(ContainsPicture))
        {
            findings.WithLostPictures.Add(row.Id);
        }
    }

    /// <summary>
    /// Trägt bei einer früher übernommenen Vorlage das Dokument nach. Wurde die Vorlage im neuen
    /// System inzwischen geändert, bleibt sie unberührt: Der Benutzer hat das Feld gesehen und
    /// vielleicht bewusst leer gelassen.
    /// </summary>
    private static void LinkLater(
        Template template,
        LegacyTemplateRow row,
        Dictionary<int, (Guid Id, bool IsDeleted)> documents,
        TemplateImportReport report)
    {
        if (template.LegacyTextDocumentId is not { } legacyDocumentId
            || !documents.TryGetValue(legacyDocumentId, out var document))
        {
            report.WithDocumentNotLinked.Add(row.Id);
            return;
        }

        if (!IsUntouchedSinceImport(template, row.Stamp))
        {
            report.DocumentsNotLinkedAfterChange.Add(row.Id);
            return;
        }

        template.LinkTextDocument(document.Id);
        report.DocumentsLinkedLater.Add(row.Id);
        if (document.IsDeleted)
        {
            report.WithDeletedDocument.Add(row.Id);
        }
    }

    /// <summary>
    /// Die Vorlage trägt noch die Änderungs-Angaben der Übernahme: keine, die des Altsystems oder
    /// die eines früheren Laufs dieses Werkzeugs (wie bei der Übernahme der Benutzer).
    /// </summary>
    private static bool IsUntouchedSinceImport(Template template, LegacyStamp stamp)
    {
        var modifiedBy = template.ModifiedBy;
        if (string.IsNullOrWhiteSpace(modifiedBy)
            || modifiedBy.StartsWith(LegacyJson.LegacyUserPrefix, StringComparison.Ordinal)
            || string.Equals(modifiedBy, ImportUser.Name, StringComparison.Ordinal))
        {
            return true;
        }

        // Ein Export mit Namen statt Ids (strUpdatedByName): unverändert ist die Vorlage, wenn
        // sie noch genau die Änderungs-Angaben des Altsystems trägt.
        return stamp.UpdatedAt is not null
            && string.Equals(modifiedBy, Limit(stamp.UpdatedBy), StringComparison.Ordinal)
            && template.ModifiedAt == ToOffset(stamp.UpdatedAt);
    }

    /// <summary>
    /// Gruppe und Textblock (Vertrag oder Mailtext) über ihre alten Ids. 0 oder leer heisst
    /// «keine Auswahl». Ein Textblock ohne übernommene Gruppe entfällt.
    /// </summary>
    private static (Guid? GroupId, Guid? BlockId) Resolve(
        int? legacyGroupId,
        int? legacyBlockId,
        IReadOnlyDictionary<int, TemplateImportGroup> groups,
        Action groupUnknown,
        Action blockUnknown)
    {
        if (legacyGroupId is not > 0)
        {
            if (legacyBlockId is > 0)
            {
                blockUnknown();
            }

            return (null, null);
        }

        if (!groups.TryGetValue(legacyGroupId.Value, out var group))
        {
            groupUnknown();
            return (null, null);
        }

        if (legacyBlockId is not > 0)
        {
            return (group.Id, null);
        }

        if (group.Blocks.TryGetValue(legacyBlockId.Value, out var blockId))
        {
            return (group.Id, blockId);
        }

        blockUnknown();
        return (group.Id, null);
    }

    /// <summary>
    /// Einzeilige Bezeichnung: RTF entfällt, zu lange Bezeichnungen werden gekürzt, eine fehlende
    /// wird durch den Platzhalter ersetzt. Kommt sie unter den aktiven Vorlagen für Verwendung
    /// und Bereich schon vor, wird die alte Id angehängt.
    /// </summary>
    private static string ToName(
        LegacyTemplateRow row,
        TemplateUsage usage,
        Guid? departmentId,
        HashSet<(TemplateUsage Usage, Guid? DepartmentId, string NameKey)> activeNames,
        TemplateImportReport findings)
    {
        var name = Template.NormalizeName(LegacyTextBlockText.ToPlainText(row.Description));
        if (name.Length == 0)
        {
            findings.WithoutName.Add(row.Id);
            name = MissingNamePlaceholder;
        }

        if (name.Length > Template.NameMaxLength)
        {
            findings.NamesShortened.Add(row.Id);
            name = name[..Template.NameMaxLength].TrimEnd();
        }

        if (!row.IsDeleted && activeNames.Contains((usage, departmentId, Template.NormalizeNameKey(name))))
        {
            findings.NamesMadeUnique.Add(row.Id);
            var suffix = $" ({row.Id.ToString(CultureInfo.InvariantCulture)})";
            var keep = Math.Min(name.Length, Template.NameMaxLength - suffix.Length);
            name = name[..keep].TrimEnd() + suffix;
        }

        return name;
    }

    /// <summary>
    /// Dateiname der Berichtsdatei aus dem verknüpften Dokument, ohne Pfad. Ein Name, der auch
    /// danach unzulässig ist, wird leer übernommen.
    /// </summary>
    private static string ToFileName(LegacyTemplateRow row, TemplateImportReport findings)
    {
        var fileName = (row.DocumentFileName ?? string.Empty).Trim();
        if (fileName.Length == 0 || Template.IsValidFileName(fileName))
        {
            return fileName;
        }

        var lastSeparator = fileName.LastIndexOfAny(['\\', '/']);
        var withoutPath = lastSeparator >= 0 ? fileName[(lastSeparator + 1)..].Trim() : fileName;
        if (lastSeparator >= 0 && withoutPath.Length > 0 && Template.IsValidFileName(withoutPath))
        {
            findings.FileNamePathsRemoved.Add(row.Id);
            return withoutPath;
        }

        findings.FileNamesDropped.Add(row.Id);
        return string.Empty;
    }

    /// <summary>Mindestens eine Sprache liegt als RTF mit einem eingebetteten Bild vor.</summary>
    private static bool ContainsPicture(LegacyTextBlockTexts texts) =>
        new[] { texts.De, texts.Fr, texts.It, texts.En }.Any(text =>
            LegacyTextBlockText.IsRtf(text)
            && (text!.Contains(@"\pict", StringComparison.Ordinal) || text.Contains(@"\object", StringComparison.Ordinal)));

    private static void Merge(TemplateImportReport report, TemplateImportReport findings)
    {
        report.WithUnknownDepartment.AddRange(findings.WithUnknownDepartment);
        report.WithDeletedDepartment.AddRange(findings.WithDeletedDepartment);
        report.WithUnknownUsage.AddRange(findings.WithUnknownUsage);
        report.WithUnknownContract.AddRange(findings.WithUnknownContract);
        report.WithUnknownContractBlock.AddRange(findings.WithUnknownContractBlock);
        report.WithUnknownMailText.AddRange(findings.WithUnknownMailText);
        report.WithUnknownMailTextBlock.AddRange(findings.WithUnknownMailTextBlock);
        report.WithDocumentNotLinked.AddRange(findings.WithDocumentNotLinked);
        report.DocumentsLinked.AddRange(findings.DocumentsLinked);
        report.WithDeletedDocument.AddRange(findings.WithDeletedDocument);
        report.FileNamesDropped.AddRange(findings.FileNamesDropped);
        report.FileNamePathsRemoved.AddRange(findings.FileNamePathsRemoved);
        report.ConvertedFromRtf.AddRange(findings.ConvertedFromRtf);
        report.FormattingLost.AddRange(findings.FormattingLost);
        report.WithLostPictures.AddRange(findings.WithLostPictures);
        report.WithoutName.AddRange(findings.WithoutName);
        report.NamesShortened.AddRange(findings.NamesShortened);
        report.NamesMadeUnique.AddRange(findings.NamesMadeUnique);
        report.AmbiguousTexts.AddRange(findings.AmbiguousTexts);
        report.Issues.AddRange(findings.Issues);
    }

    private static void AddSummaryIssues(TemplateImportReport report)
    {
        void Add(string text, IReadOnlyCollection<int> legacyIds)
        {
            if (legacyIds.Count > 0)
            {
                report.Issues.Add($"{text} (Alt-Ids): {string.Join(", ", legacyIds.Select(id => id.ToString(CultureInfo.InvariantCulture)))}.");
            }
        }

        Add(
            "Texte aus RTF in formatierten Text gewandelt (fett, kursiv, unterstrichen, Aufzählungen und Nummerierungen bleiben erhalten) – Vorlagen",
            report.ConvertedFromRtf);
        Add("Formatierung der Texte bei früher übernommenen Vorlagen nachgetragen – Vorlagen", report.FormattingAdded);
        Add(
            "Seit der Übernahme im neuen System geändert oder gelöscht, Texte unberührt gelassen (Formatierung nicht nachgetragen) – Vorlagen",
            report.FormattingNotAddedAfterChange);

        // Je Art des Verlusts die betroffenen Vorlagen; je Vorlage, Text und Sprache steht es im Bericht (FormattingLost).
        foreach (var kind in report.FormattingLost.SelectMany(loss => loss.Lost).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList())
        {
            Add(
                $"Beim Wandeln in formatierten Text verloren: {kind} – Vorlagen",
                report.FormattingLost
                    .Where(loss => loss.Lost.Contains(kind, StringComparer.Ordinal))
                    .Select(loss => loss.TemplateLegacyId)
                    .Distinct()
                    .Order()
                    .ToList());
        }

        Add("Bilder in den Texten (z. B. Logos im Fusstext) verloren – Vorlagen", report.WithLostPictures);
        Add("Bereich im neuen System nicht vorhanden (Befehl «departments»), Vorlage gilt für alle Bereiche – Vorlagen", report.WithUnknownDepartment);
        Add("Bereich im neuen System gelöscht – Vorlagen", report.WithDeletedDepartment);
        Add("Vertrag nicht übernommen (Befehl «contracts»), ohne Vertrag übernommen – Vorlagen", report.WithUnknownContract);
        Add("Textblock des Vertrags nicht gefunden, ohne Textblock übernommen – Vorlagen", report.WithUnknownContractBlock);
        Add("Mailtext nicht übernommen (Befehl «mail-texts»), ohne Mailtext übernommen – Vorlagen", report.WithUnknownMailText);
        Add("Textblock des Mailtextes nicht gefunden, ohne Textblock übernommen – Vorlagen", report.WithUnknownMailTextBlock);
        Add("Dokument nicht übernommen (Befehl «text-documents»), seine alte Id steht an der Vorlage – Vorlagen", report.WithDocumentNotLinked);
        Add("Dokument bei früher übernommenen Vorlagen nachgetragen – Vorlagen", report.DocumentsLinkedLater);
        Add("Seit der Übernahme im neuen System geändert, Dokument nicht nachgetragen (bitte in der Maske wählen) – Vorlagen", report.DocumentsNotLinkedAfterChange);
        Add("Mit einem gelöschten Dokument verknüpft, in der Maske «(nicht verfügbar)» – Vorlagen", report.WithDeletedDocument);
        Add("Dateiname am Dokument unzulässig, leer übernommen – Vorlagen", report.FileNamesDropped);
        Add("Pfad aus dem Dateinamen entfernt – Vorlagen", report.FileNamePathsRemoved);
        Add("Ohne Bezeichnung, Platzhalter eingesetzt – Vorlagen", report.WithoutName);
        Add("Bezeichnung gekürzt – Vorlagen", report.NamesShortened);
        Add("Bezeichnung kam für Verwendung und Bereich schon vor, alte Id angehängt – Vorlagen", report.NamesMadeUnique);
        Add("Mehr Textzeilen als Sprachen im Altsystem, Texte bitte prüfen – Vorlagen", report.AmbiguousTexts);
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

    /// <summary>
    /// Die Dokumente des Mandanten nach ihrer alten Id (<c>intTextDocumentID</c>): neue Id und ob
    /// das Dokument oder seine Gruppe gelöscht ist.
    /// </summary>
    private static async Task<Dictionary<int, (Guid Id, bool IsDeleted)>> LoadTextDocumentsAsync(
        DocumentDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        // Eine Gruppe wird immer mit allen ihren Dokumenten geladen, auch den gelöschten.
        var groups = await context.Set<TextDocumentGroup>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(group => group.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var result = new Dictionary<int, (Guid Id, bool IsDeleted)>();
        foreach (var group in groups)
        {
            foreach (var document in group.Documents)
            {
                if (document.LegacyId is not { } legacyId)
                {
                    continue;
                }

                // Sollte eine alte Id mehrfach vorkommen, gilt das nicht gelöschte Dokument.
                var isDeleted = group.IsDeleted || document.IsDeleted;
                if (!result.TryGetValue(legacyId, out var known) || (known.IsDeleted && !isDeleted))
                {
                    result[legacyId] = (document.Id.Value, isDeleted);
                }
            }
        }

        return result;
    }

    /// <summary>Die Verträge des Mandanten (auch gelöschte) mit ihren Textblöcken, nach der alten Id.</summary>
    private static async Task<Dictionary<int, TemplateImportGroup>> LoadContractsAsync(
        QuotationDbContext quotationContext,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var contracts = await quotationContext.Set<Contract>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(contract => contract.TenantId == tenantId && contract.LegacyId != null)
            .ToListAsync(cancellationToken);

        var result = new Dictionary<int, TemplateImportGroup>();

        // Sollte eine alte Id mehrfach vorkommen, gilt der nicht gelöschte Vertrag.
        foreach (var contract in contracts.OrderBy(contract => contract.IsDeleted))
        {
            var blocks = new Dictionary<int, Guid>();
            foreach (var block in contract.Blocks)
            {
                if (block.LegacyId is { } legacyBlockId)
                {
                    blocks.TryAdd(legacyBlockId, block.Id.Value);
                }
            }

            result.TryAdd(contract.LegacyId!.Value, new TemplateImportGroup(contract.Id.Value, blocks));
        }

        return result;
    }

    /// <summary>Die Mailtexte des Mandanten (auch gelöschte) mit ihren Textblöcken, nach der alten Id.</summary>
    private static async Task<Dictionary<int, TemplateImportGroup>> LoadMailTextsAsync(
        QuotationDbContext quotationContext,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var mailTexts = await quotationContext.Set<MailText>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(mailText => mailText.TenantId == tenantId && mailText.LegacyId != null)
            .ToListAsync(cancellationToken);

        var result = new Dictionary<int, TemplateImportGroup>();

        // Sollte eine alte Id mehrfach vorkommen, gilt der nicht gelöschte Mailtext.
        foreach (var mailText in mailTexts.OrderBy(mailText => mailText.IsDeleted))
        {
            var blocks = new Dictionary<int, Guid>();
            foreach (var block in mailText.Blocks)
            {
                if (block.LegacyId is { } legacyBlockId)
                {
                    blocks.TryAdd(legacyBlockId, block.Id.Value);
                }
            }

            result.TryAdd(mailText.LegacyId!.Value, new TemplateImportGroup(mailText.Id.Value, blocks));
        }

        return result;
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= AuditNameMaxLength ? value : value[..AuditNameMaxLength];
}
