using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Integration;

// Angebote des Auftrags an die Rechnung (Entwurf Rechnung 6.4, Paket R7). Ohne Route, nur über
// ISender (Adapter der Rechnung); sie verlangen deshalb nur eine Anmeldung (Vertrag M-9) und sind
// wiederholbar (Vertrag S-3). Listen mit Ids umfassen höchstens 200 Einträge (Vertrag K-6). Die
// Abfragen sind auf ein Dossier oder auf Ids begrenzt (IOrderInvoicingStore).

/// <summary>
/// Untergrenzen des Status, ab dem eine Position fakturierbar ist (R-11): Verkauf und Miete ohne
/// Lagermiete; alle übrigen Arten ab 15. Die Rechnung übergibt ihre Einstellungen
/// (<c>SalesBillableFromStatus</c>, <c>RentBillableFromStatus</c>).
/// </summary>
/// <param name="SalesFrom">Untergrenze für Verkauf; Original 21.</param>
/// <param name="RentFrom">Untergrenze für Miete ohne Lagermiete; Original 21.</param>
public sealed record BillingThresholds(int SalesFrom, int RentFrom)
{
    /// <summary>Die Grenzen des Originals (21 «Lagerausgang gebucht»).</summary>
    public static BillingThresholds Original { get; } = new(OrderStatusRules.WarehouseIssued, OrderStatusRules.WarehouseIssued);
}

/// <summary>
/// Regeln zwischen Auftrag und Rechnung (Entwurf Rechnung 4.3 R-11, R-16; 4.12 R-73), rein und
/// getestet. Der Datenzugriff wendet R-11 mit denselben Grenzen in der Datenbank an.
/// </summary>
public static class InvoicingRules
{
    /// <summary>Regelname: Die Position ist bereits verrechnet oder hängt an einer anderen Rechnung.</summary>
    public const string PositionTakenRule = "order.invoicing.position_taken";

    /// <summary>Höchster Status einer fakturierbaren Position; ein Rechnungsbezug zählt erst darüber (R-11).</summary>
    public const int LastBillableStatus = 34;

    /// <summary>Untergrenze aller Arten ausser Verkauf und Miete ohne Lagermiete (R-11).</summary>
    public const int DefaultBillableFrom = OrderStatusRules.Captured;

    /// <summary>Art der Artikelgruppe «Verkauf».</summary>
    public const int SalesGroupTypeNumber = 1;

    /// <summary>Art der Artikelgruppe «Miete».</summary>
    public const int RentGroupTypeNumber = 3;

    /// <summary>Kleinster zulässiger Wert einer Untergrenze.</summary>
    public const int MinThreshold = 0;

    public const string ThresholdMessage = "Die Untergrenzen der Fakturierbarkeit liegen zwischen 0 und 34.";

    /// <summary>Beide Untergrenzen liegen zwischen 0 und 34.</summary>
    public static bool AreValid(BillingThresholds? thresholds) =>
        thresholds is { SalesFrom: >= MinThreshold and <= LastBillableStatus, RentFrom: >= MinThreshold and <= LastBillableStatus };

    /// <summary>R-11: die Untergrenze für diese Art der Position.</summary>
    public static int BillableFrom(int groupTypeNumber, bool isWarehouseRent, BillingThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        return groupTypeNumber switch
        {
            SalesGroupTypeNumber => thresholds.SalesFrom,
            RentGroupTypeNumber when !isWarehouseRent => thresholds.RentFrom,
            _ => DefaultBillableFrom,
        };
    }

    /// <summary>
    /// R-11, R-16: fakturierbar ist ein Status von der Untergrenze der Art bis 34. Positionen ab 35
    /// (Rechnung erfasst bis «als fakturiert markiert») sind es nicht.
    /// </summary>
    public static bool IsBillable(int groupTypeNumber, bool isWarehouseRent, int status, BillingThresholds thresholds) =>
        status <= LastBillableStatus && status >= BillableFrom(groupTypeNumber, isWarehouseRent, thresholds);

    /// <summary>R-11 für eine Position; eine gelöschte ist nie fakturierbar.</summary>
    public static bool IsBillable(OrderPosition position, BillingThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(position);
        return !position.IsDeleted && IsBillable(position.GroupTypeNumber, position.IsWarehouseRent, position.Status, thresholds);
    }

    /// <summary>Die Position steht auf dieser Rechnung: Bezug zu ihr und Status 35 bis 45.</summary>
    public static bool IsOnInvoice(OrderPosition position, Guid? invoiceId)
    {
        ArgumentNullException.ThrowIfNull(position);
        return invoiceId is { } id
            && id != Guid.Empty
            && position.InvoiceId == id
            && OrderStatusRules.CanResetToReported(position.Status);
    }

