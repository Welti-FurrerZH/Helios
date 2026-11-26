using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Ein Text der Mail, der beim Umwandeln in formatierten Text Formatierung verloren hat. Fett,
/// kursiv, unterstrichen, Aufzählungen und Nummerierungen bleiben erhalten und stehen hier nicht.
/// </summary>
/// <param name="BlockLegacyId">Alte Id des Textblocks (<c>intMailTextDetailID</c>).</param>
/// <param name="Language">Sprache des Textes.</param>
/// <param name="Lost">Arten der verlorenen Formatierung, z. B. «Schriftfarbe».</param>
public sealed record MailTextFormattingLoss(int BlockLegacyId, string Language, IReadOnlyList<string> Lost);

/// <summary>Platzhalter eines Textes, die der Mailversand des Altsystems nicht ersetzt.</summary>
/// <param name="BlockLegacyId">Alte Id des Textblocks (<c>intMailTextDetailID</c>).</param>
/// <param name="Language">Sprache des Textes.</param>
/// <param name="Names">Namen der Platzhalter ohne Klammern.</param>
public sealed record MailTextUnknownPlaceholders(int BlockLegacyId, string Language, IReadOnlyList<string> Names);

/// <summary>
/// Platzhalter eines Textes der Mail, die durch Formatierung zerrissen sind (nur ein Teil des
/// Platzhalters ist z. B. fett). Der Mailversand ersetzt sie nicht; in der Maske bitte die
/// Auszeichnung auf den ganzen Platzhalter legen oder entfernen.
/// </summary>
/// <param name="BlockLegacyId">Alte Id des Textblocks (<c>intMailTextDetailID</c>).</param>
/// <param name="Language">Sprache des Textes.</param>
/// <param name="Names">Namen der Platzhalter ohne Klammern.</param>
public sealed record MailTextSplitPlaceholders(int BlockLegacyId, string Language, IReadOnlyList<string> Names);

/// <summary>
/// Ergebnis der Übernahme der Mailtexte. Der Bericht nennt nur Schlüssel des Altsystems und die
/// Namen von Platzhaltern, keine Texte.
/// </summary>
public sealed class MailTextImportReport
{
    public string Table { get; init; } = string.Empty;

    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Mailtexte übernommen werden.</summary>
    public int LegacyCompanyId { get; init; }

    public int SourceGroups { get; set; }

    public int SourceBlocks { get; set; }

    public int ImportedGroups { get; set; }

    public int ImportedGroupsAsDeleted { get; set; }

    public int ImportedBlocks { get; set; }

    public int ImportedBlocksAsDeleted { get; set; }

    /// <summary>
    /// Gruppen, die bei einem früheren Lauf übernommen wurden (samt ihren Textblöcken). Sie werden
    /// nicht noch einmal übernommen; nachgetragen wird nur die Formatierung der Texte ihrer
    /// Textblöcke (<see cref="BackfilledLegacyIds"/>).
    /// </summary>
    public int SkippedGroups { get; set; }

    /// <summary>Zeilen anderer Firmen des Altsystems; sie werden nicht übernommen.</summary>
    public int SkippedOtherCompany { get; set; }

    /// <summary>Textblöcke, deren Gruppe in den Quelldaten der Firma fehlt; sie werden nicht übernommen.</summary>
    public int OrphanBlocks { get; set; }

    public int Failed { get; set; }

    /// <summary>Alte Ids der in diesem Lauf übernommenen Gruppen.</summary>
    public List<int> ImportedLegacyIds { get; } = [];

    /// <summary>Alte Ids der in diesem Lauf übernommenen Textblöcke.</summary>
    public List<int> ImportedBlockLegacyIds { get; } = [];

    /// <summary>
    /// Alte Ids der in diesem Lauf übernommenen Textblöcke, deren Text (in mindestens einer
    /// Sprache) im Altsystem RTF oder HTML war. Er ist als formatierter Text übernommen: Zeichen,
    /// Absätze, Zeilenumbrüche, Tabulatoren, fett, kursiv, unterstrichen, Aufzählungen und
    /// Nummerierungen bleiben erhalten.
    /// </summary>
    public List<int> ConvertedBlockLegacyIds { get; } = [];

    /// <summary>
    /// Je Textblock und Sprache, was der Text bei der Umwandlung verloren hat (Schriftart,
    /// Schriftgrösse, Schriftfarbe, Ausrichtung, Tabellenraster, Bilder) – für die in diesem Lauf
    /// übernommenen und für die nachgetragenen Texte.
    /// </summary>
    public List<MailTextFormattingLoss> FormattingLost { get; } = [];

