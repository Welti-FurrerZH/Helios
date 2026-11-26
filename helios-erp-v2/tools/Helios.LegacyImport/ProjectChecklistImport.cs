using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Modules.Document.Infrastructure.Persistence;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Ergebnis der Übernahme der Projektchecklisten. Der Bericht nennt nur Schlüssel und Nummern
/// des Altsystems, keine Bezeichnungen.
/// </summary>
public sealed class ProjectChecklistImportReport
{
    public string Table { get; init; } = string.Empty;

    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Checklisten übernommen werden.</summary>
    public int LegacyCompanyId { get; init; }

    public int SourceChecklists { get; set; }

    public int SourceSteps { get; set; }

    public int ImportedChecklists { get; set; }

    public int ImportedChecklistsAsDeleted { get; set; }

    public int ImportedSteps { get; set; }

    public int ImportedStepsAsDeleted { get; set; }

    /// <summary>Checklisten, die bei einem früheren Lauf übernommen wurden (samt ihren Punkten).</summary>
    public int SkippedChecklists { get; set; }

    /// <summary>Zeilen anderer Firmen des Altsystems; sie werden nicht übernommen.</summary>
    public int SkippedOtherCompany { get; set; }

    /// <summary>Punkte, deren Checkliste in den Quelldaten der Firma fehlt; sie werden nicht übernommen.</summary>
    public int OrphanSteps { get; set; }

    public int Failed { get; set; }

    /// <summary>Alte Ids der in diesem Lauf übernommenen Checklisten.</summary>
    public List<int> ImportedLegacyIds { get; } = [];

    /// <summary>Alte Ids der in diesem Lauf übernommenen Punkte.</summary>
    public List<int> ImportedStepLegacyIds { get; } = [];

    /// <summary>
    /// Auftragsstatus (Wert des Typs 1092) der übernommenen, nicht gelöschten Punkte mit der Anzahl
    /// Punkte; 0 = keiner.
    /// </summary>
    public SortedDictionary<int, int> OrderStatusUse { get; } = new();

    /// <summary>
    /// Anwendung (<c>intContextType</c>) der übernommenen, nicht gelöschten Punkte mit der Anzahl
    /// Punkte. Die Nummern stammen aus <c>xst_ContextTypeMapping</c>; sie werden unverändert übernommen.
    /// </summary>
    public SortedDictionary<int, int> ContextTypeUse { get; } = new();

    /// <summary>Referenz (<c>intContextType2</c>) der übernommenen, nicht gelöschten Punkte mit der Anzahl Punkte.</summary>
    public SortedDictionary<int, int> ReferenceContextTypeUse { get; } = new();

    /// <summary>
    /// Dokumente (<c>tblTextDocument.intTextDocumentID</c>), auf die übernommene Punkte verweisen,
    /// mit der Anzahl Punkte. Die alte Nummer bleibt am Punkt stehen, auch wenn er mit dem
    /// Dokument der Maske «Dokumente» verknüpft ist.
    /// </summary>
    public SortedDictionary<int, int> TextDocumentUse { get; } = new();

    /// <summary>In diesem Lauf übernommene Punkte, die mit ihrem Dokument verknüpft wurden.</summary>
    public int LinkedSteps { get; set; }

    /// <summary>Bei einem früheren Lauf übernommene Punkte, deren Dokument in diesem Lauf nachgetragen wurde.</summary>
    public int LinkedStepsLater { get; set; }

    /// <summary>Alte Ids der früher übernommenen Punkte, deren Dokument in diesem Lauf nachgetragen wurde.</summary>
    public List<int> LinkedLaterStepLegacyIds { get; } = [];

