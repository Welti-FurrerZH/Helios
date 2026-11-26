using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.Text;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

// Gemeinsame Teile der Übernahme des Auftrags (Paket A8; Entwurf Auftrag, Abschnitt 7):
// Bericht, Befunde, Lesen der Exporte in Blöcken, Ablauf je Alttabelle und die reinen
// Umsetzungen der Altwerte. Die Befehle stehen in Order*Import.cs.

/// <summary>Eine Zeile einer Alttabelle des Auftrags, wie die Übernahme sie liest.</summary>
public interface IOrderLegacyRow
{
    /// <summary>Schlüssel der Zeile im Altsystem.</summary>
    int Id { get; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>); 0, wenn keine eingetragen ist.</summary>
    int CompanyId { get; }

    /// <summary>Im Altsystem gelöscht (<c>dbStatus = 'D'</c>).</summary>
    bool IsDeleted { get; }

    /// <summary>Audit-Angaben der Zeile.</summary>
    LegacyStamp Stamp { get; }
}

/// <summary>Ergebnis eines Laufs eines Befehls der Übernahme des Auftrags. Nennt Zeilen nur mit ihren alten Schlüsseln.</summary>
public sealed class OrderImportReport
{
    public string Command { get; init; } = string.Empty;

    /// <summary>Gelesene Alttabellen.</summary>
    public string Tables { get; init; } = string.Empty;

    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Zeilen übernommen werden.</summary>
    public int LegacyCompanyId { get; set; }

    /// <summary>Zeilen in den Exporten.</summary>
    public int SourceRows { get; set; }

    /// <summary>Zeilen anderer Firmen des Altsystems; nicht übernommen.</summary>
    public int OtherCompany { get; set; }

    /// <summary>In diesem Lauf neu übernommen.</summary>
    public int Imported { get; set; }

    /// <summary>Bereits übernommen, seither unberührt und in diesem Lauf nachgeführt (mit Änderung).</summary>
    public int Updated { get; set; }

    /// <summary>Bereits übernommen; nichts zu ändern.</summary>
    public int Unchanged { get; set; }

    /// <summary>Bereits übernommen, aber im neuen System seither geändert: nicht nachgeführt.</summary>
    public int NotUpdatedChanged { get; set; }

    /// <summary>Im Altsystem inzwischen gelöscht, im neuen System unberührt: als gelöscht markiert.</summary>
    public int MarkedDeleted { get; set; }

    /// <summary>Im Altsystem gelöscht (selbst oder ihr Auftrag, ihre Etappe): nicht übernommen.</summary>
    public int SkippedDeleted { get; set; }

    /// <summary>Im neuen System nicht darstellbar (z. B. Adresse ohne Etappe); nicht übernommen.</summary>
    public int NotImported { get; set; }

    /// <summary>Nicht übernommen, weil ein Verweis oder ein Wert fehlt; ein späterer Lauf versucht es wieder.</summary>
    public int Failed { get; set; }

    /// <summary>Gespeicherte Blöcke.</summary>
    public int Batches { get; set; }

    /// <summary>Zähler einzelner Befunde ohne Liste der Schlüssel.</summary>
    public SortedDictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);

    public List<string> Issues { get; } = [];

    /// <summary>Erhöht einen Zähler in <see cref="Counts"/>.</summary>
    public void Count(string key, int amount = 1)
    {
        Counts.TryGetValue(key, out var current);
        Counts[key] = current + amount;
    }

    public string Summary() => string.Create(
        CultureInfo.InvariantCulture,
        $"{Command} ({Tables}): {SourceRows} Quellzeilen, {Imported} übernommen, {Updated} nachgeführt, {Unchanged} unverändert, " +
        $"{NotUpdatedChanged} im neuen System geändert und unberührt, {MarkedDeleted} nachträglich als gelöscht markiert, " +
        $"{SkippedDeleted} gelöscht und nicht übernommen, {NotImported} nicht übernehmbar, {OtherCompany} anderer Firmen, " +
        $"{Failed} fehlgeschlagen, {Batches} Blöcke{(DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty)}");
}

/// <summary>
/// Befunde eines Laufs: je Befund die alten Schlüssel der betroffenen Zeilen, je fehlendem Verweis
/// die alten Schlüssel der Ziele. Nie Inhalte oder Namen.
/// </summary>
internal sealed class OrderFindings
{
    /// <summary>So viele alte Schlüssel nennt eine Zeile des Berichts höchstens.</summary>
    public const int MaxIdsPerIssue = 200;

    private readonly List<string> _texts = [];
    private readonly Dictionary<string, OrderFinding> _entries = new(StringComparer.Ordinal);
    private readonly List<string> _missingKeys = [];
    private readonly Dictionary<string, OrderMissingTarget> _missing = new(StringComparer.Ordinal);

    /// <summary>Vermerkt eine Zeile zu einem Befund.</summary>
    /// <param name="text">Der Befund, z. B. «Besichtigungsdatum ohne Haken …».</param>
    /// <param name="column">Spalte des alten Schlüssels der Zeile, z. B. <c>intOrderID</c>.</param>
    /// <param name="id">Alter Schlüssel der Zeile.</param>
    public void Add(string text, string column, int id)
    {
        if (!_entries.TryGetValue(text, out var entry))
        {
            entry = new OrderFinding(column);
            _entries[text] = entry;
            _texts.Add(text);
        }

        entry.Ids.Add(id);
    }

    /// <summary>Anzahl Zeilen eines Befunds.</summary>
    public int CountOf(string text) => _entries.TryGetValue(text, out var entry) ? entry.Ids.Count : 0;

    /// <summary>Vermerkt einen Verweis, dessen Ziel es im neuen System nicht gibt.</summary>
    /// <param name="column">Alte Spalte des Verweises, z. B. <c>intCustomerID</c>.</param>
    /// <param name="target">Was fehlt, z. B. «Kunde».</param>
    /// <param name="consequence">Folge, z. B. «übernommen ohne diesen Verweis».</param>
    /// <param name="targetId">Alter Schlüssel des Ziels.</param>
    /// <param name="rowColumn">Spalte des alten Schlüssels der Zeile.</param>
    /// <param name="rowId">Alter Schlüssel der Zeile.</param>
    public void Missing(string column, string target, string consequence, int targetId, string rowColumn, int rowId)
    {
        var key = column + "|" + consequence;
        if (!_missing.TryGetValue(key, out var entry))
        {
            entry = new OrderMissingTarget(column, target, consequence, rowColumn);
            _missing[key] = entry;
            _missingKeys.Add(key);
        }

        entry.Targets.Add(targetId);
        entry.Rows.Add(rowId);
    }

