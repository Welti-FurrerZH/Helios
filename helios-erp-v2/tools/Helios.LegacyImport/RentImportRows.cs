using System.Text.Json;

namespace Helios.LegacyImport;

// Die Zeilen der Alttabellen des Mietkontos, wie die Exporte unter exports/rent-*.sql sie liefern
// (Paket MU; Entwurf Mietkonto, Abschnitt 7). Nur Lesen und Umformen der Spalten; jede Regel steht
// in RentImportSupport.cs.

/// <summary>Eine Zeile aus <c>tblCustRentAccount</c>, wie sie <c>exports/rent-accounts.tblCustRentAccount.sql</c> liefert.</summary>
public sealed class LegacyRentAccountRow : IOrderLegacyRow
{
    public const string IdColumn = "intRentAccountID";

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    public int CustomerId { get; init; }

    /// <summary><c>intType</c>: 1 = Miete, 2 = Kundenlager, andere Werte werden nicht übernommen.</summary>
    public int Type { get; init; }

    /// <summary><c>intCompDepID</c>: Bereich bei der Anlage.</summary>
    public int DepartmentId { get; init; }

    public static LegacyRentAccountRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        CustomerId = OrderJson.Key(row, "intCustomerID"),
        Type = OrderJson.Int(row, "intType"),
        DepartmentId = OrderJson.Key(row, "intCompDepID"),
    };
}

/// <summary>Eine Zeile aus <c>tblCustRentAccountDetail</c>, wie sie <c>exports/rent-accounts.tblCustRentAccountDetail.sql</c> liefert.</summary>
public sealed class LegacyRentAccountLineRow : IOrderLegacyRow
{
    public const string IdColumn = "intRentAccountDID";

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    public int AccountId { get; init; }
    public int ItemId { get; init; }
    public int OrderId { get; init; }
    public int TaskId { get; init; }

    /// <summary><c>intOrderDID</c>: Auftragsposition der ersten Lieferung; 0 = keine.</summary>
    public int PositionId { get; init; }

    /// <summary><c>decQty</c>; NULL ergibt 0 (<see cref="IsQuantityMissing"/>).</summary>
    public decimal Quantity { get; init; }

    /// <summary><c>decQtyReturned</c>; NULL ergibt 0 (<see cref="IsReturnedQuantityMissing"/>).</summary>
    public decimal ReturnedQuantity { get; init; }

    public bool IsQuantityMissing { get; init; }
    public bool IsReturnedQuantityMissing { get; init; }

    public DateTime? DateEntered { get; init; }
    public bool IsClosed { get; init; }

    public int DepartmentId { get; init; }
    public int BranchId { get; init; }

    /// <summary>Den Auftrag gibt es im Altsystem nicht.</summary>
    public bool IsOrderMissing { get; init; }

    public bool IsOrderDeleted { get; init; }
    public bool IsTaskDeleted { get; init; }

    /// <summary>Die Position fehlt oder ist gelöscht.</summary>
    public bool IsPositionMissing { get; init; }

    // Nur für den Bericht und als Ersatz, wenn der Artikel im neuen System fehlt.
    public int OrderNumber { get; init; }
    public int TaskNumber { get; init; }
    public long? DossierNumber { get; init; }

    /// <summary><c>tblItemGroup.intType</c>; leer, wenn Artikel oder Gruppe im Altsystem fehlen.</summary>
    public int? ItemGroupType { get; init; }

    public bool IsWarehouseRent { get; init; }
    public bool HasSerialNumbers { get; init; }

    /// <summary>Summen des Journals (nicht gelöschte Zeilen), nur Vergleich im Bericht.</summary>
    public decimal JournalIn { get; init; }

    public decimal JournalOut { get; init; }
    public int JournalCount { get; init; }

    /// <summary>
    /// <c>dtmLastDateTo</c>: spätestes «bis» der nicht gelöschten Perioden auf verbuchten Rechnungen; eine
    /// Periode ohne eigenes «bis» mit dem der Rechnungszeile, sonst dem Periodenende der Rechnung (Fehler A, C).
    /// </summary>
    public DateTime? LastDateTo { get; init; }

    /// <summary><c>IsLastDateToFallback</c>: das Ersatzdatum einer Periode ohne «bis» bestimmt <see cref="LastDateTo"/>.</summary>
    public bool IsLastDateToFallback { get; init; }

