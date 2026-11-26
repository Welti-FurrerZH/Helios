using Helios.Modules.Quotation.Domain.Offers;

namespace Helios.Modules.Quotation.Domain.OfferCalculations;

/// <summary>
/// Die Angaben eines Verkehrsträgers, wie sie die Reiter «International» und «International
/// Kalkulation» erfassen (Altsystem <c>tblQuotationCarrier</c>; Offerte-Entwurf 3.5). Die Summen
/// der Kalkulation und die Freigabe gehören nicht dazu.
/// </summary>
/// <param name="SortOrder">«Sort»: Reihenfolge in der Offerte (ab 1).</param>
/// <param name="CarrierTypeNumber">Verkehrsträger: Nummer eines Werts des Typs 1240; 0 = keiner gewählt.</param>
/// <param name="Description">«Beschreibung».</param>
/// <param name="ShippingAddressId">«Reederei»: Adresse.</param>
/// <param name="ShippingContactId">Kontaktperson der Reederei.</param>
/// <param name="Duration">«Laufzeit» (freier Text).</param>
/// <param name="VolumeM3">Volumen in m³.</param>
/// <param name="VolumeCuft">Volumen in cu.ft.</param>
/// <param name="WeightCuft">Gewicht in cu.ft.</param>
/// <param name="WeightKg">Gewicht in kg.</param>
/// <param name="WeightLbs">Gewicht in lbs.</param>
/// <param name="CollisCount">Anzahl Collis.</param>
/// <param name="PickupDate">Abholdatum.</param>
/// <param name="DeliveryDate">Lieferdatum.</param>
/// <param name="PackingDate">Packdatum.</param>
/// <param name="Airline">Fluglinie.</param>
/// <param name="ShipName">Schiff.</param>
/// <param name="Awb">AWB (Luftfrachtbrief).</param>
/// <param name="BillOfLadingNo">B/L-Nummer.</param>
/// <param name="SealNo">Plombe.</param>
/// <param name="ContainerNo">Container.</param>
/// <param name="EtsDate">ETS-Datum (Abfahrt).</param>
/// <param name="EtsCity">ETS-Ort.</param>
/// <param name="EtaDate">ETA-Datum (Ankunft).</param>
/// <param name="EtaCity">ETA-Ort.</param>
/// <param name="ChargeableWeightText">«Chargeable weight(lbs)» (Altsystem <c>strPortOfDeparture</c>).</param>
/// <param name="MotorVehicleText">«Motor-Fahrzeug» (Altsystem <c>strPortOfArrival</c>).</param>
/// <param name="LiftvanCount">Anzahl Liftvans.</param>
/// <param name="SkyboxCount">Anzahl Skyboxen.</param>
/// <param name="IsPrint">«Drucken»: Der Verkehrsträger erscheint im Druck der Offerte.</param>
/// <param name="IsActive">«Aktiv»: Nur die Kalkulation eines aktiven Verkehrsträgers lässt sich ändern.</param>
public sealed record OfferCarrierData(
    int SortOrder,
    int CarrierTypeNumber,
    string? Description,
    Guid? ShippingAddressId,
    Guid? ShippingContactId,
    string? Duration,
    decimal VolumeM3,
    decimal VolumeCuft,
    decimal WeightCuft,
    decimal WeightKg,
    decimal WeightLbs,
    int CollisCount,
    DateOnly? PickupDate,
    DateOnly? DeliveryDate,
    DateOnly? PackingDate,
    string? Airline,
    string? ShipName,
    string? Awb,
    string? BillOfLadingNo,
    string? SealNo,
    string? ContainerNo,
    DateOnly? EtsDate,
    string? EtsCity,
    DateOnly? EtaDate,
    string? EtaCity,
    string? ChargeableWeightText,
    string? MotorVehicleText,
    int LiftvanCount,
    int SkyboxCount,
    bool IsPrint,
    bool IsActive)
{
    /// <summary>Vorgaben eines neuen Verkehrsträgers (Altsystem <c>AddNewQuotationCarrier</c>, <c>CTX:84-100</c>).</summary>
    /// <param name="sortOrder">Anzahl der vorhandenen Verkehrsträger + 1.</param>
    public static OfferCarrierData New(int sortOrder) =>
        new(sortOrder, 0, null, null, null, null, 0m, 0m, 0m, 0m, 0m, 0, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, 0, 0, false, false);
}

