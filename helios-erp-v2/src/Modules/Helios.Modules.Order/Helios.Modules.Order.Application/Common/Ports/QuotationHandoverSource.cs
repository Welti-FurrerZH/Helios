using FluentResults;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Order.Application.Common.Ports;

/// <summary>
/// Port P-1 (Vertrag 2.5): die Offerte in der Form, die ein Auftrag braucht, und die Meldungen an
/// die Offerte. Adapter: <c>Integration/Order/Orders/QuotationHandoverSourceAdapter.cs</c> (Welle 3,
/// Paket V3-A) mit <c>GetOfferSnapshot</c>, <c>MarkOfferOrdered</c>, <c>ReleaseOfferOrder</c>;
/// Zuordnung der Felder nach Vertrag 2.7.
/// </summary>
public interface IQuotationHandoverSource
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die Offerte in der Form, die ein Auftrag braucht; Fehler, wenn es sie nicht (mehr) gibt oder der
    /// Benutzer sie nicht lesen darf.
    /// </summary>
    Task<Result<QuotationHandover>> GetAsync(Guid quotationId, CancellationToken cancellationToken);

    /// <summary>Meldet der Offerte, dass aus ihr ein Auftrag wurde (Status 15). Wiederholbar; Nachmeldung nach S-2.</summary>
    Task<Result> MarkOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken);

    /// <summary>Meldet der Offerte, dass ein Auftrag aus ihr gelöscht wurde (Vertrag 2.2). Wiederholbar; Nachmeldung nach S-2.</summary>
    Task<Result> ReleaseOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken);
}

/// <summary>
/// Übergabe Offerte → Auftrag (Entwurf Auftrag 6.1 mit den Änderungen aus Vertrag 2.7). Texte kommen
/// formatiert und in der Sprache der Offerte; die Beträge der Positionen werden unverändert
/// übernommen.
/// </summary>
public sealed record QuotationHandover
{
    public required Guid QuotationId { get; init; }
    public required string QuotationNumber { get; init; }

    /// <summary>Version der Offerte (→ <c>OrderEntry.QuotationVersion</c>).</summary>
    public required int Version { get; init; }

    public required Guid DepartmentId { get; init; }
    public Guid? BranchId { get; init; }

    /// <summary>Kunde der Offerte; Debitor des Auftrags nur ohne Dossier (Vertrag 2.7).</summary>
    public Guid? CustomerId { get; init; }

    public int OrderTypeNumber { get; init; }
    public string Title { get; init; } = "";
    public Guid? CustomerAddressId { get; init; }
    public Guid? CustomerContactId { get; init; }
    public Guid? AccountAddressId { get; init; }
    public Guid? AccountContactId { get; init; }
    public Guid? BookingAgentAddressId { get; init; }
    public Guid? BookingAgentContactId { get; init; }
    public Guid? OriginAgentAddressId { get; init; }
    public Guid? OriginAgentContactId { get; init; }
    public Guid? DestinationAgentAddressId { get; init; }
    public Guid? DestinationAgentContactId { get; init; }
    public DateOnly? FirstContactDate { get; init; }
    public DateOnly? SurveyDate { get; init; }
    public bool IsVisitRequired { get; init; }
    public string CustomerReference { get; init; } = "";
    public Guid? ResponsibleUserId { get; init; }
    public Guid? ExternalUserId { get; init; }
    public Guid? AccountManagerUserId { get; init; }
    public string ResponsiblePerson { get; init; } = "";
    public string Contact1 { get; init; } = "";
    public string Contact2 { get; init; } = "";
    public string Phone1 { get; init; } = "";
    public string Phone2 { get; init; } = "";
    public string Mobile { get; init; } = "";
    public string InternalCostCenter { get; init; } = "";
    public string Email { get; init; } = "";
    public TimeOnly? ReachableFrom { get; init; }
    public TimeOnly? ReachableTo { get; init; }
    public int ContactTypeNumber { get; init; }
    public int DeliveryTypeNumber { get; init; }
    public int PaymentTermNumber { get; init; }
    public Guid? PriceListId { get; init; }
    public Guid? CurrencyId { get; init; }

    /// <summary>Kurs der Offerte; übernommen, nicht neu gelesen (Vertrag 2.7).</summary>
    public decimal ExchangeRate { get; init; } = 1m;

    public bool IsFlatRate { get; init; }
    public bool IsCashInvoice { get; init; }
    public decimal FlatTotal { get; init; }
    public decimal FlatTotalForeign { get; init; }
    public decimal DiscountPercent { get; init; }
    public decimal Discount2Percent { get; init; }
    public decimal Discount3Percent { get; init; }
    public decimal Discount4Percent { get; init; }
    public string TextIntroduction { get; init; } = "";
    public string TextOurServices { get; init; } = "";
    public string TextYourServices { get; init; } = "";
    public string TextSpecial { get; init; } = "";
    public string TextRemarks { get; init; } = "";
    public string TextClosing { get; init; } = "";
    public string TextFreight { get; init; } = "";
    public string InternalNotes { get; init; } = "";
    public string ObjectDescription { get; init; } = "";
    public string Volume { get; init; } = "";
    public Guid? CleaningCompanyAddressId { get; init; }
    public int CleaningStatusNumber { get; init; }

