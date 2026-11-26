using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Quotation.Domain.Contracts;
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
/// Formatierung, die ein Vertragstext bei der Umwandlung aus dem Altsystem verloren hat. Genannt
/// sind nur die Arten, kein Inhalt.
/// </summary>
/// <param name="BlockLegacyId">Alte Id des Textblocks (<c>intContractDetailID</c>).</param>
/// <param name="Language">Sprache des Textes.</param>
/// <param name="Lost">Arten der verlorenen Formatierung, z. B. «Schriftfarbe».</param>
public sealed record ContractFormattingLoss(int BlockLegacyId, string Language, IReadOnlyList<string> Lost);

/// <summary>Ergebnis der Übernahme der Verträge. Der Bericht nennt nur Schlüssel des Altsystems, keine Texte.</summary>
public sealed class ContractImportReport
{
    public string Tables { get; init; } = string.Empty;

    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Verträge übernommen werden.</summary>
    public int LegacyCompanyId { get; init; }

    /// <summary>Zeilen in <c>tblContract.json</c>.</summary>
    public int SourceContracts { get; set; }

    /// <summary>Zeilen in <c>tblContractDetail.json</c>.</summary>
    public int SourceBlocks { get; set; }

    public int ImportedContracts { get; set; }

    public int ImportedContractsAsDeleted { get; set; }

    public int ImportedBlocks { get; set; }

    public int ImportedBlocksAsDeleted { get; set; }

    /// <summary>
    /// Verträge, die bereits bei einem früheren Lauf übernommen wurden (samt ihren Textblöcken).
    /// Sie werden nicht noch einmal übernommen; nachgetragen wird nur die Formatierung ihrer
    /// Vertragstexte (<see cref="BackfilledLegacyIds"/>).
    /// </summary>
    public int Skipped { get; set; }

    /// <summary>Verträge anderer Firmen des Altsystems; sie werden nicht übernommen.</summary>
    public int SkippedOtherCompany { get; set; }

    /// <summary>Verträge, die nicht übernommen werden konnten (samt ihren Textblöcken).</summary>
    public int Failed { get; set; }

    /// <summary>Alte Ids (<c>intContractID</c>) der in diesem Lauf übernommenen Verträge.</summary>
    public List<int> ImportedLegacyIds { get; } = [];

    /// <summary>
    /// Alte Ids (<c>intContractDetailID</c>) der in diesem Lauf übernommenen Textblöcke, deren
    /// Text im Altsystem RTF war. Der Vertragstext ist als formatierter Text übernommen: Zeichen,
    /// Absätze, Zeilenumbrüche, Tabulatoren, fett, kursiv, unterstrichen, Aufzählungen und
    /// Nummerierungen bleiben erhalten. Verloren gehen Schriftart, Schriftgrösse, Schriftfarbe,
    /// Ausrichtung, Tabellenraster und Bilder; was davon vorkam, steht je Text in
    /// <see cref="FormattingLost"/>. (Ein Titel in RTF wird zu reinem Text.)
    /// </summary>
    public List<int> RtfBlockLegacyIds { get; } = [];

    /// <summary>
    /// Je Textblock und Sprache, was der Vertragstext bei der Umwandlung verloren hat – für die in
    /// diesem Lauf übernommenen und für die nachgetragenen Texte.
    /// </summary>
    public List<ContractFormattingLoss> FormattingLost { get; } = [];

    /// <summary>
    /// Alte Ids der bereits vorhandenen Verträge, bei denen in diesem Lauf die Formatierung
    /// mindestens eines Vertragstexts nachgetragen wurde.
    /// </summary>
    public List<int> BackfilledLegacyIds { get; } = [];

    /// <summary>
    /// Alte Ids der Textblöcke, deren Vertragstext in diesem Lauf durch den neu gewandelten
    /// (formatierten) Text ersetzt wurde.
    /// </summary>
    public List<int> BackfilledBlockLegacyIds { get; } = [];

    /// <summary>
    /// Alte Ids der bereits vorhandenen Verträge, die im neuen System geändert wurden und deshalb
    /// unberührt bleiben, obwohl mindestens ein Vertragstext vom neu gewandelten abweicht.
    /// </summary>
    public List<int> NotBackfilledChangedLegacyIds { get; } = [];

