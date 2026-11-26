using System.Globalization;
using System.Runtime.CompilerServices;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

// Die Tests der Übernahme der Rückmeldung (tests/Helios.Modules.Order.Tests/Feedback/Import) prüfen
// den Ablauf ohne Datenbank und brauchen dafür die internen Teile des Werkzeugs.
[assembly: InternalsVisibleTo("Helios.Modules.Order.Tests")]

namespace Helios.LegacyImport;

// Gemeinsame Teile der Übernahme der Rückmeldung (Paket R5; Entwurf Rückmeldung, Abschnitt 7):
// die reinen Umsetzungen der Altwerte, die Auswahl «höchster Schlüssel gilt», die Zählung der nicht
// übernommenen Stunden und die Nachschlagetabellen. Bericht, Befunde, Lesen der Exporte als Strom
// und der Ablauf je Alttabelle kommen aus OrderImportSupport.cs. Die Befehle stehen in
// OrderTaskReportImport.cs, OrderPositionReportImport.cs und OrderReportLinkImport.cs.

/// <summary>Zeitraum einer Rückmeldung oder Ist-Zeile nach der Umsetzung.</summary>
/// <param name="From">«Datum von».</param>
/// <param name="To">«Datum bis»; bei der Rückmeldung leer, wenn das Altsystem keines nennt.</param>
/// <param name="FromReplaced">«Datum von» war leer (NULL oder 01.01.1900) und ist durch den Ersatz belegt.</param>
/// <param name="ToCorrected">«Datum bis» lag vor «Datum von» und ist auf «Datum von» gesetzt (nur Ist-Zeilen).</param>
public readonly record struct OrderReportPeriod(DateOnly From, DateOnly? To, bool FromReplaced, bool ToCorrected);

/// <summary>Eine Ressource an einem Tag in einer Etappe: der Schlüssel der Eindeutigkeit der Ist-Zeilen (Entwurf 3.6, RF-36).</summary>
/// <param name="TaskId">Alter Schlüssel der Etappe (<c>intOrderTaskID</c> der Rückmeldung).</param>
/// <param name="ResourceKind">Art der Ressource im Nachbau (1 bis 4).</param>
/// <param name="ResourceLegacyId">Alter Schlüssel der Ressource in der Tabelle ihrer Art.</param>
/// <param name="DateFrom">«Datum von» nach der Umsetzung.</param>
public readonly record struct LegacyResourceDay(int TaskId, int ResourceKind, int ResourceLegacyId, DateOnly DateFrom);

/// <summary>
/// Reine Umsetzungen der Altwerte der Rückmeldung (Entwurf Rückmeldung, Abschnitt 7). Ohne Datenbank
/// und ohne Bericht, damit sie sich einzeln prüfen lassen.
/// </summary>
public static class OrderReportLegacyValues
{
    /// <summary>
    /// Beschreibung der Rückmeldungen, die die Rechnung ohne Eingabe anlegt
    /// (<c>usp_INVOv2_InitNewInvoice.sql:300</c>; ohne Auftrag mit dem Zusatz «(ohne Auftrag)»).
    /// </summary>
    public const string AutomaticDescription = "automatisch rückgemeldet";

    /// <summary>Platzhalter «keine Rechnung» in <c>intInvoiceID</c> (<c>usp_ORDE_InitPostOrder.sql:430</c>).</summary>
    public const int InvoicePlaceholder = 999_999;

    /// <summary>
    /// Status der Rückmeldung: 30, 35, 40 und 45 bleiben; jeder andere Wert (auch leer) wird 30 und
    /// ist als unbekannt zu zählen.
    /// </summary>
    public static (int Status, bool IsKnown) Status(int? legacyStatus) => legacyStatus switch
    {
        OrderStatusRules.Reported => (OrderStatusRules.Reported, true),
        OrderStatusRules.InvoiceCaptured => (OrderStatusRules.InvoiceCaptured, true),
        OrderStatusRules.InvoiceClosed => (OrderStatusRules.InvoiceClosed, true),
        OrderStatusRules.InvoiceTransferred => (OrderStatusRules.InvoiceTransferred, true),
        _ => (OrderStatusRules.Reported, false),
    };

