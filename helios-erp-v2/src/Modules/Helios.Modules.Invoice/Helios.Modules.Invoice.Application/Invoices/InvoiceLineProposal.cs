using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>Was der Vorschlag der Positionen neben den Quellen braucht.</summary>
/// <param name="TaskDates">«Datum (Von)» je angekreuzte Etappe, wie in der Liste geändert (R-14); ohne Eintrag gilt das Datum der Etappe.</param>
/// <param name="Orders">Kopfangaben der Aufträge.</param>
/// <param name="InvoiceCurrencyId">Währung der Rechnung (R-46).</param>
/// <param name="VatCodeId">MwSt.-Code des Kopfs: Vorgabe jeder Position (R-40).</param>
/// <param name="Options">Untergrenzen und Mengenregel (R-11, R-21).</param>
/// <param name="ForInvoiceId">Die Rechnung, für die geladen wird; ihre eigenen Positionen gelten als fakturierbar.</param>
/// <param name="Items">
/// Artikel der Rückmeldezeilen: «Rabattberechtigt» und «Pauschalpreis» einer Zeile ohne passende
/// Auftragsposition (Original: aus dem Artikel, <c>usp_INVOv2_InitNewInvoiceDetail.sql:415-416</c>).
/// Artikel der Mietperioden: Mindestmenge der Mietposition (R-82, <c>:587</c>); fehlt der Artikel, gilt
/// keine Mindestmenge.
/// </param>
public sealed record InvoiceLineProposalContext(
    IReadOnlyDictionary<Guid, DateOnly?> TaskDates,
    IReadOnlyDictionary<Guid, InvoicingOrderHeader> Orders,
    Guid? InvoiceCurrencyId,
    Guid? VatCodeId,
    InvoiceBillingOptions Options,
    Guid? ForInvoiceId,
    IReadOnlyDictionary<Guid, InvoiceItem>? Items = null);

/// <summary>
/// Vorschlag der Positionen der angekreuzten Etappen (Entwurf 4.4, R-20 bis R-26). Reine Funktion:
/// Sie liest nichts und schreibt nichts (F-08: das Original legte beim Vorschlagen Rückmeldungen an).
/// </summary>
internal static class InvoiceLineProposal
{
    /// <summary>
    /// Quellen in der Reihenfolge von R-20: (1), (2) Zeilen der Rückmeldung, (3) Mietperioden aus dem
    /// Mietkonto, (4) Auftragspositionen aller Arten ausser Dienstleistung, Miete und Hilfsmaterial,
    /// (5) Auftragspositionen dieser drei Arten, soweit (1) und (3) für dieselbe Etappe und denselben
    /// Artikel nichts geliefert haben. Verglichen wird je Etappe (F-28: das Original verglich den
    /// Artikel über den ganzen Vorschlag).
    /// </summary>
    public static IReadOnlyList<InvoiceLineInput> Build(
        IReadOnlyList<BillablePosition> positions,
        IReadOnlyList<FeedbackLine> feedback,
        IReadOnlyList<RentPeriodLine> rent,
        InvoiceLineProposalContext context)
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(feedback);
        ArgumentNullException.ThrowIfNull(rent);
        ArgumentNullException.ThrowIfNull(context);

        // Eine Regel für «fakturierbar» in Liste und Vorschlag (R-11; F-15).
        var billable = positions
            .Where(position => IsBillable(position, context))
            .OrderBy(position => position.OrderNumber)
            .ThenBy(position => position.TaskNumber)
            .ToList();