    /// <summary>Alte Ids der Textblöcke dieser Verträge, deren Vertragstext vom neu gewandelten abweicht.</summary>
    public List<int> NotBackfilledChangedBlockLegacyIds { get; } = [];

    /// <summary>
    /// Alte Ids der Textblöcke unveränderter Verträge, bei denen das Nachtragen nicht möglich war
    /// (der formatierte Text ist zu lang, oder der Text ist im Altsystem inzwischen leer). Der
    /// Grund steht in <see cref="Issues"/>.
    /// </summary>
    public List<int> BackfillFailedBlockLegacyIds { get; } = [];

    /// <summary>Alte Ids der Verträge, deren Bereich es im neuen System nicht gibt; sie sind ohne Bereich übernommen.</summary>
    public List<int> DepartmentNotFoundLegacyIds { get; } = [];

    /// <summary>Alte Ids der Textblöcke, deren Vertrag im Export fehlt; sie sind nicht übernommen.</summary>
    public List<int> OrphanBlockLegacyIds { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Tables}: {SourceContracts} Verträge und {SourceBlocks} Textblöcke in der Quelle (Firma {LegacyCompanyId} des Altsystems); " +
        $"{ImportedContracts} Verträge übernommen (davon {ImportedContractsAsDeleted} als gelöscht) mit {ImportedBlocks} Textblöcken " +
        $"(davon {ImportedBlocksAsDeleted} als gelöscht, {RtfBlockLegacyIds.Count} aus RTF in formatierten Text gewandelt); " +
        $"{Skipped} Verträge bereits vorhanden: bei {BackfilledLegacyIds.Count} die Formatierung von " +
        $"{BackfilledBlockLegacyIds.Count} Textblöcken nachgetragen, {NotBackfilledChangedLegacyIds.Count} unberührt gelassen, " +
        $"weil im neuen System geändert ({NotBackfilledChangedBlockLegacyIds.Count} Textblöcke weichen ab), " +
        $"{BackfillFailedBlockLegacyIds.Count} Textblöcke nicht nachgetragen; " +
        $"{FormattingLost.Count} Texte mit verlorener Formatierung (z. B. Schriftfarbe); " +
        $"{SkippedOtherCompany} Verträge übersprungen (andere Firma), " +
        $"{OrphanBlockLegacyIds.Count} Textblöcke ohne Vertrag, {Failed} Verträge fehlgeschlagen" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>Zeile aus <c>tblContract.json</c> (Export: <c>exports/contracts.tblContract.sql</c>).</summary>
public sealed record LegacyContractRow(
    int Id,
    int? SortOrder,
    string? Name,
    int? DepartmentId,
    int? CompanyId,
    bool IsDeleted,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    public static IReadOnlyList<LegacyContractRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    private static LegacyContractRow Parse(JsonElement row) =>
        new(
            ContractImportJson.ReadInt(row, "intContractID") ?? throw new FormatException("intContractID fehlt."),
            ContractImportJson.ReadInt(row, "intSort"),
            ContractImportJson.ReadText(row, "strDescription"),
            ContractImportJson.ReadInt(row, "intCompDepID"),
            ContractImportJson.ReadInt(row, "intCompanyID"),
            ContractImportJson.IsDeleted(row),
            ContractImportJson.ReadDateTime(row, "dtmCreatedDate"),
            ContractImportJson.ReadUser(row, "strCreatedByName", "intCreatedBy"),
            ContractImportJson.ReadDateTime(row, "dtmUpdatedDate"),
            ContractImportJson.ReadUser(row, "strUpdatedByName", "intUpdatedBy"));
}

/// <summary>Zeile aus <c>tblContractDetail.json</c> (Export: <c>exports/contracts.tblContractDetail.sql</c>).</summary>
/// <param name="Titles">Titel je Sprache (de, fr, it, en), wie im Altsystem gespeichert.</param>
/// <param name="Texts">Vertragstext je Sprache, wie im Altsystem gespeichert (RTF oder reiner Text).</param>
public sealed record LegacyContractBlockRow(
    int Id,
    int? ContractId,
    int? SortOrder,
    IReadOnlyDictionary<string, string> Titles,
    IReadOnlyDictionary<string, string> Texts,
    int TitleTextRows,
    int TextTextRows,
    bool IsDeleted,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    public static IReadOnlyList<LegacyContractBlockRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    private static LegacyContractBlockRow Parse(JsonElement row) =>
        new(
            ContractImportJson.ReadInt(row, "intContractDetailID") ?? throw new FormatException("intContractDetailID fehlt."),
            ContractImportJson.ReadInt(row, "intContractID"),
            ContractImportJson.ReadInt(row, "intSort"),
            ContractImportJson.ReadTexts(row, "strTitle_"),
            ContractImportJson.ReadTexts(row, "strText_"),
            ContractImportJson.ReadInt(row, "intTitleTextRows") ?? 0,
            ContractImportJson.ReadInt(row, "intTextTextRows") ?? 0,
            ContractImportJson.IsDeleted(row),
            ContractImportJson.ReadDateTime(row, "dtmCreatedDate"),
            ContractImportJson.ReadUser(row, "strCreatedByName", "intCreatedBy"),
            ContractImportJson.ReadDateTime(row, "dtmUpdatedDate"),
            ContractImportJson.ReadUser(row, "strUpdatedByName", "intUpdatedBy"));
}

/// <summary>Liest die Felder der exportierten JSON-Zeilen der Verträge.</summary>
internal static class ContractImportJson
{
    private static readonly string[] Languages = ["de", "fr", "it", "en"];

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