    /// <summary>
    /// Dokumente des Altsystems, die im neuen System fehlen (Befehl <c>text-documents</c>), mit der
    /// Anzahl Punkte, die deshalb nur die alte Nummer tragen. Ein späterer Lauf trägt die
    /// Verknüpfung nach.
    /// </summary>
    public SortedDictionary<int, int> UnknownTextDocuments { get; } = new();

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Table}: {SourceChecklists} Checklisten und {SourceSteps} Punkte in der Quelle, " +
        $"{ImportedChecklists} Checklisten übernommen (davon {ImportedChecklistsAsDeleted} als gelöscht), " +
        $"{ImportedSteps} Punkte übernommen (davon {ImportedStepsAsDeleted} als gelöscht), " +
        $"{SkippedChecklists} Checklisten übersprungen (bereits vorhanden), {SkippedOtherCompany} Zeilen anderer Firmen ausgelassen, " +
        $"{OrphanSteps} Punkte ohne Checkliste, " +
        $"{LinkedSteps} Punkte mit ihrem Dokument verknüpft, bei {LinkedStepsLater} früher übernommenen Punkten das Dokument nachgetragen, " +
        $"{UnknownTextDocuments.Values.Sum()} Punkte mit fehlendem Dokument, " +
        $"{Failed} fehlgeschlagen{(DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty)}";
}

/// <summary>Zeile aus <c>tblProjectChecklist.json</c> (Export: <c>exports/project-checklists.tblProjectChecklist.sql</c>).</summary>
public sealed record LegacyProjectChecklistRow(
    int Id,
    string? Name,
    bool IsProject,
    bool IsSerialInvoice,
    bool IsPreliminaryPayment,
    int? DepartmentId,
    int? BranchId,
    int? CompanyId,
    bool IsDeleted,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    public static IReadOnlyList<LegacyProjectChecklistRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    private static LegacyProjectChecklistRow Parse(JsonElement row) =>
        new(
            LegacyProjectChecklistJson.ReadInt(row, "intChecklistID") ?? throw new FormatException("intChecklistID fehlt."),
            LegacyProjectChecklistJson.ReadText(row, "strChecklistName"),
            LegacyProjectChecklistJson.ReadFlag(row, "IsProject"),
            LegacyProjectChecklistJson.ReadFlag(row, "IsSerialInvoice"),
            LegacyProjectChecklistJson.ReadFlag(row, "IsPreliminaryPayment"),
            LegacyProjectChecklistJson.ReadInt(row, "intCompDepID"),
            LegacyProjectChecklistJson.ReadInt(row, "intCompDepBraID"),
            LegacyProjectChecklistJson.ReadInt(row, "intCompanyID"),
            LegacyProjectChecklistJson.IsDeleted(row),
            LegacyProjectChecklistJson.ReadDateTime(row, "dtmCreatedDate"),
            LegacyProjectChecklistJson.ReadText(row, "strCreatedByName") ?? $"altsystem:{LegacyProjectChecklistJson.ReadInt(row, "intCreatedBy")}",
            LegacyProjectChecklistJson.ReadDateTime(row, "dtmUpdatedDate"),
            LegacyProjectChecklistJson.ReadText(row, "strUpdatedByName") ?? $"altsystem:{LegacyProjectChecklistJson.ReadInt(row, "intUpdatedBy")}");
}

/// <summary>Zeile aus <c>tblProjectChecklistDetail.json</c> (Export: <c>exports/project-checklists.tblProjectChecklistDetail.sql</c>).</summary>
public sealed record LegacyProjectChecklistDetailRow(
    int Id,
    int? ChecklistId,
    string? Name,
    int? SortOrder,
    bool IsUserInput,
    bool IsRequired,
    bool IsMultipleUse,
    int? OrderStatus,
    int? ContextType,
    int? ReferenceContextType,
    int? TextDocumentId,
    int? CompanyId,
    bool IsDeleted,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    public static IReadOnlyList<LegacyProjectChecklistDetailRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    private static LegacyProjectChecklistDetailRow Parse(JsonElement row) =>
        new(
            LegacyProjectChecklistJson.ReadInt(row, "intChecklistDID") ?? throw new FormatException("intChecklistDID fehlt."),
            LegacyProjectChecklistJson.ReadInt(row, "intChecklistID"),
            LegacyProjectChecklistJson.ReadText(row, "intChecklistStepName"),
            LegacyProjectChecklistJson.ReadInt(row, "intSort"),
            LegacyProjectChecklistJson.ReadFlag(row, "IsUserInput"),
            LegacyProjectChecklistJson.ReadFlag(row, "IsRequired"),
            LegacyProjectChecklistJson.ReadFlag(row, "IsMultipleUse"),
            LegacyProjectChecklistJson.ReadInt(row, "intOrderStatus"),
            LegacyProjectChecklistJson.ReadInt(row, "intContextType"),
            LegacyProjectChecklistJson.ReadInt(row, "intContextType2"),
            LegacyProjectChecklistJson.ReadInt(row, "intTextDocumentID"),
            LegacyProjectChecklistJson.ReadInt(row, "intCompanyID"),
            LegacyProjectChecklistJson.IsDeleted(row),
            LegacyProjectChecklistJson.ReadDateTime(row, "dtmUpdatedDate") ?? LegacyProjectChecklistJson.ReadDateTime(row, "dtmCreatedDate"),
            LegacyProjectChecklistJson.ReadText(row, "strUpdatedByName") ?? $"altsystem:{LegacyProjectChecklistJson.ReadInt(row, "intUpdatedBy")}");
}