    /// <summary>Die Befunde als Zeilen des Berichts.</summary>
    public IEnumerable<string> ToIssues()
    {
        foreach (var key in _missingKeys)
        {
            var entry = _missing[key];
            var rows = entry.Rows.Distinct().ToList();
            yield return string.Create(
                CultureInfo.InvariantCulture,
                $"{entry.Column}: {entry.Targets.Count} Schlüssel ohne {entry.Target} im neuen System ({entry.Column}: {JoinIds(entry.Targets)}); " +
                $"{rows.Count} Zeilen {entry.Consequence} ({entry.RowColumn}: {JoinIds(rows)}).");
        }

        foreach (var text in _texts)
        {
            var entry = _entries[text];
            var ids = entry.Ids.Distinct().ToList();
            yield return string.Create(CultureInfo.InvariantCulture, $"{ids.Count} × {text} ({entry.Column}: {JoinIds(ids)}).");
        }
    }

    /// <summary>Alte Schlüssel, höchstens <see cref="MaxIdsPerIssue"/>, danach die Anzahl der übrigen.</summary>
    public static string JoinIds(IEnumerable<int> ids)
    {
        var list = ids.ToList();
        var shown = string.Join(", ", list.Take(MaxIdsPerIssue).Select(id => id.ToString(CultureInfo.InvariantCulture)));
        return list.Count <= MaxIdsPerIssue
            ? shown
            : string.Create(CultureInfo.InvariantCulture, $"{shown} … und {list.Count - MaxIdsPerIssue} weitere");
    }
}

/// <summary>Ein Befund: Spalte und alte Schlüssel der betroffenen Zeilen.</summary>
internal sealed class OrderFinding(string column)
{
    public string Column { get; } = column;

    public List<int> Ids { get; } = [];
}

/// <summary>Ein Verweis ohne Ziel: alte Schlüssel der Ziele und der betroffenen Zeilen.</summary>
internal sealed class OrderMissingTarget(string column, string target, string consequence, string rowColumn)
{
    public string Column { get; } = column;

    public string Target { get; } = target;

    public string Consequence { get; } = consequence;

    public string RowColumn { get; } = rowColumn;

    public SortedSet<int> Targets { get; } = [];

    public List<int> Rows { get; } = [];
}

/// <summary>Woher der Kurs eines übernommenen Auftrags stammt (Entwurf Auftrag, Abschnitt 7).</summary>
public enum OrderRateSource
{
    /// <summary>Ohne Fremdwährung: 1.</summary>
    NoCurrency,

    /// <summary>Die Währung ist die Hauswährung: 1.</summary>
    BaseCurrency,

    /// <summary>Aus den Summen des Altsystems: <c>decGrossFlatRate / decGrossFlatRateFC</c>.</summary>
    Amounts,

    /// <summary>Ersatz: Kurs der Währung am Auftragsdatum.</summary>
    OrderDate,

    /// <summary>Ersatz: 1, weil weder Summen noch ein Kurs am Auftragsdatum vorliegen.</summary>
    Fallback,
}

/// <summary>Was an den Zeiten einer Etappe oder Zuteilung beim Übernehmen geändert wurde.</summary>
public enum OrderTimeCorrection
{
    /// <summary>Unverändert.</summary>
    None,

    /// <summary>Beide Depot-Zeiten leer (00:00): alle vier Zeiten leer, auch gesetzte Kunden-Zeiten.</summary>
    WithoutDepotTimes,

    /// <summary>Die Kunden-Zeiten lagen ausserhalb der Depot-Zeiten: nur die Depot-Zeiten übernommen.</summary>
    CustomerTimesDropped,

    /// <summary>Auch die Depot-Zeiten standen verkehrt: keine Zeit übernommen.</summary>
    AllDropped,
}

/// <summary>Die vier Zeiten einer Etappe oder Zuteilung nach der Umsetzung.</summary>
public sealed record OrderLegacyTimes(
    TimeOnly? DepotFrom,
    TimeOnly? DepotTo,
    TimeOnly? CustomerFrom,
    TimeOnly? CustomerTo,
    OrderTimeCorrection Correction);

/// <summary>Ein Zähler der Auftragsnummern aus <c>xst_AutoId</c> nach der Umsetzung.</summary>
/// <param name="DepartmentNumber">Bereichsnummer aus dem Schlüssel <c>ORDER_NO_&lt;Nummer&gt;</c>.</param>
/// <param name="Counter">Zählerstand des Altsystems (<c>intTableId</c>).</param>
/// <param name="LastNumber">Die zuletzt vergebene volle Auftragsnummer.</param>
/// <param name="IsInBlock">Die Nummer liegt im Block des Bereichs (sonst F-11: in den nächsten Block gelaufen).</param>
public sealed record OrderLegacyCounter(int DepartmentNumber, int Counter, int LastNumber, bool IsInBlock);

/// <summary>
/// Reine Umsetzungen der Altwerte des Auftrags (Entwurf Auftrag, Abschnitt 7). Ohne Datenbank und
/// ohne Bericht, damit sie sich einzeln prüfen lassen.
/// </summary>
public static class OrderLegacyValues
{
    /// <summary>Jahr des Leerwerts für Daten im Altsystem (01.01.1900).</summary>
    public const int EmptyDateYear = 1900;

    /// <summary>Beginn des Schlüssels der Zähler in <c>xst_AutoId</c> (<c>P/usp_ORDE_NO_GetOrderNo.sql:34</c>).</summary>
    public const string CounterPrefix = "ORDER_NO_";

    /// <summary>Datum; leer, NULL und der Leerwert 01.01.1900 (und früher) ergeben <c>null</c>.</summary>
    public static DateOnly? Date(DateTime? value) =>
        value is { } date && date.Year > EmptyDateYear ? DateOnly.FromDateTime(date) : null;