    /// <summary>Platzhalter, die im Altsystem niemand ersetzt (Tippfehler oder eigene Erfindung).</summary>
    public List<MailTextUnknownPlaceholders> UnknownPlaceholders { get; } = [];

    /// <summary>
    /// Platzhalter, die im formatierten Text durch Auszeichnung zerrissen sind und deshalb beim
    /// Versand nicht ersetzt werden – für die in diesem Lauf übernommenen und für die
    /// nachgetragenen Texte. (Auch das Altsystem fand solche Platzhalter im HTML der Mail nicht.)
    /// </summary>
    public List<MailTextSplitPlaceholders> SplitPlaceholders { get; } = [];

    /// <summary>Alle Platzhalter, die in den übernommenen Texten vorkommen, mit der Anzahl Texte.</summary>
    public SortedDictionary<string, int> PlaceholderUse { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Alte Ids der bereits vorhandenen Gruppen, bei denen in diesem Lauf die Formatierung
    /// mindestens eines Textes nachgetragen wurde.
    /// </summary>
    public List<int> BackfilledLegacyIds { get; } = [];

    /// <summary>
    /// Alte Ids der Textblöcke, deren Text in diesem Lauf durch den neu gewandelten (formatierten)
    /// Text ersetzt wurde.
    /// </summary>
    public List<int> BackfilledBlockLegacyIds { get; } = [];

    /// <summary>
    /// Alte Ids der bereits vorhandenen Gruppen, die im neuen System geändert wurden und deshalb
    /// unberührt bleiben, obwohl mindestens ein Text vom neu gewandelten abweicht.
    /// </summary>
    public List<int> NotBackfilledChangedLegacyIds { get; } = [];

    /// <summary>Alte Ids der Textblöcke dieser Gruppen, deren Text vom neu gewandelten abweicht.</summary>
    public List<int> NotBackfilledChangedBlockLegacyIds { get; } = [];

    /// <summary>
    /// Alte Ids der Textblöcke unveränderter Gruppen, bei denen das Nachtragen nicht möglich war
    /// (der formatierte Text ist zu lang, oder der Text ist im Altsystem inzwischen leer). Der
    /// Grund steht in <see cref="Issues"/>.
    /// </summary>
    public List<int> BackfillFailedBlockLegacyIds { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Table}: {SourceGroups} Gruppen und {SourceBlocks} Textblöcke in der Quelle, " +
        $"{ImportedGroups} Gruppen übernommen (davon {ImportedGroupsAsDeleted} als gelöscht), " +
        $"{ImportedBlocks} Textblöcke übernommen (davon {ImportedBlocksAsDeleted} als gelöscht), " +
        $"{SkippedGroups} Gruppen bereits vorhanden: bei {BackfilledLegacyIds.Count} die Formatierung von " +
        $"{BackfilledBlockLegacyIds.Count} Textblöcken nachgetragen, {NotBackfilledChangedLegacyIds.Count} unberührt gelassen, " +
        $"weil im neuen System geändert ({NotBackfilledChangedBlockLegacyIds.Count} Textblöcke weichen ab), " +
        $"{BackfillFailedBlockLegacyIds.Count} Textblöcke nicht nachgetragen; " +
        $"{SkippedOtherCompany} Zeilen anderer Firmen ausgelassen, {OrphanBlocks} Textblöcke ohne Gruppe, " +
        $"{FormattingLost.Count} Texte mit verlorener Formatierung (z. B. Schriftfarbe), " +
        $"{SplitPlaceholders.Count} Texte mit zerrissenen Platzhaltern, " +
        $"{Failed} fehlgeschlagen{(DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty)}";
}

/// <summary>Zeile aus <c>tblMailText.json</c> (Export: <c>exports/mail-texts.tblMailText.sql</c>).</summary>
public sealed record LegacyMailTextRow(
    int Id,
    int? SortOrder,
    string? Description,
    int? DaysBack,
    decimal? DiscountNew,
    int? ContextType,
    int? DepartmentId,
    int? CompanyId,
    bool IsDeleted,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    public static IReadOnlyList<LegacyMailTextRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    private static LegacyMailTextRow Parse(JsonElement row) =>
        new(
            LegacyMailTextJson.ReadInt(row, "intMailTextID") ?? throw new FormatException("intMailTextID fehlt."),
            LegacyMailTextJson.ReadInt(row, "intSort"),
            LegacyMailTextJson.ReadText(row, "strDescription"),
            LegacyMailTextJson.ReadInt(row, "intDaysBack"),
            LegacyMailTextJson.ReadDecimal(row, "decDiscountNew"),
            LegacyMailTextJson.ReadInt(row, "intContextType"),
            LegacyMailTextJson.ReadInt(row, "intCompDepID"),
            LegacyMailTextJson.ReadInt(row, "intCompanyID"),
            LegacyMailTextJson.IsDeleted(row),
            LegacyMailTextJson.ReadDateTime(row, "dtmCreatedDate"),
            LegacyMailTextJson.ReadText(row, "strCreatedByName") ?? $"altsystem:{LegacyMailTextJson.ReadInt(row, "intCreatedBy")}",
            LegacyMailTextJson.ReadDateTime(row, "dtmUpdatedDate"),
            LegacyMailTextJson.ReadText(row, "strUpdatedByName") ?? $"altsystem:{LegacyMailTextJson.ReadInt(row, "intUpdatedBy")}");
}

/// <summary>Zeile aus <c>tblMailTextDetail.json</c> (Export: <c>exports/mail-texts.tblMailTextDetail.sql</c>).</summary>
public sealed record LegacyMailTextDetailRow(
    int Id,
    int? MailTextId,
    int? SortOrder,
    int? CompanyId,
    IReadOnlyDictionary<string, string> Titles,
    IReadOnlyDictionary<string, string> Texts,
    int TitleTextRows,
    int TextTextRows,
    bool IsDeleted,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    public static IReadOnlyList<LegacyMailTextDetailRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    private static LegacyMailTextDetailRow Parse(JsonElement row) =>
        new(
            LegacyMailTextJson.ReadInt(row, "intMailTextDetailID") ?? throw new FormatException("intMailTextDetailID fehlt."),
            LegacyMailTextJson.ReadInt(row, "intMailTextID"),
            LegacyMailTextJson.ReadInt(row, "intSort"),
            LegacyMailTextJson.ReadInt(row, "intCompanyID"),
            LegacyMailTextJson.ReadTexts(row, "strTitle_"),
            LegacyMailTextJson.ReadTexts(row, "strText_"),
            LegacyMailTextJson.ReadInt(row, "intTitleTextRows") ?? 0,
            LegacyMailTextJson.ReadInt(row, "intTextTextRows") ?? 0,
            LegacyMailTextJson.IsDeleted(row),
            LegacyMailTextJson.ReadDateTime(row, "dtmUpdatedDate") ?? LegacyMailTextJson.ReadDateTime(row, "dtmCreatedDate"),
            LegacyMailTextJson.ReadText(row, "strUpdatedByName") ?? $"altsystem:{LegacyMailTextJson.ReadInt(row, "intUpdatedBy")}");
}

/// <summary>Lesen der exportierten Zeilen: Zahlen kommen je nach Export als Zahl oder als Text.</summary>
internal static class LegacyMailTextJson
{
    public static readonly string[] Languages = ["de", "fr", "it", "en"];

