using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Tasks;

/// <summary>
/// Eine Etappe (Maske: «Bestellung»; Entwurf Auftrag 2.2, 3.3) mit Zustand der Disposition und den
/// Zählern ihrer Unterlisten. Die Liste der Maske zeigt Nr., Dispo, Datum (Von) und Bezeichnung.
/// </summary>
public sealed record OrderTaskDto
{
    public required Guid Id { get; init; }
    public required Guid OrderId { get; init; }
    public required int Number { get; init; }

    /// <summary>Status (Liste 1092): 15 erfasst, 20 bereitgestellt, 25 disponiert, 26 Auftragsschein gedruckt, 30 rückgemeldet.</summary>
    public required int Status { get; init; }

    /// <summary>Bearbeitbar bei 15 ≤ Status ≤ 24 (R-36); gilt auch für Positionen, Adressen und Bedarf.</summary>
    public required bool IsEditable { get; init; }

    /// <summary>Löschbar unter Status 25 (R-37).</summary>
    public required bool IsDeletable { get; init; }

    /// <summary>Die Angaben der Etappe, wie sie <c>UpdateOrderTask</c> annimmt.</summary>
    public required OrderTaskData Data { get; init; }

    public required bool IsLocked { get; init; }
    public required bool IsTemporarilyScheduled { get; init; }
    public required int TransferStatus { get; init; }
    public required bool IsOpportunitySlip { get; init; }
    public Guid? SourceTaskId { get; init; }

    /// <summary>Anzahl Positionen aller Arten.</summary>
    public required int PositionCount { get; init; }

    /// <summary>Anzahl Bedarfe (R-35 verlangt mit «In Disposition anzeigen» mindestens einen).</summary>
    public required int RequirementCount { get; init; }

    /// <summary>Versionsmarke für <c>UpdateOrderTask</c> und <c>DeleteOrderTask</c>.</summary>
    public required uint Version { get; init; }
}

/// <summary>
/// Vorgaben für eine neue Etappe (R-32) und den Schalter «Depot» (R-31) dieses Auftrags.
/// </summary>
/// <param name="NextNumber">Nummer der nächsten Etappe (höchste + 1).</param>
/// <param name="DateFrom">«Datum von» einer neuen Etappe: heute.</param>
/// <param name="ShowInScheduling">«In Disposition anzeigen» einer neuen Etappe: ja.</param>
/// <param name="DepotSwitchStart">Vorgabe «von» beim Einschalten von «Depot» (einstellbar, sonst 06:30).</param>
/// <param name="DepotSwitchStop">Vorgabe «bis» beim Einschalten von «Depot» (einstellbar, sonst 18:00).</param>
/// <param name="DossierClosingDate">Abschlussdatum des Dossiers; spätere Etappendaten lehnt der Server ab (Vertrag 2.9).</param>
public sealed record OrderTaskDefaultsDto(
    int NextNumber,
    DateOnly DateFrom,
    bool ShowInScheduling,
    TimeOnly DepotSwitchStart,
    TimeOnly DepotSwitchStop,
    DateOnly? DossierClosingDate);

/// <summary>
/// Eine Position (Entwurf Auftrag 3.4). Die sechs Listen der Maske sind Arten derselben Tabelle:
/// <see cref="GroupTypeNumber"/> 1 Verkauf, 2 Dienstleistung, 3 Miete (mit Lagermiete), 4 Gebühren,
/// 6 Pauschal National, 7 Pauschal International (Liste 1078).
/// </summary>
public sealed record OrderPositionDto
{
    public required Guid Id { get; init; }
    public required Guid OrderId { get; init; }
    public required Guid TaskId { get; init; }
    public required int Sequence { get; init; }
    public required Guid ItemId { get; init; }
    public required string ItemNumber { get; init; }
    public required string ItemName { get; init; }
    public required int UnitNumber { get; init; }
    public required int GroupTypeNumber { get; init; }
    public required bool IsWarehouseRent { get; init; }

    /// <summary>Art für den Rechenkern (31 = Lagermiete).</summary>
    public required PriceLineKind Kind { get; init; }