    /// <summary>Uhrzeit auf die Sekunde; NULL und der Leerwert 00:00:00 ergeben <c>null</c> (Entwurf 3).</summary>
    public static TimeOnly? Time(DateTime? value) =>
        value is { } time && time.TimeOfDay != TimeSpan.Zero ? new TimeOnly(time.Hour, time.Minute, time.Second) : null;

    /// <summary>
    /// Die vier Zeiten (Entwurf 7): sind beide Depot-Zeiten leer (00:00), sind alle vier leer. Sonst
    /// gilt jede Zeit für sich; stehen sie nicht in der Folge Depot von ≤ Kunde von ≤ Kunde bis ≤
    /// Depot bis (R-30), entfallen zuerst die Kunden-Zeiten, dann alle.
    /// </summary>
    public static OrderLegacyTimes Times(DateTime? depotFrom, DateTime? depotTo, DateTime? customerFrom, DateTime? customerTo)
    {
        var fromDepot = Time(depotFrom);
        var toDepot = Time(depotTo);
        var fromCustomer = Time(customerFrom);
        var toCustomer = Time(customerTo);
        if (fromDepot is null && toDepot is null)
        {
            var correction = fromCustomer is null && toCustomer is null ? OrderTimeCorrection.None : OrderTimeCorrection.WithoutDepotTimes;
            return new OrderLegacyTimes(null, null, null, null, correction);
        }

        if (InOrder(fromDepot, fromCustomer, toCustomer, toDepot))
        {
            return new OrderLegacyTimes(fromDepot, toDepot, fromCustomer, toCustomer, OrderTimeCorrection.None);
        }

        return InOrder(fromDepot, null, null, toDepot)
            ? new OrderLegacyTimes(fromDepot, toDepot, null, null, OrderTimeCorrection.CustomerTimesDropped)
            : new OrderLegacyTimes(null, null, null, null, OrderTimeCorrection.AllDropped);
    }

    /// <summary>Gesetzte Zeiten stehen in der Folge der Argumente (leere zählen nicht).</summary>
    public static bool InOrder(params TimeOnly?[] times)
    {
        ArgumentNullException.ThrowIfNull(times);
        TimeOnly? previous = null;
        foreach (var time in times)
        {
            if (time is not { } current)
            {
                continue;
            }

            if (previous is { } before && current < before)
            {
                return false;
            }

            previous = current;
        }

        return true;
    }

    /// <summary>
    /// Kurs eines Auftrags (Entwurf 7): ohne Währung und für die Hauswährung 1; sonst
    /// <c>decGrossFlatRate / decGrossFlatRateFC</c>, wenn beide ≠ 0 sind und ein gültiger Kurs
    /// entsteht; sonst der Kurs am Auftragsdatum; sonst 1. Auf sechs Stellen (<c>decimal(18,6)</c>).
    /// </summary>
    public static (decimal Rate, OrderRateSource Source) ExchangeRate(
        bool hasCurrency,
        bool isBaseCurrency,
        decimal totalHome,
        decimal totalForeign,
        decimal? rateOnOrderDate)
    {
        if (!hasCurrency)
        {
            return (1m, OrderRateSource.NoCurrency);
        }

        if (isBaseCurrency)
        {
            return (1m, OrderRateSource.BaseCurrency);
        }

        if (totalHome != 0m && totalForeign != 0m)
        {
            var derived = Math.Round(totalHome / totalForeign, OrderValues.RateScale, MidpointRounding.AwayFromZero);
            if (derived > 0m && derived <= OrderValues.RateMax)
            {
                return (derived, OrderRateSource.Amounts);
            }
        }

        if (rateOnOrderDate is { } onDate)
        {
            var rounded = Math.Round(onDate, OrderValues.RateScale, MidpointRounding.AwayFromZero);
            if (rounded > 0m && rounded <= OrderValues.RateMax)
            {
                return (rounded, OrderRateSource.OrderDate);
            }
        }

        return (1m, OrderRateSource.Fallback);
    }

    /// <summary>Prozentsatz auf zwei Stellen und in den Bereich 0 bis 100 (die Domäne lehnt andere ab).</summary>
    public static decimal Percent(decimal value) =>
        Math.Clamp(Math.Round(value, OrderValues.QuantityScale, MidpointRounding.AwayFromZero), 0m, 100m);