    public static Dictionary<string, string> ReadTexts(JsonElement row, string prefix) =>
        Languages.ToDictionary(language => language, language => ReadText(row, prefix + language) ?? string.Empty, StringComparer.Ordinal);
}

/// <summary>
/// Übernimmt die Verträge (Altsystem: Gruppen in <c>tblContract</c>) mit ihren Textblöcken
/// (<c>tblContractDetail</c>, Texte je Sprache aus <c>tblTextDetail</c>) aus den exportierten
/// JSON-Dateien, samt gelöschter Zeilen. Liest keine Altdatenbank. Wiederholbar: Bereits
/// übernommene Verträge werden an der alten Id erkannt und nicht noch einmal übernommen; ein
/// zweiter Lauf mit denselben Dateien ändert nichts.
/// </summary>
/// <remarks>
/// <para>
/// Die Vertragstexte sind im Altsystem RTF. Sie werden als formatierter Text übernommen
/// (<see cref="LegacyRtf"/>, <c>docs/druck/formatierte-texte.md</c>): Zeichen, Absätze,
/// Zeilenumbrüche, Tabulatoren, fett, kursiv, unterstrichen, Aufzählungen und Nummerierungen
/// bleiben erhalten. Schriftart, Schriftgrösse, Schriftfarbe, Ausrichtung, Tabellenraster und
/// Bilder gehen verloren; der Bericht nennt je Textblock und Sprache, was davon vorkam
/// (<see cref="ContractImportReport.FormattingLost"/>). Der Titel bleibt reiner Text
/// (<see cref="LegacyContractText"/>).
/// </para>
/// <para>
/// Formatierung nachtragen: Frühere Läufe haben die Vertragstexte als reinen Text übernommen
/// (eine Migration hat ihn seither in Absätze gewandelt). Bei einem bereits übernommenen Vertrag
/// ersetzt dieser Lauf deshalb jeden Vertragstext, der nicht dem neu gewandelten entspricht –
/// aber nur, wenn der Vertrag im neuen System seit der Übernahme nicht geändert wurde
/// (<c>IsUntouchedSinceImport</c>; der Änderungsstempel steht am Vertrag und wechselt auch bei
/// einer Änderung an einem Textblock). Geänderte Verträge bleiben unberührt und stehen im Bericht.
/// Titel, Sortierung, Name und Bereich werden nie nachgeführt.
/// </para>
/// <para>
/// Der Bereich (<c>intCompDepID</c>) wird über die alte Id der Bereiche zugeordnet; die Bereiche
/// müssen deshalb vorher übernommen sein (Befehl <c>departments</c>). Ein Vertrag wird ganz oder
/// gar nicht übernommen: Scheitert einer seiner Textblöcke, bleibt der Vertrag für einen
/// späteren Lauf offen.
/// </para>
/// </remarks>
public static class ContractImport
{
    public const string Command = "contracts";