    /// <summary>
    /// Eine Rechnung darf die Position aufnehmen, wenn sie noch offen ist (Status bis 34) oder schon
    /// auf dieser Rechnung steht. Alles andere gehört einer anderen Rechnung oder ist geschlossen
    /// (R-73, R-16; berichtigt F-11 und F-25: ein fremder Rechnungsbezug wird nie überschrieben).
    /// </summary>
    public static bool CanReserve(OrderPosition position, Guid invoiceId)
    {
        ArgumentNullException.ThrowIfNull(position);
        return position.Status <= LastBillableStatus || IsOnInvoice(position, invoiceId);
    }

    /// <summary>Fehler <see cref="PositionTakenRule"/> für die abgelehnten Positionen.</summary>
    public static BusinessRuleError PositionTaken(int count) =>
        OrderSupport.Rule(
            PositionTakenRule,
            count == 1
                ? "Eine Position ist bereits verrechnet oder gehört zu einer anderen Rechnung. Bitte die Rechnung neu laden."
                : $"{count} Positionen sind bereits verrechnet oder gehören zu einer anderen Rechnung. Bitte die Rechnung neu laden.");

    /// <summary>
    /// R-73: der Status des Kopfs nach einer Änderung an seinen Positionen. Trägt eine Position einen
    /// Status 35 bis 45, steigt der Kopf mindestens auf den höchsten davon; sonst fällt er auf 30,
    /// wenn er zwischen 35 und 45 stand. In allen anderen Fällen bleibt er.
    /// </summary>
    /// <param name="current">Bisheriger Status des Kopfs.</param>
    /// <param name="highestInvoiceStatus">Höchster Status 35 bis 45 der nicht gelöschten Positionen; leer ohne solche Position.</param>
    public static int HeadStatus(int current, int? highestInvoiceStatus)
    {
        if (highestInvoiceStatus is { } highest)
        {
            return Math.Max(current, highest);
        }

        return OrderStatusRules.CanResetToReported(current) ? OrderStatusRules.Reported : current;
    }

    /// <summary>
    /// Die Position darf diese Rechnung verlassen: Sie hängt an ihr und steht auf 35 (Entwurf). Positionen
    /// einer abgeschlossenen Rechnung (40, 45) nur mit <paramref name="releaseInvoiced"/> (Storno-Gutschrift,
    /// Reg. C-065); geschlossene (99) nie.
    /// </summary>
    public static bool CanRelease(OrderPosition position, Guid invoiceId, bool releaseInvoiced)
    {
        ArgumentNullException.ThrowIfNull(position);
        return position.InvoiceId == invoiceId
            && (position.Status == OrderStatusRules.InvoiceCaptured || (releaseInvoiced && OrderStatusRules.CanResetToReported(position.Status)));
    }

    /// <summary>R-73: aus den Stufen der Rechnung (35 bis 45) zurück auf 30; jeder andere Status bleibt.</summary>
    public static int ReleasedStatus(int status) =>
        OrderStatusRules.CanResetToReported(status) ? OrderStatusRules.Reported : status;

    /// <summary>Setzt den Kopf nach <see cref="HeadStatus"/>.</summary>
    internal static void ApplyHead(OrderEntry order, int? highestInvoiceStatus)
    {
        var target = HeadStatus(order.Status, highestInvoiceStatus);
        if (target > order.Status)
        {
            order.RaiseStatus(target);
        }
        else if (target < order.Status)
        {
            order.ResetStatus(target);
        }
    }

    /// <summary>Der höchste Status 35 bis 45 unter diesen Positionen; leer ohne solche.</summary>
    internal static int? HighestInvoiceStatus(IEnumerable<OrderPosition> positions)
    {
        int? highest = null;
        foreach (var position in positions)
        {
            if (!position.IsDeleted && OrderStatusRules.CanResetToReported(position.Status) && (highest is null || position.Status > highest))
            {
                highest = position.Status;
            }
        }

        return highest;
    }

    /// <summary>
    /// Setzt die Köpfe der Aufträge nach R-73: Stand der geladenen Positionen aus dem Arbeitsspeicher,
    /// Stand aller übrigen aus der Datenbank.
    /// </summary>
    internal static async Task ApplyHeadsAsync(
        IOrderInvoicingStore store,
        IReadOnlyCollection<OrderPosition> loaded,
        IReadOnlyCollection<OrderEntryId> orderIds,
        Guid? exceptInvoiceId,
        CancellationToken cancellationToken)
    {
        if (orderIds.Count == 0)
        {
            return;
        }

        var loadedIds = loaded.Select(position => position.Id).ToList();
        var others = await store.MaxInvoiceStatusByOrderAsync(orderIds, exceptInvoiceId, loadedIds, cancellationToken).ConfigureAwait(false);
        var inMemory = loaded.ToLookup(position => position.OrderId);
        foreach (var order in await store.LoadOrdersAsync(orderIds, cancellationToken).ConfigureAwait(false))
        {
            var highest = HighestInvoiceStatus(inMemory[order.Id]);
            if (others.TryGetValue(order.Id, out var stored) && (highest is null || stored > highest))
            {
                highest = stored;
            }

            ApplyHead(order, highest);
        }
    }
}