    /// <summary>
    /// Von der Rechnung ohne Eingabe angelegt: Die Beschreibung beginnt mit «automatisch rückgemeldet»
    /// <b>und</b> die Etappe hat keine Ist-Zeile.
    /// </summary>
    public static bool IsAutomatic(string? description, bool hasResourceRows) =>
        !hasResourceRows
        && (description ?? string.Empty).TrimStart().StartsWith(AutomaticDescription, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Zeiten: der Uhrzeitteil auf die Sekunde; NULL bleibt leer. Steht «von» <b>und</b> «bis» auf
    /// 00:00:00 (oder ist leer), sind beide leer; sonst bleibt 00:00 eine gültige Zeit (Mitternacht).
    /// </summary>
    public static (TimeOnly? From, TimeOnly? To) Times(DateTime? from, DateTime? to)
    {
        var timeFrom = TimeOfDay(from);
        var timeTo = TimeOfDay(to);
        var isFromEmpty = timeFrom is null || timeFrom == TimeOnly.MinValue;
        var isToEmpty = timeTo is null || timeTo == TimeOnly.MinValue;
        return isFromEmpty && isToEmpty ? (null, null) : (timeFrom, timeTo);
    }

    /// <summary>
    /// Zeitraum einer Rückmeldung: «Datum von» leer (NULL, 01.01.1900) → <paramref name="fallback"/>
    /// («Datum von» der Etappe); «Datum bis» leer bleibt leer. «Datum bis» wird nicht an «Datum von»
    /// angeglichen: Die Rechnung überschreibt «Datum von» mit ihrem Leistungsdatum.
    /// </summary>
    public static OrderReportPeriod ReportPeriod(DateTime? from, DateTime? to, DateOnly fallback)
    {
        var dateFrom = OrderLegacyValues.Date(from);
        return new OrderReportPeriod(dateFrom ?? fallback, OrderLegacyValues.Date(to), dateFrom is null, ToCorrected: false);
    }

    /// <summary>
    /// Zeitraum einer Ist-Zeile: «Datum von» leer → <paramref name="fallback"/>; «Datum bis» leer oder
    /// vor «Datum von» → «Datum von».
    /// </summary>
    public static OrderReportPeriod ResourcePeriod(DateTime? from, DateTime? to, DateOnly fallback)
    {
        var dateFrom = OrderLegacyValues.Date(from);
        var start = dateFrom ?? fallback;
        var end = OrderLegacyValues.Date(to);
        var isBefore = end is { } value && value < start;
        return new OrderReportPeriod(start, isBefore || end is null ? start : end, dateFrom is null, isBefore);
    }

    /// <summary>
    /// Pause in Stunden: auf zwei Stellen; ein negativer Altwert wird 0 und ist zu melden (die Domäne
    /// führt die Pause nur ab 0). Stunden und Kilometer bleiben dagegen, wie sie sind, auch negativ.
    /// </summary>
    public static (decimal Value, bool WasNegative) Break(decimal legacyValue)
    {
        var rounded = Math.Round(legacyValue, OrderValues.QuantityScale, MidpointRounding.AwayFromZero);
        return rounded < 0m ? (0m, true) : (rounded, false);
    }

    /// <summary>Rechnungsbezug: 0, negativ und der Platzhalter 999'999 heissen «keine Rechnung» (0).</summary>
    public static int InvoiceKey(int legacyInvoiceId) =>
        legacyInvoiceId <= 0 || legacyInvoiceId == InvoicePlaceholder ? 0 : legacyInvoiceId;

    /// <summary>Zeitpunkt der Übertragung an den Lohn (Ortszeit des Altsystems); NULL und 01.01.1900 → leer.</summary>
    public static DateTime? PayrollTransferredAt(DateTime? legacyValue) =>
        legacyValue is { } value && value.Year > OrderLegacyValues.EmptyDateYear ? value : null;

    /// <summary>
    /// Der Schlüssel der Eindeutigkeit einer Ist-Zeile; <c>null</c>, wenn die Ressource nicht
    /// zuordenbar ist (Schlüssel leer, genau 100'000 oder unbekannte Art).
    /// </summary>
    public static LegacyResourceDay? ResourceDay(int taskId, int resourceType, int resourceId, DateOnly dateFrom) =>
        LegacyResourceKey.Map(resourceType, resourceId) is { } mapped
            ? new LegacyResourceDay(taskId, mapped.Kind, mapped.LegacyId, dateFrom)
            : null;

    /// <summary>
    /// Der Betrag einer Amortisationszeile wird im Nachbau immer gerechnet (RF-10). Liefert, ob der
    /// Betrag des Altsystems davon abweicht (F-Rm-14: Das Original schreibt beim Ändern Menge und
    /// Preis, aber nicht den Betrag).
    /// </summary>
    public static bool AmountDiffers(decimal amortizedQuantity, decimal unitPrice, decimal legacyAmount) =>
        AmortizationRules.Amount(amortizedQuantity, unitPrice) != Math.Round(legacyAmount, OrderValues.MoneyScale, MidpointRounding.AwayFromZero);

    private static TimeOnly? TimeOfDay(DateTime? value) =>
        value is { } moment ? new TimeOnly(moment.Hour, moment.Minute, moment.Second) : null;
}

/// <summary>
/// «Der höchste Schlüssel gilt»: je Gruppe (Etappe, Position, Ressource am Tag) der höchste alte
/// Schlüssel. Das Ergebnis hängt weder von der Reihenfolge noch von Wiederholungen ab; darauf ruht
/// die Wiederholbarkeit der Übernahme.
/// </summary>
/// <typeparam name="TGroup">Schlüssel der Gruppe.</typeparam>
public sealed class LegacyKeyWinners<TGroup>
    where TGroup : notnull
{
    private readonly Dictionary<TGroup, int> _winners = [];

    /// <summary>Anzahl Gruppen.</summary>
    public int Count => _winners.Count;

    /// <summary>
    /// Meldet eine Zeile an. Liefert den alten Schlüssel der Zeile, die dadurch unterliegt (die
    /// angemeldete oder die bisher geltende); <c>null</c>, wenn keine unterliegt.
    /// </summary>
    public int? Offer(TGroup group, int id)
    {
        if (!_winners.TryGetValue(group, out var current))
        {
            _winners[group] = id;
            return null;
        }

        if (id == current)
        {
            return null;
        }

        if (id > current)
        {
            _winners[group] = id;
            return current;
        }

        return id;
    }

    /// <summary>Der alte Schlüssel, der für die Gruppe gilt; <c>null</c> ohne angemeldete Zeile.</summary>
    public int? WinnerOf(TGroup group) => _winners.TryGetValue(group, out var current) ? current : null;

    /// <summary>Für die Gruppe gilt eine andere Zeile als <paramref name="id"/>.</summary>
    public bool IsSuperseded(TGroup group, int id) => _winners.TryGetValue(group, out var current) && current != id;
}

/// <summary>
/// Stunden und Kilometer von Ist-Zeilen, die nicht übernommen werden, je Grund: damit keine Stunden
/// unbemerkt fehlen (Entwurf 7). Nennt nur alte Schlüssel und Zahlen.
/// </summary>
public sealed class OrderReportDroppedHours
{
    /// <summary>So viele Zeilen nennt ein Grund einzeln.</summary>
    public const int MaxRowsPerReason = OrderFindings.MaxIdsPerIssue;