    /// <summary><c>intUndatedPeriodCount</c>: gezählte (verbuchte) Perioden ohne eigenes «bis».</summary>
    public int UndatedPeriodCount { get; init; }

    /// <summary><c>dtmLastLineDateFrom</c>: frühestes «von» dieser Position auf der Rechnungszeile, die <see cref="LastDateTo"/> bestimmt.</summary>
    public DateTime? LastLineDateFrom { get; init; }

    /// <summary>
    /// <c>decLastLineFactor</c>: Faktor (<c>decHRPeriod</c>) dieser Rechnungszeile; leer, wenn die Zeile fehlt
    /// oder nicht zur Position gehört (anderer Artikel oder andere Auftragsposition).
    /// </summary>
    public decimal? LastLineFactor { get; init; }

    /// <summary><c>dtmUnbookedLastDateTo</c>: spätestes «bis» auf Entwürfen und auf fehlenden oder gelöschten Rechnungen (zählt nicht).</summary>
    public DateTime? UnbookedLastDateTo { get; init; }

    /// <summary>
    /// <c>intOtherCompanyPeriodCount</c>: nicht gelöschte Perioden einer anderen (oder ohne) Firma; sie zählen
    /// wie im Original nicht für «fakturiert bis» (usp_INVOv3_InitInvoiceMakeRentItem.sql:276).
    /// </summary>
    public int OtherCompanyPeriodCount { get; init; }

    public bool IsLastInvoice { get; init; }

    public decimal Balance => Quantity - ReturnedQuantity;

    /// <summary>Die Angaben zu «fakturiert bis» für <see cref="RentBilledThroughRules"/>.</summary>
    public RentBilledThroughSource BilledThroughSource => new(
        RentLegacyValues.BilledThrough(LastDateTo),
        RentLegacyValues.BilledThrough(LastLineDateFrom),
        LastLineFactor,
        RentLegacyValues.BilledThrough(UnbookedLastDateTo));

    public static LegacyRentAccountLineRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        AccountId = OrderJson.Key(row, "intRentAccountID"),
        ItemId = OrderJson.Key(row, "intItemID"),
        OrderId = OrderJson.Key(row, "intOrderID"),
        TaskId = OrderJson.Key(row, "intOrderTaskID"),
        PositionId = OrderJson.Key(row, "intOrderDID"),
        Quantity = OrderJson.Decimal(row, "decQty"),
        ReturnedQuantity = OrderJson.Decimal(row, "decQtyReturned"),
        IsQuantityMissing = RentJson.IsEmpty(row, "decQty"),
        IsReturnedQuantityMissing = RentJson.IsEmpty(row, "decQtyReturned"),
        DateEntered = OrderJson.Moment(row, "dtmDateEntered"),
        IsClosed = OrderJson.Flag(row, "IsClosed"),
        DepartmentId = OrderJson.Key(row, "intCompDepID"),
        BranchId = OrderJson.Key(row, "intCompDepBraID"),
        IsOrderMissing = OrderJson.Flag(row, "IsOrderMissing"),
        IsOrderDeleted = OrderJson.Flag(row, "IsOrderDeleted"),
        IsTaskDeleted = OrderJson.Flag(row, "IsTaskDeleted"),
        IsPositionMissing = OrderJson.Flag(row, "IsPositionMissing"),
        OrderNumber = OrderJson.Int(row, "intOrderNo"),
        TaskNumber = OrderJson.Int(row, "intTaskNumber"),
        DossierNumber = RentJson.NullableLong(row, "intrProjectNo"),
        ItemGroupType = OrderJson.NullableInt(row, "intItemGroupType"),
        IsWarehouseRent = OrderJson.Flag(row, "IsWarehouseRent"),
        HasSerialNumbers = OrderJson.Flag(row, "IsSerialNo"),
        JournalIn = OrderJson.Decimal(row, "decQtyIn"),
        JournalOut = OrderJson.Decimal(row, "decQtyOut"),
        JournalCount = OrderJson.Int(row, "intJournalCount"),
        LastDateTo = OrderJson.Moment(row, "dtmLastDateTo"),
        IsLastDateToFallback = OrderJson.Flag(row, "IsLastDateToFallback"),
        UndatedPeriodCount = OrderJson.Int(row, "intUndatedPeriodCount"),
        LastLineDateFrom = OrderJson.Moment(row, "dtmLastLineDateFrom"),
        LastLineFactor = RentJson.NullableDecimal(row, "decLastLineFactor"),
        UnbookedLastDateTo = OrderJson.Moment(row, "dtmUnbookedLastDateTo"),
        OtherCompanyPeriodCount = OrderJson.Int(row, "intOtherCompanyPeriodCount"),
        IsLastInvoice = OrderJson.Flag(row, "IsLastInvoice"),
    };
}