    /// <summary>Liest den Schlüssel eines Zählers: <c>ORDER_NO_&lt;Bereichsnummer&gt;</c>.</summary>
    public static bool TryParseCounterKey(string? key, out int departmentNumber)
    {
        departmentNumber = 0;
        var trimmed = key?.Trim();
        return trimmed is not null
            && trimmed.StartsWith(CounterPrefix, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(trimmed.AsSpan(CounterPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out departmentNumber);
    }

    /// <summary>
    /// Zuletzt vergebene volle Auftragsnummer eines Zählers (<c>P/usp_ORDE_NO_GetOrderNo.sql:38-44</c>):
    /// liegt der Stand unter <c>Bereichsnummer × 100'000</c>, ist die Nummer
    /// <c>Bereichsnummer × 100'000 + Stand</c> (<see cref="OrderNumbering.Compose"/>), sonst der Stand
    /// selbst. Ein Stand von 0 oder weniger heisst «noch nichts vergeben» (0).
    /// </summary>
    public static OrderLegacyCounter Counter(int departmentNumber, int counter)
    {
        if (departmentNumber is < 0 or > OrderNumbering.MaxDepartmentNumber)
        {
            return new OrderLegacyCounter(departmentNumber, counter, 0, IsInBlock: false);
        }

        if (counter <= 0)
        {
            return new OrderLegacyCounter(departmentNumber, counter, 0, IsInBlock: true);
        }

        var blockStart = (long)departmentNumber * OrderNumbering.BlockSize;
        long number;
        if (counter < blockStart && counter <= OrderNumbering.MaxSerial)
        {
            number = OrderNumbering.Compose(departmentNumber, counter);
        }
        else
        {
            // F-11: über den Block hinaus gezählt; die Nummer liegt im Block eines anderen Bereichs.
            number = counter < blockStart ? blockStart + counter : counter;
        }

        var lastNumber = number > int.MaxValue ? int.MaxValue : (int)number;
        return new OrderLegacyCounter(departmentNumber, counter, lastNumber, OrderNumbering.IsInBlock(departmentNumber, lastNumber));
    }
}

/// <summary>Liest einzelne Werte aus den exportierten Zeilen (Ergänzung zu <see cref="LegacyJson"/>).</summary>
internal static class OrderJson
{
    /// <summary>Schlüssel eines Verweises; leer, 0 und negativ ergeben 0.</summary>
    public static int Key(JsonElement row, string name) => Math.Max(0, LegacyJson.ReadInt(row, name) ?? 0);

    /// <summary>Ganze Zahl; leer ergibt <paramref name="fallback"/>.</summary>
    public static int Int(JsonElement row, string name, int fallback = 0) => LegacyJson.ReadInt(row, name) ?? fallback;

    public static int? NullableInt(JsonElement row, string name) => LegacyJson.ReadInt(row, name);

    public static bool Flag(JsonElement row, string name) => LegacyJson.ReadFlag(row, name);

    public static string? Text(JsonElement row, string name) => LegacyJson.ReadText(row, name);

    public static DateTime? Moment(JsonElement row, string name) => LegacyJson.ReadDateTime(row, name);

    public static bool IsDeleted(JsonElement row) => LegacyJson.ReadIsDeleted(row);

    public static LegacyStamp Stamp(JsonElement row) => LegacyJson.ReadStamp(row);

    /// <summary>Dezimalzahl als Zahl oder als Text mit Punkt (auch mit Exponent); leer ergibt 0.</summary>
    public static decimal Decimal(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return 0m;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                return value.GetDecimal();

            case JsonValueKind.String:
                var text = (value.GetString() ?? string.Empty).Trim();
                if (text.Length == 0)
                {
                    return 0m;
                }

                return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : throw new FormatException($"{name} ist keine Zahl.");

            case JsonValueKind.True:
                return 1m;

            case JsonValueKind.False:
                return 0m;

            default:
                return 0m;
        }
    }
}

/// <summary>
/// Ein Lauf eines Befehls: Mandant, Probelauf, Firma des Altsystems, Bericht und Befunde, dazu die
/// Audit-Angaben und die Prüfung «seit der Übernahme unberührt».
/// </summary>
internal sealed class OrderImportRun(Guid tenantId, bool dryRun, int legacyCompanyId, OrderImportReport report)
{
    /// <summary>Höchstlänge eines Benutzernamens in den Prüffeldern.</summary>
    public const int UserNameMaxLength = OrderValues.AuditUserMaxLength;

    /// <summary>Folge eines fehlenden Verweises, der die Zeile nicht verhindert.</summary>
    public const string TakenWithout = "übernommen ohne diesen Verweis";

    /// <summary>Folge eines fehlenden Verweises, ohne den die Zeile nicht entstehen kann.</summary>
    public const string NotTaken = "nicht übernommen (ein späterer Lauf versucht es wieder)";

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    public Guid TenantId { get; } = tenantId;

    public bool DryRun { get; } = dryRun;

    public int LegacyCompanyId { get; } = legacyCompanyId;

    public OrderImportReport Report { get; } = report;

    public OrderFindings Findings { get; } = new();

    /// <summary>Beginn des Laufs (UTC); Ersatz, wo das Altsystem keinen Zeitpunkt nennt.</summary>
    public DateTimeOffset Now { get; } = DateTimeOffset.UtcNow;

    /// <summary>Die Zeile gehört zur Firma des Mandanten (ohne Firma: ja).</summary>
    public bool BelongsToCompany(IOrderLegacyRow row) => row.CompanyId <= 0 || row.CompanyId == LegacyCompanyId;

    /// <summary>Setzt Mandant und Audit-Angaben des Altsystems.</summary>
    public void Stamp<TEntity>(TEntity entity, LegacyStamp stamp)
        where TEntity : IAuditStamp, ITenantStamp
    {
        entity.SetTenant(TenantId);
        entity.SetCreated(stamp.CreatedAt is { } created ? ToOffset(created) : Now, LimitUser(stamp.CreatedBy));
        if (stamp.UpdatedAt is { } updated)
        {
            entity.SetModified(ToOffset(updated), LegacyModifiedBy(stamp.UpdatedBy));
        }
    }

    /// <summary>
    /// Ordnet einen alten Schlüssel über eine Zuordnung zu. Ein Schlüssel ohne Ziel wird vermerkt,
    /// wenn <paramref name="record"/> gesetzt ist.
    /// </summary>
    public Guid? Reference(
        IReadOnlyDictionary<int, Guid> map,
        int legacyId,
        string column,
        string target,
        string rowColumn,
        int rowId,
        bool record,
        string consequence = TakenWithout)
    {
        if (legacyId <= 0)
        {
            return null;
        }

        if (map.TryGetValue(legacyId, out var id))
        {
            return id;
        }

        if (record)
        {
            Findings.Missing(column, target, consequence, legacyId, rowColumn, rowId);
        }

        return null;
    }

    /// <summary>Zahl, die nicht negativ sein darf; ein negativer Altwert wird 0 und vermerkt.</summary>
    public int NotNegative(int value, string field, string rowColumn, int rowId, bool record)
    {
        if (value >= 0)
        {
            return value;
        }

        if (record)
        {
            Findings.Add($"{field} negativ im Altsystem; übernommen als 0", rowColumn, rowId);
        }

        return 0;
    }

    /// <summary>Prozentsatz im Bereich 0 bis 100; ein anderer Altwert wird begrenzt und vermerkt.</summary>
    public decimal Percent(decimal value, string field, string rowColumn, int rowId, bool record)
    {
        var limited = OrderLegacyValues.Percent(value);
        if (record && limited != Math.Round(value, OrderValues.QuantityScale, MidpointRounding.AwayFromZero))
        {
            Findings.Add($"{field} ausserhalb 0 bis 100; auf {limited.ToString(CultureInfo.InvariantCulture)} begrenzt (Beträge unverändert)", rowColumn, rowId);
        }

        return limited;
    }

    /// <summary>Schreibt die Befunde in den Bericht; am Ende jedes Befehls.</summary>
    public void Finish() => Report.Issues.AddRange(Findings.ToIssues());

