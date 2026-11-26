using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Document.Domain.TextBlocks;
using Helios.Modules.Document.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Die Texte eines Schlüssels des Altsystems je Sprache (de, fr, it, en), wie exportiert.</summary>
public sealed record LegacyTextBlockTexts(string? De, string? Fr, string? It, string? En)
{
    public static LegacyTextBlockTexts Read(JsonElement row, string prefix) =>
        new(
            LegacyJson.ReadText(row, prefix + "de"),
            LegacyJson.ReadText(row, prefix + "fr"),
            LegacyJson.ReadText(row, prefix + "it"),
            LegacyJson.ReadText(row, prefix + "en"));

    /// <summary>Mindestens eine Sprache liegt als RTF vor.</summary>
    public bool ContainsRtf() =>
        LegacyTextBlockText.IsRtf(De) || LegacyTextBlockText.IsRtf(Fr) || LegacyTextBlockText.IsRtf(It) || LegacyTextBlockText.IsRtf(En);

    /// <summary>
    /// Die vier Sprachen in formatierten Text gewandelt (<see cref="LegacyRtf.ToRichText"/>): für
    /// Felder, die im neuen System formatiert geführt werden (Text eines Textblocks, Texte einer
    /// Druckvorlage). Felder, die reiner Text bleiben, wandelt weiterhin
    /// <see cref="LegacyTextBlockText.ToPlainText"/>.
    /// </summary>
    public LegacyTextBlockRichTexts ToRichTexts() =>
        new(LegacyRtf.ToRichText(De), LegacyRtf.ToRichText(Fr), LegacyRtf.ToRichText(It), LegacyRtf.ToRichText(En));
}

/// <summary>
/// Die Texte eines Schlüssels des Altsystems je Sprache, in formatierten Text gewandelt, je mit
/// der Angabe, was dabei verloren ging.
/// </summary>
public sealed record LegacyTextBlockRichTexts(LegacyRichText De, LegacyRichText Fr, LegacyRichText It, LegacyRichText En)
{
    /// <summary>Mindestens eine Sprache lag als RTF vor.</summary>
    public bool WasRtf => De.WasRtf || Fr.WasRtf || It.WasRtf || En.WasRtf;

    /// <summary>Mindestens eine Sprache enthielt Bilder; sie sind verloren.</summary>
    public bool HadPictures => De.HadPictures || Fr.HadPictures || It.HadPictures || En.HadPictures;

    /// <summary>Sprache und gewandelter Text, in fester Reihenfolge (de, fr, it, en).</summary>
    public IEnumerable<(string Language, LegacyRichText Text)> ByLanguage()
    {
        yield return ("de", De);
        yield return ("fr", Fr);
        yield return ("it", It);
        yield return ("en", En);
    }
}

/// <summary>Ein Text eines Textblocks, der beim Wandeln in formatierten Text etwas verloren hat.</summary>
/// <param name="BlockLegacyId">Alte Id des Textblocks (<c>intTextBlockID</c>).</param>
/// <param name="Language">Sprache des Textes.</param>
/// <param name="Lost">Was verloren ging, z. B. «Schriftfarbe», «Tabelle», «Bild».</param>
public sealed record TextBlockFormattingLoss(int BlockLegacyId, string Language, IReadOnlyList<string> Lost);

/// <summary>Zeile aus <c>tblTextBlockGroup.json</c> (Export: <c>exports/text-blocks.tblTextBlockGroup.sql</c>).</summary>
public sealed record LegacyTextBlockGroupRow(
    int Id,
    int? SortOrder,
    int? DepartmentId,
    int? CompanyId,
    LegacyTextBlockTexts Names,
    int NameTextRows,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static LegacyTextBlockGroupRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intTextBlockGroupID"),
            LegacyJson.ReadInt(row, "intSort"),
            LegacyJson.ReadInt(row, "intCompDepID"),
            LegacyJson.ReadInt(row, "intCompanyID"),
            LegacyTextBlockTexts.Read(row, "strName_"),
            LegacyJson.ReadInt(row, "intNameTextRows") ?? 0,
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
}

