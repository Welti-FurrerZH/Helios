using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Helios.Modules.Disposition.Domain.AgencyOrders;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Modules.Disposition.Infrastructure.Persistence;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblOrderTaskResourceGroup</c>, wie sie <c>exports/agency-orders.tblOrderTaskResourceGroup.sql</c> liefert.</summary>
public sealed class LegacyAgencyOrderRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intTempResourceGroupID</c>: die Agentur; 0 ohne.</summary>
    public int AgencyId { get; init; }

    /// <summary><c>intCompDepID</c>: der Dispositionsbereich; 0 ohne.</summary>
    public int DepartmentId { get; init; }

    /// <summary><c>intStatus</c>; leer gilt im Altsystem als 1.</summary>
    public int? Status { get; init; }

    /// <summary><c>dtmDateFrom</c>: nur das Datum zählt.</summary>
    public DateTime? Date { get; init; }

    /// <summary><c>strDateSend</c>: Versandvermerk im Wortlaut.</summary>
    public string? SendNote { get; init; }

    /// <summary><c>strRemarks</c>: Bemerkungen, im Altsystem RTF.</summary>
    public string? Remarks { get; init; }

    /// <summary><c>intUpdatedBy</c>: beim Versand der Benutzer, der gesendet hat; 0 ohne.</summary>
    public int UpdatedByUserId { get; init; }

    public static LegacyAgencyOrderRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intOrderTaskResourceGroupID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        AgencyId = OrderJson.Key(row, "intTempResourceGroupID"),
        DepartmentId = OrderJson.Key(row, "intCompDepID"),
        Status = OrderJson.NullableInt(row, "intStatus"),
        Date = OrderJson.Moment(row, "dtmDateFrom"),
        SendNote = OrderJson.Text(row, "strDateSend"),
        Remarks = OrderJson.Text(row, "strRemarks"),
        UpdatedByUserId = OrderJson.Key(row, "intUpdatedBy"),
    };
}

/// <summary>Eine Zeile aus <c>tblOrderTaskResourceGroupDocument</c>, wie sie <c>exports/agency-orders.tblOrderTaskResourceGroupDocument.sql</c> liefert.</summary>
public sealed class LegacyAgencyOrderPaperRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intOrderTaskResourceGroupID</c>: die Bestellung; 0 ohne.</summary>
    public int AgencyOrderId { get; init; }

    /// <summary><c>intOrderID</c>: der Auftrag; 0 ohne (massgebend ist der Auftrag der Etappe).</summary>
    public int OrderId { get; init; }

    /// <summary><c>intOrderTaskID</c>: die Etappe; 0 ohne.</summary>
    public int TaskId { get; init; }

    /// <summary><c>strOrderNo</c>: Beschriftung «Nr.-A-Etappe».</summary>
    public string? Label { get; init; }

    /// <summary><c>IsChecked</c>: «mitsenden».</summary>
    public bool IsIncluded { get; init; }

    public static LegacyAgencyOrderPaperRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intOrderTaskResourceGroupDocumentID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        AgencyOrderId = OrderJson.Key(row, "intOrderTaskResourceGroupID"),
        OrderId = OrderJson.Key(row, "intOrderID"),
        TaskId = OrderJson.Key(row, "intOrderTaskID"),
        Label = OrderJson.Text(row, "strOrderNo"),
        IsIncluded = OrderJson.Flag(row, "IsChecked"),
    };
}

/// <summary>
/// Reine Umsetzungen der Altwerte der Agentur-Bestellung (Entwurf Disposition, Abschnitt 7). Ohne
/// Datenbank und ohne Bericht, damit sie sich einzeln prüfen lassen.
/// </summary>
public static partial class AgencyOrderLegacyValues
{
    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo _swissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>
    /// Status: leer gilt wie im Altsystem als 1 (<c>ISNULL(intStatus, 1)</c>); 1, 9 und 54 bleiben;
    /// jeder andere Wert wird 1 und ist als unbekannt zu melden.
    /// </summary>
    public static (int Status, bool IsKnown) Status(int? legacyStatus)
    {
        if (legacyStatus is not { } status)
        {
            return (AgencyOrderRules.Ready, true);
        }

        return AgencyOrderRules.IsKnown(status) ? (status, true) : (AgencyOrderRules.Ready, false);
    }