    private readonly List<string> _reasons = [];
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>Vermerkt eine nicht übernommene Ist-Zeile.</summary>
    /// <param name="reason">Grund, z. B. «Ressource nicht zuordenbar».</param>
    /// <param name="id">Alter Schlüssel der Zeile (<c>intPostTaskResourceID</c>).</param>
    /// <param name="hours">Stunden der Zeile im Altsystem.</param>
    /// <param name="kilometres">Kilometer der Zeile im Altsystem.</param>
    public void Add(string reason, int id, decimal hours, decimal kilometres)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (!_entries.TryGetValue(reason, out var entry))
        {
            entry = new Entry();
            _entries[reason] = entry;
            _reasons.Add(reason);
        }

        entry.Rows++;
        entry.Hours += hours;
        entry.Kilometres += kilometres;
        if (entry.Shown.Count < MaxRowsPerReason)
        {
            entry.Shown.Add((id, hours, kilometres));
        }
    }

    /// <summary>Anzahl Zeilen eines Grunds.</summary>
    public int RowsOf(string reason) => _entries.TryGetValue(reason, out var entry) ? entry.Rows : 0;

    /// <summary>Summe der Stunden eines Grunds.</summary>
    public decimal HoursOf(string reason) => _entries.TryGetValue(reason, out var entry) ? entry.Hours : 0m;