    public static Dictionary<string, string> ReadTexts(JsonElement row, string prefix) =>
        Languages.ToDictionary(language => language, language => ReadText(row, prefix + language) ?? string.Empty, StringComparer.Ordinal);

    public static string? ReadText(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static bool IsDeleted(JsonElement row) =>
        string.Equals(ReadText(row, "dbStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase);

    public static int? ReadInt(JsonElement row, string name) =>
        ReadDecimal(row, name) is { } number ? (int)number : (int?)null;

    public static decimal? ReadDecimal(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDecimal(),
            JsonValueKind.String when decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };
    }

    public static DateTime? ReadDateTime(JsonElement row, string name) =>
        ReadText(row, name) is { Length: > 0 } text
            ? DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.None)
            : null;
}

/// <summary>
/// Übernimmt die Mailtexte aus den exportierten Dateien <c>tblMailText.json</c> (Gruppen) und
/// <c>tblMailTextDetail.json</c> (Textblöcke samt Texten je Sprache), auch gelöschte Zeilen.
/// Liest keine Altdatenbank. Wiederholbar: Eine bereits übernommene Gruppe wird an der alten Id
/// erkannt und nicht noch einmal übernommen; ein zweiter Lauf mit denselben Dateien ändert nichts.
/// </summary>
/// <remarks>
/// <para>
/// Der Text der Mail liegt im Altsystem als RTF vor und wird als formatierter Text übernommen
/// (<see cref="LegacyRtf"/>, <c>docs/druck/formatierte-texte.md</c>): Zeichen, Absätze,
/// Zeilenumbrüche, Tabulatoren, fett, kursiv, unterstrichen, Aufzählungen und Nummerierungen
/// bleiben erhalten. Schriftart, Schriftgrösse, Schriftfarbe, Ausrichtung, Tabellenraster und
/// Bilder gehen verloren; der Bericht nennt je Textblock und Sprache, was davon vorkam. Der Titel
/// bleibt reiner Text (<see cref="LegacyMailTextBody"/>). Platzhalter <c>[[Name]]</c> bleiben
/// unverändert; liegt eine Auszeichnung mitten in einem Platzhalter, meldet der Bericht ihn als
/// zerrissen. Der Bereich wird über die alte Id des Bereichs (<c>intCompDepID</c>) zugeordnet;
/// die Bereiche müssen deshalb vorher übernommen sein (Befehl <c>departments</c>).
/// </para>
/// <para>
/// Formatierung nachtragen: Frühere Läufe haben die Texte als reinen Text übernommen (eine
/// Migration hat ihn seither in Absätze gewandelt). Bei einer bereits übernommenen Gruppe ersetzt
/// dieser Lauf deshalb in jedem ihrer Textblöcke – auch den gelöschten – jeden Text, der nicht dem
/// neu gewandelten entspricht, aber nur, wenn die Gruppe im neuen System seit der Übernahme nicht
/// geändert wurde (<c>IsUntouchedSinceImport</c>; der Änderungsstempel steht an der Gruppe, ein
/// Textblock trägt keinen). Geänderte Gruppen bleiben unberührt und stehen im Bericht. Titel,
/// Sortierung und die Angaben der Gruppe werden nie nachgeführt.
/// </para>
/// </remarks>
public static class MailTextImport
{
    public const string Command = "mail-texts";

