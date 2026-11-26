using FluentResults;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Application.Series;

/// <summary>
/// Port der Serienfakturierung zum Auftrag: alle nicht gelöschten Positionen der Aufträge in jedem
/// Status (auch 35, 45 und 99) und die Nummern ihrer Etappen. Die Serie liest daraus Preis, Rabatt und
/// Dokumentnr. der Mietpositionen (R-23, R-24, R-90; Original <c>usp_INVOv3_InitNewInvoiceSeries.sql:747</c>,
/// <c>:758-761</c>) und die Gebühren des Auftrags (Artikelgruppe der Art 4, <c>:913-1027</c>).
/// </summary>
/// <remarks>
/// <para>
/// Die fakturierbaren Positionen des Ports <c>IInvoiceOrderGateway</c> (R-11) taugen dafür nicht: Die
/// erste Einzelrechnung mit Miete besetzt die Miet-Auftragsposition (Status 35, nach dem Abschliessen
/// 45), «Aufträge schliessen» setzt 99 (W-9). Danach fände die Serie den vereinbarten Preis nicht mehr
/// und rechnete mit der Preisliste (Befund serie/B1).
/// </para>
/// <para>
/// Adapter im Host über ein Angebot des Auftrags, das die Positionen der Aufträge ohne Statusfilter
/// liefert; höchstens 200 Aufträge je Aufruf (Vertrag K-2, K-6). Bis dahin gilt die Ersatz-Umsetzung,
/// und die Serie fällt auf die fakturierbaren Positionen zurück (ohne Gebühren, mit Hinweis).
/// </para>
/// </remarks>
public interface ISeriesOrderPositionSource
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Etappen und nicht gelöschte Positionen dieser Aufträge, jeder Status; unbekannte Aufträge fehlen.
    /// Höchstens 200 Aufträge je Aufruf. Jede Position trägt ihre Reihenfolge in der Etappe
    /// (<see cref="SeriesOrderPosition.Sequence"/>); danach wählt die Serie, welche Position zählt.
    /// </summary>
    Task<Result<SeriesOrderPositions>> GetAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);
}

/// <summary>Etappen und Positionen der angefragten Aufträge.</summary>
public sealed record SeriesOrderPositions(IReadOnlyList<SeriesOrderTask> Tasks, IReadOnlyList<SeriesOrderPosition> Positions)
{
    public static SeriesOrderPositions Empty { get; } = new([], []);
}

/// <summary>Eine Etappe des Auftrags.</summary>
/// <param name="TaskNumber">Etappennummer: Dokumentnr. der Position und Gruppenkopf «M…» im Druck (R-90).</param>
public sealed record SeriesOrderTask(Guid TaskId, Guid OrderId, int TaskNumber);

/// <summary>Eine nicht gelöschte Auftragsposition, gleich welcher Status.</summary>
/// <param name="Kind">Art aus der Artikelgruppe; <see cref="PriceLineKind.Fee"/> = Gebühr (Art 4).</param>
/// <param name="Quantity">Bestellte Menge.</param>
/// <param name="UnitPrice">Preis in Hauswährung.</param>
/// <param name="UnitPriceForeign">Preis in der Währung des Auftrags.</param>
/// <param name="Sequence">
/// Reihenfolge der Position in der Etappe (Auftragsposition <c>Sequence</c>). Führt eine Etappe einen
/// Artikel mehrmals, zählt für Preis und Rabatt die erste Position mit einem Preis in dieser Reihenfolge,
/// gleich in welcher Reihenfolge der Adapter liefert. Das Original nimmt <c>TOP 1</c> ohne Ordnung
/// (<c>usp_INVOv3_InitNewInvoiceSeries.sql:758-761</c>), also eine zufällige.
/// </param>
public sealed record SeriesOrderPosition(
    Guid PositionId,
    Guid OrderId,
    Guid TaskId,
    Guid ItemId,
    PriceLineKind Kind,
    decimal Quantity,
    decimal UnitPrice,
    decimal UnitPriceForeign,
    decimal DiscountPercent,
    int Sequence = 0);

/// <summary>
/// Ersatz-Umsetzung, solange der Auftrag das Angebot nicht hat: keine Etappen, keine Positionen.
/// Die Serie erkennt sie an <see cref="IsAvailable"/> und liest dann die fakturierbaren Positionen.
/// </summary>
public sealed class UnavailableSeriesOrderPositionSource : ISeriesOrderPositionSource
{
    /// <summary>Kurzname des Ports in Fehlermeldungen.</summary>
    public const string PortName = "series_order_position_source";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<SeriesOrderPositions>> GetAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(SeriesOrderPositions.Empty));
}