    /// <summary>
    /// Die Zeile trägt noch die Änderungs-Angaben der Übernahme: keine, die des Altsystems oder die
    /// eines früheren Laufs dieses Werkzeugs (wie bei den Übernahmen der Kunden und Vorlagen).
    /// </summary>
    public static bool IsUntouchedSinceImport(IAuditable entity, LegacyStamp stamp)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(stamp);
        var modifiedBy = entity.ModifiedBy;
        if (string.IsNullOrWhiteSpace(modifiedBy)
            || modifiedBy.StartsWith(LegacyJson.LegacyUserPrefix, StringComparison.Ordinal)
            || string.Equals(modifiedBy, ImportUser.Name, StringComparison.Ordinal))
        {
            return true;
        }

        // Ein Export mit Namen statt Ids (strUpdatedByName): unberührt ist die Zeile, wenn sie noch
        // genau die Änderungs-Angaben des Altsystems trägt.
        return stamp.UpdatedAt is { } updated
            && string.Equals(modifiedBy, LimitUser(stamp.UpdatedBy), StringComparison.Ordinal)
            && entity.ModifiedAt == ToOffset(updated);
    }

    public static DateTimeOffset ToOffset(DateTime local)
    {
        var value = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    public static string LimitUser(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];

    /// <summary>
    /// Name in den Änderungs-Angaben einer übernommenen Zeile: immer mit «altsystem:» davor (wie bei
    /// Offerte und Dossier). So erkennt ein späterer Lauf die Zeile als unberührt, auch wenn sie im
    /// Altsystem inzwischen erneut bearbeitet wurde; eine Änderung in der Maske schreibt den Namen ohne
    /// Vorsatz.
    /// </summary>
    public static string LegacyModifiedBy(string value) =>
        LimitUser(value.StartsWith(LegacyJson.LegacyUserPrefix, StringComparison.Ordinal) ? value : LegacyJson.LegacyUserPrefix + value);
}

/// <summary>
/// Wandelt Texte des Altsystems: formatierte Felder über <see cref="LegacyRtf.ToRichText"/>, reine
/// Felder zu reinem Text. Kürzt auf die Länge des Feldes und vermerkt Verluste mit dem alten Schlüssel.
/// </summary>
internal sealed class OrderTextConverter(OrderImportRun run, string rowColumn)
{
    /// <summary>Höchstlänge des reinen Textes, wenn ein formatierter Text zu lang ist.</summary>
    private const int ShortenedRichTextLength = OrderValues.RichTextMaxLength / 2;

    /// <summary>Verluste, die den Inhalt betreffen; sie werden mit den alten Schlüsseln genannt.</summary>
    private static readonly HashSet<string> ContentLosses = new(StringComparer.Ordinal) { "Bild", "Tabelle" };

    /// <summary>Formatierter Text (Entwurf 3.12; <c>docs/druck/formatierte-texte.md</c>).</summary>
    public string Rich(string? source, string field, int rowId, bool record)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return string.Empty;
        }

        var converted = LegacyRtf.ToRichText(source);
        if (record)
        {
            if (converted.WasRtf)
            {
                run.Report.Count($"{field}: RTF in formatierten Text gewandelt");
            }

            var lost = converted.LostFormatting.ToList();
            if (converted.HadPictures && !lost.Contains("Bild", StringComparer.Ordinal))
            {
                lost.Add("Bild");
            }

            foreach (var kind in lost)
            {
                if (ContentLosses.Contains(kind))
                {
                    run.Findings.Add($"{field}: «{kind}» des Originals ging bei der Umwandlung verloren", rowColumn, rowId);
                }
                else
                {
                    run.Report.Count($"{field}: Formatierung «{kind}» entfallen");
                }
            }
        }

        var text = RichText.Sanitize(converted.RichText);
        if (text.Length <= OrderValues.RichTextMaxLength)
        {
            return text;
        }

        var plain = RichText.ToPlainText(text);
        if (record)
        {
            run.Findings.Add($"{field}: formatierter Text zu lang; als gekürzter reiner Text übernommen", rowColumn, rowId);
        }

        return RichText.FromPlainText(plain.Length <= ShortenedRichTextLength ? plain : plain[..ShortenedRichTextLength]);
    }

    /// <summary>Reiner, mehrzeiliger Text; RTF wird reiner Text (Entwurf 3.12), zu Langes gekürzt.</summary>
    public string Plain(string? source, int maxLength, string field, int rowId, bool record)
    {
        var text = ToPlain(source, field, rowId, record)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();
        return Fit(text, maxLength, field, rowId, record);
    }

    /// <summary>Einzeiliger Text; RTF wird reiner Text, zu Langes gekürzt.</summary>
    public string Line(string? source, int maxLength, string field, int rowId, bool record) =>
        Fit(ToPlain(source, field, rowId, record).Trim(), maxLength, field, rowId, record);

    private string ToPlain(string? source, string field, int rowId, bool record)
    {
        if (string.IsNullOrEmpty(source))
        {
            return string.Empty;
        }

        if (!LegacyRtf.IsRtf(source))
        {
            return source;
        }

        if (record)
        {
            run.Findings.Add($"{field}: formatierter Text (RTF) als reiner Text übernommen", rowColumn, rowId);
        }

        return RichText.ToPlainText(LegacyRtf.ToRichText(source).RichText);
    }

    private string Fit(string text, int maxLength, string field, int rowId, bool record)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        if (record)
        {
            run.Findings.Add(
                string.Create(CultureInfo.InvariantCulture, $"{field}: länger als {maxLength} Zeichen; gekürzt"),
                rowColumn,
                rowId);
        }

        return text[..maxLength].TrimEnd();
    }
}

/// <summary>Firma des Altsystems, deren Zeilen übernommen werden.</summary>
internal static class OrderLegacyCompany
{
    /// <summary>Firma des Altsystems, wenn an der Firma des Mandanten keine steht.</summary>
    public const int DefaultLegacyCompanyId = 1;

    /// <summary>
    /// Die Firma, deren Schlüssel des Altsystems an der Firma des Mandanten steht (Befehl
    /// «identity»), sonst Firma 1.
    /// </summary>
    public static async Task<(int LegacyCompanyId, bool IsLinked)> FindAsync(
        SystemAdminDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var companyKey = Helios.Shared.Domain.Primitives.TenantId.From(tenantId);
        var company = await context.Companies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == companyKey, cancellationToken);

        return company?.LegacyId is { } legacyId ? (legacyId, true) : (DefaultLegacyCompanyId, false);
    }
}