    /// <summary>Summe der Kilometer eines Grunds.</summary>
    public decimal KilometresOf(string reason) => _entries.TryGetValue(reason, out var entry) ? entry.Kilometres : 0m;

    /// <summary>Summe der Stunden über alle Gründe.</summary>
    public decimal TotalHours => _entries.Values.Sum(entry => entry.Hours);

    /// <summary>Die Gründe als Zeilen des Berichts: Anzahl, Summen und je Zeile «Schlüssel: Stunden / km».</summary>
    /// <param name="column">Spalte des alten Schlüssels, z. B. <c>intPostTaskResourceID</c>.</param>
    public IEnumerable<string> ToIssues(string column)
    {
        foreach (var reason in _reasons)
        {
            var entry = _entries[reason];
            var shown = string.Join(
                ", ",
                entry.Shown.Select(row => string.Create(CultureInfo.InvariantCulture, $"{row.Id}: {row.Hours:0.00} h / {row.Kilometres:0.00} km")));
            var more = entry.Rows > entry.Shown.Count
                ? string.Create(CultureInfo.InvariantCulture, $" … und {entry.Rows - entry.Shown.Count} weitere")
                : string.Empty;
            yield return string.Create(
                CultureInfo.InvariantCulture,
                $"{entry.Rows} Ist-Zeilen nicht übernommen ({reason}): zusammen {entry.Hours:0.00} Stunden und {entry.Kilometres:0.00} km ({column}: {shown}{more}).");
        }
    }

    private sealed class Entry
    {
        public int Rows { get; set; }

        public decimal Hours { get; set; }

        public decimal Kilometres { get; set; }

        public List<(int Id, decimal Hours, decimal Kilometres)> Shown { get; } = [];
    }
}

