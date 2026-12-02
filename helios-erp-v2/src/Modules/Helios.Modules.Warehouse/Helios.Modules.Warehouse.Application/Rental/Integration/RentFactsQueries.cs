using FluentResults;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Rental.Integration;

/// <summary>
/// Abschlussprüfung des Dossiers (Angebot <see cref="GetDossierRentFacts"/>, R-43, DE R-27): offene
/// Mietartikel sind nicht geschlossene Positionen eines nicht gelöschten Auftrags des Dossiers mit
/// Menge &gt; Rücknahme, ohne Lagermiete. Die Aufträge kommen aus dem Auftrag; ist er nicht erreichbar,
/// scheitert die Abfrage (unbekannt ist nicht «keine»). Nur Anmeldung (V M-9).
/// </summary>
public sealed class GetDossierRentFactsHandler(
    IRentIntegrationReadStore store,
    IRentOrderDirectory orders,
    ICurrentUser currentUser)
    : IQueryHandler<GetDossierRentFacts, DossierRentFactsDto>
{
    public async Task<Result<DossierRentFactsDto>> Handle(GetDossierRentFacts query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<DossierRentFactsDto>(new UnauthorizedError());
        }

        var orderIds = await RentIntegrationSupport.OrdersOfDossierAsync(orders, query.DossierId, null, cancellationToken).ConfigureAwait(false);
        if (orderIds.IsFailed)
        {
            return Result.Fail<DossierRentFactsDto>(orderIds.Errors);
        }

        var count = orderIds.Value.Count == 0
            ? 0
            : await store.CountOpenRentItemsAsync(orderIds.Value, cancellationToken).ConfigureAwait(false);
        return Result.Ok(new DossierRentFactsDto(count > 0, count));
    }
}

/// <summary>
/// Debitor-Sperre des Auftrags (Angebot <see cref="GetOrderRentGoods"/>, R-44, AE R-39): offene Güter
/// sind nicht geschlossene Positionen des Auftrags mit Menge ≠ Rücknahme, beide Kontoarten. Nur Anmeldung.
/// </summary>
public sealed class GetOrderRentGoodsHandler(IRentIntegrationReadStore store, ICurrentUser currentUser)
    : IQueryHandler<GetOrderRentGoods, bool>
{
    public async Task<Result<bool>> Handle(GetOrderRentGoods query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<bool>(new UnauthorizedError());
        }

        if (query.OrderId == Guid.Empty)
        {
            return Result.Ok(false);
        }

        return Result.Ok(await store.HasOpenGoodsAsync(query.OrderId, cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>
/// Menge beim Kunden je Mietartikel (Entwurf «Mietkonto» 8.5 «M3», R-06): Summe der Salden aller nicht
/// gelöschten Positionen, auch geschlossener (wie <c>udf_ITEM_GetItemRentAtCustomerQty</c>). Der Zähler am
/// Artikel entfällt (W-Mk-05). Für Lager und Auftrag (später); nur Anmeldung, ohne Route.
/// </summary>
/// <param name="ItemIds">Höchstens 200 Artikel (V K-6).</param>
public sealed record GetRentItemQuantitiesAtCustomer(IReadOnlyList<Guid> ItemIds) : IQuery<IReadOnlyList<RentItemQuantityDto>>;

/// <summary>Menge eines Mietartikels beim Kunden.</summary>
/// <param name="ItemId">Artikel.</param>
/// <param name="Quantity">Summe der Salden (0, wenn keine Position besteht).</param>
public sealed record RentItemQuantityDto(Guid ItemId, decimal Quantity);

/// <summary>Handler von <see cref="GetRentItemQuantitiesAtCustomer"/>: je angefragtem Artikel eine Zeile, in der Reihenfolge der Anfrage.</summary>
public sealed class GetRentItemQuantitiesAtCustomerHandler(IRentIntegrationReadStore store, ICurrentUser currentUser)
    : IQueryHandler<GetRentItemQuantitiesAtCustomer, IReadOnlyList<RentItemQuantityDto>>
{
    public async Task<Result<IReadOnlyList<RentItemQuantityDto>>> Handle(GetRentItemQuantitiesAtCustomer query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<RentItemQuantityDto>>(new UnauthorizedError());
        }

        var ids = query.ItemIds ?? [];
        if (ids.Count > RentIntegrationSupport.MaxIds)
        {
            return Result.Fail<IReadOnlyList<RentItemQuantityDto>>(
                RentIntegrationSupport.TooManyIds(nameof(GetRentItemQuantitiesAtCustomer.ItemIds), ids.Count));
        }

        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<RentItemQuantityDto>>([]);
        }

        var sums = (await store.SumBalancesByItemAsync(wanted, cancellationToken).ConfigureAwait(false))
            .ToDictionary(row => row.ItemId, row => row.Quantity);
        return Result.Ok<IReadOnlyList<RentItemQuantityDto>>(
            wanted.Select(id => new RentItemQuantityDto(id, sums.TryGetValue(id, out var quantity) ? quantity : 0m)).ToList());
    }
}