/// <summary>
/// Die Eingaben einer Zeile der Kalkulation (Altsystem <c>tblQuotationCalculation</c>; Spalten der
/// Tabelle im Reiter «International Kalkulation», <c>CTX:2321-2343</c>). Was die Rechnung daraus
/// bildet (Beträge, Marge, MwSt.), steht nicht hier.
/// </summary>
/// <param name="Description">«Beschreibung».</param>
/// <param name="AgentCustomerId">«Agent»: Kunde mit Agent-Kennzeichen.</param>
/// <param name="CurrencyId">«Währung» der Kosten; leer = Hauswährung.</param>
/// <param name="ExchangeRate">«Kurs»: voller Kurs; 0 heisst «Kurs am Offertdatum lesen».</param>
/// <param name="CalcCode">«Calc»; ist es gesetzt, sind die Preise der Zeile gesperrt.</param>
/// <param name="Quantity">«Menge».</param>
/// <param name="PriceForeign">«Preis FW».</param>
/// <param name="AmountForeign">«Betrag FW».</param>
/// <param name="Price">«Preis CHF».</param>
/// <param name="Amount">«Betrag CHF».</param>
/// <param name="MarginPercent">«Marge %».</param>
/// <param name="IsMarginPercentManual">Die Marge in Prozent ist von Hand gesetzt und geht der aus «Preis VK» vor.</param>
/// <param name="SalesPrice">«Preis VK CHF».</param>
/// <param name="VatCodeId">«MwSt.»: MwSt.-Code der Zeile.</param>
/// <param name="ActualQuantity">«ef. Menge» (reine Eingabe; geht in den Auftrag).</param>
/// <param name="ActualAmount">«ef. Betrag» (reine Eingabe; geht in den Auftrag).</param>
/// <param name="IsIncluded">«inkludiert»: Die Zeile zählt zum Total.</param>
public sealed record OfferCalculationLineData(
    string? Description,
    Guid? AgentCustomerId,
    Guid? CurrencyId,
    decimal ExchangeRate,
    string? CalcCode,
    decimal Quantity,
    decimal PriceForeign,
    decimal AmountForeign,
    decimal Price,
    decimal Amount,
    decimal MarginPercent,
    bool IsMarginPercentManual,
    decimal SalesPrice,
    Guid? VatCodeId,
    decimal ActualQuantity,
    decimal ActualAmount,
    bool IsIncluded)
{
    /// <summary>Vorgaben einer Zeile, die «neue Zeile» von Hand anhängt (<c>CTX:220-234</c>): alles leer, nicht inkludiert.</summary>
    public static OfferCalculationLineData Empty { get; } =
        new(null, null, null, 0m, null, 0m, 0m, 0m, 0m, 0m, 0m, false, 0m, null, 0m, 0m, false);
}

/// <summary>Summen der Positionen einer Etappe, aus denen Kostenzeilen ihren Betrag holen.</summary>
/// <param name="Service">Σ Zeilentotal der Positionen «Dienstleistung».</param>
/// <param name="Sales">Σ Zeilentotal der Positionen «Verkauf».</param>
public sealed record StagePositionTotals(decimal Service, decimal Sales);

/// <summary>Was die Rechnung eines Verkehrsträgers ausserhalb seiner selbst braucht.</summary>
/// <param name="VatRatePercentByCode">Satz je MwSt.-Code am Offertdatum; fehlt ein Code oder ist er leer, gilt «kein Satz».</param>
/// <param name="PositionTotalsByStage">
/// Summen der Positionen je Etappe; <c>null</c>, wenn sie nicht bekannt sind. Dann behalten Zeilen,
/// die ihren Betrag aus den Positionen holen, den gespeicherten Betrag.
/// </param>
public sealed record OfferCalculationContext(
    IReadOnlyDictionary<Guid, decimal?> VatRatePercentByCode,
    IReadOnlyDictionary<OfferStageId, StagePositionTotals>? PositionTotalsByStage)
{
    /// <summary>Ohne Sätze und ohne Summen der Positionen.</summary>
    public static OfferCalculationContext None { get; } = new(new Dictionary<Guid, decimal?>(), null);
}