/// <summary>
/// Zählerstand eines Berichts. Ein Befehl mit mehreren Alttabellen hält damit fest, was jede Tabelle
/// zum Bericht beigetragen hat (<see cref="WriteDifference"/>).
/// </summary>
public readonly record struct OrderReportCounters(
    int SourceRows,
    int OtherCompany,
    int Imported,
    int Updated,
    int Unchanged,
    int NotUpdatedChanged,
    int MarkedDeleted,
    int SkippedDeleted,
    int NotImported,
    int Failed)
{
    /// <summary>Der heutige Stand der Zähler eines Berichts.</summary>
    public static OrderReportCounters Of(OrderImportReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new OrderReportCounters(
            report.SourceRows,
            report.OtherCompany,
            report.Imported,
            report.Updated,
            report.Unchanged,
            report.NotUpdatedChanged,
            report.MarkedDeleted,
            report.SkippedDeleted,
            report.NotImported,
            report.Failed);
    }

    /// <summary>
    /// Schreibt, was seit diesem Stand dazugekommen ist, als Zähler «&lt;Tabelle&gt;: …» in den Bericht
    /// (nur Werte über 0, die Quellzeilen immer).
    /// </summary>
    public void WriteDifference(OrderImportReport report, string table)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentException.ThrowIfNullOrWhiteSpace(table);
        var now = Of(report);
        report.Counts[$"{table}: Quellzeilen"] = now.SourceRows - SourceRows;
        Write(report, table, "anderer Firmen", now.OtherCompany - OtherCompany);
        Write(report, table, "übernommen", now.Imported - Imported);
        Write(report, table, "nachgeführt", now.Updated - Updated);
        Write(report, table, "unverändert", now.Unchanged - Unchanged);
        Write(report, table, "im neuen System geändert und unberührt", now.NotUpdatedChanged - NotUpdatedChanged);
        Write(report, table, "nachträglich als gelöscht markiert", now.MarkedDeleted - MarkedDeleted);
        Write(report, table, "gelöscht oder verdrängt und nicht übernommen", now.SkippedDeleted - SkippedDeleted);
        Write(report, table, "nicht übernehmbar", now.NotImported - NotImported);
        Write(report, table, "fehlgeschlagen", now.Failed - Failed);
    }

    private static void Write(OrderImportReport report, string table, string what, int amount)
    {
        if (amount > 0)
        {
            report.Count($"{table}: {what}", amount);
        }
    }
}

/// <summary>
/// Vermerkt Zeilen, die im Altsystem gelöscht sind oder deren Auftrag, Etappe oder Rückmeldung
/// gelöscht ist, mit ihren alten Schlüsseln. Der Ablauf zählt sie nur; der Bericht soll sie nennen.
/// </summary>
internal static class OrderReportSkips
{
    /// <summary>Befund für eine im Altsystem gelöschte Zeile.</summary>
    public const string Deleted = "im Altsystem gelöscht (dbStatus = 'D'); nicht übernommen";

    /// <summary>Befund zu einem Grund aus <see cref="OrderTaskRows.SkipReason"/> oder einem eigenen.</summary>
    public static string Because(string reason) => reason + "; nicht übernommen";

    public static void Record(OrderImportRun run, string column, int id, bool isDeleted, string? reason)
    {
        if (isDeleted)
        {
            run.Findings.Add(Deleted, column, id);
        }
        else if (reason is not null)
        {
            run.Findings.Add(Because(reason), column, id);
        }
    }
}

/// <summary>Eine Ressource an einem Tag in einer Rückmeldung des neuen Systems (eindeutiger Index der Ist-Zeilen, Entwurf 3.6).</summary>
internal readonly record struct OrderReportResourceKey(Guid ReportId, int ResourceKind, Guid ResourceId, DateOnly DateFrom);

/// <summary>Eine übernommene Zuteilung: Id und Etappe.</summary>
internal sealed record OrderReportAssignmentTarget(Guid Id, Guid TaskId);

/// <summary>Eine übernommene Position: Id, Etappe und ob sie im neuen System gelöscht ist.</summary>
internal sealed record OrderReportPositionTarget(Guid Id, Guid TaskId, bool IsDeleted);

