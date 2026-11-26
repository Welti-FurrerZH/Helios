using FluentResults;
using Helios.Modules.Order.Application.Common.Ports;

namespace Helios.Modules.Order.Application.Calculation;

/// <summary>
/// Preisvorschlag einer neuen Position mit Standardpreisliste des Bereichs (Entwurf Auftrag R-25,
/// R-27; Vertrag 5, VA-3; wie die Offerte): Preisliste des Belegs (die des Auftrags, sonst die des
/// Kunden; bestimmt der Aufrufer), sonst die Standardpreisliste des Bereichs, sonst die der Firma;
/// Stichtag = Auftragsdatum. Adapter (Paket 4): <c>Integration/Order/Tasks/OrderPriceSourceAdapter.cs</c>
/// mit <c>GetCompanyPricingDefaults(DepartmentId)</c> und <c>FindItemPrice(…)</c>.
/// </summary>
/// <remarks>
/// Ergänzt <see cref="IItemCatalog.FindUnitPriceAsync"/>, das ohne Bereich nur auf die Firma
/// zurückfällt. Der Port gehört nach Vertrag M-2 nach <c>Common/Ports/</c>; er liegt hier, weil
/// Paket 4 jenen Ordner nicht ändert (Bericht A4). Ohne Adapter gilt <see cref="CatalogOrderPriceSource"/>.
/// </remarks>
public interface IOrderPriceSource
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung über einen nicht angeschlossenen Artikelkatalog gilt.</summary>
    bool IsAvailable { get; }

    /// <summary>Der Preis des Artikels; ohne Preis <see cref="OrderPriceQuote.HasPrice"/> = <c>false</c> und 0.</summary>
    /// <param name="request">Artikel, Stichtag, Preisliste des Belegs und Bereich.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<OrderPriceQuote>> FindPriceAsync(OrderPriceRequest request, CancellationToken cancellationToken);
}

/// <summary>Anfrage an die Preisfindung.</summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Date">Stichtag (Auftragsdatum, Reg. C-037).</param>
/// <param name="PriceListId">Preisliste des Belegs: die des Auftrags, sonst die des Kunden; leer = keine.</param>
/// <param name="DepartmentId">Bereich des Auftrags; bestimmt die Standardpreisliste.</param>
public sealed record OrderPriceRequest(Guid ItemId, DateOnly Date, Guid? PriceListId, Guid DepartmentId);

/// <summary>Antwort der Preisfindung.</summary>
/// <param name="HasPrice">Die Preisfindung kennt einen Preis.</param>
/// <param name="UnitPrice">Preis in Hauswährung; 0 ohne Preis.</param>
public sealed record OrderPriceQuote(bool HasPrice, decimal UnitPrice)
{
    /// <summary>Kein Preis bekannt.</summary>
    public static OrderPriceQuote None { get; } = new(false, 0m);
}

/// <summary>
/// Ersatz-Umsetzung, solange der Adapter fehlt: fragt <see cref="IItemCatalog.FindUnitPriceAsync"/>
/// (ohne Bereich, Rückfall auf die Firma). Ist auch der Artikelkatalog nicht angeschlossen, ist der
/// Preis 0, und <c>AddOrderPositions</c> nimmt den Preis aus der Anfrage (Entwurf 6.1).
/// </summary>
public sealed class CatalogOrderPriceSource(IItemCatalog catalog) : IOrderPriceSource
{
    /// <inheritdoc />
    public bool IsAvailable => catalog.IsAvailable;

    /// <inheritdoc />
    public async Task<Result<OrderPriceQuote>> FindPriceAsync(OrderPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!catalog.IsAvailable)
        {
            return Result.Ok(OrderPriceQuote.None);
        }

        var price = await catalog.FindUnitPriceAsync(request.ItemId, request.Date, request.PriceListId, cancellationToken).ConfigureAwait(false);
        return Result.Ok(price == 0m ? OrderPriceQuote.None : new OrderPriceQuote(true, price));
    }
}