// ---------------------------------------------------------------------------
// Vorschlag: fakturierbare Etappen und Positionen, Kopfangaben
// ---------------------------------------------------------------------------

/// <summary>Etappe der Liste «Auftrag» einer Rechnung (R-10, R-13).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="TaskNumber">Nummer der Etappe im Auftrag.</param>
/// <param name="DateFrom">«Datum von» der Etappe.</param>
/// <param name="Kinds">Arten ihrer fakturierbaren und der bereits aufgenommenen Positionen, in der Reihenfolge der Anzeige.</param>
/// <param name="IsOnThisInvoice">Mindestens eine Position der Etappe steht auf der Rechnung der Abfrage.</param>
public sealed record BillableTaskDto(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    DateOnly DateFrom,
    IReadOnlyList<PriceLineKind> Kinds,
    bool IsOnThisInvoice);

/// <summary>
/// Etappen mit mindestens einer fakturierbaren Position (R-11) oder einer Position auf
/// <paramref name="ForInvoiceId"/> (R-10), aus den nicht gelöschten Aufträgen des Dossiers; mit
/// <paramref name="OrderId"/> nur dieser Auftrag und seine direkten Unteraufträge (W-1). Nach
/// Auftragsnummer und Etappennummer. Eine Rückmeldung ist keine Voraussetzung (R-12).
/// </summary>
public sealed record ListBillableTasks(Guid DossierId, Guid? OrderId, Guid? ForInvoiceId, BillingThresholds Thresholds)
    : IQuery<IReadOnlyList<BillableTaskDto>>;

public sealed class ListBillableTasksValidator : AbstractValidator<ListBillableTasks>
{
    public ListBillableTasksValidator()
    {
        RuleFor(query => query.DossierId).NotEmpty();
        RuleFor(query => query.Thresholds).Must(InvoicingRules.AreValid).WithMessage(InvoicingRules.ThresholdMessage);
    }
}

public sealed class ListBillableTasksHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : IQueryHandler<ListBillableTasks, IReadOnlyList<BillableTaskDto>>
{
    public async Task<Result<IReadOnlyList<BillableTaskDto>>> Handle(ListBillableTasks query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var rows = await store.ListBillableTaskRowsAsync(
            query.DossierId,
            OrderSupport.NonEmpty(query.OrderId),
            OrderSupport.NonEmpty(query.ForInvoiceId),
            query.Thresholds,
            cancellationToken);

        IReadOnlyList<BillableTaskDto> result = rows
            .GroupBy(row => row.TaskId)
            .Select(group =>
            {
                var first = group.First();
                var kinds = group
                    .Select(row => PriceLineKinds.FromItemGroup(row.GroupTypeNumber, row.IsWarehouseRent))
                    .Distinct()
                    .OrderBy(DisplayRank)
                    .ToList();
                return new BillableTaskDto(
                    first.TaskId,
                    first.OrderId,
                    first.OrderNumber,
                    first.TaskNumber,
                    first.DateFrom,
                    kinds,
                    group.Any(row => row.IsOnThisInvoice));
            })
            .OrderBy(task => task.OrderNumber)
            .ThenBy(task => task.TaskNumber)
            .ThenBy(task => task.TaskId)
            .ToList();
        return Result.Ok(result);
    }

    private static int DisplayRank(PriceLineKind kind)
    {
        for (var index = 0; index < PriceLineKinds.DisplayOrder.Count; index++)
        {
            if (PriceLineKinds.DisplayOrder[index] == kind)
            {
                return index;
            }
        }

        return int.MaxValue;
    }
}

/// <summary>
/// Position für den Vorschlag einer Rechnung (Entwurf Rechnung 4.4): Momentaufnahme des Artikels,
/// Mengen, Preise und Stand der Verrechnung. Bezeichnungen fremder Module trägt sie nicht.
/// </summary>
public sealed record BillablePositionDto
{
    public required Guid PositionId { get; init; }
    public required Guid OrderId { get; init; }
    public required int OrderNumber { get; init; }
    public required Guid TaskId { get; init; }
    public required int TaskNumber { get; init; }
    public required DateOnly TaskDateFrom { get; init; }

    /// <summary>Reihenfolge der Erfassung in der Etappe.</summary>
    public required int Sequence { get; init; }