    public required bool IsDiscountAllowed { get; init; }
    public required bool IsFlatPrice { get; init; }
    public Guid? VatCodeId { get; init; }
    public required decimal Quantity { get; init; }

    /// <summary>Stunden (Dienstleistung) bzw. Periode (Miete).</summary>
    public required decimal Factor { get; init; }

    public required decimal GrossFactor { get; init; }
    public required decimal DeliveredQuantity { get; init; }
    public required decimal UnitPrice { get; init; }
    public required decimal UnitPriceForeign { get; init; }

    /// <summary>Wirksamer Rabatt der Zeile (RK-4).</summary>
    public required decimal DiscountPercent { get; init; }

    public required decimal NetAmount { get; init; }
    public required decimal Discount1Amount { get; init; }
    public required decimal Discount2Amount { get; init; }
    public required decimal Discount3Amount { get; init; }
    public required decimal Discount4Amount { get; init; }
    public required decimal TotalAmount { get; init; }
    public required decimal NetAmountForeign { get; init; }
    public required decimal Discount1AmountForeign { get; init; }
    public required decimal Discount2AmountForeign { get; init; }
    public required decimal Discount3AmountForeign { get; init; }
    public required decimal Discount4AmountForeign { get; init; }
    public required decimal TotalAmountForeign { get; init; }
    public required int Status { get; init; }
    public Guid? InvoiceId { get; init; }
    public required int OrderTypeNumber { get; init; }
    public required string Room { get; init; }
    public Guid? SourcePositionId { get; init; }

    /// <summary>Versionsmarke für <c>UpdateOrderPosition</c> und <c>DeleteOrderPosition</c>.</summary>
    public required uint Version { get; init; }
}

/// <summary>Eine Lade- oder Abladeadresse einer Etappe (Entwurf Auftrag 3.5).</summary>
/// <param name="Id">Id der Adresse.</param>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="SortOrder">Reihenfolge (Spalte «Nr.»).</param>
/// <param name="Data">Die Angaben, wie sie <c>UpdateOrderTaskAddress</c> annimmt.</param>
/// <param name="SourceAddressId">Adresse des Referenzauftrags.</param>
/// <param name="Version">Versionsmarke.</param>
public sealed record OrderTaskAddressDto(
    Guid Id,
    Guid TaskId,
    int SortOrder,
    OrderTaskAddressData Data,
    Guid? SourceAddressId,
    uint Version);

/// <summary>Ein Bedarf einer Etappe an einer Fähigkeit oder Bewilligung (Entwurf Auftrag 3.5).</summary>
/// <param name="Id">Id des Bedarfs.</param>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="FunctionId">Fähigkeit (Funktion) → Modul Mitarbeiter.</param>
/// <param name="LicenseTypeNumber">Bewilligung (Liste 1047); 0 = keine.</param>
/// <param name="Quantity">Anzahl.</param>
/// <param name="Version">Versionsmarke.</param>
public sealed record OrderTaskRequirementDto(
    Guid Id,
    Guid TaskId,
    Guid? FunctionId,
    int LicenseTypeNumber,
    decimal Quantity,
    uint Version);

/// <summary>Ergebnis von <c>AddOrderPositions</c>.</summary>
/// <param name="PositionIds">Die neuen Positionen in der Reihenfolge der Anfrage.</param>
/// <param name="SkippedItemIds">Artikel, die in der Etappe schon standen (wie die Offerte: die Auswahl zeigt sie als gewählt).</param>
/// <param name="ItemIdsWithoutPrice">Artikel, für die die Preisfindung keinen Preis kennt und die Anfrage keinen nennt (Preis 0).</param>
public sealed record OrderPositionsAdded(
    IReadOnlyList<Guid> PositionIds,
    IReadOnlyList<Guid> SkippedItemIds,
    IReadOnlyList<Guid> ItemIdsWithoutPrice);