    /// <summary>
    /// Versandvermerk im Wortlaut: Zeilenenden vereinheitlicht, Ränder ohne Leerraum. Zu Langes wird
    /// gekürzt (<paramref name="wasShortened"/>).
    /// </summary>
    public static string SendNote(string? legacyNote, out bool wasShortened)
    {
        var note = (legacyNote ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
        wasShortened = note.Length > AgencyOrder.SendNoteMaxLength;
        return wasShortened ? note[..AgencyOrder.SendNoteMaxLength].TrimEnd() : note;
    }

    /// <summary>
    /// Zeitpunkt des Versands aus dem Vermerk «Versendet am TT.MM.JJJJ HH:MM» (Schweizer Ortszeit);
    /// <c>null</c>, wenn der Vermerk anders lautet oder kein gültiges Datum nennt.
    /// </summary>
    public static DateTimeOffset? SentAt(string? legacyNote)
    {
        var match = SentNotePattern().Match(legacyNote ?? string.Empty);
        if (!match.Success)
        {
            return null;
        }

        var text = string.Create(
            CultureInfo.InvariantCulture,
            $"{int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture):0000}-{int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture):00}-{int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture):00} {int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture):00}:{match.Groups[5].Value}");
        if (!DateTime.TryParseExact(text, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            return null;
        }

        var value = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(value, _swissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    /// <summary>
    /// Mehrere nicht gelöschte Zeilen mit gleicher Agentur, gleichem Tag und gleichem Bereich: die
    /// jüngste gilt (letzte Änderung, sonst Erstellung, bei Gleichstand der höhere Schlüssel). Liefert
    /// je verdrängter Zeile den Schlüssel der Zeile, die gilt.
    /// </summary>
    public static IReadOnlyDictionary<int, int> Superseded(IEnumerable<LegacyAgencyOrderRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var result = new Dictionary<int, int>();
        var groups = rows
            .Where(row => !row.IsDeleted && row.AgencyId > 0 && row.DepartmentId > 0 && OrderLegacyValues.Date(row.Date) is not null)
            .GroupBy(row => (row.AgencyId, Day: OrderLegacyValues.Date(row.Date)!.Value, row.DepartmentId));
        foreach (var group in groups)
        {
            var ordered = group
                .OrderByDescending(row => row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt ?? DateTime.MinValue)
                .ThenByDescending(row => row.Id)
                .ToList();
            foreach (var row in ordered.Skip(1))
            {
                result[row.Id] = ordered[0].Id;
            }
        }

        return result;
    }

    /// <summary>
    /// Je Etappe ein Arbeitspapier: bei mehreren Zeilen derselben Etappe gilt die angekreuzte, sonst
    /// die mit dem tiefsten Schlüssel. Liefert die Zeilen, die gelten, nach Schlüssel.
    /// </summary>
    public static IReadOnlyList<LegacyAgencyOrderPaperRow> OnePerTask(IEnumerable<LegacyAgencyOrderPaperRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return rows
            .GroupBy(row => row.TaskId)
            .Select(group => group.OrderByDescending(row => row.IsIncluded).ThenBy(row => row.Id).First())
            .OrderBy(row => row.Id)
            .ToList();
    }

    [GeneratedRegex(@"Versendet\s+am\s*(\d{1,2})\.(\d{1,2})\.(\d{4})\s+(\d{1,2}):(\d{2})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SentNotePattern();
}

/// <summary>
/// Übernimmt die Agentur-Bestellungen aus <c>tblOrderTaskResourceGroup</c> mit ihren Arbeitspapieren
/// aus <c>tblOrderTaskResourceGroupDocument</c> (Befehl <c>agency-orders</c>; Entwurf Disposition 3.2
/// und 7). Vorher «departments», «agencies», «orders» und «order-tasks»; danach «order-links»
/// (trägt <c>AgencyOrderId</c> der Zuteilungen nach).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Wiederholbar über den alten Schlüssel (<c>LegacyId</c>); unberührte Bestellungen werden nachgeführt.</item>
/// <item>
/// Die Arbeitspapiere sind Unterzeilen des Aggregats und entstehen im selben Befehl (der Entwurf
/// nannte dafür einen eigenen Befehl «agency-order-papers»). Die Tabelle enthält keine Dokumente,
/// nur das Kästchen «mitsenden» je Etappe.
/// </item>
/// <item>
/// Mehrere Zeilen mit gleicher Agentur, gleichem Tag und gleichem Bereich: die jüngste gilt, die
/// übrigen stehen mit ihren alten Schlüsseln im Bericht (im neuen System ist die Bestellung je
/// Agentur, Tag und Bereich eindeutig, F-07).
/// </item>
/// <item>Der Bericht nennt Zeilen nur mit ihren alten Schlüsseln, nie Inhalte.</item>
/// </list>
/// </remarks>
public static class AgencyOrderImport
{
    public const string Command = "agency-orders";

    public const string OrderFileName = "tblOrderTaskResourceGroup.json";

    public const string PaperFileName = "tblOrderTaskResourceGroupDocument.json";

    public const int BlockSize = 500;

    private const string Column = "intOrderTaskResourceGroupID";

    private const string PaperColumn = "intOrderTaskResourceGroupDocumentID";

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    /// <summary>
    /// Übernommene, nicht gelöschte Bestellungen nach <c>intOrderTaskResourceGroupID</c> für den Befehl
    /// «order-links» (<c>OrderLinkTargets.AgencyOrdersAsync</c>); <c>null</c>, solange keine übernommen ist.
    /// </summary>
    internal static async Task<IReadOnlyDictionary<int, Guid>?> TargetsAsync(IServiceProvider services, Guid tenantId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        var context = services.GetRequiredService<DispositionDbContext>();
        var orders = await context.Set<AgencyOrder>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId && order.LegacyId != null && !order.IsDeleted)
            .Select(order => new { order.Id, LegacyId = order.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        if (orders.Count == 0)
        {
            return null;
        }

        var map = new Dictionary<int, Guid>(orders.Count);
        foreach (var order in orders)
        {
            map.TryAdd(order.LegacyId, order.Id.Value);
        }

        return map;
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var orderPath = OrderImportRunner.RequireFile(exportDirectory, OrderFileName);
        var paperPath = OrderImportRunner.RequireFile(exportDirectory, PaperFileName);

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblOrderTaskResourceGroup/tblOrderTaskResourceGroupDocument",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<DispositionDbContext>();

        var agencies = await AgenciesAsync(services.GetRequiredService<EmployeeDbContext>(), tenantId, cancellationToken);
        if (agencies.Count == 0)
        {
            throw new InvalidDataException("Im neuen System gibt es keine übernommenen Agenturen. Zuerst den Befehl «agencies» ausführen.");
        }

        var departments = (await OrderImportLookups.DepartmentsAsync(systemAdmin, tenantId, cancellationToken)).Departments;
        var users = await OrderImportLookups.UsersAsync(systemAdmin, cancellationToken);
        var tasks = await OrderImportLookups.TasksAsync(services.GetRequiredService<OrderDbContext>(), tenantId, cancellationToken);
        if (tasks.Count == 0)
        {
            throw new InvalidDataException("Im neuen System gibt es keine übernommenen Etappen. Zuerst die Befehle «orders» und «order-tasks» ausführen.");
        }

        // Arbeitspapiere: ganz gelesen (rund 9'000 Zeilen) und je Bestellung gruppiert.
        var paperRows = await OrderRowReader.ReadAllAsync(paperPath, LegacyAgencyOrderPaperRow.Parse, cancellationToken);
        var duplicatePapers = paperRows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicatePapers.Count > 0)
        {
            throw new InvalidDataException($"Der Export '{PaperFileName}' enthält {PaperColumn} mehrfach: {OrderFindings.JoinIds(duplicatePapers)}.");
        }

        report.SourceRows += paperRows.Count;
        report.OtherCompany += paperRows.Count(row => !run.BelongsToCompany(row));
        var papersByOrder = paperRows
            .Where(row => run.BelongsToCompany(row) && !row.IsDeleted)
            .GroupBy(row => row.AgencyOrderId)
            .ToDictionary(group => group.Key, group => group.OrderBy(row => row.Id).ToList());

        // Bestellungen: zuerst ganz gelesen, um doppelte Schlüssel (Agentur, Tag, Bereich) zu erkennen.
        var orderRows = await OrderRowReader.ReadAllAsync(orderPath, LegacyAgencyOrderRow.Parse, cancellationToken);
        var superseded = AgencyOrderLegacyValues.Superseded(orderRows.Where(run.BelongsToCompany));
        foreach (var (rowId, _) in superseded)
        {
            run.Findings.Add("ältere Zeile mit gleicher Agentur, gleichem Tag und gleichem Bereich; nicht übernommen (die jüngste gilt)", Column, rowId);
        }

        var existing = await context.Set<AgencyOrder>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId)
            .Select(order => new { order.Id, order.LegacyId, order.AgencyId, order.Date, order.DepartmentId, order.IsDeleted })
            .ToListAsync(cancellationToken);
        var known = new Dictionary<int, Guid>();
        var takenKeys = new Dictionary<(Guid AgencyId, DateOnly Date, Guid DepartmentId), Guid>();
        foreach (var order in existing)
        {
            if (order.LegacyId is { } legacyId)
            {
                known.TryAdd(legacyId, order.Id.Value);
            }

            if (!order.IsDeleted)
            {
                takenKeys.TryAdd((order.AgencyId, order.Date, order.DepartmentId), order.Id.Value);
            }
        }

        var texts = new OrderTextConverter(run, Column);
        var ordersInExport = new HashSet<int>();

        List<AgencyOrderPaperData> Papers(LegacyAgencyOrderRow row, bool record)
        {
            if (!papersByOrder.TryGetValue(row.Id, out var lines))
            {
                return [];
            }

            var usable = new List<LegacyAgencyOrderPaperRow>();
            foreach (var line in lines)
            {
                if (line.TaskId <= 0)
                {
                    if (record)
                    {
                        run.Findings.Add("Arbeitspapier ohne Etappe (intOrderTaskID leer oder 0); nicht übernommen", PaperColumn, line.Id);
                    }

                    continue;
                }

                if (!tasks.TryGetValue(line.TaskId, out var task))
                {
                    if (record)
                    {
                        run.Findings.Missing("intOrderTaskID", "Etappe", "nicht übernommen (Arbeitspapiere; ein späterer Lauf versucht es wieder)", line.TaskId, PaperColumn, line.Id);
                    }

                    continue;
                }

                if (task.IsDeleted)
                {
                    if (record)
                    {
                        report.Count("Arbeitspapiere gelöschter Etappen nicht übernommen");
                    }

                    continue;
                }

                usable.Add(line);
            }

            var chosen = AgencyOrderLegacyValues.OnePerTask(usable);
            if (record)
            {
                var kept = chosen.Select(line => line.Id).ToHashSet();
                foreach (var line in usable.Where(line => !kept.Contains(line.Id)))
                {
                    run.Findings.Add("weiteres Arbeitspapier derselben Etappe in derselben Bestellung; nicht übernommen", PaperColumn, line.Id);
                }
            }

            return chosen
                .Take(AgencyOrder.MaxPapers)
                .Select(line => new AgencyOrderPaperData(tasks[line.TaskId].OrderId, tasks[line.TaskId].Id, line.Label ?? string.Empty, line.IsIncluded, line.Id))
                .ToList();
        }

        (int Status, string Note, DateTimeOffset? SentAt, Guid? SentBy, string Remarks) Values(LegacyAgencyOrderRow row, bool record)
        {
            var (status, isKnown) = AgencyOrderLegacyValues.Status(row.Status);
            if (!isKnown && record)
            {
                run.Findings.Add(
                    string.Create(CultureInfo.InvariantCulture, $"Status {row.Status} unbekannt (bekannt sind 1, 9 und 54); übernommen als 1 «bereit»"),
                    Column,
                    row.Id);
            }

            var note = AgencyOrderLegacyValues.SendNote(row.SendNote, out var wasShortened);
            if (wasShortened && record)
            {
                run.Findings.Add(
                    string.Create(CultureInfo.InvariantCulture, $"Versandvermerk (strDateSend): länger als {AgencyOrder.SendNoteMaxLength} Zeichen; gekürzt"),
                    Column,
                    row.Id);
            }

            var sentAt = AgencyOrderLegacyValues.SentAt(row.SendNote);
            Guid? sentBy = null;
            if (sentAt is not null && row.UpdatedByUserId > 0 && users.TryGetValue(row.UpdatedByUserId, out var userId))
            {
                sentBy = userId;
            }

            if (record)
            {
                if (sentAt is not null)
                {
                    report.Count("Versandzeitpunkt aus dem Vermerk gelesen");
                }
                else if (status == AgencyOrderRules.Sent)
                {
                    run.Findings.Add("gesendet (Status 54), aber der Vermerk nennt keinen lesbaren Zeitpunkt; ohne Versandzeitpunkt übernommen", Column, row.Id);
                }
            }

            var remarks = texts.Rich(row.Remarks, "Bemerkungen (strRemarks)", row.Id, record);
            return (status, note, sentAt, sentBy, remarks);
        }

        OrderCreateResult<AgencyOrder> Create(LegacyAgencyOrderRow row, Func<int, Guid?> sameTable)
        {
            if (row.AgencyId <= 0 || row.DepartmentId <= 0 || OrderLegacyValues.Date(row.Date) is not { } date)
            {
                run.Findings.Add("ohne Agentur, Bereich oder Datum; im neuen System nicht darstellbar", Column, row.Id);
                return OrderCreate.NotImported<AgencyOrder>();
            }

            var agencyId = run.Reference(agencies, row.AgencyId, "intTempResourceGroupID", "Agentur", Column, row.Id, record: true, OrderImportRun.NotTaken);
            var departmentId = run.Reference(departments, row.DepartmentId, "intCompDepID", "Bereich", Column, row.Id, record: true, OrderImportRun.NotTaken);
            if (agencyId is not { } agency || departmentId is not { } department)
            {
                return OrderCreate.Failed<AgencyOrder>();
            }

            if (takenKeys.ContainsKey((agency, date, department)))
            {
                run.Findings.Add(
                    "im neuen System besteht für Agentur, Tag und Bereich bereits eine andere Bestellung; nicht übernommen (ein späterer Lauf versucht es wieder)",
                    Column,
                    row.Id);
                return OrderCreate.Failed<AgencyOrder>();
            }

            var (status, note, sentAt, sentBy, remarks) = Values(row, record: true);
            var papers = Papers(row, record: true);
            var order = AgencyOrder.Restore(AgencyOrderId.New(), agency, date, department, status, note, sentAt, sentBy, remarks, papers, row.Id);
            takenKeys[(agency, date, department)] = order.Id.Value;
            report.Count("Arbeitspapiere übernommen", order.Papers.Count);
            return OrderCreate.Done(order);
        }

        bool Update(AgencyOrder order, LegacyAgencyOrderRow row)
        {
            var (status, note, sentAt, sentBy, remarks) = Values(row, record: false);
            order.ApplyLegacy(status, note, sentAt, sentBy, remarks, Papers(row, record: false));
            return true;
        }

        var table = new OrderTableImport<LegacyAgencyOrderRow, AgencyOrder>
        {
            Run = run,
            Context = context,
            IdColumn = Column,
            FilePath = orderPath,
            Parse = LegacyAgencyOrderRow.Parse,
            Known = known,
            BlockSize = BlockSize,
            LoadExisting = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<AgencyOrder>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(order => order.TenantId == tenantId && order.LegacyId != null && wanted.Contains(order.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LegacyIdOf = order => order.LegacyId!.Value,
            IdOf = order => order.Id.Value,
            SkipReason = row => superseded.ContainsKey(row.Id) ? "ältere Zeile gleicher Agentur, gleichen Tags und Bereichs" : null,
            Inspect = row => ordersInExport.Add(row.Id),
            Create = Create,
            Update = Update,
        };

        var scan = await table.ScanAsync(cancellationToken);
        await table.RunAsync(scan, cancellationToken);

        foreach (var entry in papersByOrder.Where(entry => !ordersInExport.Contains(entry.Key)))
        {
            foreach (var line in entry.Value)
            {
                if (entry.Key <= 0)
                {
                    run.Findings.Add("Arbeitspapier ohne Bestellung (intOrderTaskResourceGroupID leer oder 0); nicht übernommen", PaperColumn, line.Id);
                }
                else
                {
                    run.Findings.Missing(Column, "Bestellung im Export", "nicht übernommen (Arbeitspapiere)", entry.Key, PaperColumn, line.Id);
                }
            }
        }

        run.Finish();
        return report;
    }

    /// <summary>Agenturen nach <c>tblTempResourceGroup.intTempResourceGroupID</c> (Befehl «agencies»), auch gelöschte.</summary>
    private static async Task<IReadOnlyDictionary<int, Guid>> AgenciesAsync(EmployeeDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var agencies = await context.Set<Agency>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(agency => agency.TenantId == tenantId && agency.LegacyId != null)
            .Select(agency => new { agency.Id, LegacyId = agency.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, Guid>(agencies.Count);
        foreach (var agency in agencies)
        {
            map.TryAdd(agency.LegacyId, agency.Id.Value);
        }

        return map;
    }
}