    public required Guid ItemId { get; init; }
    public required string ItemNumber { get; init; }

    /// <summary>Bezeichnung des Artikels, wie sie am Auftrag steht (bei überschreibbaren Artikeln der Text des Benutzers).</summary>
    public required string ItemName { get; init; }

    public required int UnitNumber { get; init; }
    public required PriceLineKind Kind { get; init; }
    public required int GroupTypeNumber { get; init; }
    public required bool IsWarehouseRent { get; init; }
    public required bool IsDiscountAllowed { get; init; }
    public required bool IsFlatPrice { get; init; }

    /// <summary>Inland-MwSt.-Code des Artikels zum Zeitpunkt der Erfassung.</summary>
    public Guid? VatCodeId { get; init; }

    public required decimal Quantity { get; init; }
    public required decimal DeliveredQuantity { get; init; }

    /// <summary>Stunden bzw. Periode.</summary>
    public required decimal Factor { get; init; }

    public required decimal UnitPrice { get; init; }
    public required decimal UnitPriceForeign { get; init; }
    public required decimal DiscountPercent { get; init; }
    public required int Status { get; init; }

    /// <summary>Rechnungsbezug; er zählt nur bei Status über 34 (R-11).</summary>
    public Guid? InvoiceId { get; init; }
}

/// <summary>
/// Die fakturierbaren Positionen dieser Etappen (R-11) und die bereits an
/// <paramref name="ForInvoiceId"/> hängenden; nach Auftragsnummer, Etappennummer und Reihenfolge der
/// Erfassung. Höchstens 200 Etappen je Aufruf.
/// </summary>
public sealed record ListBillablePositions(IReadOnlyList<Guid> TaskIds, Guid? ForInvoiceId, BillingThresholds Thresholds)
    : IQuery<IReadOnlyList<BillablePositionDto>>;