/// <summary>Eine MwSt.-Zeile der Summen (Vertrag RK-12), zur Laufzeit gebildet, nicht gespeichert (Entwurf 4.6).</summary>
/// <param name="VatCodeId">Der MwSt.-Code.</param>
/// <param name="RatePercent">Satz am Auftragsdatum.</param>
/// <param name="BaseAmount">Basis.</param>
/// <param name="VatAmount">MwSt.-Betrag.</param>
public sealed record OrderVatLineDto(Guid VatCodeId, decimal RatePercent, decimal BaseAmount, decimal VatAmount);

/// <summary>
/// Kasten «Währung und Beträge» (Entwurf Auftrag 2.2, 4.2 bis 4.4, 8.3): gespeicherte Summen, Kurs,
/// Kennzeichen «Kurs fehlt», wirksamer Gesamtbetrag und die MwSt. am Auftragsdatum.
/// </summary>
/// <remarks>
/// Die Summen sind die gespeicherten des Auftrags (<c>orders.order_totals</c>), ohne MwSt. (R-10 bis
/// R-14). MwSt. und Optionen bildet die Abfrage aus den gespeicherten Zeilenbeträgen mit dem
/// Rechenkern (<c>PriceCalculator.Summarize</c>, <c>VatCalculator</c>); gespeichert werden sie nicht.
/// </remarks>
public sealed record OrderTotalsDto
{
    public required Guid OrderId { get; init; }

    /// <summary>Versionsmarke des Kopfs (für «Kurs aktualisieren» und das Speichern des Kopfs).</summary>
    public required uint OrderVersion { get; init; }

    public required DateOnly OrderDate { get; init; }
    public Guid? CurrencyId { get; init; }

    /// <summary>Gespeicherter Kurs; ohne Fremdwährung 1 (R-15).</summary>
    public required decimal ExchangeRate { get; init; }

    /// <summary>Am Auftragsdatum gilt für die Währung keine Kursperiode; gerechnet wird mit 1 (Reg. A-047).</summary>
    public required bool IsExchangeRateMissing { get; init; }

    public required bool IsFlatRate { get; init; }
    public required decimal FlatTotal { get; init; }
    public required decimal FlatTotalForeign { get; init; }
    public required decimal DiscountPercent { get; init; }

    public required decimal NetAmount { get; init; }
    public required decimal Discount1Amount { get; init; }
    public required decimal Discount2Amount { get; init; }
    public required decimal Discount3Amount { get; init; }
    public required decimal Discount4Amount { get; init; }

    /// <summary>Summe der vier Rabattstufen (R-13).</summary>
    public required decimal DiscountAmount { get; init; }

    /// <summary>Gesamtbetrag der Zeilen; bei Hauswährung CHF auf 5 Rappen (R-11).</summary>
    public required decimal TotalAmount { get; init; }

    public required decimal NetAmountForeign { get; init; }
    public required decimal DiscountAmountForeign { get; init; }
    public required decimal TotalAmountForeign { get; init; }

    /// <summary>Was für Abnehmer gilt: im Pauschal-Modus der Pauschalbetrag, sonst <see cref="TotalAmount"/> (R-21).</summary>
    public required decimal EffectiveTotalAmount { get; init; }

    /// <summary>Wie <see cref="EffectiveTotalAmount"/> in Fremdwährung.</summary>
    public required decimal EffectiveTotalAmountForeign { get; init; }

    /// <summary>Summe der Zeilen von Etappen mit «Optionen», immer getrennt ausgewiesen (F-13).</summary>
    public required decimal OptionTotalAmount { get; init; }

    public required decimal VatAmount { get; init; }

    /// <summary>Gesamtbetrag mit MwSt. (bei CHF auf 5 Rappen); leer nur im Pauschal-Modus ohne Positionen.</summary>
    public decimal? TotalInclVat { get; init; }

    public required IReadOnlyList<OrderVatLineDto> VatLines { get; init; }

    /// <summary>MwSt.-Codes ohne Satz am Auftragsdatum (Reg. A-022); ihre Positionen tragen keine MwSt.</summary>
    public required IReadOnlyList<Guid> VatCodesWithoutRate { get; init; }

    /// <summary>Positionen ohne MwSt.-Code.</summary>
    public required int LinesWithoutVatCode { get; init; }

    public required int PositionCount { get; init; }
    public DateTimeOffset? CalculatedAt { get; init; }

