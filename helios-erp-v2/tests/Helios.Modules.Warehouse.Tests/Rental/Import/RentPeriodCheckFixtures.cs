#if HELIOS_LEGACY_IMPORT
using System.Globalization;
using Helios.LegacyImport;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>Erfundene Positionen, Rechnungszeilen und Perioden für die Tests des Prüflaufs «rent-period-check».</summary>
internal static class RentPeriodCheckFixtures
{
    /// <summary>Eine übernommene Position; Lagermiete im Monatsraster, sonst Mietartikel im Halbmonatsraster.</summary>
    public static RentAccountLine Position(int legacyId, bool warehouseRent = false, bool closed = false) =>
        RentAccountLine.ImportLegacy(new RentAccountLineLegacyData
        {
            LegacyId = legacyId,
            AccountId = RentAccountId.New(),
            Reference = new RentLineReference(
                Id(700), Id(800), null, 1_000_700, new DateOnly(2025, 1, 5), 1, null, null, Id(15), null, null, IsOrderDeleted: false),
            Item = new RentItemSnapshot(Id(50), 1, warehouseRent, false),
            Quantity = 10m,
            ReturnedQuantity = 0m,
            EnteredAt = new DateTimeOffset(2024, 12, 20, 8, 0, 0, TimeSpan.Zero),
            IsClosed = closed,
        });

    public static void Deliver(RentAccountLine position, int legacyId, decimal quantity, DateOnly valueDate) =>
        position.ImportLegacyEntry(Entry(legacyId, RentMoveType.Delivery, RentEntryKind.Delivery, quantity, valueDate));

    public static void Return(RentAccountLine position, int legacyId, decimal quantity, DateOnly valueDate) =>
        position.ImportLegacyEntry(Entry(legacyId, RentMoveType.Return, RentEntryKind.Return, quantity, valueDate));

    /// <summary>
    /// Rechnung im Status 45 mit einer Zeile; eine Periode je Zeile, wenn nichts anderes gesagt. Das Total der Zeile
    /// ist Menge × Faktor × Einzelpreis (ohne Rabatt).
    /// </summary>
    public static RentPeriodCheckInvoice InvoiceLineOf(
        int lineLegacyId,
        decimal quantity,
        decimal factor,
        decimal unitPrice = 10m,
        int status = InvoiceStatus.Final,
        int linePeriodCount = 1,
        bool isSeries = false,
        InvoiceKind kind = InvoiceKind.Invoice) => new()
        {
            InvoiceId = Id(9000 + lineLegacyId),
            InvoiceLegacyId = 300_000 + lineLegacyId,
            Status = status,
            Kind = (int)kind,
            IsSeries = isSeries,
            InvoiceDate = new DateOnly(2025, 1, 15),
            LineId = Id(lineLegacyId),
            LineLegacyId = lineLegacyId,
            LineQuantity = quantity,
            LineFactor = factor,
            UnitPrice = unitPrice,
            TotalAmount = quantity * factor * unitPrice,
            LinePeriodCount = linePeriodCount,
        };

    public static RentCheckedPeriod Period(int legacyId, string from, string to, decimal quantity, decimal period) =>
        new(legacyId, Date(from), Date(to), quantity, period);

    /// <summary>Vergleicht wie der Prüflauf (bisheriger Vergleich) und misst die Periode.</summary>
    public static RentPeriodCheckEntry Add(
        RentPeriodCheckEvaluation evaluation,
        RentAccountLine position,
        RentCheckedPeriod period,
        RentPeriodCheckInvoice invoice,
        decimal minQuantity = 0m,
        bool isFinalInvoice = false)
    {
        var raw = RentPeriodComparer.Compare(period, position.Item.Grid, RentalValues.SwissDate(position.EnteredAt), RentPeriodComparer.Movements(position));
        return evaluation.Add(period, isFinalInvoice, invoice, position, raw, minQuantity);
    }

    public static DateOnly Date(string value) => DateOnly.Parse(value, CultureInfo.InvariantCulture);

    public static Guid Id(int value) => new(string.Create(CultureInfo.InvariantCulture, $"00000000-0000-7000-8000-{value:D12}"));

    private static RentJournalEntryLegacyData Entry(int legacyId, RentMoveType moveType, RentEntryKind kind, decimal quantity, DateOnly valueDate) => new()
    {
        LegacyId = legacyId,
        MoveType = moveType,
        Kind = kind,
        Quantity = quantity,
        ValueDate = valueDate,
        MovedAt = new DateTimeOffset(valueDate.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero),
        IsRecordedInHistory = false,
    };
}
#endif