public sealed class ListBillablePositionsValidator : AbstractValidator<ListBillablePositions>
{
    public ListBillablePositionsValidator()
    {
        RuleFor(query => query.TaskIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
        RuleFor(query => query.Thresholds).Must(InvoicingRules.AreValid).WithMessage(InvoicingRules.ThresholdMessage);
    }
}

public sealed class ListBillablePositionsHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : IQueryHandler<ListBillablePositions, IReadOnlyList<BillablePositionDto>>
{
    public async Task<Result<IReadOnlyList<BillablePositionDto>>> Handle(ListBillablePositions query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var rows = await store.ListBillablePositionsAsync(
            query.TaskIds.Distinct().ToList(),
            OrderSupport.NonEmpty(query.ForInvoiceId),
            query.Thresholds,
            cancellationToken);

        IReadOnlyList<BillablePositionDto> result = rows
            .OrderBy(row => row.OrderNumber)
            .ThenBy(row => row.TaskNumber)
            .ThenBy(row => row.Position.TaskId.Value)
            .ThenBy(row => row.Position.Sequence)
            .Select(row => new BillablePositionDto
            {
                PositionId = row.Position.Id.Value,
                OrderId = row.Position.OrderId.Value,
                OrderNumber = row.OrderNumber,
                TaskId = row.Position.TaskId.Value,
                TaskNumber = row.TaskNumber,
                TaskDateFrom = row.TaskDateFrom,
                Sequence = row.Position.Sequence,
                ItemId = row.Position.ItemId,
                ItemNumber = row.Position.ItemNumber,
                ItemName = row.Position.ItemName,
                UnitNumber = row.Position.UnitNumber,
                Kind = row.Position.Kind,
                GroupTypeNumber = row.Position.GroupTypeNumber,
                IsWarehouseRent = row.Position.IsWarehouseRent,
                IsDiscountAllowed = row.Position.IsDiscountAllowed,
                IsFlatPrice = row.Position.IsFlatPrice,
                VatCodeId = row.Position.VatCodeId,
                Quantity = row.Position.Quantity,
                DeliveredQuantity = row.Position.DeliveredQuantity,
                Factor = row.Position.Factor,
                UnitPrice = row.Position.UnitPrice,
                UnitPriceForeign = row.Position.UnitPriceForeign,
                DiscountPercent = row.Position.DiscountPercent,
                Status = row.Position.Status,
                InvoiceId = row.Position.InvoiceId,
            })
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>
/// Kopfangaben eines Auftrags für den Vorschlag einer Rechnung (R-04, R-05, R-07, R-23, F-24):
/// Zahlungskondition, Währung, Kurs, Preisliste, Rabattstufen und Pauschale. Namen fremder Module
/// trägt er nicht.
/// </summary>
public sealed record OrderInvoicingHeaderDto
{
    public required Guid OrderId { get; init; }
    public required int Number { get; init; }
    public Guid? DossierId { get; init; }
    public Guid? ParentOrderId { get; init; }
    public Guid? SourceOrderId { get; init; }
    public required Guid DepartmentId { get; init; }
    public Guid? BranchId { get; init; }
    public Guid? CustomerId { get; init; }
    public required string Title { get; init; }
    public required string CustomerReference { get; init; }
    public required int Status { get; init; }
    public required int PaymentTermNumber { get; init; }
    public required int DeliveryTypeNumber { get; init; }
    public Guid? PriceListId { get; init; }
    public Guid? CurrencyId { get; init; }
    public required decimal ExchangeRate { get; init; }
    public required decimal DiscountPercent { get; init; }
    public required decimal Discount2Percent { get; init; }
    public required decimal Discount3Percent { get; init; }
    public required decimal Discount4Percent { get; init; }
    public required bool IsFlatRate { get; init; }
    public required decimal FlatTotal { get; init; }
    public required decimal FlatTotalForeign { get; init; }

    /// <summary>Gelöscht (Vertrag K-4): geliefert, nicht verschwiegen.</summary>
    public required bool IsDeleted { get; init; }
}

/// <summary>Die Kopfangaben dieser Aufträge, auch gelöschter (K-4); unbekannte fehlen. Höchstens 200 Ids; nach Auftragsnummer.</summary>
public sealed record GetOrderInvoicingHeaders(IReadOnlyList<Guid> OrderIds) : IQuery<IReadOnlyList<OrderInvoicingHeaderDto>>;

public sealed class GetOrderInvoicingHeadersValidator : AbstractValidator<GetOrderInvoicingHeaders>
{
    public GetOrderInvoicingHeadersValidator() =>
        RuleFor(query => query.OrderIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
}

public sealed class GetOrderInvoicingHeadersHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : IQueryHandler<GetOrderInvoicingHeaders, IReadOnlyList<OrderInvoicingHeaderDto>>
{
    public async Task<Result<IReadOnlyList<OrderInvoicingHeaderDto>>> Handle(GetOrderInvoicingHeaders query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var orders = await store.ListOrdersIncludingDeletedAsync(query.OrderIds.Distinct().ToList(), cancellationToken);
        IReadOnlyList<OrderInvoicingHeaderDto> result = orders
            .OrderBy(order => order.Number)
            .ThenBy(order => order.Id.Value)
            .Select(order => new OrderInvoicingHeaderDto
            {
                OrderId = order.Id.Value,
                Number = order.Number,
                DossierId = order.DossierId,
                ParentOrderId = order.ParentOrderId?.Value,
                SourceOrderId = order.SourceOrderId?.Value,
                DepartmentId = order.DepartmentId,
                BranchId = order.BranchId,
                CustomerId = order.CustomerId,
                Title = order.Title,
                CustomerReference = order.CustomerReference,
                Status = order.Status,
                PaymentTermNumber = order.PaymentTermNumber,
                DeliveryTypeNumber = order.DeliveryTypeNumber,
                PriceListId = order.PriceListId,
                CurrencyId = order.CurrencyId,
                ExchangeRate = order.ExchangeRate,
                DiscountPercent = order.DiscountPercent,
                Discount2Percent = order.Discount2Percent,
                Discount3Percent = order.Discount3Percent,
                Discount4Percent = order.Discount4Percent,
                IsFlatRate = order.IsFlatRate,
                FlatTotal = order.FlatTotal,
                FlatTotalForeign = order.FlatTotalForeign,
                IsDeleted = order.IsDeleted,
            })
            .ToList();
        return Result.Ok(result);
    }
}

// ---------------------------------------------------------------------------
// Rückwirkung der Rechnung auf Positionen und Kopf (R-73, R-78, W-9)
// ---------------------------------------------------------------------------

/// <summary>
/// Speichern eines Rechnungsentwurfs in einem Befehl (R-73): <paramref name="ReservePositionIds"/>
/// erhalten den Rechnungsbezug und den Status; <paramref name="ReleasePositionIds"/> verlieren ihn und
/// fallen auf 30, sofern sie an dieser Rechnung hängen. Hängt eine aufzunehmende Position an einer
/// anderen Rechnung oder ist sie geschlossen, wird der ganze Befehl abgelehnt
/// (<see cref="InvoicingRules.PositionTakenRule"/>) und nichts ändert sich. Der Kopf der betroffenen
/// Aufträge folgt R-73. Eine bereits aufgenommene Position behält einen höheren Status.
/// </summary>
/// <remarks>
/// Freigegeben wird nur, was ein Entwurf besetzt hält: Status 35. Eine Position, die inzwischen
/// abgeschlossen (40, 45) oder geschlossen (99) ist, bleibt, wie sie ist; ein veralteter Speicherbefehl
/// kann so eine definitive Rechnung nicht mehr aushöhlen. Nur die Freigabe durch eine Storno-Gutschrift
/// (Reg. C-065) nennt <see cref="ReleaseInvoiced"/> und gibt auch 40 und 45 frei.
/// </remarks>
public sealed record SyncInvoicePositions(
    Guid InvoiceId,
    IReadOnlyList<Guid> ReservePositionIds,
    IReadOnlyList<Guid> ReleasePositionIds,
    int Status) : ICommand
{
    /// <summary>Storno-Gutschrift (Reg. C-065): auch Positionen im Status 40 und 45 dieser Rechnung freigeben.</summary>
    public bool ReleaseInvoiced { get; init; }
}

public sealed class SyncInvoicePositionsValidator : AbstractValidator<SyncInvoicePositions>
{
    public const string ListMessage = "Es sind höchstens 200 Ids je Liste zulässig, keine davon leer, und keine Position steht in beiden Listen.";

    public SyncInvoicePositionsValidator()
    {
        RuleFor(command => command.InvoiceId).NotEmpty();
        RuleFor(command => command.ReservePositionIds).Must(IsOptionalIdList).WithMessage(ListMessage);
        RuleFor(command => command.ReleasePositionIds).Must(IsOptionalIdList).WithMessage(ListMessage);
        RuleFor(command => command)
            .Must(command => command.ReservePositionIds is null
                || command.ReleasePositionIds is null
                || !command.ReservePositionIds.Intersect(command.ReleasePositionIds).Any())
            .WithMessage(ListMessage);
        RuleFor(command => command.Status)
            .Must(status => status is OrderStatusRules.InvoiceCaptured or OrderStatusRules.InvoiceClosed or OrderStatusRules.InvoiceTransferred)
            .WithMessage("Der Status einer Rechnung ist 35, 40 oder 45.");
    }

    /// <summary>0 bis 200 Ids, keine leer.</summary>
    internal static bool IsOptionalIdList(IReadOnlyList<Guid>? ids) =>
        ids is { Count: <= OrderFollowUpSupport.MaxIds } && ids.All(id => id != Guid.Empty);
}

public sealed class SyncInvoicePositionsHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : ICommandHandler<SyncInvoicePositions>
{
    public async Task<Result> Handle(SyncInvoicePositions command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var reserveIds = command.ReservePositionIds.Distinct().ToList();
        var releaseIds = command.ReleasePositionIds.Distinct().ToList();
        if (reserveIds.Count == 0 && releaseIds.Count == 0)
        {
            return Result.Ok();
        }

        var loaded = await store.LoadPositionsAsync([.. reserveIds, .. releaseIds], cancellationToken);
        var byId = loaded.ToDictionary(position => position.Id.Value);

        // Zuerst alles prüfen, dann ändern: Ein abgelehnter Befehl lässt jede Position unberührt.
        var taken = 0;
        foreach (var id in reserveIds)
        {
            if (!byId.TryGetValue(id, out var position))
            {
                return Result.Fail(OrderFollowUpSupport.PositionNotFound(id));
            }

            if (!InvoicingRules.CanReserve(position, command.InvoiceId))
            {
                taken++;
            }
        }

        if (taken > 0)
        {
            return Result.Fail(InvoicingRules.PositionTaken(taken));
        }

        var changed = new List<OrderPosition>();
        foreach (var id in reserveIds)
        {
            var position = byId[id];
            var target = InvoicingRules.IsOnInvoice(position, command.InvoiceId)
                ? Math.Max(position.Status, command.Status)
                : command.Status;
            if (position.InvoiceId != command.InvoiceId || position.Status != target)
            {
                position.SetInvoice(command.InvoiceId, target);
                changed.Add(position);
            }
        }

        // Eine inzwischen gelöschte oder nicht (mehr) an dieser Rechnung hängende Position ist schon frei;
        // eine abgeschlossene oder geschlossene bleibt (ausser bei der Storno-Freigabe).
        foreach (var id in releaseIds)
        {
            if (byId.TryGetValue(id, out var position) && InvoicingRules.CanRelease(position, command.InvoiceId, command.ReleaseInvoiced))
            {
                position.SetInvoice(null, InvoicingRules.ReleasedStatus(position.Status));
                changed.Add(position);
            }
        }

        var orderIds = changed.Select(position => position.OrderId).Distinct().ToList();
        await InvoicingRules.ApplyHeadsAsync(store, loaded, orderIds, exceptInvoiceId: null, cancellationToken);
        return Result.Ok();
    }
}

/// <summary>
/// Ein Rechnungsentwurf wurde gelöscht (R-78): genau seine Positionen verlieren den Bezug und fallen
/// aus den Stufen der Rechnung auf 30; der Kopf ihrer Aufträge folgt R-73 (höchster Status 35 bis 45
/// der übrigen Positionen, sonst 30). Ohne Positionen dieser Rechnung geschieht nichts.
/// </summary>
/// <remarks>
/// Berichtigt F-11: Das Original setzt nach Auftrag und Artikel zurück und den Kopf pauschal auf 30.
/// Das ältere <see cref="ResetInvoiced"/> bleibt unverändert bestehen (Kopf pauschal 30).
/// Nur Positionen im Status 35 fallen zurück: Läuft gleichzeitig das Abschliessen derselben Rechnung,
/// bleiben ihre Positionen auf 40 bzw. 45. «Aufträge schliessen» (99) verliert nur den Bezug.
/// </remarks>
public sealed record ReleaseInvoicePositions(Guid InvoiceId) : ICommand;

public sealed class ReleaseInvoicePositionsValidator : AbstractValidator<ReleaseInvoicePositions>
{
    public ReleaseInvoicePositionsValidator() => RuleFor(command => command.InvoiceId).NotEmpty();
}

public sealed class ReleaseInvoicePositionsHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : ICommandHandler<ReleaseInvoicePositions>
{
    public async Task<Result> Handle(ReleaseInvoicePositions command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var all = await store.LoadPositionsByInvoiceAsync(command.InvoiceId, cancellationToken);
        var invoiced = all
            .Where(position => InvoicingRules.CanRelease(position, command.InvoiceId, releaseInvoiced: false) || position.Status == OrderStatusRules.MarkedInvoiced)
            .ToList();
        if (invoiced.Count == 0)
        {
            return Result.Ok();
        }

        foreach (var position in invoiced)
        {
            position.SetInvoice(null, InvoicingRules.ReleasedStatus(position.Status));
        }

        // Alle Positionen dieser Rechnung sind geladen: die freigegebenen mit ihrem neuen Stand, die
        // abgeschlossenen (40, 45) zählen weiter für den Kopf; die Datenbank liefert den Stand der übrigen.
        var orderIds = invoiced.Select(position => position.OrderId).Distinct().ToList();
        await InvoicingRules.ApplyHeadsAsync(store, all, orderIds, exceptInvoiceId: null, cancellationToken);
        return Result.Ok();
    }
}

/// <summary>
/// «Aufträge schliessen» (W-9): Die Positionen dieser Etappen ohne zählenden Rechnungsbezug (Status
/// bis 34) erhalten Status 99 und den Bezug zur gewählten Rechnung
/// (<c>usp_INVOv2_MarkeOrderAsInvoiced.sql:56-75</c>). Bereits verrechnete Positionen und der Kopf des
/// Auftrags bleiben unverändert. Höchstens 200 Etappen je Aufruf.
/// </summary>
public sealed record MarkTasksAsInvoiced(IReadOnlyList<Guid> TaskIds, Guid InvoiceId) : ICommand;

public sealed class MarkTasksAsInvoicedValidator : AbstractValidator<MarkTasksAsInvoiced>
{
    public MarkTasksAsInvoicedValidator()
    {
        RuleFor(command => command.TaskIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
        RuleFor(command => command.InvoiceId).NotEmpty();
    }
}

public sealed class MarkTasksAsInvoicedHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : ICommandHandler<MarkTasksAsInvoiced>
{
    public async Task<Result> Handle(MarkTasksAsInvoiced command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var open = await store.LoadOpenPositionsByTasksAsync(command.TaskIds.Distinct().ToList(), cancellationToken);
        foreach (var position in open.Where(entry => !entry.IsDeleted && entry.Status <= InvoicingRules.LastBillableStatus))
        {
            position.SetInvoice(command.InvoiceId, OrderStatusRules.MarkedInvoiced);
        }

        return Result.Ok();
    }
}

/// <summary>
/// Die verschiedenen Rechnungen, an denen Positionen im Status 35 hängen: Grundlage des Abgleichs der
/// Rechnung (Entwurf Rechnung 5.10), der Bezüge auf nicht mehr vorhandene Entwürfe löst.
/// </summary>
/// <remarks>
/// Mit <see cref="ModifiedBefore"/> zählen nur Positionen, die vorher zuletzt geändert wurden: Ein
/// Entwurf, der gerade gespeichert wird, hat seine Positionen schon besetzt, ist selbst aber noch nicht
/// gespeichert; der Abgleich darf ihn nicht für verwaist halten.
/// </remarks>
public sealed record ListDraftInvoiceReferences : IQuery<IReadOnlyList<Guid>>
{
    /// <summary>Schonfrist: nur Bezüge, deren Position seit diesem Zeitpunkt nicht geändert wurde.</summary>
    public DateTimeOffset? ModifiedBefore { get; init; }
}

public sealed class ListDraftInvoiceReferencesHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : IQueryHandler<ListDraftInvoiceReferences, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(ListDraftInvoiceReferences query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        return Result.Ok(await store.ListDraftInvoiceIdsAsync(query.ModifiedBefore, cancellationToken));
    }
}

/// <summary>Eine Position mit Bezug zu einer Rechnung und ihr Status (35, 40, 45 oder 99).</summary>
/// <param name="PositionId">Die Position.</param>
/// <param name="TaskId">Ihre Etappe.</param>
/// <param name="Status">Status der Position.</param>
/// <param name="ModifiedAt">
/// Letzte Änderung der Position; leer, wenn sie nie geändert wurde. Damit gibt der Abgleich der Rechnung
/// eine eben besetzte Position nicht frei, solange das Speichern des Entwurfs noch laufen kann.
/// </param>
public sealed record InvoicePositionLinkDto(Guid PositionId, Guid TaskId, int Status, DateTimeOffset? ModifiedAt = null);

/// <summary>
/// Die nicht gelöschten Positionen mit Bezug zu dieser Rechnung, gleich welcher Status. Damit gibt die
/// Rechnung beim Speichern und im Abgleich nach dem Bestand des Auftrags frei, was sie nicht mehr
/// enthält (<c>usp_INVO_SaveInvoice.sql:430-439</c>), und prüft vor dem Abschliessen, ob ihre
/// Positionen noch bestehen und zu ihr gehören. Liest nur, begrenzt auf die Rechnung.
/// </summary>
public sealed record ListInvoicePositions(Guid InvoiceId) : IQuery<IReadOnlyList<InvoicePositionLinkDto>>;

public sealed class ListInvoicePositionsValidator : AbstractValidator<ListInvoicePositions>
{
    public ListInvoicePositionsValidator() => RuleFor(query => query.InvoiceId).NotEmpty();
}

public sealed class ListInvoicePositionsHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : IQueryHandler<ListInvoicePositions, IReadOnlyList<InvoicePositionLinkDto>>
{
    public async Task<Result<IReadOnlyList<InvoicePositionLinkDto>>> Handle(ListInvoicePositions query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var positions = await store.ListPositionLinksByInvoiceAsync(query.InvoiceId, cancellationToken);
        IReadOnlyList<InvoicePositionLinkDto> result = positions
            .OrderBy(link => link.TaskId)
            .ThenBy(link => link.PositionId)
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>Etappen und Positionen, die nicht zum Dossier gehören (unbekannt, gelöscht oder in einem anderen Dossier).</summary>
public sealed record InvoicingScopeDto(IReadOnlyList<Guid> ForeignTaskIds, IReadOnlyList<Guid> ForeignPositionIds);

/// <summary>
/// Gehören diese Etappen und Positionen zu nicht gelöschten Aufträgen des Dossiers? Die Rechnung prüft
/// damit beim Speichern, dass sie nur Positionen und Ist-Zeilen ihres Gutschrifts-Dossiers besetzt.
/// Höchstens 200 Ids je Liste; liest nur über die Schlüssel.
/// </summary>
public sealed record CheckInvoicingScope(Guid DossierId, IReadOnlyList<Guid> TaskIds, IReadOnlyList<Guid> PositionIds) : IQuery<InvoicingScopeDto>;

public sealed class CheckInvoicingScopeValidator : AbstractValidator<CheckInvoicingScope>
{
    public CheckInvoicingScopeValidator()
    {
        RuleFor(query => query.DossierId).NotEmpty();
        RuleFor(query => query.TaskIds).Must(SyncInvoicePositionsValidator.IsOptionalIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
        RuleFor(query => query.PositionIds).Must(SyncInvoicePositionsValidator.IsOptionalIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
    }
}

public sealed class CheckInvoicingScopeHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : IQueryHandler<CheckInvoicingScope, InvoicingScopeDto>
{
    public async Task<Result<InvoicingScopeDto>> Handle(CheckInvoicingScope query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var taskIds = query.TaskIds.Distinct().ToList();
        var positionIds = query.PositionIds.Distinct().ToList();
        var tasks = await store.ListTaskDossiersAsync(taskIds, cancellationToken);
        var positions = await store.ListPositionDossiersAsync(positionIds, cancellationToken);
        return Result.Ok(new InvoicingScopeDto(
            [.. taskIds.Where(id => !tasks.TryGetValue(id, out var dossier) || dossier != query.DossierId)],
            [.. positionIds.Where(id => !positions.TryGetValue(id, out var dossier) || dossier != query.DossierId)]));
    }
}