/// <summary>Zeile aus <c>tblTextBlock.json</c> (Export: <c>exports/text-blocks.tblTextBlock.sql</c>).</summary>
public sealed record LegacyTextBlockRow(
    int Id,
    int? GroupId,
    int? SortOrder,
    int? CompanyId,
    LegacyTextBlockTexts Titles,
    LegacyTextBlockTexts Texts,
    int TitleTextRows,
    int TextTextRows,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static LegacyTextBlockRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intTextBlockID"),
            LegacyJson.ReadInt(row, "intTextBlockGroupID"),
            LegacyJson.ReadInt(row, "intSort"),
            LegacyJson.ReadInt(row, "intCompanyID"),
            LegacyTextBlockTexts.Read(row, "strTitle_"),
            LegacyTextBlockTexts.Read(row, "strText_"),
            LegacyJson.ReadInt(row, "intTitleTextRows") ?? 0,
            LegacyJson.ReadInt(row, "intTextTextRows") ?? 0,
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
}

/// <summary>Ergebnis der Übernahme der Textblöcke. Der Bericht nennt nur Schlüssel des Altsystems, keine Texte.</summary>
public sealed class TextBlockImportReport
{
    public bool DryRun { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Textblöcke übernommen werden.</summary>
    public int LegacyCompanyId { get; set; }

    public int SourceGroups { get; set; }

    public int SourceBlocks { get; set; }

    public int ImportedGroups { get; set; }

    public int ImportedGroupsAsDeleted { get; set; }

    public int ImportedBlocks { get; set; }

    public int ImportedBlocksAsDeleted { get; set; }

    /// <summary>Bereits bei einem früheren Lauf übernommen.</summary>
    public int SkippedGroups { get; set; }

    /// <summary>Bereits bei einem früheren Lauf übernommen.</summary>
    public int SkippedBlocks { get; set; }

    public int Failed { get; set; }

    /// <summary>Alte Ids der Gruppen anderer Firmen des Altsystems; sie werden nicht übernommen.</summary>
    public List<int> GroupsOfOtherCompany { get; } = [];

    /// <summary>Alte Ids der Textblöcke anderer Firmen des Altsystems; sie werden nicht übernommen.</summary>
    public List<int> BlocksOfOtherCompany { get; } = [];

    /// <summary>
    /// Alte Ids der Textblöcke ohne übernommene Gruppe (Gruppe fehlt, gehört einer anderen Firma
    /// oder ist fehlgeschlagen). Die Maske des Altsystems zeigt sie ebenfalls nicht.
    /// </summary>
    public List<int> BlocksWithoutGroup { get; } = [];

    /// <summary>Alte Ids der Gruppen, deren Bereich im neuen System fehlt; sie gelten für alle Bereiche.</summary>
    public List<int> GroupsWithUnknownDepartment { get; } = [];

    /// <summary>Alte Ids der Gruppen, deren Bereich im neuen System gelöscht ist.</summary>
    public List<int> GroupsWithDeletedDepartment { get; } = [];

    /// <summary>
    /// Alte Ids der in diesem Lauf übernommenen Textblöcke, deren Text (in mindestens einer
    /// Sprache) RTF war und in formatierten Text gewandelt wurde. Erhalten bleiben Zeichen,
    /// Absätze, Zeilenumbrüche, Tabulatoren, fett, kursiv, unterstrichen, Aufzählungen und
    /// Nummerierungen; was darüber hinaus verloren ging, steht in <see cref="FormattingLost"/>.
    /// </summary>
    public List<int> BlocksConvertedFromRtf { get; } = [];

    /// <summary>
    /// Alte Ids der bei einem früheren Lauf übernommenen Textblöcke, deren Text in diesem Lauf
    /// durch den neu gewandelten formatierten Text ersetzt wurde (Formatierung nachgetragen).
    /// </summary>
    public List<int> BlocksFormattingAdded { get; } = [];

    /// <summary>
    /// Alte Ids der früher übernommenen Textblöcke, deren Text vom neu gewandelten abweicht, die
    /// aber im neuen System seit der Übernahme geändert oder gelöscht wurden: Sie bleiben
    /// unberührt.
    /// </summary>
    public List<int> BlocksFormattingNotAddedAfterChange { get; } = [];

    /// <summary>Anzahl der früher übernommenen Textblöcke, deren Text dem neu gewandelten bereits entspricht.</summary>
    public int BlocksFormattingUpToDate { get; set; }

    /// <summary>
    /// Je Textblock und Sprache, was beim Wandeln in formatierten Text verloren ging (Schriftart,
    /// Schriftgrösse, Farbe, Ausrichtung, Tabellenraster, Bilder). Genannt werden nur in diesem
    /// Lauf übernommene oder nachgetragene Textblöcke.
    /// </summary>
    public List<TextBlockFormattingLoss> FormattingLost { get; } = [];

    /// <summary>
    /// Alte Ids der in diesem Lauf übernommenen oder nachgetragenen Textblöcke, deren Text Bilder
    /// enthielt; die Bilder sind verloren.
    /// </summary>
    public List<int> BlocksWithLostPictures { get; } = [];

    /// <summary>Alte Ids der Textblöcke, deren Titel RTF war; der Titel bleibt reiner Text.</summary>
    public List<int> BlockTitlesConvertedFromRtf { get; } = [];

    /// <summary>Alte Ids der Gruppen, deren Name RTF war; der Name bleibt reiner Text.</summary>
    public List<int> GroupNamesConvertedFromRtf { get; } = [];

    /// <summary>Alte Ids der Gruppen ohne deutschen Namen; der Name einer anderen Sprache oder ein Platzhalter steht an seiner Stelle.</summary>
    public List<int> GroupsWithoutGermanName { get; } = [];

    /// <summary>Alte Ids der Textblöcke ohne deutschen Titel; der Titel einer anderen Sprache oder ein Platzhalter steht an seiner Stelle.</summary>
    public List<int> BlocksWithoutGermanTitle { get; } = [];

    /// <summary>Alte Ids der Gruppen, deren Name gekürzt wurde.</summary>
    public List<int> GroupNamesShortened { get; } = [];

    /// <summary>Alte Ids der Textblöcke, deren Titel gekürzt wurde.</summary>
    public List<int> BlockTitlesShortened { get; } = [];

    /// <summary>Alte Ids der Gruppen, deren Sortierung fehlte oder ausserhalb des Bereichs lag.</summary>
    public List<int> GroupSortOrdersAdjusted { get; } = [];

    /// <summary>Alte Ids der Textblöcke, deren Sortierung fehlte oder ausserhalb des Bereichs lag.</summary>
    public List<int> BlockSortOrdersAdjusted { get; } = [];

    /// <summary>Alte Ids (Gruppen und Textblöcke) mit mehr Textzeilen als Sprachen; die Texte bitte prüfen.</summary>
    public List<string> AmbiguousTexts { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"tblTextBlockGroup: {SourceGroups} Quellzeilen (Firma {LegacyCompanyId} des Altsystems), {ImportedGroups} übernommen " +
        $"(davon {ImportedGroupsAsDeleted} als gelöscht), {SkippedGroups} bereits vorhanden, {GroupsOfOtherCompany.Count} anderer Firmen ausgelassen; " +
        $"tblTextBlock: {SourceBlocks} Quellzeilen, {ImportedBlocks} übernommen (davon {ImportedBlocksAsDeleted} als gelöscht), " +
        $"{SkippedBlocks} bereits vorhanden, {BlocksOfOtherCompany.Count} anderer Firmen und {BlocksWithoutGroup.Count} ohne Gruppe ausgelassen, " +
        $"{BlocksConvertedFromRtf.Count} aus RTF in formatierten Text gewandelt; " +
        $"Formatierung bei früher übernommenen: {BlocksFormattingAdded.Count} nachgetragen, {BlocksFormattingUpToDate} bereits aktuell, " +
        $"{BlocksFormattingNotAddedAfterChange.Count} seither geändert und unberührt gelassen; " +
        $"{FormattingLost.Select(loss => loss.BlockLegacyId).Distinct().Count()} mit Verlusten beim Wandeln " +
        $"(Schrift, Farbe, Ausrichtung, Tabelle, Bild), {BlocksWithLostPictures.Count} mit Bildern; {Failed} fehlgeschlagen" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>
/// Übernimmt Gruppen und Textblöcke aus <c>tblTextBlockGroup</c> und <c>tblTextBlock</c>
/// (Befehl <c>text-blocks</c>).
/// </summary>
/// <remarks>
/// <para>
/// Gelesen werden <c>tblTextBlockGroup.json</c> und <c>tblTextBlock.json</c> aus dem Export-Ordner,
/// nie eine Datenbank des Altsystems. Der Lauf ist wiederholbar: bereits übernommene Gruppen und
/// Textblöcke (erkannt an ihrer alten Id) werden übersprungen; ein neuer Textblock einer bereits
/// übernommenen Gruppe wird ihr hinzugefügt. Im Altsystem gelöschte Zeilen (<c>dbStatus = 'D'</c>)
/// werden als gelöscht übernommen.
/// </para>
/// <para>
/// Der Text eines Textblocks ist im Altsystem RTF. Er wird in formatierten Text gewandelt
/// (<see cref="LegacyRtf.ToRichText"/>): Zeichen, Absätze, Zeilenumbrüche, Tabulatoren, fett,
/// kursiv, unterstrichen, Aufzählungen und Nummerierungen bleiben erhalten; Schriftart,
/// Schriftgrösse, Farbe, Ausrichtung, Tabellenraster und Bilder entfallen. Der Bericht nennt je
/// Textblock und Sprache, was verloren ging. Name und Titel bleiben reiner Text
/// (<see cref="LegacyTextBlockText"/>).
/// </para>
/// <para>
/// Bei einem früher übernommenen Textblock wird die Formatierung nachgetragen: Sein Text wird
/// durch den neu gewandelten ersetzt, wenn er davon abweicht und der Textblock im neuen System
/// seit der Übernahme nicht geändert wurde. Massgebend sind die Änderungs-Angaben des Textblocks
/// selbst, nicht die seiner Gruppe. Ein inzwischen geänderter oder gelöschter Textblock bleibt
/// unberührt; der Bericht nennt seine alte Id. Ein zweiter Lauf findet nichts mehr nachzutragen.
/// </para>
/// <para>
/// Name, Titel und Text bleiben je Sprache erhalten (de, fr, it, en). Der Bereich einer Gruppe
/// (<c>intCompDepID</c>) wird über die alte Id der Bereiche zugeordnet (Befehl <c>departments</c>
/// vorher ausführen); 0 oder leer heisst «alle Bereiche». Übernommen werden die Zeilen der Firma
/// des Altsystems, mit der der Mandant verknüpft ist, sonst die der Firma 1.
/// </para>
/// </remarks>
public static class TextBlockImport
{
    public const string Command = "text-blocks";

    public const string GroupFile = "tblTextBlockGroup.json";

    public const string BlockFile = "tblTextBlock.json";

    /// <summary>Firma des Altsystems, wenn der Mandant mit keiner verknüpft ist.</summary>
    public const int DefaultLegacyCompanyId = 1;

    /// <summary>Name einer Gruppe, die im Altsystem in keiner Sprache einen Namen hat.</summary>
    public const string MissingNamePlaceholder = "(ohne Namen)";

    /// <summary>Titel eines Textblocks, der im Altsystem in keiner Sprache einen Titel hat.</summary>
    public const string MissingTitlePlaceholder = "(ohne Titel)";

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

        TextBlockImportReport report;
        try
        {
            var directory = Path.GetFullPath(exportDirectory);
            var groups = ReadFile(Path.Combine(directory, GroupFile), GroupFile, LegacyTextBlockGroupRow.Parse);
            var blocks = ReadFile(Path.Combine(directory, BlockFile), BlockFile, LegacyTextBlockRow.Parse);

            var documentContext = services.GetRequiredService<DocumentDbContext>();
            var systemContext = services.GetRequiredService<SystemAdminDbContext>();
            report = await ImportAsync(documentContext, systemContext, groups, blocks, tenantId, dryRun, cancellationToken);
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
    public static async Task<TextBlockImportReport> ImportAsync(
        DocumentDbContext context,
        SystemAdminDbContext systemContext,
        IReadOnlyList<LegacyTextBlockGroupRow> groupRows,
        IReadOnlyList<LegacyTextBlockRow> blockRows,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(systemContext);
        ArgumentNullException.ThrowIfNull(groupRows);
        ArgumentNullException.ThrowIfNull(blockRows);

        var report = new TextBlockImportReport
        {
            DryRun = dryRun,
            TenantId = tenantId,
            SourceGroups = groupRows.Count,
            SourceBlocks = blockRows.Count,
        };

        report.LegacyCompanyId = await FindLegacyCompanyIdAsync(systemContext, tenantId, report, cancellationToken);
        var departments = await LoadDepartmentsAsync(systemContext, tenantId, cancellationToken);

        // Bereits übernommene Gruppen (auch gelöschte) samt ihren Textblöcken; sie werden verfolgt,
        // damit ein neuer Textblock einer vorhandenen Gruppe hinzugefügt werden kann.
        var groupSet = context.Set<TextBlockGroup>();
        var groupsByLegacyId = (await groupSet
                .IgnoreQueryFilters()
                .Where(group => group.TenantId == tenantId && group.LegacyId != null)
                .ToListAsync(cancellationToken))
            .ToDictionary(group => group.LegacyId!.Value);

        var importedBlockIds = (await context.Set<TextBlock>()
                .IgnoreQueryFilters()
                .Where(block => block.TenantId == tenantId && block.LegacyId != null)
                .Select(block => block.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Die früher übernommenen Textblöcke (auch gelöschte) mit ihrer Gruppe, nach der alten Id:
        // Bei ihnen wird die Formatierung nachgetragen. Sie sind mit ihrer Gruppe geladen und
        // werden verfolgt, damit das Nachtragen gespeichert wird.
        var earlierBlocks = new Dictionary<int, (TextBlockGroup Group, TextBlock Block)>();
        foreach (var earlierGroup in groupsByLegacyId.Values)
        {
            foreach (var earlierBlock in earlierGroup.Blocks)
            {
                if (earlierBlock.LegacyId is { } legacyBlockId)
                {
                    earlierBlocks.TryAdd(legacyBlockId, (earlierGroup, earlierBlock));
                }
            }
        }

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

        var seenBlocks = new HashSet<int>();
        foreach (var row in blockRows.OrderBy(row => row.Id))
        {
            if (!seenBlocks.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Textblock {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (row.CompanyId != report.LegacyCompanyId)
            {
                report.BlocksOfOtherCompany.Add(row.Id);
                continue;
            }

            if (importedBlockIds.Contains(row.Id))
            {
                report.SkippedBlocks++;
                if (earlierBlocks.TryGetValue(row.Id, out var earlier))
                {
                    AddFormattingLater(earlier.Group, earlier.Block, row, report);
                }

                continue;
            }

            if (row.GroupId is not { } legacyGroupId || !groupsByLegacyId.TryGetValue(legacyGroupId, out var group))
            {
                report.BlocksWithoutGroup.Add(row.Id);
                continue;
            }

            var block = AddBlock(group, row, report);
            if (block is null)
            {
                continue;
            }

            block.SetTenant(tenantId);
            block.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                block.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            report.ImportedBlocks++;
            if (block.IsDeleted)
            {
                report.ImportedBlocksAsDeleted++;
            }

            // Der Textblock wird ausdrücklich als neu gemeldet, auch wenn seine Gruppe schon zur
            // Datenbank gehört oder bereits hinzugefügt ist: So hängt sein Zustand nicht davon ab,
            // wie EF Core einen über die Gruppe entdeckten Eintrag mit gesetzter Id einstuft.
            await context.Set<TextBlock>().AddAsync(block, cancellationToken);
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
        TextBlockImportReport report,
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

    private static TextBlockGroup? CreateGroup(
        LegacyTextBlockGroupRow row,
        Dictionary<int, (Guid Id, bool IsDeleted)> departments,
        TextBlockImportReport report)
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

        if (row.Names.ContainsRtf())
        {
            report.GroupNamesConvertedFromRtf.Add(row.Id);
        }

        if (row.NameTextRows > LanguageCount)
        {
            report.AmbiguousTexts.Add($"Gruppe {row.Id}");
        }

        var names = ToNames(
            row.Names,
            TextBlockGroup.NameMaxLength,
            MissingNamePlaceholder,
            () => report.GroupsWithoutGermanName.Add(row.Id),
            () => report.GroupNamesShortened.Add(row.Id));

        try
        {
            return TextBlockGroup.Create(
                TextBlockGroupId.New(),
                departmentId,
                ToSortOrder(row.SortOrder, () => report.GroupSortOrdersAdjusted.Add(row.Id)),
                names,
                row.Id);
        }
        catch (DomainException exception)
        {
            report.Failed++;
            report.Issues.Add($"Gruppe {row.Id}: {exception.Message}");
            return null;
        }
    }

    private static TextBlock? AddBlock(TextBlockGroup group, LegacyTextBlockRow row, TextBlockImportReport report)
    {
        var titles = ToNames(
            row.Titles,
            TextBlock.TitleMaxLength,
            MissingTitlePlaceholder,
            () => report.BlocksWithoutGermanTitle.Add(row.Id),
            () => report.BlockTitlesShortened.Add(row.Id));

        // Der Text wird formatierter Text; Titel und Name bleiben reiner Text.
        var converted = row.Texts.ToRichTexts();
        var texts = ToStoredTexts(converted);

        var sortOrder = ToSortOrder(row.SortOrder, () => report.BlockSortOrdersAdjusted.Add(row.Id));

        TextBlock block;
        try
        {
            block = row.IsDeleted
                ? group.AddRemovedBlock(
                    TextBlockId.New(),
                    sortOrder,
                    titles,
                    texts,
                    row.Id,
                    ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt),
                    Limit(row.Stamp.UpdatedBy))
                : group.AddBlock(TextBlockId.New(), sortOrder, titles, texts, row.Id);
        }
        catch (DomainException exception)
        {
            report.Failed++;
            report.Issues.Add($"Textblock {row.Id}: {exception.Message}");
            return null;
        }

        // Erst nach dem Gelingen festhalten, damit der Bericht nur übernommene Textblöcke nennt.
        if (converted.WasRtf)
        {
            report.BlocksConvertedFromRtf.Add(row.Id);
        }

        NoteLosses(row.Id, converted, report);

        if (row.Titles.ContainsRtf())
        {
            report.BlockTitlesConvertedFromRtf.Add(row.Id);
        }

        if (row.TitleTextRows > LanguageCount || row.TextTextRows > LanguageCount)
        {
            report.AmbiguousTexts.Add($"Textblock {row.Id}");
        }

        return block;
    }

    /// <summary>
    /// Trägt bei einem früher übernommenen Textblock die Formatierung nach: Sein Text wird durch
    /// den neu gewandelten formatierten Text ersetzt, wenn er davon abweicht und der Textblock im
    /// neuen System seit der Übernahme nicht geändert wurde.
    /// </summary>
    /// <remarks>
    /// Vor dem ersten Lauf mit formatierten Texten hat eine Migration den bisherigen reinen Text
    /// in Absätze gestellt, ohne die Änderungs-Angaben zu berühren. Entspricht der gespeicherte
    /// Text bereits dem neu gewandelten (z. B. weil die Quelle nie formatiert war oder ein
    /// früherer Lauf nachgetragen hat), geschieht nichts: Ein zweiter Lauf ändert nichts.
    /// </remarks>
    private static void AddFormattingLater(TextBlockGroup group, TextBlock block, LegacyTextBlockRow row, TextBlockImportReport report)
    {
        var converted = row.Texts.ToRichTexts();
        var wanted = ToStoredTexts(converted);
        var stored = block.GetTexts();
        if (wanted.De == stored.De && wanted.Fr == stored.Fr && wanted.It == stored.It && wanted.En == stored.En)
        {
            report.BlocksFormattingUpToDate++;
            return;
        }

        if (!IsUntouchedSinceImport(block.ModifiedBy, block.ModifiedAt, row.Stamp))
        {
            report.BlocksFormattingNotAddedAfterChange.Add(row.Id);
            return;
        }

        try
        {
            group.ReplaceBlockTexts(block.Id, wanted);
        }
        catch (DomainException exception)
        {
            report.Failed++;
            report.Issues.Add($"Textblock {row.Id}: Formatierung nicht nachgetragen. {exception.Message}");
            return;
        }

        report.BlocksFormattingAdded.Add(row.Id);
        NoteLosses(row.Id, converted, report);
    }

    /// <summary>
    /// Der Textblock trägt noch die Änderungs-Angaben der Übernahme: keine, die des Altsystems oder
    /// die eines früheren Laufs dieses Werkzeugs (wie bei der Übernahme der Benutzer).
    /// </summary>
    /// <remarks>
    /// Massgebend sind die Angaben des Textblocks selbst. Gruppe und Textblock tragen je eigene:
    /// Wer Namen, Bereich oder Sortierung der Gruppe ändert oder die Gruppe löscht, stempelt nur
    /// die Gruppe und ändert keinen Text; wer einen Textblock ändert oder löscht, stempelt nur
    /// ihn. Jeder andere Name als der der Übernahme (auch «system») gilt als Änderung im neuen
    /// System.
    /// </remarks>
    private static bool IsUntouchedSinceImport(string? modifiedBy, DateTimeOffset? modifiedAt, LegacyStamp stamp)
    {
        if (string.IsNullOrWhiteSpace(modifiedBy)
            || modifiedBy.StartsWith(LegacyJson.LegacyUserPrefix, StringComparison.Ordinal)
            || string.Equals(modifiedBy, ImportUser.Name, StringComparison.Ordinal))
        {
            return true;
        }

        // Ein Export mit Namen statt Ids (strUpdatedByName): unverändert ist der Textblock, wenn
        // er noch genau die Änderungs-Angaben des Altsystems trägt.
        return stamp.UpdatedAt is not null
            && string.Equals(modifiedBy, Limit(stamp.UpdatedBy), StringComparison.Ordinal)
            && modifiedAt == ToOffset(stamp.UpdatedAt);
    }

    /// <summary>
    /// Die gewandelten Texte in der Form, in der ein Textblock sie speichert
    /// (<see cref="TextBlock.NormalizeText"/>). Nur so lässt sich der gespeicherte Text mit dem neu
    /// gewandelten vergleichen.
    /// </summary>
    private static TextBlockTranslations ToStoredTexts(LegacyTextBlockRichTexts converted) =>
        new(
            TextBlock.NormalizeText(converted.De.RichText),
            TextBlock.NormalizeText(converted.Fr.RichText),
            TextBlock.NormalizeText(converted.It.RichText),
            TextBlock.NormalizeText(converted.En.RichText));

    /// <summary>Hält je Sprache fest, was beim Wandeln verloren ging, und ob der Text Bilder enthielt.</summary>
    private static void NoteLosses(int legacyId, LegacyTextBlockRichTexts converted, TextBlockImportReport report)
    {
        foreach (var (language, text) in converted.ByLanguage())
        {
            if (text.LostFormatting.Count > 0)
            {
                report.FormattingLost.Add(new TextBlockFormattingLoss(legacyId, language, text.LostFormatting));
            }
        }

        if (converted.HadPictures)
        {
            report.BlocksWithLostPictures.Add(legacyId);
        }
    }

    /// <summary>
    /// Einzeilige Bezeichnung je Sprache aus dem Altsystem: RTF entfällt, Zeilenumbrüche werden zu
    /// Leerzeichen, zu lange Texte werden gekürzt. Fehlt der deutsche Text, steht an seiner Stelle
    /// der erste vorhandene einer anderen Sprache, sonst der Platzhalter.
    /// </summary>
    private static TextBlockTranslations ToNames(
        LegacyTextBlockTexts source,
        int maxLength,
        string placeholder,
        Action germanMissing,
        Action shortened)
    {
        var wasShortened = false;

        string Clean(string? value)
        {
            var text = LegacyTextBlockText.ToPlainText(value).Replace('\n', ' ').Replace('\t', ' ').Trim();
            if (text.Length > maxLength)
            {
                wasShortened = true;
                text = text[..maxLength].TrimEnd();
            }

            return text;
        }

        var german = Clean(source.De);
        var french = Clean(source.Fr);
        var italian = Clean(source.It);
        var english = Clean(source.En);

        if (wasShortened)
        {
            shortened();
        }

        if (german.Length == 0)
        {
            germanMissing();
            german = french.Length > 0 ? french
                : italian.Length > 0 ? italian
                : english.Length > 0 ? english
                : placeholder;
        }

        return new TextBlockTranslations(german, french, italian, english);
    }

    /// <summary>Das Altsystem begrenzt die Sortierung nicht; hier gilt 0 bis <see cref="TextBlockGroup.SortOrderMax"/>.</summary>
    private static int ToSortOrder(int? value, Action adjusted)
    {
        if (value is { } sortOrder and >= 0 and <= TextBlockGroup.SortOrderMax)
        {
            return sortOrder;
        }

        adjusted();
        return value is > TextBlockGroup.SortOrderMax ? TextBlockGroup.SortOrderMax : 0;
    }

    private static void AddSummaryIssues(TextBlockImportReport report)
    {
        void Add(string text, IReadOnlyCollection<int> legacyIds)
        {
            if (legacyIds.Count > 0)
            {
                report.Issues.Add($"{text} (Alt-Ids): {string.Join(", ", legacyIds.Select(id => id.ToString(CultureInfo.InvariantCulture)))}.");
            }
        }

        Add(
            "Text aus RTF in formatierten Text gewandelt (fett, kursiv, unterstrichen, Aufzählungen und Nummerierungen bleiben erhalten) – Textblöcke",
            report.BlocksConvertedFromRtf);
        Add("Formatierung bei früher übernommenen Textblöcken nachgetragen – Textblöcke", report.BlocksFormattingAdded);
        Add(
            "Seit der Übernahme im neuen System geändert oder gelöscht, Text unberührt gelassen (Formatierung nicht nachgetragen) – Textblöcke",
            report.BlocksFormattingNotAddedAfterChange);

        // Je Art des Verlusts die betroffenen Textblöcke; je Textblock und Sprache steht es im Bericht (FormattingLost).
        foreach (var kind in report.FormattingLost.SelectMany(loss => loss.Lost).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList())
        {
            Add(
                $"Beim Wandeln in formatierten Text verloren: {kind} – Textblöcke",
                report.FormattingLost
                    .Where(loss => loss.Lost.Contains(kind, StringComparer.Ordinal))
                    .Select(loss => loss.BlockLegacyId)
                    .Distinct()
                    .Order()
                    .ToList());
        }

        Add("Bilder im Text verloren – Textblöcke", report.BlocksWithLostPictures);
        Add("Titel aus RTF in reinen Text gewandelt (Titel bleiben reiner Text) – Textblöcke", report.BlockTitlesConvertedFromRtf);
        Add("Name aus RTF in reinen Text gewandelt (Namen bleiben reiner Text) – Gruppen", report.GroupNamesConvertedFromRtf);
        Add("Bereich im neuen System nicht vorhanden, Gruppe gilt für alle Bereiche – Gruppen", report.GroupsWithUnknownDepartment);
        Add("Bereich im neuen System gelöscht – Gruppen", report.GroupsWithDeletedDepartment);
        Add("Ohne deutschen Namen übernommen – Gruppen", report.GroupsWithoutGermanName);
        Add("Ohne deutschen Titel übernommen – Textblöcke", report.BlocksWithoutGermanTitle);
        Add("Name gekürzt – Gruppen", report.GroupNamesShortened);
        Add("Titel gekürzt – Textblöcke", report.BlockTitlesShortened);
        Add("Sortierung fehlte oder lag ausserhalb des Bereichs – Gruppen", report.GroupSortOrdersAdjusted);
        Add("Sortierung fehlte oder lag ausserhalb des Bereichs – Textblöcke", report.BlockSortOrdersAdjusted);
        Add("Ohne übernommene Gruppe ausgelassen – Textblöcke", report.BlocksWithoutGroup);

        if (report.AmbiguousTexts.Count > 0)
        {
            report.Issues.Add(
                $"Im Altsystem gibt es mehr Textzeilen als Sprachen; die Texte bitte prüfen: {string.Join(", ", report.AmbiguousTexts)}.");
        }
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= AuditNameMaxLength ? value : value[..AuditNameMaxLength];
}