        var result = new List<InvoiceLineInput>();
        foreach (var task in billable.GroupBy(position => position.TaskId))
        {
            var taskPositions = task.ToList();
            var meta = taskPositions[0];
            var serviceDate = context.TaskDates.GetValueOrDefault(task.Key) ?? meta.TaskDateFrom;
            var taskFeedback = feedback.Where(line => line.TaskId == task.Key).ToList();
            var taskRent = rent.Where(line => line.TaskId == task.Key).ToList();
            var covered = new HashSet<Guid>();

            // (1), (2): Dienstleistungen aus den rückgemeldeten Stunden je Funktion, Zuschläge nach Lohnart.
            foreach (var line in taskFeedback.OrderBy(line => line.Kind))
            {
                var match = taskPositions.FirstOrDefault(position =>
                    position.ItemId == line.ItemId && !covered.Contains(position.PositionId) && IsReplaceable(position.Kind));
                if (match is not null)
                {
                    covered.Add(match.PositionId);
                }

                // Preis, Fremdwährungspreis, Rabatt und Art kommen für jede Zeile aus der Auftragsposition
                // derselben Etappe und desselben Artikels, auch wenn eine frühere Zeile (andere Art der
                // Ressource) sie schon besetzt; besetzt wird sie nur einmal (Original:
                // usp_INVOv2_InitNewInvoiceDetail.sql:330, :364, :368 je Zeile TOP 1).
                var priced = match ?? taskPositions.FirstOrDefault(position => position.ItemId == line.ItemId && IsReplaceable(position.Kind));

                // «Rabattberechtigt» und «Pauschalpreis» gehören zum Preis: aus derselben Auftragsposition,
                // ohne sie aus dem Artikel. Die Zeile behält sie beim Speichern und Abschliessen
                // (InvoiceComposer), damit Zeilen desselben Artikels gleich rechnen (Nachprüfung B-rechnen).
                var catalogItem = priced is null ? context.Items?.GetValueOrDefault(line.ItemId) : null;
                result.Add(FromSource(meta, priced, context, serviceDate) with
                {
                    Origin = InvoiceLineOrigin.Feedback,
                    OrderPositionId = match?.PositionId,
                    ItemId = line.ItemId,
                    Kind = line.Kind == FeedbackLineKind.Service ? PriceLineKind.Service : priced?.Kind,
                    IsDiscountAllowed = priced?.IsDiscountAllowed ?? catalogItem?.IsDiscountAllowed ?? true,
                    IsFlatPrice = priced?.IsFlatPrice ?? catalogItem?.IsFlatPrice ?? false,
                    Quantity = line.Quantity,
                    Factor = line.Hours,
                });
            }

            // (3): Mietpositionen mit Perioden aus dem Mietkonto. Perioden ohne Festpreis je Etappe und Artikel
            // in einer Zeile wie bisher; eine Position mit «Festpreis je Periode» (Reg. C-091) in einer eigenen
            // Zeile, weil ihr Betrag nicht von der Menge abhängt (RentFixedPrice).
            foreach (var item in taskRent.GroupBy(line => line.ItemId))
            {
                var periods = item.Where(period => period.FixedPricePerPeriod is null).OrderBy(period => period.DateFrom).ToList();
                if (periods.Count > 0)
                {
                    var match = TakeRentPosition(taskPositions, covered, item.Key);
                    var rented = periods.Max(period => period.Quantity);
                    var factor = rented == 0m ? 0m : MoneyRounding.Round2(periods.Sum(period => period.Quantity * period.Period) / rented);

                    // R-82: mindestens die Mindestmenge des Artikels, wie die Serie (Original
                    // usp_INVOv2_InitNewInvoiceDetail.sql:587, Befund serie/B4). Stunden/Periode und die Perioden
                    // für das Mietkonto behalten die tatsächliche Menge.
                    var quantity = SeriesRules.RentQuantity(rented, context.Items?.GetValueOrDefault(item.Key)?.MinQuantity ?? 0m);
                    result.Add(FromRent(meta, match, context, item.Key, periods) with
                    {
                        Quantity = quantity,
                        Factor = factor,
                    });
                }

                foreach (var fixedLine in item.Where(period => period.FixedPricePerPeriod is not null).GroupBy(period => period.RentAccountLineId))
                {
                    var fixedPeriods = fixedLine.OrderBy(period => period.DateFrom).ToList();
                    var match = TakeRentPosition(taskPositions, covered, item.Key);

                    // Art und Rabatt wie bei den Zeilen der Rückmeldung (1), (2): aus der Mietposition des Auftrags derselben
                    // Etappe und desselben Artikels, auch wenn eine andere Zeile sie schon besetzt (etwa eine zweite
                    // Mietkonto-Position dieses Artikels); besetzt wird sie nur einmal. Ohne eine solche gilt die Art des
                    // Artikels, damit Lagermiete auch dann Lagermiete bleibt (R-25, Reihenfolge R-90).
                    var priced = match ?? taskPositions.FirstOrDefault(position => position.ItemId == item.Key && IsRent(position.Kind));
                    var catalogItem = context.Items?.GetValueOrDefault(item.Key);

                    // Menge 1, Stunden/Periode = Perioden, Preis = Festpreis (RentFixedPrice); ohne Mindestmenge (R-82)
                    // und ohne Preisliste (R-23). «Rabattberechtigt» und «Pauschalpreis» wie beim Zusammenstellen
                    // (InvoiceComposer): mit besetzter Auftragsposition aus ihr, ohne aus dem Artikel. Die Perioden behalten
                    // die tatsächliche Menge.
                    var kind = priced?.Kind ?? catalogItem?.Kind ?? PriceLineKind.Rent;
                    var isFlatPrice = match?.IsFlatPrice ?? catalogItem?.IsFlatPrice ?? priced?.IsFlatPrice ?? false;
                    var periodCount = fixedPeriods.Sum(period => period.Period);
                    result.Add(FromRent(meta, priced, context, item.Key, fixedPeriods) with
                    {
                        OrderPositionId = match?.PositionId,
                        Kind = kind,
                        IsDiscountAllowed = match?.IsDiscountAllowed ?? catalogItem?.IsDiscountAllowed ?? priced?.IsDiscountAllowed ?? true,
                        IsFlatPrice = isFlatPrice,
                        Quantity = RentFixedPrice.Quantity,
                        Factor = periodCount,
                        UnitPrice = RentFixedPrice.UnitPrice(
                            fixedPeriods[0].FixedPricePerPeriod!.Value,
                            periodCount,
                            RentFixedPrice.FactorCounts(kind, isFlatPrice)),
                        // Der Festpreis ist in CHF: Den Fremdwährungspreis rechnet das Zusammenstellen zum Kurs der Rechnung (R-46).
                        UnitPriceForeign = 0m,
                    });
                }
            }

            // (4), (5): Auftragspositionen.
            foreach (var position in taskPositions.Where(position => !covered.Contains(position.PositionId)))
            {
                var delivered = IsReplaceable(position.Kind)
                    && (taskFeedback.Exists(line => line.ItemId == position.ItemId) || taskRent.Exists(line => line.ItemId == position.ItemId));
                if (delivered)
                {
                    continue;
                }

                result.Add(FromSource(meta, position, context, serviceDate) with
                {
                    Origin = InvoiceLineOrigin.OrderPosition,
                    // R-21, R-22: Menge und Stunden/Periode der Auftragsposition.
                    Quantity = InvoiceBillingRules.Quantity(position.Kind, position.Quantity, position.DeliveredQuantity, context.Options),
                    Factor = position.Factor,
                });
            }
        }