    /// <summary>Dateien im Export-Ordner, die verarbeitet werden.</summary>
    public const string ContractFile = "tblContract.json";

    public const string BlockFile = "tblContractDetail.json";

    /// <summary>Firma des Altsystems, wenn an der Firma des Mandanten keine steht.</summary>
    public const int DefaultLegacyCompanyId = 1;

    private const string Tables = "tblContract/tblContractDetail";
    private const int UserNameMaxLength = 100;

    /// <summary>Art «Bild» in der Liste der verlorenen Formatierung.</summary>
    private const string PictureLoss = "Bild";

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>
    /// Führt die Übernahme aus. Exit-Code: 0 = in Ordnung, 1 = Abbruch vor dem Speichern
    /// (Datei fehlt oder ist unlesbar), 2 = mindestens ein Vertrag ist fehlgeschlagen oder die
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
        var contractPath = Path.Combine(directory, ContractFile);
        var blockPath = Path.Combine(directory, BlockFile);
        foreach (var path in new[] { contractPath, blockPath })
        {
            if (!File.Exists(path))
            {
                await Console.Error.WriteLineAsync($"Abbruch: {path} fehlt.");
                return 1;
            }
        }

        IReadOnlyList<LegacyContractRow> contracts;
        IReadOnlyList<LegacyContractBlockRow> blocks;
        var reading = contractPath;
        try
        {
            contracts = LegacyContractRow.ReadFile(contractPath);
            reading = blockPath;
            blocks = LegacyContractBlockRow.ReadFile(blockPath);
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

        // Bereiche des Mandanten nach ihrer alten Id, auch gelöschte: Ein alter Vertrag darf auf
        // einen gelöschten Bereich verweisen.
        var departmentRows = await systemAdmin.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId && department.LegacyId != null)
            .Select(department => new { department.Id, department.LegacyId })
            .ToListAsync(cancellationToken);
        var departments = departmentRows.ToDictionary(row => row.LegacyId!.Value, row => row.Id.Value);

        var context = services.GetRequiredService<QuotationDbContext>();
        var report = await ImportAsync(context, contracts, blocks, departments, tenantId, legacyCompanyId, dryRun, cancellationToken);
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

                // Umlaute lesbar statt als ü; der Bericht wird von Menschen geprüft.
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
    /// Übernimmt die Zeilen in den Kontext, trägt bei bereits übernommenen Verträgen die
    /// Formatierung nach und speichert, ausser im Probelauf.
    /// </summary>
    /// <param name="context">Datenbankkontext des Moduls Offerten.</param>
    /// <param name="contracts">Zeilen aus <c>tblContract.json</c>.</param>
    /// <param name="blocks">Zeilen aus <c>tblContractDetail.json</c>.</param>
    /// <param name="departments">Bereiche des Mandanten: alte Id (<c>intCompDepID</c>) → Id im neuen System.</param>
    /// <param name="tenantId">Mandant, dem die Verträge zugeordnet werden.</param>
    /// <param name="legacyCompanyId">Firma des Altsystems (<c>intCompanyID</c>), deren Verträge zum Mandanten gehören.</param>
    /// <param name="dryRun">Probelauf: nichts speichern.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    public static async Task<ContractImportReport> ImportAsync(
        QuotationDbContext context,
        IReadOnlyList<LegacyContractRow> contracts,
        IReadOnlyList<LegacyContractBlockRow> blocks,
        IReadOnlyDictionary<int, Guid> departments,
        Guid tenantId,
        int legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(contracts);
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(departments);

        var report = new ContractImportReport
        {
            Tables = Tables,
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
            SourceContracts = contracts.Count,
            SourceBlocks = blocks.Count,
        };

        var set = context.Set<Contract>();

        // Bereits übernommene Verträge samt allen Textblöcken, auch gelöschten (ohne Löschfilter):
        // Sie werden nicht noch einmal übernommen; nachgetragen wird die Formatierung ihrer Texte.
        var alreadyImported = (await set
                .IgnoreQueryFilters()
                .Where(contract => contract.TenantId == tenantId && contract.LegacyId != null)
                .ToListAsync(cancellationToken))
            .GroupBy(contract => contract.LegacyId!.Value)
            .ToDictionary(group => group.Key, group => group.First());