/// <summary>Ergebnis des ersten Durchgangs durch einen Export.</summary>
/// <param name="Rows">Zeilen der Datei.</param>
/// <param name="Ids">Alte Schlüssel der Zeilen der Firma des Mandanten.</param>
internal sealed record OrderExportScan(int Rows, HashSet<int> Ids);

/// <summary>Liest einen Export Zeile für Zeile, ohne ihn als Ganzes im Speicher zu halten.</summary>
internal static class OrderRowReader
{
    private const int StreamBufferSize = 1 << 16;

    /// <summary>
    /// Erster Durchgang: liest jede Zeile, prüft Format, eindeutige Schlüssel und (mit
    /// <paramref name="groupKey"/>) die Sortierung nach Gruppen. Bricht ab, bevor etwas gespeichert wird.
    /// </summary>
    public static async Task<OrderExportScan> ScanAsync<TRow>(
        string path,
        Func<JsonElement, TRow> parse,
        string idColumn,
        Func<TRow, bool> belongs,
        Func<TRow, int>? groupKey,
        Action<TRow>? inspect,
        CancellationToken cancellationToken)
        where TRow : class, IOrderLegacyRow
    {
        var all = new HashSet<int>();
        var ids = new HashSet<int>();
        var duplicates = new List<int>();
        var finishedGroups = new HashSet<int>();
        int? currentGroup = null;
        var rows = 0;
        try
        {
            await foreach (var element in ElementsAsync(path, cancellationToken))
            {
                rows++;
                var row = Parse(element, parse, rows, path);
                if (!all.Add(row.Id))
                {
                    duplicates.Add(row.Id);
                }

                if (belongs(row))
                {
                    ids.Add(row.Id);
                    inspect?.Invoke(row);
                }

                if (groupKey is null)
                {
                    continue;
                }

                var group = groupKey(row);
                if (group == currentGroup)
                {
                    continue;
                }

                if (currentGroup is { } finished)
                {
                    finishedGroups.Add(finished);
                }

                if (finishedGroups.Contains(group))
                {
                    throw new InvalidDataException(
                        $"Der Export '{Path.GetFileName(path)}' ist nicht nach Gruppen sortiert (Zeile {rows}); die Abfrage unter exports/ sortiert ihn, bitte unverändert ausführen.");
                }

                currentGroup = group;
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"'{path}' ist kein gültiges JSON (nach Zeile {rows}): {exception.Message}", exception);
        }

        if (duplicates.Count > 0)
        {
            throw new InvalidDataException($"Der Export '{Path.GetFileName(path)}' enthält {idColumn} mehrfach: {OrderFindings.JoinIds(duplicates)}.");
        }

        return new OrderExportScan(rows, ids);
    }

    /// <summary>Zweiter Durchgang: die Zeilen in Blöcken; Zeilen derselben Gruppe bleiben im selben Block.</summary>
    public static async IAsyncEnumerable<List<TRow>> ReadBlocksAsync<TRow>(
        string path,
        Func<JsonElement, TRow> parse,
        int blockSize,
        Func<TRow, int>? groupKey,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var block = new List<TRow>(blockSize);
        int? lastGroup = null;
        var index = 0;
        await foreach (var element in ElementsAsync(path, cancellationToken))
        {
            index++;
            var row = Parse(element, parse, index, path);
            int? group = groupKey is null ? null : groupKey(row);
            if (block.Count >= blockSize && (groupKey is null || group != lastGroup))
            {
                yield return block;
                block = new List<TRow>(blockSize);
            }

            block.Add(row);
            lastGroup = group;
        }

        if (block.Count > 0)
        {
            yield return block;
        }
    }

    /// <summary>Liest einen kleinen Export ganz (z. B. Kalkulationszeilen, Journal).</summary>
    public static async Task<List<TRow>> ReadAllAsync<TRow>(string path, Func<JsonElement, TRow> parse, CancellationToken cancellationToken)
    {
        var rows = new List<TRow>();
        try
        {
            await foreach (var element in ElementsAsync(path, cancellationToken))
            {
                rows.Add(Parse(element, parse, rows.Count + 1, path));
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"'{path}' ist kein gültiges JSON (nach Zeile {rows.Count}): {exception.Message}", exception);
        }

        return rows;
    }

    private static async IAsyncEnumerable<JsonElement> ElementsAsync(string path, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            StreamBufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        await foreach (var element in JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(stream, cancellationToken: cancellationToken))
        {
            yield return element;
        }
    }

    private static TRow Parse<TRow>(JsonElement element, Func<JsonElement, TRow> parse, int index, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"'{path}': Zeile {index} ist kein Objekt.");
        }

        try
        {
            return parse(element);
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException($"'{path}' ist nicht lesbar (Zeile {index}): {exception.Message}", exception);
        }
    }
}

/// <summary>Ergebnis der Anlage einer Zeile.</summary>
/// <param name="Entity">Die neue Entität; <c>null</c>, wenn keine entstand.</param>
/// <param name="IsFailure">Keine Entität, weil ein Verweis oder Wert fehlt (zählt als fehlgeschlagen); sonst «nicht übernehmbar».</param>
internal readonly record struct OrderCreateResult<TEntity>(TEntity? Entity, bool IsFailure)
    where TEntity : class;

internal static class OrderCreate
{
    public static OrderCreateResult<TEntity> Done<TEntity>(TEntity entity)
        where TEntity : class => new(entity, false);

    public static OrderCreateResult<TEntity> Failed<TEntity>()
        where TEntity : class => new(null, true);

    public static OrderCreateResult<TEntity> NotImported<TEntity>()
        where TEntity : class => new(null, false);
}

