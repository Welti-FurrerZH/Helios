using Helios.Modules.Order.Application.Common.Ports;

namespace Helios.Modules.Order.Application.Feedback.Positions;

/// <summary>
/// Eine Zeile des Reiters «Auftragsdetail» (Entwurf Rückmeldung 8.3): eine gespeicherte
/// Amortisationszeile (mit <see cref="Id"/>) oder ein Vorschlag aus einer Position des Auftrags
/// (ohne <see cref="Id"/>; RF-02 bis RF-05).
/// </summary>
public sealed record PositionReportRowDto
{
    /// <summary>Id der Amortisationszeile; leer = Vorschlag oder noch nicht gespeicherte Zusatzposition.</summary>
    public Guid? Id { get; init; }

    /// <summary>Versionsmarke der gespeicherten Zeile; 0 beim Vorschlag.</summary>
    public uint Version { get; init; }

    /// <summary>Der Auftrag.</summary>
    public required Guid OrderId { get; init; }

    /// <summary>Auftragsnummer als Zahl (Schreibweise «300-00001» bildet die Oberfläche).</summary>
    public required int OrderNumber { get; init; }

    /// <summary>Die Etappe.</summary>
    public required Guid TaskId { get; init; }

    /// <summary>Nummer der Etappe («Arbeitsschrittnr.»).</summary>
    public required int TaskNumber { get; init; }

    /// <summary>«Datum von» der Etappe («Bestelldatum», <c>usp_ORDE_GetPostOrderDetail.sql:117</c>).</summary>
    public required DateOnly TaskDateFrom { get; init; }

    /// <summary>Die Position des Auftrags; leer = Zusatzposition aus «Hinzufügen».</summary>
    public Guid? PositionId { get; init; }

    /// <summary>Der Artikel.</summary>
    public required Guid ItemId { get; init; }

    /// <summary>Artikelnummer (Momentaufnahme).</summary>
    public required string ItemNumber { get; init; }

    /// <summary>
    /// Bezeichnung des Artikels (Momentaufnahme), ohne den Zusatz «(V)» bzw. «(M)»: Den bildet die
    /// Oberfläche aus <see cref="GroupTypeNumber"/> (1 = Verkauf, 3 = Miete).
    /// </summary>
    public required string ItemName { get; init; }

    /// <summary>Art der Artikelgruppe: 1 Verkauf, 3 Miete.</summary>
    public required int GroupTypeNumber { get; init; }

    /// <summary>Menge der Position; bei einer Zusatzposition 0.</summary>
    public decimal Quantity { get; init; }

    /// <summary>Liefermenge der Position; bei einer Zusatzposition 0.</summary>
    public decimal DeliveredQuantity { get; init; }

    /// <summary>«Menge Amort.»: gespeichert oder Vorgabe nach RF-03.</summary>
    public decimal AmortizedQuantity { get; init; }

    /// <summary>«Preis»: gespeichert oder interner Preis am heutigen Tag (RF-04); 0 ohne Preis.</summary>
    public decimal UnitPrice { get; init; }

    /// <summary>«Gesamt» = Menge Amort. × Preis, kaufmännisch auf zwei Stellen (RF-10).</summary>
    public decimal Amount { get; init; }

    /// <summary>Status der Position (Typgruppe 1092); bei einer Zusatzposition 30.</summary>
    public int Status { get; init; }
}

/// <summary>Eine Etappe des gewählten Auftrags für den Dialog «Neue Position erstellen» (RF-08).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="TaskNumber">Nummer der Etappe.</param>
/// <param name="DateFrom">«Datum von» der Etappe.</param>
public sealed record PositionReportTaskDto(Guid TaskId, int TaskNumber, DateOnly DateFrom);

/// <summary>Antwort auf «Anzeigen» (Entwurf 5.1): gespeicherte Zeilen und Vorschläge in einer Liste.</summary>
/// <param name="OrderId">Der Auftrag, wenn eine bekannte Auftragsnummer gewählt ist.</param>
/// <param name="OrderNumber">Seine Nummer.</param>
/// <param name="Tasks">Die Etappen des Auftrags nach Nummer; leer, wenn nur ein Dossier gewählt ist.</param>
/// <param name="Rows">Die Zeilen nach Auftragsnummer, Etappennummer und Artikeltext (RF-06).</param>
/// <param name="IsTruncated">Es gibt mehr als <see cref="ListPositionReports.MaxRows"/> Zeilen (RF-14): «Bitte Auftrag oder Etappe angeben».</param>
/// <param name="PriceSourceAvailable">Die Preisfindung ist angeschlossen; sonst ist der Preis der Vorschläge 0.</param>
public sealed record PositionReportSheetDto(
    Guid? OrderId,
    int? OrderNumber,
    IReadOnlyList<PositionReportTaskDto> Tasks,
    IReadOnlyList<PositionReportRowDto> Rows,
    bool IsTruncated,
    bool PriceSourceAvailable)
{
    /// <summary>
    /// Hinweise zur Anzeige, meist leer. Heute nur: Für mehr als
    /// <see cref="AmortizationPriceLimits.MaxItemsPerCall"/> verschiedene Artikel liess
    /// sich der interne Preis nicht ermitteln (Übergangslösung, Entwurf 6.2); die übrigen stehen mit 0.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Leere Antwort: nichts gewählt oder Nummer unbekannt (RF-01).</summary>
    public static PositionReportSheetDto Empty(bool priceSourceAvailable) => new(null, null, [], [], false, priceSourceAvailable);
}

/// <summary>Eine Zeile zum Speichern (Entwurf 5.3): neu (ohne <paramref name="Id"/>) oder geändert.</summary>
/// <param name="Id">Id der gespeicherten Zeile; leer = neu.</param>
/// <param name="ExpectedVersion">Versionsmarke der gelesenen Zeile; Pflicht mit <paramref name="Id"/>.</param>
/// <param name="TaskId">Die Etappe (bei einer neuen Zeile massgebend).</param>
/// <param name="PositionId">Die Position des Auftrags; leer = Zusatzposition.</param>
/// <param name="ItemId">Der Artikel; massgebend nur bei einer Zusatzposition (sonst gilt der Artikel der Position).</param>
/// <param name="AmortizedQuantity">«Menge Amort.», 0 bis 99'999'999.99.</param>
/// <param name="UnitPrice">«Preis», 0 bis 99'999'999.99.</param>
public sealed record PositionReportInput(
    Guid? Id,
    uint? ExpectedVersion,
    Guid TaskId,
    Guid? PositionId,
    Guid ItemId,
    decimal AmortizedQuantity,
    decimal UnitPrice);

/// <summary>Einstellungen der Amortisation für die Oberfläche (Reg. C-063).</summary>
/// <param name="DefaultPercent">Vorgabe des Prozentsatzes im Druckdialog (heute 75).</param>
/// <param name="PriceSourceAvailable">Die Preisfindung ist angeschlossen.</param>
public sealed record AmortizationSettingsDto(decimal DefaultPercent, bool PriceSourceAvailable);