    /// <summary>Dateien im Export-Ordner, die verarbeitet werden.</summary>
    public const string GroupSourceFile = "tblMailText.json";
    public const string BlockSourceFile = "tblMailTextDetail.json";

    /// <summary>Firma des Altsystems, wenn an der Firma des Mandanten keine steht.</summary>
    public const int DefaultLegacyCompanyId = 1;

    private const string Table = "tblMailText";
    private const int UserNameMaxLength = 100;

    /// <summary>Art «Bild» in der Liste der verlorenen Formatierung.</summary>
    private const string PictureLoss = "Bild";

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>
    /// Führt die Übernahme aus. Rückgabe: 0 = in Ordnung, 1 = Abbruch vor dem Speichern (Datei
    /// fehlt oder ist unlesbar), 2 = mindestens eine Zeile ist fehlgeschlagen oder die
    /// Formatierung mindestens eines Textblocks liess sich nicht nachtragen.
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
        var groupPath = Path.Combine(directory, GroupSourceFile);
        var blockPath = Path.Combine(directory, BlockSourceFile);
        foreach (var path in new[] { groupPath, blockPath })
        {
            if (!File.Exists(path))
            {
                await Console.Error.WriteLineAsync($"Abbruch: {path} fehlt.");
                return 1;
            }
        }

        IReadOnlyList<LegacyMailTextRow> groups;
        IReadOnlyList<LegacyMailTextDetailRow> blocks;
        var reading = groupPath;
        try
        {
            groups = LegacyMailTextRow.ReadFile(groupPath);
            reading = blockPath;
            blocks = LegacyMailTextDetailRow.ReadFile(blockPath);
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

        // Bereiche des Mandanten nach ihrer alten Id, auch gelöschte.
        var departments = (await systemAdmin.Set<Department>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(department => department.TenantId == tenantId && department.LegacyId != null)
                .Select(department => new { LegacyId = department.LegacyId!.Value, department.Id })
                .ToListAsync(cancellationToken))
            .GroupBy(entry => entry.LegacyId)
            .ToDictionary(entries => entries.Key, entries => entries.First().Id.Value);

        var context = services.GetRequiredService<QuotationDbContext>();
        var report = await ImportAsync(context, groups, blocks, departments, tenantId, legacyCompanyId, dryRun, cancellationToken);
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

        return report.Failed > 0 || report.BackfillFailedBlockLegacyIds.Count > 0 ? 2 : 0;
    }