/// <summary>
/// Ablauf je Alttabelle: zwei Durchgänge durch den Export, Verarbeitung und Speichern in Blöcken,
/// wiederholbar über den alten Schlüssel (<c>LegacyId</c>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Neue Zeilen werden angelegt; gelöschte Zeilen (selbst oder über <see cref="SkipReason"/>) nicht.</item>
/// <item>
/// Bereits übernommene Zeilen werden nachgeführt, wenn sie im neuen System seit der Übernahme
/// unberührt sind (<see cref="OrderImportRun.IsUntouchedSinceImport"/>); ist die Zeile im
/// Altsystem inzwischen gelöscht, wird sie als gelöscht markiert. Geänderte Zeilen bleiben und
/// stehen im Bericht.
/// </item>
/// <item>
/// Verweise innerhalb derselben Tabelle (Hauptauftrag, Referenzauftrag, Ersatz-Zuteilung usw.):
/// Steht das Ziel im Export weiter hinten, wird die Zeile zurückgestellt und nach dem ersten
/// Durchgang angelegt («zweiter Durchgang innerhalb des Befehls», Entwurf 7). Ein Kreis wird
/// aufgelöst, indem die übrigen Zeilen ohne den Verweis entstehen; das steht im Bericht.
/// </item>
/// </list>
/// </remarks>
internal sealed class OrderTableImport<TRow, TEntity>
    where TRow : class, IOrderLegacyRow
    where TEntity : class, IAuditable, IAuditStamp, ISoftDeleteStamp, ITenantStamp
{
    /// <summary>Anzahl Zeilen je Block, wenn der Befehl nichts anderes nennt.</summary>
    public const int DefaultBlockSize = 1000;

    private readonly HashSet<int> _processed = [];
    private readonly List<TRow> _deferred = [];
    private HashSet<int> _exportIds = [];
    private HashSet<int> _preexisting = [];

    public required OrderImportRun Run { get; init; }

    public required DbContext Context { get; init; }

    /// <summary>Spalte des alten Schlüssels, z. B. <c>intOrderID</c>.</summary>
    public required string IdColumn { get; init; }

    public required string FilePath { get; init; }

    public required Func<JsonElement, TRow> Parse { get; init; }

    /// <summary>Alter Schlüssel → Id: vor dem Lauf übernommene Zeilen und die dieses Laufs.</summary>
    public required Dictionary<int, Guid> Known { get; init; }

    /// <summary>Lädt bereits übernommene Entitäten zu alten Schlüsseln, verfolgt (zum Nachführen).</summary>
    public required Func<IReadOnlyList<int>, CancellationToken, Task<List<TEntity>>> LoadExisting { get; init; }

    public required Func<TEntity, int> LegacyIdOf { get; init; }

    public required Func<TEntity, Guid> IdOf { get; init; }

    /// <summary>Legt die Entität an; die zweite Funktion ordnet Verweise derselben Tabelle zu.</summary>
    public required Func<TRow, Func<int, Guid?>, OrderCreateResult<TEntity>> Create { get; init; }

    /// <summary>Führt eine unberührte Entität nach; <c>false</c>, wenn nichts nachgeführt werden konnte.</summary>
    public required Func<TEntity, TRow, bool> Update { get; init; }

    public int BlockSize { get; init; } = DefaultBlockSize;

    /// <summary>Zeilen derselben Gruppe (z. B. alle Positionen eines Auftrags) bleiben im selben Block.</summary>
    public Func<TRow, int>? GroupKey { get; init; }

    /// <summary>Weiterer Grund, eine Zeile nicht zu übernehmen (z. B. «Auftrag gelöscht»); <c>null</c> = übernehmen.</summary>
    public Func<TRow, string?>? SkipReason { get; init; }

    /// <summary>Alte Schlüssel von Zeilen derselben Tabelle, auf die die Zeile verweist.</summary>
    public Func<TRow, IEnumerable<int>>? SameTableReferences { get; init; }

    /// <summary>Im ersten Durchgang für jede Zeile der Firma (z. B. um Nummern vorzumerken).</summary>
    public Action<TRow>? Inspect { get; init; }

    /// <summary>Vor jedem Block, nach dem Laden der vorhandenen Entitäten (z. B. Nummern, Summen).</summary>
    public Func<IReadOnlyList<TRow>, CancellationToken, Task>? BeforeBlock { get; init; }

    /// <summary>Nach jedem Block des ersten Durchgangs, vor dem Speichern (z. B. Summen).</summary>
    public Func<IReadOnlyList<TRow>, CancellationToken, Task>? AfterBlock { get; init; }

    /// <summary>Erster Durchgang (Prüfung).</summary>
    public Task<OrderExportScan> ScanAsync(CancellationToken cancellationToken) =>
        OrderRowReader.ScanAsync(FilePath, Parse, IdColumn, Run.BelongsToCompany, GroupKey, Inspect, cancellationToken);

    /// <summary>Zweiter Durchgang und zurückgestellte Zeilen.</summary>
    public async Task RunAsync(OrderExportScan scan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scan);
        _exportIds = scan.Ids;
        _preexisting = [.. Known.Keys];
        Run.Report.SourceRows += scan.Rows;

        await foreach (var block in OrderRowReader.ReadBlocksAsync(FilePath, Parse, BlockSize, GroupKey, cancellationToken))
        {
            var rows = new List<TRow>(block.Count);
            foreach (var row in block)
            {
                if (Run.BelongsToCompany(row))
                {
                    rows.Add(row);
                }
                else
                {
                    Run.Report.OtherCompany++;
                }
            }

            if (rows.Count > 0)
            {
                await ProcessBlockAsync(rows, cancellationToken);
            }
        }

        await ProcessDeferredAsync(cancellationToken);
    }

    private async Task ProcessBlockAsync(IReadOnlyList<TRow> rows, CancellationToken cancellationToken)
    {
        var existingIds = rows.Select(row => row.Id).Where(_preexisting.Contains).ToList();
        var existing = existingIds.Count == 0
            ? new Dictionary<int, TEntity>()
            : (await LoadExisting(existingIds, cancellationToken)).ToDictionary(LegacyIdOf);

        if (BeforeBlock is not null)
        {
            await BeforeBlock(rows, cancellationToken);
        }

        var updated = new List<TEntity>();
        foreach (var row in rows)
        {
            if (_preexisting.Contains(row.Id))
            {
                if (existing.TryGetValue(row.Id, out var entity))
                {
                    HandleExisting(entity, row, updated);
                }
                else
                {
                    Run.Report.Unchanged++;
                }

                _processed.Add(row.Id);
                continue;
            }

            var skip = SkipOf(row);
            if (skip is not null)
            {
                Run.Report.SkippedDeleted++;
                Run.Report.Count("nicht übernommen: " + skip);
                _processed.Add(row.Id);
                continue;
            }

            if (HasPendingReference(row))
            {
                _deferred.Add(row);
                continue;
            }

            CreateOne(row);
            _processed.Add(row.Id);
        }

        Context.ChangeTracker.DetectChanges();
        foreach (var entity in updated)
        {
            if (Context.Entry(entity).State == EntityState.Modified)
            {
                Run.Report.Updated++;
            }
            else
            {
                Run.Report.Unchanged++;
            }
        }

        if (AfterBlock is not null)
        {
            await AfterBlock(rows, cancellationToken);
        }

        await SaveAsync(cancellationToken);
    }

    private void HandleExisting(TEntity entity, TRow row, List<TEntity> updated)
    {
        if (entity.IsDeleted)
        {
            Run.Report.Unchanged++;
            Run.Report.Count("im neuen System gelöscht; unberührt");
            return;
        }

        var skip = SkipOf(row);
        if (!OrderImportRun.IsUntouchedSinceImport(entity, row.Stamp))
        {
            Run.Report.NotUpdatedChanged++;
            Run.Findings.Add(
                skip is null
                    ? "im neuen System seit der Übernahme geändert; nicht nachgeführt"
                    : $"im Altsystem inzwischen gelöscht ({skip}), im neuen System aber geändert; bleibt bestehen",
                IdColumn,
                row.Id);
            return;
        }

        if (skip is not null)
        {
            entity.MarkDeleted(
                row.Stamp.UpdatedAt is { } deletedAt ? OrderImportRun.ToOffset(deletedAt) : Run.Now,
                OrderImportRun.LegacyModifiedBy(row.Stamp.UpdatedBy));
            Run.Report.MarkedDeleted++;
            Run.Findings.Add($"im Altsystem inzwischen gelöscht ({skip}); im neuen System als gelöscht markiert", IdColumn, row.Id);
            return;
        }

        try
        {
            if (Update(entity, row))
            {
                updated.Add(entity);
            }
            else
            {
                Run.Report.Unchanged++;
            }
        }
        catch (DomainException exception)
        {
            Run.Report.Failed++;
            Run.Findings.Add($"nicht nachgeführt: {exception.Message}", IdColumn, row.Id);
        }
    }

    private void CreateOne(TRow row)
    {
        OrderCreateResult<TEntity> result;
        try
        {
            result = Create(row, Resolve);
        }
        catch (DomainException exception)
        {
            Run.Report.Failed++;
            Run.Findings.Add($"nicht übernommen: {exception.Message}", IdColumn, row.Id);
            return;
        }

        if (result.Entity is { } entity)
        {
            Run.Stamp(entity, row.Stamp);
            Context.Add(entity);
            Known[row.Id] = IdOf(entity);
            Run.Report.Imported++;
        }
        else if (result.IsFailure)
        {
            Run.Report.Failed++;
        }
        else
        {
            Run.Report.NotImported++;
        }
    }

    private async Task ProcessDeferredAsync(CancellationToken cancellationToken)
    {
        if (_deferred.Count > 0)
        {
            Run.Report.Count("zurückgestellt (Verweis auf eine spätere Zeile derselben Tabelle)", _deferred.Count);
        }

        while (_deferred.Count > 0)
        {
            var ready = _deferred.Where(row => !HasPendingReference(row)).ToList();
            if (ready.Count == 0)
            {
                // Kreis in den Verweisen: die übrigen Zeilen entstehen; was dann noch fehlt, meldet die Anlage.
                ready = [.. _deferred];
            }

            foreach (var chunk in ready.Chunk(BlockSize))
            {
                if (BeforeBlock is not null)
                {
                    await BeforeBlock(chunk, cancellationToken);
                }

                foreach (var row in chunk)
                {
                    CreateOne(row);
                    _processed.Add(row.Id);
                }

                await SaveAsync(cancellationToken);
            }

            _deferred.RemoveAll(row => _processed.Contains(row.Id));
        }
    }

    private string? SkipOf(TRow row) => row.IsDeleted ? "im Altsystem gelöscht" : SkipReason?.Invoke(row);

    private Guid? Resolve(int legacyId) => legacyId > 0 && Known.TryGetValue(legacyId, out var id) ? id : null;

    private bool HasPendingReference(TRow row) =>
        SameTableReferences is not null
        && SameTableReferences(row).Any(reference =>
            reference > 0
            && reference != row.Id
            && !Known.ContainsKey(reference)
            && _exportIds.Contains(reference)
            && !_processed.Contains(reference));

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        if (!Run.DryRun)
        {
            await Context.SaveChangesAsync(cancellationToken);
        }

        Context.ChangeTracker.Clear();
        Run.Report.Batches++;
    }
}