        return ApplyWarehouseRentInsurance(result);
    }

    /// <summary>R-11: Status zwischen Untergrenze und 34, oder bereits auf dieser Rechnung; Status 99 nie (R-16).</summary>
    internal static bool IsBillable(BillablePosition position, InvoiceLineProposalContext context) =>
        InvoiceBillingRules.IsBillable(position.Kind, position.Status, context.Options)
        || (context.ForInvoiceId is { } invoiceId
            && position.InvoiceId == invoiceId
            && position.Status is > InvoiceBillingRules.BillableToStatus and < InvoiceBillingRules.ClosedWithoutInvoiceStatus);

    /// <summary>Arten, die Rückmeldung oder Mietkonto ersetzen: Dienstleistung, Miete, Lagermiete, Hilfsmaterial (R-20, Stufe 5).</summary>
    internal static bool IsReplaceable(PriceLineKind kind) =>
        kind is PriceLineKind.Service or PriceLineKind.Rent or PriceLineKind.WarehouseRent or PriceLineKind.Other;

    private static bool IsRent(PriceLineKind kind) => kind is PriceLineKind.Rent or PriceLineKind.WarehouseRent;

    /// <summary>Die erste noch freie Auftragsposition der Art Miete oder Lagermiete mit diesem Artikel; sie wird besetzt.</summary>
    private static BillablePosition? TakeRentPosition(List<BillablePosition> taskPositions, HashSet<Guid> covered, Guid itemId)
    {
        var match = taskPositions.FirstOrDefault(position =>
            position.ItemId == itemId && !covered.Contains(position.PositionId) && IsRent(position.Kind));
        if (match is not null)
        {
            covered.Add(match.PositionId);
        }

        return match;
    }

    /// <summary>
    /// Gemeinsame Angaben einer Mietzeile aus dem Mietkonto (R-20 Stufe 3): Zeitraum und Stichtag ab der ersten
    /// Periode, Abschluss und Rücklieferung, die Perioden mit der tatsächlichen Menge. Menge und Stunden/Periode
    /// setzt der Aufrufer; eine Zeile mit Festpreis auch Auftragsposition und Art.
    /// </summary>
    private static InvoiceLineInput FromRent(
        BillablePosition meta,
        BillablePosition? match,
        InvoiceLineProposalContext context,
        Guid itemId,
        List<RentPeriodLine> periods)
    {
        var dateFrom = periods[0].DateFrom;
        return FromSource(meta, match, context, dateFrom) with
        {
            Origin = InvoiceLineOrigin.RentAccount,
            ItemId = itemId,
            Kind = match?.Kind ?? PriceLineKind.Rent,
            DateFrom = dateFrom,
            DateTo = periods.Max(period => period.DateTo),
            IsFinalInvoice = periods.Exists(period => period.IsFinalInvoice),
            HasReturns = periods.Exists(period => period.HasReturns),
            Periods =
            [
                .. periods.Select(period => new InvoiceLinePeriodInput(
                    null,
                    period.OrderId,
                    period.ItemId,
                    period.RentAccountLineId,
                    period.Period,
                    period.Quantity,
                    period.DateFrom,
                    period.DateTo,
                    period.IsFinalInvoice)),
            ],
        };
    }

    /// <summary>
    /// Gemeinsame Angaben einer vorgeschlagenen Position: Auftrag, Etappe, Preis (R-23, R-46), Rabatt
    /// (R-24), MwSt.-Code des Kopfs (R-40), Stichtag (R-41). Die Auftragsposition wird besetzt, wenn
    /// eine passt (R-73).
    /// </summary>
    private static InvoiceLineInput FromSource(
        BillablePosition meta,
        BillablePosition? position,
        InvoiceLineProposalContext context,
        DateOnly serviceDate)
    {
        var order = context.Orders.GetValueOrDefault(meta.OrderId);
        var sameCurrency = order is not null && order.CurrencyId is not null && order.CurrencyId == context.InvoiceCurrencyId;
        return new InvoiceLineInput
        {
            OrderId = meta.OrderId,
            OrderNumber = meta.OrderNumber,
            OrderReference = order?.CustomerReference ?? string.Empty,
            OrderTaskId = meta.TaskId,
            DocumentNumber = meta.TaskNumber,
            OrderPositionId = position?.PositionId,
            ItemId = position?.ItemId ?? Guid.Empty,
            ItemNumber = position?.ItemNumber,
            UnitNumber = position?.UnitNumber ?? 0,
            Kind = position?.Kind,
            IsDiscountAllowed = position?.IsDiscountAllowed ?? true,
            IsFlatPrice = position?.IsFlatPrice ?? false,
            UnitPrice = position?.UnitPrice ?? 0m,
            // R-46: Der Fremdwährungspreis des Auftrags gilt nur, wenn die Rechnung seine Währung trägt.
            UnitPriceForeign = position is not null && sameCurrency ? position.UnitPriceForeign : 0m,
            // R-24: Gesamtrabatt des Auftrags, wenn > 0, sonst Rabatt der Auftragsposition.
            DiscountPercent = order is { DiscountPercent: > 0m } ? order.DiscountPercent : position?.DiscountPercent ?? 0m,
            VatCodeId = context.VatCodeId,
            ServiceDate = serviceDate,
        };
    }

    /// <summary>
    /// R-25: Enthält der Vorschlag eine Lagermiete-Position, erhalten die Gebühren desselben Auftrags
    /// die Art «Dienstleistung» sowie Stunden/Periode, MwSt.-Code und Stichtag der (ersten)
    /// Lagermiete-Position; der Preis der Gebühr wird so mit der Mietperiode multipliziert.
    /// </summary>
    private static List<InvoiceLineInput> ApplyWarehouseRentInsurance(List<InvoiceLineInput> lines)
    {
        var rentByOrder = lines
            .Where(line => line.Kind == PriceLineKind.WarehouseRent && line.OrderId is not null)
            .GroupBy(line => line.OrderId!.Value)
            .ToDictionary(group => group.Key, group => group.First());
        if (rentByOrder.Count == 0)
        {
            return lines;
        }

        return
        [
            .. lines.Select(line =>
                line.Kind == PriceLineKind.Fee && line.OrderId is { } orderId && rentByOrder.TryGetValue(orderId, out var rent)
                    ? line with { Kind = PriceLineKind.Service, Factor = rent.Factor, VatCodeId = rent.VatCodeId, ServiceDate = rent.ServiceDate }
                    : line),
        ];
    }
}