    /// <summary>Artikel und Preisfindung sind angeschlossen (sonst nimmt das Hinzufügen Angaben und Preis aus der Anfrage).</summary>
    public required bool IsItemCatalogAvailable { get; init; }

    /// <summary>Kurse sind angeschlossen (sonst gilt Kurs 1, «Kurs aktualisieren» bleibt ohne Wirkung).</summary>
    public required bool IsCurrencyRatesAvailable { get; init; }

    /// <summary>MwSt.-Sätze sind angeschlossen (sonst ist die MwSt. 0 und alle Codes gelten als «ohne Satz»).</summary>
    public required bool IsVatRatesAvailable { get; init; }

    /// <summary>Meldungen in Worten (Kurs fehlt, Codes ohne Satz, Positionen ohne Code, Pauschal ohne Positionen).</summary>
    public required IReadOnlyList<string> Warnings { get; init; }
}

internal static class OrderTaskMapping
{
    public static OrderTaskDto ToDto(this OrderTask task, int positionCount, int requirementCount) => new()
    {
        Id = task.Id.Value,
        OrderId = task.OrderId.Value,
        Number = task.Number,
        Status = task.Status,
        IsEditable = task.IsEditable,
        IsDeletable = task.IsDeletable,
        Data = task.ToData(),
        IsLocked = task.IsLocked,
        IsTemporarilyScheduled = task.IsTemporarilyScheduled,
        TransferStatus = task.TransferStatus,
        IsOpportunitySlip = task.IsOpportunitySlip,
        SourceTaskId = task.SourceTaskId?.Value,
        PositionCount = positionCount,
        RequirementCount = requirementCount,
        Version = task.Version,
    };

    public static OrderPositionDto ToDto(this OrderPosition position) => new()
    {
        Id = position.Id.Value,
        OrderId = position.OrderId.Value,
        TaskId = position.TaskId.Value,
        Sequence = position.Sequence,
        ItemId = position.ItemId,
        ItemNumber = position.ItemNumber,
        ItemName = position.ItemName,
        UnitNumber = position.UnitNumber,
        GroupTypeNumber = position.GroupTypeNumber,
        IsWarehouseRent = position.IsWarehouseRent,
        Kind = position.Kind,
        IsDiscountAllowed = position.IsDiscountAllowed,
        IsFlatPrice = position.IsFlatPrice,
        VatCodeId = position.VatCodeId,
        Quantity = position.Quantity,
        Factor = position.Factor,
        GrossFactor = position.GrossFactor,
        DeliveredQuantity = position.DeliveredQuantity,
        UnitPrice = position.UnitPrice,
        UnitPriceForeign = position.UnitPriceForeign,
        DiscountPercent = position.DiscountPercent,
        NetAmount = position.NetAmount,
        Discount1Amount = position.Discount1Amount,
        Discount2Amount = position.Discount2Amount,
        Discount3Amount = position.Discount3Amount,
        Discount4Amount = position.Discount4Amount,
        TotalAmount = position.TotalAmount,
        NetAmountForeign = position.NetAmountForeign,
        Discount1AmountForeign = position.Discount1AmountForeign,
        Discount2AmountForeign = position.Discount2AmountForeign,
        Discount3AmountForeign = position.Discount3AmountForeign,
        Discount4AmountForeign = position.Discount4AmountForeign,
        TotalAmountForeign = position.TotalAmountForeign,
        Status = position.Status,
        InvoiceId = position.InvoiceId,
        OrderTypeNumber = position.OrderTypeNumber,
        Room = position.Room,
        SourcePositionId = position.SourcePositionId?.Value,
        Version = position.Version,
    };

    public static OrderTaskAddressDto ToDto(this OrderTaskAddress address) =>
        new(address.Id.Value, address.TaskId.Value, address.SortOrder, address.ToData(), address.SourceAddressId?.Value, address.Version);

    public static OrderTaskRequirementDto ToDto(this OrderTaskRequirement requirement) =>
        new(requirement.Id.Value, requirement.TaskId.Value, requirement.FunctionId, requirement.LicenseTypeNumber, requirement.Quantity, requirement.Version);
}