/// <summary>Eine Zeile aus <c>tblCustRentAccountJournal</c>, wie sie <c>exports/rent-journal.tblCustRentAccountJournal.sql</c> liefert.</summary>
public sealed class LegacyRentJournalRow : IOrderLegacyRow
{
    public const string IdColumn = "intRAJournalID";

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intRentAccountDID</c>: die Position; der Export ist danach sortiert.</summary>
    public int LineId { get; init; }

    public int OrderId { get; init; }

    /// <summary><c>intOrderDID</c>; 0 = keine.</summary>
    public int PositionId { get; init; }

    public int ItemId { get; init; }

    /// <summary><c>intMoveType</c> (Liste 1009): 1 = Lieferung, sonst Rücknahme.</summary>
    public int MoveType { get; init; }

    public decimal Quantity { get; init; }
    public string? Text { get; init; }
    public DateTime? ValueDate { get; init; }
    public DateTime? MoveDate { get; init; }
    public DateTime? MoveTime { get; init; }

    /// <summary><c>intInvoiceItemPeriodID</c>: 0, Merker 999'999'999 oder Verweis einer Rechnungsperiode.</summary>
    public int InvoicePeriodId { get; init; }

    public static LegacyRentJournalRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, IdColumn),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        LineId = OrderJson.Key(row, "intRentAccountDID"),
        OrderId = OrderJson.Key(row, "intOrderID"),
        PositionId = OrderJson.Key(row, "intOrderDID"),
        ItemId = OrderJson.Key(row, "intItemID"),
        MoveType = OrderJson.Int(row, "intMoveType"),
        Quantity = OrderJson.Decimal(row, "decQty"),
        Text = OrderJson.Text(row, "strText"),
        ValueDate = OrderJson.Moment(row, "dtmValDate"),
        MoveDate = OrderJson.Moment(row, "dtmMoveDate"),
        MoveTime = OrderJson.Moment(row, "dtmMoveTime"),
        InvoicePeriodId = OrderJson.Int(row, "intInvoiceItemPeriodID"),
    };
}

/// <summary>Eine Zeile aus <c>xst_AutoId</c>, wie sie <c>exports/rent-history-counter.xst_AutoId.sql</c> liefert.</summary>
public sealed record LegacyRentCounterRow(string TableName, long Value)
{
    public static LegacyRentCounterRow Parse(JsonElement row) => new(
        (OrderJson.Text(row, "strTableName") ?? string.Empty).Trim(),
        RentJson.NullableLong(row, "intTableId") ?? 0);
}

/// <summary>Liest Werte, die <see cref="OrderJson"/> nicht kennt.</summary>
internal static class RentJson
{
    /// <summary>Die Spalte fehlt, ist NULL oder leerer Text.</summary>
    public static bool IsEmpty(JsonElement row, string name) =>
        !row.TryGetProperty(name, out var value)
        || value.ValueKind == JsonValueKind.Null
        || (value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString()));

    /// <summary>Dezimalzahl; leer ergibt <c>null</c> (sonst wie <see cref="OrderJson.Decimal"/>).</summary>
    public static decimal? NullableDecimal(JsonElement row, string name) =>
        IsEmpty(row, name) ? null : OrderJson.Decimal(row, name);

    /// <summary>Ganze Zahl bis 64 Bit; leer ergibt <c>null</c>.</summary>
    public static long? NullableLong(JsonElement row, string name)
    {
        if (IsEmpty(row, name))
        {
            return null;
        }

        var value = row.GetProperty(name);
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
        {
            return number;
        }

        var amount = OrderJson.Decimal(row, name);
        return amount == decimal.Truncate(amount) && amount >= long.MinValue && amount <= long.MaxValue
            ? (long)amount
            : throw new FormatException($"{name} ist keine ganze Zahl.");
    }
}