/// <summary>Lesen der exportierten Zeilen: Zahlen kommen je nach Export als Zahl oder als Text.</summary>
internal static class LegacyProjectChecklistJson
{
    public static string? ReadText(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static bool IsDeleted(JsonElement row) =>
        string.Equals(ReadText(row, "dbStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase);

    public static int? ReadInt(JsonElement row, string name) =>
        ReadDecimal(row, name) is { } number ? (int)number : (int?)null;

    /// <summary>Schalter des Altsystems (int, 0 oder 1; leer = 0). Auch <c>true</c>/<c>false</c> wird gelesen.</summary>
    public static bool ReadFlag(JsonElement row, string name)
    {
        if (row.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return value.GetBoolean();
        }

        return ReadDecimal(row, name) is { } number && number != 0m;
    }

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

/// <summary>Sparte des neuen Systems zu einer alten Id, mit ihrem Bereich.</summary>
/// <param name="BranchId">Id der Sparte im neuen System.</param>
/// <param name="DepartmentId">Id des Bereichs, zu dem die Sparte gehört.</param>
public readonly record struct ProjectChecklistBranchTarget(Guid BranchId, Guid DepartmentId);

/// <summary>
/// Übernimmt die Projektchecklisten aus den exportierten Dateien <c>tblProjectChecklist.json</c>
/// (Checklisten) und <c>tblProjectChecklistDetail.json</c> (Punkte), auch gelöschte Zeilen. Liest
/// keine Altdatenbank. Wiederholbar: Eine bereits übernommene Checkliste wird an der alten Id
/// erkannt und samt ihren Punkten übersprungen; nachgetragen wird an ihren Punkten einzig das
/// Dokument.
/// </summary>
/// <remarks>
/// <para>
/// Bereich und Sparte werden über ihre alten Ids (<c>intCompDepID</c>, <c>intCompDepBraID</c>)
/// zugeordnet; die Bereiche müssen deshalb vorher übernommen sein (Befehl <c>departments</c>).
/// Auftragsstatus, Anwendung und Referenz bleiben Nummern des Altsystems. Gelöschte Punkte
/// werden mit übernommen, weil Schritte bestehender Dossiers darauf verweisen; die spätere
/// Übernahme der Dossiers ordnet sie über die alte Id des Punktes zu.
/// </para>
/// <para>
/// Das Dokument eines Punktes (<c>intTextDocumentID</c>) wird über die alte Id der Dokumente
/// zugeordnet (Befehl <c>text-documents</c>, Modul Dokumente); die alte Nummer bleibt daneben am
/// Punkt stehen. Fehlt das Dokument, trägt ein späterer Lauf die Verknüpfung nach: an jedem
/// früher übernommenen Punkt (auch einem gelöschten), der eine alte Nummer und noch kein
/// Dokument hat. Ändert ein Benutzer das Dokument in der Maske, leert sie die alte Nummer; ein
/// solcher Punkt wird deshalb nicht mehr angefasst.
/// </para>
/// </remarks>
public static class ProjectChecklistImport
{
    public const string Command = "project-checklists";

    /// <summary>Dateien im Export-Ordner, die verarbeitet werden.</summary>
    public const string ChecklistSourceFile = "tblProjectChecklist.json";
    public const string StepSourceFile = "tblProjectChecklistDetail.json";

    /// <summary>Firma des Altsystems, wenn an der Firma des Mandanten keine steht.</summary>
    public const int DefaultLegacyCompanyId = 1;

    private const string Table = "tblProjectChecklist";
    private const int UserNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>
    /// Führt die Übernahme aus. Rückgabe: 0 = in Ordnung, 1 = Abbruch vor dem Speichern (Datei
    /// fehlt oder ist unlesbar), 2 = mindestens eine Zeile ist fehlgeschlagen.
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
        var checklistPath = Path.Combine(directory, ChecklistSourceFile);
        var stepPath = Path.Combine(directory, StepSourceFile);
        foreach (var path in new[] { checklistPath, stepPath })
        {
            if (!File.Exists(path))
            {
                await Console.Error.WriteLineAsync($"Abbruch: {path} fehlt.");
                return 1;
            }
        }

        IReadOnlyList<LegacyProjectChecklistRow> checklists;
        IReadOnlyList<LegacyProjectChecklistDetailRow> steps;
        var reading = checklistPath;
        try
        {
            checklists = LegacyProjectChecklistRow.ReadFile(checklistPath);
            reading = stepPath;
            steps = LegacyProjectChecklistDetailRow.ReadFile(stepPath);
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

        // Bereiche des Mandanten mit ihren Sparten nach alter Id, auch gelöschte.
        var departmentRows = await systemAdmin.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AsSplitQuery()
            .Where(department => department.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var departments = departmentRows
            .Where(department => department.LegacyId is not null)
            .GroupBy(department => department.LegacyId!.Value)
            .ToDictionary(entries => entries.Key, entries => entries.First().Id.Value);

        var branches = departmentRows
            .SelectMany(department => department.Branches
                .Where(branch => branch.LegacyId is not null)
                .Select(branch => (LegacyId: branch.LegacyId!.Value, Target: new ProjectChecklistBranchTarget(branch.Id.Value, department.Id.Value))))
            .GroupBy(entry => entry.LegacyId)
            .ToDictionary(entries => entries.Key, entries => entries.First().Target);

        // Dokumente des Mandanten (Modul Dokumente) nach alter Id, auch gelöschte.
        var textDocuments = await LoadTextDocumentsAsync(services.GetRequiredService<DocumentDbContext>(), tenantId, cancellationToken);

        var context = services.GetRequiredService<ProjectDbContext>();
        var report = await ImportAsync(
            context, checklists, steps, departments, branches, textDocuments, tenantId, legacyCompanyId, dryRun, cancellationToken);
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
    /// <param name="departments">Bereiche des Mandanten: alte Id (<c>intCompDepID</c>) -> neue Id.</param>
    /// <param name="branches">Sparten des Mandanten: alte Id (<c>intCompDepBraID</c>) -> neue Id mit Bereich.</param>
    /// <param name="textDocuments">Dokumente des Mandanten: alte Id (<c>intTextDocumentID</c>) -> neue Id.</param>
    public static async Task<ProjectChecklistImportReport> ImportAsync(
        ProjectDbContext context,
        IReadOnlyList<LegacyProjectChecklistRow> checklists,
        IReadOnlyList<LegacyProjectChecklistDetailRow> steps,
        IReadOnlyDictionary<int, Guid> departments,
        IReadOnlyDictionary<int, ProjectChecklistBranchTarget> branches,
        IReadOnlyDictionary<int, Guid> textDocuments,
        Guid tenantId,
        int legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(checklists);
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(departments);
        ArgumentNullException.ThrowIfNull(branches);
        ArgumentNullException.ThrowIfNull(textDocuments);

        var report = new ProjectChecklistImportReport
        {
            Table = Table,
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
            SourceChecklists = checklists.Count,
            SourceSteps = steps.Count,
        };

        var set = context.Set<ProjectChecklist>();
        var alreadyImported = (await set
                .IgnoreQueryFilters()
                .Where(checklist => checklist.TenantId == tenantId && checklist.LegacyId != null)
                .Select(checklist => checklist.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Punkte der Firma je Checkliste; doppelte Ids und fremde Firmen fallen hier heraus.
        var stepsByChecklist = new Dictionary<int, List<LegacyProjectChecklistDetailRow>>();
        var seenSteps = new HashSet<int>();
        foreach (var step in steps.OrderBy(row => row.Id))
        {
            if (!seenSteps.Add(step.Id))
            {
                report.Failed++;
                report.Issues.Add($"Punkt {step.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (step.CompanyId != legacyCompanyId)
            {
                report.SkippedOtherCompany++;
                continue;
            }

            if (!stepsByChecklist.TryGetValue(step.ChecklistId ?? 0, out var list))
            {
                list = [];
                stepsByChecklist[step.ChecklistId ?? 0] = list;
            }

            list.Add(step);
        }

        // Bezeichnungen der nicht gelöschten Checklisten je Bereich, Sparte und Art: Doppelte lehnt
        // die Maske beim nächsten Speichern ab.
        var activeNames = new HashSet<(Guid? DepartmentId, Guid? BranchId, bool IsProject, string Name)>();
        var seenChecklists = new HashSet<int>();
        foreach (var row in checklists.OrderBy(row => row.Id))
        {
            if (!seenChecklists.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Checkliste {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (row.CompanyId != legacyCompanyId)
            {
                report.SkippedOtherCompany++;
                report.Issues.Add(
                    $"Checkliste {row.Id}: gehört im Altsystem zur Firma {row.CompanyId?.ToString(CultureInfo.InvariantCulture) ?? "(leer)"}, " +
                    $"übernommen wird die Firma {legacyCompanyId}; nicht übernommen.");
                continue;
            }

            stepsByChecklist.Remove(row.Id, out var checklistSteps);
            checklistSteps ??= [];

            if (alreadyImported.Contains(row.Id))
            {
                report.SkippedChecklists++;
                continue;
            }

            var pendingIssues = new List<string>();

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
                    pendingIssues.Add(
                        $"Checkliste {row.Id}: Bereich {row.DepartmentId} des Altsystems ist nicht übernommen (Befehl «departments»); " +
                        "ohne Bereich übernommen.");
                }
            }

            // Sparte: 0 oder leer heisst «keine Sparte».
            Guid? branchId = null;
            if (row.BranchId is > 0)
            {
                if (!branches.TryGetValue(row.BranchId.Value, out var target))
                {
                    pendingIssues.Add(
                        $"Checkliste {row.Id}: Sparte {row.BranchId} des Altsystems ist nicht übernommen (Befehl «departments»); " +
                        "ohne Sparte übernommen.");
                }
                else if (departmentId is null)
                {
                    pendingIssues.Add(
                        $"Checkliste {row.Id}: Sparte {row.BranchId} ohne Bereich; ohne Sparte übernommen (eine Sparte setzt einen Bereich voraus).");
                }
                else
                {
                    branchId = target.BranchId;
                    if (target.DepartmentId != departmentId)
                    {
                        pendingIssues.Add(
                            $"Checkliste {row.Id}: Sparte {row.BranchId} gehört nicht zum Bereich {row.DepartmentId}; unverändert übernommen, in der Maske bitte bereinigen.");
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(row.Name))
            {
                pendingIssues.Add($"Checkliste {row.Id}: hat keine Bezeichnung; unverändert übernommen, in der Maske bitte ergänzen.");
            }

            var stepData = new List<ProjectChecklistStepData>();
            var deletedSteps = new List<(ProjectChecklistStepId Id, LegacyProjectChecklistDetailRow Row)>();
            foreach (var step in checklistSteps.OrderBy(entry => entry.SortOrder ?? 0).ThenBy(entry => entry.Id))
            {
                var stepId = ProjectChecklistStepId.New();

                // Dokument: 0 oder leer heisst «keines». Fehlt es im neuen System, bleibt nur die
                // alte Nummer am Punkt; ein späterer Lauf trägt die Verknüpfung nach.
                Guid? textDocumentId =
                    step.TextDocumentId is > 0 && textDocuments.TryGetValue(step.TextDocumentId.Value, out var linkedDocument)
                        ? linkedDocument
                        : null;

                stepData.Add(new ProjectChecklistStepData(
                    stepId,
                    NotNegative(step.SortOrder, $"Punkt {step.Id}: Sortierung", pendingIssues),
                    step.Name,
                    NotNegative(step.OrderStatus, $"Punkt {step.Id}: Auftragsstatus", pendingIssues),
                    NotNegative(step.ContextType, $"Punkt {step.Id}: Anwendung", pendingIssues),
                    NotNegative(step.ReferenceContextType, $"Punkt {step.Id}: Referenz", pendingIssues),
                    step.TextDocumentId is > 0 ? step.TextDocumentId : null,
                    step.IsUserInput,
                    step.IsRequired,
                    step.IsMultipleUse,
                    step.Id,
                    textDocumentId));

                if (step.IsDeleted)
                {
                    deletedSteps.Add((stepId, step));
                }
                else if (string.IsNullOrWhiteSpace(step.Name))
                {
                    pendingIssues.Add($"Punkt {step.Id}: hat keine Bezeichnung; unverändert übernommen, in der Maske bitte ergänzen.");
                }
            }

            ProjectChecklist checklist;
            try
            {
                checklist = ProjectChecklist.Create(
                    ProjectChecklistId.New(),
                    new ProjectChecklistSettings(
                        row.Name,
                        departmentId,
                        branchId,
                        row.IsProject,
                        row.IsSerialInvoice,
                        row.IsPreliminaryPayment),
                    stepData,
                    row.Id);

                foreach (var (stepId, step) in deletedSteps)
                {
                    checklist.RemoveStep(stepId, ToOffset(step.UpdatedAt), Limit(step.UpdatedBy));
                }
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Checkliste {row.Id} (mit {checklistSteps.Count} Punkten): {exception.Message}");
                continue;
            }

            // Erst jetzt steht fest, dass die Checkliste übernommen wird: Die Befunde zu ihr zählen.
            report.Issues.AddRange(pendingIssues);

            if (!row.IsDeleted
                && checklist.Name.Length > 0
                && !activeNames.Add((departmentId, branchId, row.IsProject, checklist.Name.ToUpperInvariant())))
            {
                report.Issues.Add(
                    $"Checkliste {row.Id}: gleiche Bezeichnung wie eine andere Checkliste desselben Bereichs, derselben Sparte und Art; " +
                    "unverändert übernommen, in der Maske bitte umbenennen (das Speichern verlangt eine eindeutige Bezeichnung).");
            }

            foreach (var step in checklistSteps.Where(entry => !entry.IsDeleted && !row.IsDeleted))
            {
                Count(report.OrderStatusUse, Math.Max(step.OrderStatus ?? 0, 0));
                Count(report.ContextTypeUse, Math.Max(step.ContextType ?? 0, 0));
                Count(report.ReferenceContextTypeUse, Math.Max(step.ReferenceContextType ?? 0, 0));
            }

            foreach (var step in checklistSteps.Where(entry => entry.TextDocumentId is > 0))
            {
                var legacyDocumentId = step.TextDocumentId!.Value;
                Count(report.TextDocumentUse, legacyDocumentId);
                if (textDocuments.ContainsKey(legacyDocumentId))
                {
                    report.LinkedSteps++;
                }
                else
                {
                    Count(report.UnknownTextDocuments, legacyDocumentId);
                }
            }

            checklist.SetTenant(tenantId);
            checklist.SetCreated(ToOffset(row.CreatedAt), Limit(row.CreatedBy));
            if (row.UpdatedAt is not null)
            {
                checklist.SetModified(ToOffset(row.UpdatedAt), Limit(row.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                checklist.MarkDeleted(ToOffset(row.UpdatedAt ?? row.CreatedAt), Limit(row.UpdatedBy));
                report.ImportedChecklistsAsDeleted++;
            }

            report.ImportedChecklists++;
            report.ImportedLegacyIds.Add(row.Id);
            report.ImportedSteps += checklistSteps.Count;
            report.ImportedStepsAsDeleted += deletedSteps.Count;
            report.ImportedStepLegacyIds.AddRange(checklistSteps.Select(step => step.Id).Order());
            await set.AddAsync(checklist, cancellationToken);
        }

        // Was übrig bleibt, hat in den Quelldaten der Firma keine Checkliste. Auch das Altsystem zeigt
        // solche Punkte nicht an (die Maske hängt sie über die Checkliste ein).
        foreach (var (checklistId, orphans) in stepsByChecklist.OrderBy(entry => entry.Key))
        {
            report.OrphanSteps += orphans.Count;
            report.Issues.Add(
                $"Punkte {string.Join(", ", orphans.Select(step => step.Id))}: Checkliste {checklistId} fehlt in den Quelldaten der Firma {legacyCompanyId}; nicht übernommen.");
        }

        await LinkEarlierStepsAsync(set, textDocuments, tenantId, report, cancellationToken);

        if (report.UnknownTextDocuments.Count > 0)
        {
            report.Issues.Add(
                $"Dokumente {string.Join(", ", report.UnknownTextDocuments.Keys)} des Altsystems sind nicht übernommen (Befehl «text-documents»); " +
                $"{report.UnknownTextDocuments.Values.Sum()} Punkte tragen nur die alte Nummer. Ein späterer Lauf trägt die Verknüpfung nach.");
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>
    /// Trägt an den Punkten früher übernommener Checklisten das Dokument nach: an jedem Punkt
    /// (auch einem gelöschten, auch in einer gelöschten Checkliste), der eine alte Nummer und noch
    /// kein Dokument hat. Die in diesem Lauf angelegten Checklisten sind noch nicht gespeichert und
    /// kommen hier nicht vor.
    /// </summary>
    private static async Task LinkEarlierStepsAsync(
        DbSet<ProjectChecklist> set,
        IReadOnlyDictionary<int, Guid> textDocuments,
        Guid tenantId,
        ProjectChecklistImportReport report,
        CancellationToken cancellationToken)
    {
        // Verfolgt geladen, damit das Nachtragen gespeichert wird; die Punkte kommen mit der Checkliste.
        var pending = await set
            .IgnoreQueryFilters()
            .Where(checklist => checklist.TenantId == tenantId
                && checklist.LegacyId != null
                && checklist.Steps.Any(step => step.TextDocumentId == null && step.TextDocumentLegacyId != null))
            .ToListAsync(cancellationToken);

        foreach (var checklist in pending.OrderBy(entry => entry.LegacyId))
        {
            var open = checklist.Steps
                .Where(step => step.TextDocumentId is null && step.TextDocumentLegacyId is not null)
                .OrderBy(step => step.LegacyId)
                .ToList();

            foreach (var step in open)
            {
                var legacyDocumentId = step.TextDocumentLegacyId!.Value;
                if (!textDocuments.TryGetValue(legacyDocumentId, out var documentId))
                {
                    Count(report.UnknownTextDocuments, legacyDocumentId);
                    continue;
                }

                if (checklist.LinkStepTextDocument(step.Id, documentId))
                {
                    report.LinkedStepsLater++;
                    if (step.LegacyId is { } legacyStepId)
                    {
                        report.LinkedLaterStepLegacyIds.Add(legacyStepId);
                    }
                }
            }
        }
    }

    /// <summary>Die Dokumente des Mandanten (Modul Dokumente) nach ihrer alten Id, auch gelöschte.</summary>
    private static async Task<Dictionary<int, Guid>> LoadTextDocumentsAsync(
        DocumentDbContext documentContext,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        // Eine Gruppe wird immer mit allen ihren Dokumenten geladen, auch den gelöschten.
        var groups = await documentContext.Set<TextDocumentGroup>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(group => group.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var result = new Dictionary<int, Guid>();

        // Sollte eine alte Id mehrfach vorkommen, gilt das nicht gelöschte Dokument.
        var documents = groups
            .SelectMany(group => group.Documents.Select(document => (Document: document, IsDeleted: group.IsDeleted || document.IsDeleted)))
            .Where(entry => entry.Document.LegacyId is not null)
            .OrderBy(entry => entry.IsDeleted);
        foreach (var (document, _) in documents)
        {
            result.TryAdd(document.LegacyId!.Value, document.Id.Value);
        }

        return result;
    }

    /// <summary>Leere Werte sind 0 wie im Altsystem (<c>ISNULL(…, 0)</c>); negative gibt es dort nicht, sie werden 0.</summary>
    private static int NotNegative(int? value, string what, List<string> issues)
    {
        if (value is < 0)
        {
            issues.Add($"{what} {value} ist negativ; als 0 übernommen.");
            return 0;
        }

        return value ?? 0;
    }

    private static void Count(SortedDictionary<int, int> use, int key) =>
        use[key] = use.GetValueOrDefault(key) + 1;

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