    /// <summary>
    /// Übernimmt die Zeilen in den Kontext, trägt bei bereits übernommenen Gruppen die
    /// Formatierung nach und speichert, ausser im Probelauf.
    /// </summary>
    /// <param name="departments">Bereiche des Mandanten: alte Id (<c>intCompDepID</c>) -> neue Id.</param>
    public static async Task<MailTextImportReport> ImportAsync(
        QuotationDbContext context,
        IReadOnlyList<LegacyMailTextRow> groups,
        IReadOnlyList<LegacyMailTextDetailRow> blocks,
        IReadOnlyDictionary<int, Guid> departments,
        Guid tenantId,
        int legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(departments);

        var report = new MailTextImportReport
        {
            Table = Table,
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
            SourceGroups = groups.Count,
            SourceBlocks = blocks.Count,
        };

        var mailTexts = context.Set<MailText>();

        // Bereits übernommene Gruppen samt allen Textblöcken, auch gelöschten: Sie werden nicht
        // noch einmal übernommen; nachgetragen wird die Formatierung der Texte ihrer Textblöcke.
        var alreadyImported = (await mailTexts
                .IgnoreQueryFilters()
                .Where(mailText => mailText.TenantId == tenantId && mailText.LegacyId != null)
                .ToListAsync(cancellationToken))
            .GroupBy(mailText => mailText.LegacyId!.Value)
            .ToDictionary(group => group.Key, group => group.First());

        // Textblöcke der Firma je Gruppe; doppelte Ids und fremde Firmen fallen hier heraus.
        var blocksByGroup = new Dictionary<int, List<LegacyMailTextDetailRow>>();
        var seenBlocks = new HashSet<int>();
        foreach (var block in blocks.OrderBy(row => row.Id))
        {
            if (!seenBlocks.Add(block.Id))
            {
                report.Failed++;
                report.Issues.Add($"Textblock {block.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (block.CompanyId != legacyCompanyId)
            {
                report.SkippedOtherCompany++;
                continue;
            }

            if (!blocksByGroup.TryGetValue(block.MailTextId ?? 0, out var list))
            {
                list = [];
                blocksByGroup[block.MailTextId ?? 0] = list;
            }

            list.Add(block);
        }

        var followUpDepartments = new HashSet<Guid>();
        var seenGroups = new HashSet<int>();
        foreach (var row in groups.OrderBy(row => row.Id))
        {
            if (!seenGroups.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Gruppe {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (row.CompanyId != legacyCompanyId)
            {
                report.SkippedOtherCompany++;
                report.Issues.Add(
                    $"Gruppe {row.Id}: gehört im Altsystem zur Firma {row.CompanyId?.ToString(CultureInfo.InvariantCulture) ?? "(leer)"}, " +
                    $"übernommen wird die Firma {legacyCompanyId}; nicht übernommen.");
                continue;
            }

            blocksByGroup.Remove(row.Id, out var groupBlocks);
            groupBlocks ??= [];

            if (alreadyImported.TryGetValue(row.Id, out var existing))
            {
                // Die Gruppe wird nicht noch einmal übernommen – aber ihre Textblöcke werden
                // trotzdem durchgesehen, damit die Formatierung nachgetragen wird.
                report.SkippedGroups++;
                BackfillFormatting(existing, row, groupBlocks, report);
                continue;
            }

            // Bereich: 0 oder leer heisst «kein Bereich».
            Guid? departmentId = null;
            if (row.DepartmentId is > 0)
            {
                if (departments.TryGetValue(row.DepartmentId.Value, out var mapped))
                {
                    departmentId = mapped;
                }
                else
                {
                    report.Issues.Add(
                        $"Gruppe {row.Id}: Bereich {row.DepartmentId} des Altsystems ist nicht übernommen (Befehl «departments»); " +
                        "ohne Bereich übernommen.");
                }
            }

            if (!MailTextUsageCodes.TryFromLegacy(row.ContextType, out var usage))
            {
                report.Issues.Add(
                    $"Gruppe {row.Id}: intContextType {row.ContextType} ist unbekannt (ausgewertet wird im Altsystem nur 10); als «allgemein» übernommen.");
            }

            if (string.IsNullOrWhiteSpace(row.Description))
            {
                report.Issues.Add($"Gruppe {row.Id}: hat keinen Namen; unverändert übernommen, in der Maske bitte ergänzen.");
            }

            var blockData = new List<MailTextBlockData>();
            var deletedBlocks = new List<(MailTextBlockId Id, LegacyMailTextDetailRow Row)>();
            var pending = new MailTextImportReport();
            foreach (var block in groupBlocks.OrderBy(entry => entry.SortOrder ?? 0).ThenBy(entry => entry.Id))
            {
                var blockId = MailTextBlockId.New();
                blockData.Add(new MailTextBlockData(blockId, block.SortOrder ?? 0, ConvertTexts(block, pending), block.Id));
                if (block.IsDeleted)
                {
                    deletedBlocks.Add((blockId, block));
                }
            }

            MailText mailText;
            try
            {
                mailText = MailText.Create(
                    MailTextId.New(),
                    new MailTextSettings(
                        departmentId,
                        row.SortOrder ?? 0,
                        row.Description,
                        usage,
                        row.DaysBack ?? 0,
                        row.DiscountNew ?? 0m),
                    blockData,
                    row.Id);

                foreach (var (blockId, block) in deletedBlocks)
                {
                    mailText.RemoveBlock(blockId, ToOffset(block.UpdatedAt), Limit(block.UpdatedBy));
                }
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Gruppe {row.Id} (mit {groupBlocks.Count} Textblöcken): {exception.Message}");
                continue;
            }

            // Erst jetzt steht fest, dass die Gruppe übernommen wird: Die Befunde zu ihren Texten zählen.
            report.ConvertedBlockLegacyIds.AddRange(pending.ConvertedBlockLegacyIds);
            report.FormattingLost.AddRange(pending.FormattingLost);
            report.UnknownPlaceholders.AddRange(pending.UnknownPlaceholders);
            report.SplitPlaceholders.AddRange(pending.SplitPlaceholders);
            report.Issues.AddRange(pending.Issues);
            foreach (var (name, count) in pending.PlaceholderUse)
            {
                report.PlaceholderUse[name] = report.PlaceholderUse.GetValueOrDefault(name) + count;
            }

            if (usage == MailTextUsage.QuotationFollowUp && !row.IsDeleted)
            {
                // Hinweise zu dem, was die Maske beim nächsten Speichern verlangt.
                if (departmentId is null)
                {
                    report.Issues.Add($"Gruppe {row.Id}: Nachfass-Mail ohne Bereich; im Altsystem wurde sie so nie verschickt.");
                }
                else if (!followUpDepartments.Add(departmentId.Value))
                {
                    report.Issues.Add(
                        $"Gruppe {row.Id}: zweite Nachfass-Mail für denselben Bereich (alte Id {row.DepartmentId}); " +
                        "das Altsystem verschickte damit jede Offerte doppelt. In der Maske bitte bereinigen.");
                }

                if (groupBlocks.All(block => block.IsDeleted))
                {
                    report.Issues.Add($"Gruppe {row.Id}: Nachfass-Mail ohne Textblock.");
                }
            }

            mailText.SetTenant(tenantId);
            mailText.SetCreated(ToOffset(row.CreatedAt), Limit(row.CreatedBy));
            if (row.UpdatedAt is not null)
            {
                mailText.SetModified(ToOffset(row.UpdatedAt), Limit(row.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                mailText.MarkDeleted(ToOffset(row.UpdatedAt ?? row.CreatedAt), Limit(row.UpdatedBy));
                report.ImportedGroupsAsDeleted++;
            }

            report.ImportedGroups++;
            report.ImportedLegacyIds.Add(row.Id);
            report.ImportedBlocks += groupBlocks.Count;
            report.ImportedBlocksAsDeleted += deletedBlocks.Count;
            report.ImportedBlockLegacyIds.AddRange(groupBlocks.Select(block => block.Id).Order());
            await mailTexts.AddAsync(mailText, cancellationToken);
        }

        // Was übrig bleibt, hat in den Quelldaten der Firma keine Gruppe. Auch das Altsystem zeigt
        // solche Textblöcke nicht an (die Maske hängt sie über die Gruppe ein).
        foreach (var (groupId, orphans) in blocksByGroup.OrderBy(entry => entry.Key))
        {
            report.OrphanBlocks += orphans.Count;
            report.Issues.Add(
                $"Textblöcke {string.Join(", ", orphans.Select(block => block.Id))}: Gruppe {groupId} fehlt in den Quelldaten der Firma {legacyCompanyId}; nicht übernommen.");
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>
    /// Trägt bei einer früher übernommenen Gruppe die Formatierung der Texte ihrer Textblöcke
    /// nach: Jeder Text, der nicht dem neu gewandelten entspricht, wird durch diesen ersetzt.
    /// Wurde die Gruppe im neuen System geändert, bleibt sie unberührt und steht im Bericht.
    /// </summary>
    /// <remarks>
    /// Verglichen wird die geprüfte Form beider Texte: Ein gespeicherter Text, der sich vom neu
    /// gewandelten nur durch die Schreibweise unterscheidet (etwa Leerzeilen am Ende, die die
    /// Migration stehen liess), gilt als gleich. Ein zweiter Lauf findet deshalb nichts mehr.
    /// Ein vorhandener Text wird nie durch einen leeren ersetzt.
    /// </remarks>
    private static void BackfillFormatting(
        MailText mailText,
        LegacyMailTextRow row,
        IReadOnlyList<LegacyMailTextDetailRow> blockRows,
        MailTextImportReport report)
    {
        var untouched = IsUntouchedSinceImport(mailText, row);
        var blocks = mailText.Blocks
            .Where(block => block.LegacyId is not null)
            .GroupBy(block => block.LegacyId!.Value)
            .ToDictionary(group => group.Key, group => group.First());

        var backfilled = false;
        var leftUnchanged = false;
        foreach (var blockRow in blockRows.OrderBy(entry => entry.Id))
        {
            if (!blocks.TryGetValue(blockRow.Id, out var block))
            {
                report.Issues.Add(
                    $"Gruppe {row.Id}: Textblock {blockRow.Id} des Altsystems fehlt im neuen System " +
                    "(nach der ersten Übernahme angelegt?); er wird nicht nachträglich übernommen.");
                continue;
            }

            var replacements = new Dictionary<LanguageCode, string>();
            var losses = new List<MailTextFormattingLoss>();
            var split = new List<MailTextSplitPlaceholders>();
            var emptied = new List<string>();
            foreach (var language in LanguageCode.All)
            {
                var converted = LegacyRtf.ToRichText(blockRow.Texts.GetValueOrDefault(language.Value));
                var body = MailTextBlock.NormalizeBody(converted.RichText);
                var stored = MailTextBlock.NormalizeBody(block.OwnContentIn(language).Body);
                if (string.Equals(stored, body, StringComparison.Ordinal))
                {
                    continue;
                }

                if (body.Length == 0)
                {
                    emptied.Add(language.Value);
                    continue;
                }

                replacements[language] = body;
                var lost = LostOf(converted);
                if (lost.Count > 0)
                {
                    losses.Add(new MailTextFormattingLoss(blockRow.Id, language.Value, lost));
                }

                var torn = MailTextPlaceholders.FindSplitInBody(body);
                if (torn.Count > 0)
                {
                    split.Add(new MailTextSplitPlaceholders(blockRow.Id, language.Value, torn));
                }
            }

            if (replacements.Count == 0 && emptied.Count == 0)
            {
                // Alle Texte entsprechen schon den neu gewandelten.
                continue;
            }

            if (!untouched)
            {
                leftUnchanged = true;
                report.NotBackfilledChangedBlockLegacyIds.Add(blockRow.Id);
                continue;
            }

            var failed = false;
            if (emptied.Count > 0)
            {
                failed = true;
                report.Issues.Add(
                    $"Textblock {blockRow.Id} ({string.Join(", ", emptied)}): der Text ist im Altsystem leer, im neuen System nicht; " +
                    "er wurde nicht geleert. Bitte prüfen.");
            }

            if (replacements.Count > 0)
            {
                try
                {
                    if (mailText.ReplaceBlockBodies(block.Id, replacements))
                    {
                        backfilled = true;
                        report.BackfilledBlockLegacyIds.Add(blockRow.Id);
                        report.FormattingLost.AddRange(losses);
                        report.SplitPlaceholders.AddRange(split);
                    }
                }
                catch (DomainException exception)
                {
                    failed = true;
                    report.Issues.Add($"Textblock {blockRow.Id}: {exception.Message} Die Formatierung wurde nicht nachgetragen.");
                }
            }

            if (failed)
            {
                report.BackfillFailedBlockLegacyIds.Add(blockRow.Id);
            }
        }

        if (backfilled)
        {
            report.BackfilledLegacyIds.Add(row.Id);
        }

        if (leftUnchanged)
        {
            report.NotBackfilledChangedLegacyIds.Add(row.Id);
        }
    }

    /// <summary>
    /// Die Gruppe trägt noch die Änderungs-Angaben der Übernahme: keine, die des Altsystems oder
    /// die eines früheren Laufs dieses Werkzeugs (wie bei der Übernahme der Benutzer und der
    /// Vorlagen). Der Stempel steht an der Gruppe: Jede Änderung in der Maske, auch nur an einem
    /// Textblock, erhöht ihre Revision und schreibt damit ihre Zeile.
    /// </summary>
    private static bool IsUntouchedSinceImport(MailText mailText, LegacyMailTextRow row)
    {
        var modifiedBy = mailText.ModifiedBy;
        if (string.IsNullOrWhiteSpace(modifiedBy)
            || modifiedBy.StartsWith(LegacyJson.LegacyUserPrefix, StringComparison.Ordinal)
            || string.Equals(modifiedBy, ImportUser.Name, StringComparison.Ordinal))
        {
            return true;
        }

        // Ein Export mit Namen statt Ids (strUpdatedByName): unverändert ist die Gruppe, wenn sie
        // noch genau die Änderungs-Angaben des Altsystems trägt.
        return row.UpdatedAt is not null
            && string.Equals(modifiedBy, Limit(row.UpdatedBy), StringComparison.Ordinal)
            && mailText.ModifiedAt == ToOffset(row.UpdatedAt);
    }

    /// <summary>
    /// Arten der Formatierung, die bei der Umwandlung verloren gingen; ein Bild zählt auch dann,
    /// wenn die Umwandlung es nur als Schalter meldet.
    /// </summary>
    private static IReadOnlyList<string> LostOf(LegacyRichText converted)
    {
        if (!converted.HadPictures || converted.LostFormatting.Contains(PictureLoss, StringComparer.Ordinal))
        {
            return converted.LostFormatting;
        }

        return [.. converted.LostFormatting, PictureLoss];
    }

    /// <summary>
    /// Titel (reiner Text) und Texte der Mail (formatierter Text) eines Textblocks je Sprache.
    /// Befunde (Umwandlung, verlorene Formatierung, unbekannte und zerrissene Platzhalter) werden
    /// in <paramref name="findings"/> notiert.
    /// </summary>
    private static List<MailTextContent> ConvertTexts(LegacyMailTextDetailRow block, MailTextImportReport findings)
    {
        if (block.TitleTextRows > LanguageCode.All.Count || block.TextTextRows > LanguageCode.All.Count)
        {
            findings.Issues.Add(
                $"Textblock {block.Id}: im Altsystem gibt es mehr Textzeilen als Sprachen " +
                $"(Titel {block.TitleTextRows}, Text {block.TextTextRows}); die Texte bitte prüfen.");
        }

        var texts = new List<MailTextContent>();
        var converted = false;
        foreach (var language in LanguageCode.All)
        {
            // Der Titel ist im Altsystem ein einfaches Textfeld und bleibt reiner Text; sollte dort
            // doch RTF stehen, wird es zu reinem Text gewandelt.
            var title = LegacyMailTextBody.ToPlainText(block.Titles.GetValueOrDefault(language.Value));
            var source = block.Texts.GetValueOrDefault(language.Value);

            // Der Text der Mail ist formatierter Text; die Domäne prüft ihn beim Setzen noch einmal.
            var body = LegacyRtf.ToRichText(source);
            if (title.Length == 0 && RichText.IsEmpty(body.RichText))
            {
                continue;
            }

            texts.Add(new MailTextContent(language, title, body.RichText));
            converted |= LegacyMailTextBody.Detect(source) != LegacyMailTextFormat.Plain;
            var lost = LostOf(body);
            if (lost.Count > 0)
            {
                findings.FormattingLost.Add(new MailTextFormattingLoss(block.Id, language.Value, lost));
            }

            // Gesucht wird je Feld mit der passenden Funktion: im Titel als reinem Text, im Text
            // der Mail im reinen Text des formatierten Textes.
            var placeholders = MailTextPlaceholders.FindInTitle(title)
                .Concat(MailTextPlaceholders.FindInBody(body.RichText))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            foreach (var name in placeholders)
            {
                findings.PlaceholderUse[name] = findings.PlaceholderUse.GetValueOrDefault(name) + 1;
            }

            var unknown = placeholders.Where(name => !MailTextPlaceholders.IsKnown(name)).ToList();
            if (unknown.Count > 0)
            {
                findings.UnknownPlaceholders.Add(new MailTextUnknownPlaceholders(block.Id, language.Value, unknown));
            }

            var torn = MailTextPlaceholders.FindSplitInBody(body.RichText);
            if (torn.Count > 0)
            {
                findings.SplitPlaceholders.Add(new MailTextSplitPlaceholders(block.Id, language.Value, torn));
            }
        }

        if (converted)
        {
            findings.ConvertedBlockLegacyIds.Add(block.Id);
        }

        if (!block.IsDeleted && string.IsNullOrWhiteSpace(block.Titles.GetValueOrDefault("de")))
        {
            findings.Issues.Add($"Textblock {block.Id}: hat keinen deutschen Titel; unverändert übernommen, in der Maske bitte ergänzen.");
        }

        return texts;
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