        var knownContracts = contracts.Select(row => row.Id).ToHashSet();
        foreach (var orphan in blocks.Where(block => block.ContractId is not { } id || !knownContracts.Contains(id)).OrderBy(block => block.Id))
        {
            report.OrphanBlockLegacyIds.Add(orphan.Id);
            report.Issues.Add(
                $"Textblock {orphan.Id}: sein Vertrag {orphan.ContractId?.ToString(CultureInfo.InvariantCulture) ?? "(leer)"} fehlt im Export; nicht übernommen.");
        }

        var blocksByContract = blocks
            .Where(block => block.ContractId is not null)
            .GroupBy(block => block.ContractId!.Value)
            .ToDictionary(group => group.Key, group => group.OrderBy(block => block.Id).ToList());

        var seen = new HashSet<int>();
        foreach (var row in contracts.OrderBy(row => row.Id))
        {
            if (!seen.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Vertrag {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (row.CompanyId != legacyCompanyId)
            {
                report.SkippedOtherCompany++;
                report.Issues.Add(
                    $"Vertrag {row.Id}: gehört im Altsystem zur Firma {row.CompanyId?.ToString(CultureInfo.InvariantCulture) ?? "(leer)"}, " +
                    $"übernommen wird die Firma {legacyCompanyId}; nicht übernommen.");
                continue;
            }

            if (alreadyImported.TryGetValue(row.Id, out var existing))
            {
                report.Skipped++;
                BackfillFormatting(existing, row, blocksByContract.GetValueOrDefault(row.Id) ?? [], report);
                continue;
            }

            // Meldungen und Zähler dieses Vertrags gelten erst, wenn er ganz übernommen ist.
            var issues = new List<string>();
            var rtfBlocks = new List<int>();
            var losses = new List<ContractFormattingLoss>();
            var deletedBlocks = 0;
            var departmentMissing = false;

            Guid? departmentId = null;
            if (row.DepartmentId is > 0)
            {
                if (departments.TryGetValue(row.DepartmentId.Value, out var mapped))
                {
                    departmentId = mapped;
                }
                else
                {
                    departmentMissing = true;
                    issues.Add(
                        $"Vertrag {row.Id}: den Bereich {row.DepartmentId.Value} des Altsystems gibt es im neuen System nicht " +
                        "(Befehl «departments» zuerst ausführen?); ohne Bereich übernommen.");
                }
            }

            if (string.IsNullOrWhiteSpace(row.Name))
            {
                issues.Add($"Vertrag {row.Id}: hat keinen Namen; unverändert übernommen, in der Maske bitte ergänzen.");
            }

            Contract contract;
            var blockRows = blocksByContract.GetValueOrDefault(row.Id) ?? [];
            try
            {
                contract = Contract.Create(ContractId.New(), SortOrderOf(row.SortOrder, $"Vertrag {row.Id}", issues), row.Name, departmentId, row.Id);

                var seenBlocks = new HashSet<int>();
                foreach (var blockRow in blockRows)
                {
                    if (!seenBlocks.Add(blockRow.Id))
                    {
                        throw new InvalidDataException($"Textblock {blockRow.Id} kommt in den Quelldaten mehrfach vor.");
                    }

                    AddBlock(contract, blockRow, issues, rtfBlocks, losses);
                    if (blockRow.IsDeleted)
                    {
                        deletedBlocks++;
                    }
                }
            }
            catch (Exception exception) when (exception is DomainException or InvalidDataException)
            {
                report.Failed++;
                report.Issues.Add($"Vertrag {row.Id}: {exception.Message} Der Vertrag wurde samt seinen Textblöcken nicht übernommen.");
                continue;
            }

            contract.SetTenant(tenantId);
            contract.SetCreated(ToOffset(row.CreatedAt), Limit(row.CreatedBy));
            if (row.UpdatedAt is not null)
            {
                contract.SetModified(ToOffset(row.UpdatedAt), Limit(row.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                var deletedAt = ToOffset(row.UpdatedAt ?? row.CreatedAt);
                var deletedBy = Limit(row.UpdatedBy);

                // Ein gelöschter Vertrag hat keine aktiven Textblöcke mehr.
                deletedBlocks = blockRows.Count;
                contract.RemoveAllBlocks(deletedAt, deletedBy);
                contract.MarkDeleted(deletedAt, deletedBy);
                report.ImportedContractsAsDeleted++;
            }

            report.ImportedContracts++;
            report.ImportedLegacyIds.Add(row.Id);
            report.ImportedBlocks += blockRows.Count;
            report.ImportedBlocksAsDeleted += deletedBlocks;
            report.RtfBlockLegacyIds.AddRange(rtfBlocks);
            report.FormattingLost.AddRange(losses);
            report.Issues.AddRange(issues);
            if (departmentMissing)
            {
                report.DepartmentNotFoundLegacyIds.Add(row.Id);
            }

            await set.AddAsync(contract, cancellationToken);
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>
    /// Trägt bei einem früher übernommenen Vertrag die Formatierung der Vertragstexte nach: Jeder
    /// Vertragstext, der nicht dem neu gewandelten entspricht, wird durch diesen ersetzt. Wurde
    /// der Vertrag im neuen System geändert, bleibt er unberührt und steht im Bericht.
    /// </summary>
    /// <remarks>
    /// Verglichen wird die geprüfte Form beider Texte: Ein gespeicherter Text, der sich vom neu
    /// gewandelten nur durch die Schreibweise unterscheidet (etwa Leerzeilen am Ende, die die
    /// Migration stehen liess), gilt als gleich. Ein zweiter Lauf findet deshalb nichts mehr.
    /// Ein vorhandener Text wird nie durch einen leeren ersetzt.
    /// </remarks>
    private static void BackfillFormatting(
        Contract contract,
        LegacyContractRow row,
        IReadOnlyList<LegacyContractBlockRow> blockRows,
        ContractImportReport report)
    {
        var untouched = IsUntouchedSinceImport(contract, row);
        var blocks = contract.Blocks
            .Where(block => block.LegacyId is not null)
            .GroupBy(block => block.LegacyId!.Value)
            .ToDictionary(group => group.Key, group => group.First());

        var backfilled = false;
        var leftUnchanged = false;
        var seen = new HashSet<int>();
        foreach (var blockRow in blockRows)
        {
            if (!seen.Add(blockRow.Id))
            {
                // Doppelte Zeile der Quelle: Es gilt die erste, wie bei der Übernahme.
                continue;
            }

            if (!blocks.TryGetValue(blockRow.Id, out var block))
            {
                report.Issues.Add(
                    $"Vertrag {row.Id}: Textblock {blockRow.Id} des Altsystems fehlt im neuen System " +
                    "(nach der ersten Übernahme angelegt?); er wird nicht nachträglich übernommen.");
                continue;
            }

            var replacements = new Dictionary<LanguageCode, string>();
            var losses = new List<ContractFormattingLoss>();
            var emptied = new List<string>();
            foreach (var language in LanguageCode.All)
            {
                var converted = LegacyRtf.ToRichText(blockRow.Texts.GetValueOrDefault(language.Value));
                var text = ContractBlock.NormalizeText(converted.RichText);
                var stored = ContractBlock.NormalizeText(block.OwnTextIn(language).Text);
                if (string.Equals(stored, text, StringComparison.Ordinal))
                {
                    continue;
                }

                if (text.Length == 0)
                {
                    emptied.Add(language.Value);
                    continue;
                }

                replacements[language] = text;
                var lost = LostOf(converted);
                if (lost.Count > 0)
                {
                    losses.Add(new ContractFormattingLoss(blockRow.Id, language.Value, lost));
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
                    if (contract.ReplaceBlockTexts(block.Id, replacements))
                    {
                        backfilled = true;
                        report.BackfilledBlockLegacyIds.Add(blockRow.Id);
                        report.FormattingLost.AddRange(losses);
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
    /// Der Vertrag trägt noch die Änderungs-Angaben der Übernahme: keine, die des Altsystems oder
    /// die eines früheren Laufs dieses Werkzeugs (wie bei der Übernahme der Benutzer und der
    /// Vorlagen). Der Stempel steht am Vertrag: Jede Änderung in der Maske, auch nur an einem
    /// Textblock, erhöht seine Revision und schreibt damit seine Zeile.
    /// </summary>
    private static bool IsUntouchedSinceImport(Contract contract, LegacyContractRow row)
    {
        var modifiedBy = contract.ModifiedBy;
        if (string.IsNullOrWhiteSpace(modifiedBy)
            || modifiedBy.StartsWith(LegacyJson.LegacyUserPrefix, StringComparison.Ordinal)
            || string.Equals(modifiedBy, ImportUser.Name, StringComparison.Ordinal))
        {
            return true;
        }

        // Ein Export mit Namen statt Ids (strUpdatedByName): unverändert ist der Vertrag, wenn er
        // noch genau die Änderungs-Angaben des Altsystems trägt.
        return row.UpdatedAt is not null
            && string.Equals(modifiedBy, Limit(row.UpdatedBy), StringComparison.Ordinal)
            && contract.ModifiedAt == ToOffset(row.UpdatedAt);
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

    private static void AddBlock(
        Contract contract,
        LegacyContractBlockRow row,
        List<string> issues,
        List<int> rtfBlocks,
        List<ContractFormattingLoss> losses)
    {
        if (row.TitleTextRows > LanguageCode.All.Count || row.TextTextRows > LanguageCode.All.Count)
        {
            issues.Add(
                $"Textblock {row.Id}: im Altsystem gibt es mehr Textzeilen als Sprachen " +
                $"(Titel {row.TitleTextRows}, Text {row.TextTextRows}); die Texte bitte prüfen.");
        }

        var wasRtf = false;
        var texts = new List<ContractBlockText>();
        foreach (var language in LanguageCode.All)
        {
            var sourceTitle = row.Titles[language.Value];
            var converted = LegacyRtf.ToRichText(row.Texts[language.Value]);
            wasRtf |= LegacyContractText.IsRtf(sourceTitle) || converted.WasRtf;

            // Der Titel ist reiner Text und einzeilig: Zeilenumbrüche und Tabulatoren werden zu Leerzeichen.
            var title = string.Join(
                ' ',
                LegacyContractText.ToPlainText(sourceTitle).Split(['\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

            // Der Vertragstext ist formatierter Text; die Domäne prüft ihn beim Setzen noch einmal.
            var text = converted.RichText;
            if (title.Length > 0 || !RichText.IsEmpty(text))
            {
                texts.Add(new ContractBlockText(language, title, text));
            }

            var lost = LostOf(converted);
            if (lost.Count > 0)
            {
                losses.Add(new ContractFormattingLoss(row.Id, language.Value, lost));
            }
        }

        if (wasRtf)
        {
            rtfBlocks.Add(row.Id);
        }

        if (!texts.Any(text => text.Language.Value == LanguageCode.Default.Value && text.Title.Length > 0))
        {
            issues.Add($"Textblock {row.Id}: hat keinen deutschen Titel; unverändert übernommen, in der Maske bitte ergänzen.");
        }

        var block = contract.AddBlock(ContractBlockId.New(), SortOrderOf(row.SortOrder, $"Textblock {row.Id}", issues), texts, row.Id);
        block.SetCreated(ToOffset(row.CreatedAt), Limit(row.CreatedBy));
        if (row.UpdatedAt is not null)
        {
            block.SetModified(ToOffset(row.UpdatedAt), Limit(row.UpdatedBy));
        }

        if (row.IsDeleted)
        {
            contract.RemoveBlock(block.Id, ToOffset(row.UpdatedAt ?? row.CreatedAt), Limit(row.UpdatedBy));
        }
    }

    /// <summary>Sortierung des Altsystems im zulässigen Bereich; leer wird 0, ein Wert ausserhalb wird begrenzt und gemeldet.</summary>
    private static int SortOrderOf(int? legacy, string what, List<string> issues)
    {
        var value = legacy ?? 0;
        var limited = Math.Clamp(value, 0, Contract.SortOrderMax);
        if (limited != value)
        {
            issues.Add($"{what}: die Sortierung {value} liegt ausserhalb von 0 bis {Contract.SortOrderMax}; übernommen als {limited}.");
        }

        return limited;
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