/// <summary>Rahmen jedes Befehls: Abbruch, Ausgabe und Bericht wie bei den übrigen Übernahmen.</summary>
internal static class OrderImportRunner
{
    /// <summary>Führt den Befehl aus; 0 = in Ordnung, 1 = Abbruch, 2 = Zeilen fehlgeschlagen.</summary>
    public static async Task<int> RunAsync(string? reportPath, Func<Task<OrderImportReport>> body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        OrderImportReport report;
        try
        {
            report = await body();
        }
        catch (InvalidDataException exception)
        {
            // Abbruch, bevor etwas gespeichert wurde.
            await Console.Error.WriteLineAsync("Abbruch: " + exception.Message);
            return 1;
        }
        catch (JsonException exception)
        {
            await Console.Error.WriteLineAsync("Abbruch: Ein Export ist kein gültiges JSON: " + exception.Message);
            return 1;
        }
        catch (DbUpdateException exception)
        {
            await Console.Error.WriteLineAsync(
                "Abbruch beim Speichern: " + (exception.InnerException?.Message ?? exception.Message) +
                " Bereits gespeicherte Blöcke bleiben bestehen; der Lauf lässt sich wiederholen.");
            return 1;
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

    /// <summary>Pfad einer Datei im Export-Ordner; fehlt sie, bricht der Befehl ab.</summary>
    public static string RequireFile(string exportDirectory, string fileName)
    {
        var path = Path.Combine(Path.GetFullPath(exportDirectory), fileName);
        return File.Exists(path) ? path : throw new InvalidDataException($"Die Datei '{path}' fehlt.");
    }

    /// <summary>Prüft die Angaben des Aufrufs.</summary>
    public static void RequireTenant(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new InvalidDataException("Die Id der Firma im neuen System (--tenant) fehlt.");
        }
    }
}
