using FluentResults;

namespace Helios.Modules.Warehouse.Application.Wms.Pricing;

/// <summary>
/// Modulinterner Vertrag der Preisregel (Entwurf «WMS-Kern» 6.6; Teil 4 B-3, Teil 2 L01): Preise der Kundenartikel nach
/// dem Preismodell des Lagerkunden (WR-71) und Schrittkosten eines Zeitraums (WR-72). Liest nur; Rechte prüft der Aufrufer.
/// </summary>
public interface IWmsPriceCalculator
{
    /// <summary>
    /// Preis und Betrag je Position (WR-71, Teil 4 WR-P36): Positions-Nummern eindeutig, Menge &gt; 0, nur Kundenartikel
    /// des Lagerkunden. Die Adressen ändern die Distanz nicht (Distanz nach WR-71).
    /// </summary>
    Task<Result<IReadOnlyList<WmsPriceLine>>> CalculateAsync(Guid clientId, WmsPriceRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Preise je Kundenartikel für jede im Portal gezeigte Distanz und jede Auftragsart mit Stufengruppe (Teil 4 B-3);
    /// fremde Artikel fehlen.
    /// </summary>
    Task<IReadOnlyList<WmsItemPrice>> ListItemPricesAsync(Guid clientId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);

    /// <summary>
    /// Schrittkosten (WR-72): Etappen des Lagerkunden mit «in Disposition zeigen» und Datum im Zeitraum (über
    /// <c>IWmsOrderGateway.ListTaskIdsAsync</c>); je Kundenartikel-Zeile und Stufe Preis × max(Menge, gelieferte Menge);
    /// Ausgabe je Etappe und Stufe. Distanz: <paramref name="distanceId"/>, sonst nach WR-71. Höchstens
    /// <see cref="WmsPricingLimits.MaxStepCostDays"/> Tage.
    /// </summary>
    Task<Result<IReadOnlyList<WmsStepCost>>> StepCostsAsync(
        Guid clientId,
        DateOnly from,
        DateOnly to,
        Guid? distanceId,
        CancellationToken cancellationToken);
}

/// <summary>Anfrage der Preisberechnung (Teil 4 B-3).</summary>
public sealed record WmsPriceRequest(WmsPriceAddress From, WmsPriceAddress To, IReadOnlyList<WmsPricePosition> Positions);

/// <summary>Adresse der Anfrage (nur Information, WR-71).</summary>
public sealed record WmsPriceAddress(string Zip, string City, string Street);

/// <summary>Position der Anfrage; <c>OrderTypeNumber</c> = Auftragsart (Liste 1087 des WMS).</summary>
public sealed record WmsPricePosition(int Position, Guid ItemId, decimal Quantity, int OrderTypeNumber);

/// <summary>Preis und Betrag (Preis × Menge, auf 0.01 gerundet) je Position.</summary>
public sealed record WmsPriceLine(int Position, Guid ItemId, decimal Price, decimal Amount);

/// <summary>Preis eines Kundenartikels für eine Distanz und Auftragsart (Teil 4 B-3).</summary>
public sealed record WmsItemPrice(Guid ItemId, string Distance, string OrderType, decimal Price);

/// <summary>Schrittkosten einer Etappe und Stufe (WR-72); die Pivotierung macht die Liste (Teil 2).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="StepId">Die Stufe.</param>
/// <param name="StepDescription">Bezeichnung der Stufe.</param>
/// <param name="StepSortOrder">Reihenfolge der Stufe.</param>
/// <param name="LineTypeNumber">Auftragsart der Stufe.</param>
/// <param name="Amount">Summe Preis × max(Menge, gelieferte Menge) der Zeilen der Etappe.</param>
public sealed record WmsStepCost(Guid TaskId, Guid StepId, string StepDescription, int StepSortOrder, int LineTypeNumber, decimal Amount);