    /// <summary>Sprache der Texte, aus der Offerte (Vertrag 2.7).</summary>
    public string Language { get; init; } = "de";

    public IReadOnlyList<QuotationHandoverTask> Tasks { get; init; } = [];
    public IReadOnlyList<QuotationHandoverCarrier> Carriers { get; init; } = [];

    /// <summary>Die drei Zuständigen, wie sie zwischen den Modulen heissen (Vertrag 2.1, K-5).</summary>
    public BusinessResponsibles Responsibles => new(ResponsibleUserId, ExternalUserId, AccountManagerUserId);
}

/// <summary>Eine Etappe der Offerte (Vertrag 2.7: Depot-Zeiten leer, «In Disposition anzeigen» ja, Status 15).</summary>
public sealed record QuotationHandoverTask(
    int Number,
    string Name,
    string Description,
    bool IsOption,
    DateOnly? DateFrom,
    DateOnly? DateTo,
    TimeOnly? CustomerTimeFrom,
    TimeOnly? CustomerTimeTo,
    string DateTimeText,
    IReadOnlyList<QuotationHandoverAddress> Addresses,
    IReadOnlyList<QuotationHandoverPosition> Positions);

/// <summary>
/// Eine Position der Offerte mit ihren Momentaufnahmen und unveränderten Beträgen (Vertrag 2.7). Die
/// Art «Lagermiete» der Offerte (31) übersetzt der Adapter in Art 3 mit <see cref="IsWarehouseRent"/>.
/// </summary>
public sealed record QuotationHandoverPosition(
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    int UnitNumber,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    Guid? VatCodeId,
    decimal Quantity,
    decimal Factor,
    decimal UnitPrice,
    decimal UnitPriceForeign,
    decimal DiscountPercent,
    decimal NetAmount,
    decimal Discount1Amount,
    decimal Discount2Amount,
    decimal Discount3Amount,
    decimal Discount4Amount,
    decimal TotalAmount,
    decimal NetAmountForeign,
    decimal Discount1AmountForeign,
    decimal Discount2AmountForeign,
    decimal Discount3AmountForeign,
    decimal Discount4AmountForeign,
    decimal TotalAmountForeign)
{
    /// <summary>Die Momentaufnahme des Artikels für <c>OrderPosition.Create</c>.</summary>
    public OrderPositionItem ToPositionItem() =>
        new(ItemId, ItemNumber, ItemName, UnitNumber, GroupTypeNumber, IsWarehouseRent, IsDiscountAllowed, IsFlatPrice, VatCodeId);
}

/// <summary>Eine Adresse einer Etappe der Offerte (Vertrag 2.7: «Auf Materialschein drucken» = nein).</summary>
public sealed record QuotationHandoverAddress(
    int SortOrder,
    int Kind,
    string Company,
    string Name,
    string FirstName,
    string Street,
    string AddressLine2,
    string Zip,
    string City,
    Guid? CountryId,
    string Phone1,
    string Phone2,
    string Mobile,
    string Floor,
    string Distance,
    string Elevator,
    string Remarks);

/// <summary>
/// Ein Verkehrsträger der Offerte: die Felder von <c>OrderCarrier</c> (Entwurf 3.6) und seine
/// Kalkulationszeilen mit den Feldern von <c>OrderCarrierCalculationLine</c> (Vertrag 2.7). Die
/// Datensätze der Domäne tragen genau diese Felder; die Zuordnung der Namen der Offerte (z. B.
/// <c>CollisCount</c> → <c>PieceCount</c>, <c>CostAmount</c> → <c>Amount</c>) leistet der Adapter.
/// </summary>
public sealed record QuotationHandoverCarrier
{
    /// <summary>Die änderbaren Angaben des Verkehrsträgers.</summary>
    public required OrderCarrierData Carrier { get; init; }

    /// <summary>Die aus der Offerte mitgenommenen, im Auftrag gesperrten Werte.</summary>
    public OrderCarrierQuotationValues Values { get; init; } = new();

    /// <summary>Die Kalkulationszeilen als nur lesbare Abschrift; mit <c>TemplateLineId</c>.</summary>
    public IReadOnlyList<OrderCarrierCalculationLineData> CalculationLines { get; init; } = [];
}

/// <summary>
/// Ersatz-Umsetzung, solange die Offerte nicht angeschlossen ist (Vertrag 1.5, P-1): Lesen scheitert
/// mit <c>integration.quotation_handover.unavailable</c>, also lehnt <c>CreateOrder</c> eine
/// <c>QuotationId</c> ab; die beiden Meldungen gelingen ohne Wirkung.
/// </summary>
public sealed class UnavailableQuotationHandoverSource : IQuotationHandoverSource
{
    /// <summary>Kurzname des Ports im Regelnamen des Fehlers.</summary>
    public const string PortName = "quotation_handover";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<QuotationHandover>> GetAsync(Guid quotationId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<QuotationHandover>(IntegrationErrors.Unavailable(PortName)));

    /// <inheritdoc />
    public Task<Result> MarkOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());

    /// <inheritdoc />
    public Task<Result> ReleaseOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());
}