/// <summary>
/// Nachschlagetabellen der Übernahme der Rückmeldung. Etappen, Ressourcen, Funktionen und Artikel
/// liefert <see cref="OrderImportLookups"/> als Ganzes; Zuteilungen (rund 860'000) und Positionen
/// (rund 1.39 Mio.) werden je Block nachgeschlagen, damit sie nie als Ganzes im Speicher liegen.
/// </summary>
internal static class OrderReportLookups
{
    /// <summary>
    /// Die nicht gelöschten Rückmeldungen des Mandanten nach Etappe: übernommene (mit altem Schlüssel)
    /// mit ihrer Id, im neuen System erfasste (ohne alten Schlüssel) nur als Etappe.
    /// </summary>
    public static async Task<(Dictionary<Guid, Guid> Imported, HashSet<Guid> EnteredHere)> ReportsByTaskAsync(
        OrderDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var reports = await ReportsQuery(context, tenantId)
            .Select(report => new { report.Id, report.TaskId, report.LegacyId })
            .ToListAsync(cancellationToken);

        var imported = new Dictionary<Guid, Guid>(reports.Count);
        var enteredHere = new HashSet<Guid>();
        foreach (var report in reports)
        {
            if (report.LegacyId is null)
            {
                enteredHere.Add(report.TaskId.Value);
            }
            else
            {
                imported.TryAdd(report.TaskId.Value, report.Id.Value);
            }
        }

        return (imported, enteredHere);
    }

    // Die Abfragen stehen für sich, damit die Tests ihre Übersetzung nach SQL ohne Datenbank prüfen.

    public static IQueryable<OrderTaskReport> ReportsQuery(OrderDbContext context, Guid tenantId) =>
        context.Set<OrderTaskReport>()
            .IgnoreQueryFilters()
            .IgnoreAutoIncludes()
            .AsNoTracking()
            .Where(report => report.TenantId == tenantId && !report.IsDeleted);

    public static IQueryable<OrderTaskAssignment> AssignmentsQuery(OrderDbContext context, Guid tenantId, IReadOnlyCollection<int> legacyIds)
    {
        var wanted = legacyIds.ToList();
        return context.Set<OrderTaskAssignment>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(assignment => assignment.TenantId == tenantId && assignment.LegacyId != null && wanted.Contains(assignment.LegacyId!.Value));
    }

    public static IQueryable<OrderTaskReportResource> ResourceKeysQuery(OrderDbContext context, Guid tenantId, IReadOnlyCollection<Guid> reportIds)
    {
        var wanted = reportIds.Select(OrderTaskReportId.From).ToList();
        return context.Set<OrderTaskReportResource>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(row => row.TenantId == tenantId && !row.IsDeleted && wanted.Contains(row.ReportId));
    }

    public static IQueryable<OrderPosition> PositionsQuery(OrderDbContext context, Guid tenantId, IReadOnlyCollection<int> legacyIds)
    {
        var wanted = legacyIds.ToList();
        return context.Set<OrderPosition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(position => position.TenantId == tenantId && position.LegacyId != null && wanted.Contains(position.LegacyId!.Value));
    }

    public static IQueryable<OrderPositionReport> PositionReportsQuery(OrderDbContext context, Guid tenantId, IReadOnlyCollection<Guid> positionIds)
    {
        var wanted = positionIds.Select(id => (OrderPositionId?)OrderPositionId.From(id)).ToList();
        return context.Set<OrderPositionReport>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(report => report.TenantId == tenantId && !report.IsDeleted && report.PositionId != null && wanted.Contains(report.PositionId));
    }

