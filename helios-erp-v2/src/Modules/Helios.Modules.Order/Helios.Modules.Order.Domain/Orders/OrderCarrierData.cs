namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Die änderbaren Angaben eines Verkehrsträgers (Reiter «International»; Entwurf Auftrag 3.6;
/// Altsystem <c>tblOrderCarrier</c>). Volumen und Gewichte rechnet die Oberfläche in die anderen
/// Einheiten um (<c>web/src/lib/freightUnits.ts</c>, Vertrag V-07); der Server rechnet nicht nach.
/// </summary>
public sealed record OrderCarrierData
{
    /// <summary>Reihenfolge (<c>intSort</c>).</summary>
    public int SortOrder { get; init; }

    /// <summary>Verkehrsträger, Typgruppe <see cref="OrderTypeGroups.CarrierType"/>.</summary>
    public int CarrierTypeNumber { get; init; }

    /// <summary>Reederei (<c>intShippingAddrID</c>): Adresse mit Kennzeichen Reederei (<c>X:1283</c>).</summary>
    public Guid? ShippingAddressId { get; init; }

    /// <summary>Kontaktperson der Reederei (<c>intShippingAddrDID</c>).</summary>
    public Guid? ShippingContactId { get; init; }

    /// <summary>Dauer (<c>strDuration</c>).</summary>
    public string? Duration { get; init; }

    public decimal VolumeM3 { get; init; }
    public decimal VolumeCuft { get; init; }
    public decimal WeightKg { get; init; }
    public decimal WeightLbs { get; init; }
    public decimal WeightCuft { get; init; }

    /// <summary>Anzahl Colli (<c>intNoOfCollis</c>; in der Offerte <c>CollisCount</c>).</summary>
    public int PieceCount { get; init; }

    public DateOnly? PickupDate { get; init; }
    public DateOnly? DeliveryDate { get; init; }
    public DateOnly? PackingDate { get; init; }
    public string? Airline { get; init; }
    public string? ShipName { get; init; }
    public string? Awb { get; init; }
    public string? BillOfLadingNo { get; init; }
    public string? SealNo { get; init; }
    public string? ContainerNo { get; init; }
    public DateOnly? EtsDate { get; init; }
    public string? EtsCity { get; init; }
    public DateOnly? EtaDate { get; init; }
    public string? EtaCity { get; init; }

    /// <summary>«Chargeable weight(lbs)» (alt <c>strPortOfDeparture</c>; Vertrag 2.9).</summary>
    public string? ChargeableWeightText { get; init; }

    /// <summary>«Motor-Fahrzeug» (alt <c>strPortOfArrival</c>; Vertrag 2.9).</summary>
    public string? MotorVehicleText { get; init; }

    public int LiftvanCount { get; init; }
    public int SkyboxCount { get; init; }
}

/// <summary>
/// Die aus der Offerte mitgenommenen, in der Maske gesperrten Werte eines Verkehrsträgers
/// (<c>X:2795-2812</c>; Vertrag 2.7). Sie entstehen bei der Umwandlung oder der Datenübernahme und
/// werden danach nicht mehr geändert.
/// </summary>
public sealed record OrderCarrierQuotationValues
{
    /// <summary>Beschreibung (<c>strDescription</c>).</summary>
    public string? Description { get; init; }

    /// <summary>Währung (<c>intCurrencyID</c>) → Modul Finanzen.</summary>
    public Guid? CurrencyId { get; init; }

    public decimal AmountForeign { get; init; }

    /// <summary>Kosten (Offerte <c>CostAmount</c>).</summary>
    public decimal Amount { get; init; }

    /// <summary>Marge in Prozent (Offerte <c>MarginPercent</c>).</summary>
    public decimal ProfitPercent { get; init; }

    /// <summary>Marge (Offerte <c>MarginAmount</c>).</summary>
    public decimal ProfitAmount { get; init; }

    public decimal SellPrice { get; init; }

    /// <summary>Verkauf (Offerte <c>SalesAmount</c>).</summary>
    public decimal SellAmount { get; init; }

    /// <summary>MwSt.-Code (<c>intVATID</c>) → Modul Finanzen.</summary>
    public Guid? VatCodeId { get; init; }

    public decimal ActualQuantity { get; init; }
    public decimal ActualAmount { get; init; }
    public bool IsPrint { get; init; }
    public bool IsActive { get; init; }
    public bool IsApproved { get; init; }
}

/// <summary>
/// Eine Kalkulationszeile eines Verkehrsträgers als nur lesbare Abschrift (Altsystem
/// <c>tblOrderCalculation</c>; Feldnamen wie <c>OfferCalculationLine</c> im Entwurf der Offerte 3.5,
/// Vertrag 2.7). Im Auftrag wird sie nie bearbeitet (W-07).
/// </summary>
public sealed record OrderCarrierCalculationLineData
{
    /// <summary>Art: 0 Kosten, 1 Profit, 2 Total (alt <c>intProfitOrTotal</c>).</summary>
    public int Kind { get; init; }

    /// <summary>Zeile des Kalkulationsschemas → Modul Offerte (alt <c>intCalculationDID</c>; Reg. A-039).</summary>
    public Guid? TemplateLineId { get; init; }

    public int SortOrder { get; init; }
    public string? Description { get; init; }

    /// <summary>Agent als Kunde (alt <c>intCustomerID</c>) → Modul Kunde.</summary>
    public Guid? AgentCustomerId { get; init; }

    public Guid? CurrencyId { get; init; }

    /// <summary>Kurs der Zeile (alt <c>decRate</c>).</summary>
    public decimal ExchangeRate { get; init; }

    /// <summary>Kennzeichen «Calc» (<c>strCalc</c>).</summary>
    public string? CalcCode { get; init; }

    public decimal Quantity { get; init; }
    public decimal PriceForeign { get; init; }
    public decimal AmountForeign { get; init; }
    public decimal Price { get; init; }
    public decimal Amount { get; init; }
    public decimal MarginPercent { get; init; }
    public decimal MarginAmount { get; init; }
    public bool IsMarginPercentManual { get; init; }
    public bool IsMarginAmountManual { get; init; }
    public decimal SalesPrice { get; init; }
    public decimal SalesAmount { get; init; }
    public Guid? VatCodeId { get; init; }

    /// <summary>MwSt.-Satz (neu in der Offerte; bei Altdaten 0).</summary>
    public decimal VatRatePercent { get; init; }

    public decimal VatAmount { get; init; }
    public decimal ActualQuantity { get; init; }
    public decimal ActualAmount { get; init; }

    /// <summary>Die Zeile zählt zum Total (alt <c>IsOption</c>).</summary>
    public bool IsIncluded { get; init; }

    /// <summary>Herkunft der Kosten: 0 von Hand, 1 Dienstleistung, 2 Verkauf (alt <c>IsServiceItem</c>, <c>IsSellItem</c>).</summary>
    public int CostSource { get; init; }
}