    /// <summary>
    /// Die Zuteilungen zu alten Schlüsseln (<c>intTaskResourceID</c>), auch im neuen System gelöschte:
    /// Die Ist-Zeile behält ihren Verweis, wie wenn die Zuteilung später gelöscht wird.
    /// </summary>
    public static async Task<Dictionary<int, OrderReportAssignmentTarget>> AssignmentsAsync(
        OrderDbContext context,
        Guid tenantId,
        IReadOnlyCollection<int> legacyIds,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<int, OrderReportAssignmentTarget>(legacyIds.Count);
        if (legacyIds.Count == 0)
        {
            return map;
        }

        var assignments = await AssignmentsQuery(context, tenantId, legacyIds)
            .Select(assignment => new { assignment.Id, assignment.TaskId, LegacyId = assignment.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        foreach (var assignment in assignments)
        {
            map.TryAdd(assignment.LegacyId, new OrderReportAssignmentTarget(assignment.Id.Value, assignment.TaskId.Value));
        }

        return map;
    }

    /// <summary>
    /// Die nicht gelöschten Ist-Zeilen der genannten Rückmeldungen nach ihrem eindeutigen Schlüssel:
    /// Schlüssel → alter Schlüssel der Zeile (<c>null</c> = im neuen System erfasst).
    /// </summary>
    public static async Task<Dictionary<OrderReportResourceKey, int?>> ResourceKeysAsync(
        OrderDbContext context,
        Guid tenantId,
        IReadOnlyCollection<Guid> reportIds,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<OrderReportResourceKey, int?>();
        if (reportIds.Count == 0)
        {
            return map;
        }

        var rows = await ResourceKeysQuery(context, tenantId, reportIds)
            .Select(row => new { row.ReportId, row.ResourceKind, row.ResourceId, row.DateFrom, row.LegacyId })
            .ToListAsync(cancellationToken);
        foreach (var row in rows)
        {
            map.TryAdd(new OrderReportResourceKey(row.ReportId.Value, row.ResourceKind, row.ResourceId, row.DateFrom), row.LegacyId);
        }

        return map;
    }

    /// <summary>Die Positionen zu alten Schlüsseln (<c>intOrderDID</c>), auch gelöschte.</summary>
    public static async Task<Dictionary<int, OrderReportPositionTarget>> PositionsAsync(
        OrderDbContext context,
        Guid tenantId,
        IReadOnlyCollection<int> legacyIds,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<int, OrderReportPositionTarget>(legacyIds.Count);
        if (legacyIds.Count == 0)
        {
            return map;
        }

        var positions = await PositionsQuery(context, tenantId, legacyIds)
            .Select(position => new { position.Id, position.TaskId, position.IsDeleted, LegacyId = position.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        foreach (var position in positions)
        {
            map.TryAdd(position.LegacyId, new OrderReportPositionTarget(position.Id.Value, position.TaskId.Value, position.IsDeleted));
        }

        return map;
    }

    /// <summary>
    /// Die nicht gelöschten Amortisationszeilen zu Positionen: Position → alter Schlüssel der Zeile
    /// (<c>null</c> = im neuen System erfasst). Je Position gibt es höchstens eine (Entwurf 3.6).
    /// </summary>
    public static async Task<Dictionary<Guid, int?>> PositionReportsAsync(
        OrderDbContext context,
        Guid tenantId,
        IReadOnlyCollection<Guid> positionIds,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<Guid, int?>(positionIds.Count);
        if (positionIds.Count == 0)
        {
            return map;
        }

        var reports = await PositionReportsQuery(context, tenantId, positionIds)
            .Select(report => new { report.PositionId, report.LegacyId })
            .ToListAsync(cancellationToken);
        foreach (var report in reports)
        {
            map.TryAdd(report.PositionId!.Value.Value, report.LegacyId);
        }

        return map;
    }
}

/// <summary>
/// Führt eine bereits übernommene, unberührte Zeile nach, wo die Domäne nur den Weg der Maske kennt
/// (dessen Regeln für Altdaten nicht gelten): Die Werte baut die Fabrik der Datenübernahme
/// (<c>CreateImported</c>), geschrieben werden sie Feld für Feld über EF Core (wie
/// <see cref="OrderLinkWriter"/> bei Verweisen ohne Befehl).
/// </summary>
internal static class OrderReportSync
{
    /// <summary>Setzt einen Wert nur, wenn er sich unterscheidet (sonst gälte die Zeile als geändert).</summary>
    public static void Set<TEntity, TValue>(PropertyEntry<TEntity, TValue> property, TValue value)
        where TEntity : class
    {
        if (!EqualityComparer<TValue>.Default.Equals(property.CurrentValue, value))
        {
            property.CurrentValue = value;
        }
    }
}
