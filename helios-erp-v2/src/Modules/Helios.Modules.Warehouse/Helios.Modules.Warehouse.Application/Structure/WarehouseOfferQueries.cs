using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Structure;

// Was das Lager anderen Masken anbietet (Entwurf «Lager» 6.5; Gesamtplan 3.4): Ortsauswahl, Bestand je
// Artikel, Fähigkeiten. Verlangen nur eine Anmeldung; die Ortsauswahl beachtet den Sichtbereich (R-L05).

// ---------------------------------------------------------------------------
// Ortsauswahl
// ---------------------------------------------------------------------------

/// <summary>
/// Orte zur Auswahl (Quelle, Ziel; später Lagerort eines Guts im Kundenlager): eingelagert, im
/// Sichtbereich, Pfad nach R-L10.
/// </summary>
/// <param name="Kinds">Arten; leer = Fach, Container, Liftvan.</param>
/// <param name="Search">Teiltext im Pfad.</param>
/// <param name="StockOnly">Nur Orte mit Bestand (des Artikels, sonst irgendeines).</param>
/// <param name="ItemId">Artikel: Menge am Ort und « (Menge)» am Pfad (Quelle).</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite (1 bis 200).</param>
public sealed record SearchLocationOptions(
    IReadOnlyList<StorageLocationKind> Kinds,
    string? Search,
    bool StockOnly,
    Guid? ItemId,
    int Page,
    int PageSize)
    : IQuery<PagedResult<LocationOptionDto>>
{
    /// <summary>Vorgabe der Seitengrösse.</summary>
    public const int DefaultPageSize = 50;
}

/// <summary>Prüft die Anfrage.</summary>
public sealed class SearchLocationOptionsValidator : AbstractValidator<SearchLocationOptions>
{
    /// <summary>Regeln.</summary>
    public SearchLocationOptionsValidator()
    {
        RuleFor(query => query.Kinds).NotNull();
        When(query => query.Kinds is not null, () =>
        {
            RuleFor(query => query.Kinds).Must(kinds => kinds.Count <= 6).WithMessage("Höchstens sechs Arten.");
            RuleForEach(query => query.Kinds).IsInEnum();
        });
        RuleFor(query => query.Search).MaximumLength(StructureSupport.SearchMaxLength);
        RuleFor(query => query.ItemId).NotEqual(Guid.Empty).When(query => query.ItemId is not null);
        RuleFor(query => query.Page).InclusiveBetween(1, StructureSupport.MaxPage);
        RuleFor(query => query.PageSize).InclusiveBetween(1, StructureSupport.MaxPageSize);
    }
}

/// <summary>
/// Rechnet die Auswahl aus dem Baum (eine Abfrage, ≈ 1'000 Orte); Bestand über den Index
/// (<c>tenant_id</c>, <c>item_id</c>) bzw. je Ort in Teilen zu 500.
/// </summary>
public sealed class SearchLocationOptionsHandler(
    IWarehouseTreeReader trees,
    IStockRepository stock,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<SearchLocationOptions, PagedResult<LocationOptionDto>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<LocationOptionDto>>> Handle(SearchLocationOptions request, CancellationToken cancellationToken)
    {
        var signedIn = WarehousePermissions.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);

        var quantities = new Dictionary<StorageLocationId, decimal>();
        if (request.ItemId is { } itemId)
        {
            foreach (var balance in await stock.ListOfItemsAsync([itemId], cancellationToken).ConfigureAwait(false))
            {
                quantities[balance.LocationId] = quantities.GetValueOrDefault(balance.LocationId) + balance.Quantity;
            }
        }
        else if (request.StockOnly)
        {
            var kinds = request.Kinds.Count == 0 ? LocationOptionBuilder.DefaultKinds : request.Kinds;
            var candidates = tree.Nodes.Where(node => kinds.Contains(node.Kind)).Select(node => node.Id).ToList();
            foreach (var balance in await StructureSupport.StockAtAsync(stock, candidates, cancellationToken).ConfigureAwait(false))
            {
                quantities[balance.LocationId] = quantities.GetValueOrDefault(balance.LocationId) + balance.Quantity;
            }
        }

        var options = LocationOptionBuilder.Build(
            tree,
            scope,
            request.Kinds,
            quantities,
            request.StockOnly,
            request.ItemId is not null,
            request.Search);
        var page = options.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToList();
        return Result.Ok(PagedResult<LocationOptionDto>.Create(page, request.Page, request.PageSize, options.Count));
    }
}

// ---------------------------------------------------------------------------
// Bestand je Artikel
// ---------------------------------------------------------------------------

/// <summary>Bestand und Verfügbarkeit im Bereich je Artikel (R-L51).</summary>
/// <param name="ItemIds">Die Artikel (höchstens 500).</param>
/// <param name="DepartmentId">Bereich; leer = Bereich des Benutzers.</param>
public sealed record GetItemStock(IReadOnlyList<Guid> ItemIds, Guid? DepartmentId) : IQuery<IReadOnlyList<ItemStockDto>>
{
    /// <summary>Höchstens so viele Artikel je Anfrage.</summary>
    public const int MaxItems = 500;
}

/// <summary>Prüft die Anfrage.</summary>
public sealed class GetItemStockValidator : AbstractValidator<GetItemStock>
{
    /// <summary>Regeln.</summary>
    public GetItemStockValidator()
    {
        RuleFor(query => query.ItemIds).NotNull();
        When(query => query.ItemIds is not null, () =>
        {
            RuleFor(query => query.ItemIds)
                .Must(ids => ids.Count <= GetItemStock.MaxItems)
                .WithMessage($"Höchstens {GetItemStock.MaxItems} Artikel je Anfrage.");
            RuleForEach(query => query.ItemIds).NotEmpty();
        });
        RuleFor(query => query.DepartmentId).NotEqual(Guid.Empty).When(query => query.DepartmentId is not null);
    }
}

/// <summary>Liest die Bestände der Artikel über den Index (<c>tenant_id</c>, <c>item_id</c>) und den Baum mit den Freigaben.</summary>
public sealed class GetItemStockHandler(
    IStockRepository stock,
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<GetItemStock, IReadOnlyList<ItemStockDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ItemStockDto>>> Handle(GetItemStock request, CancellationToken cancellationToken)
    {
        var signedIn = WarehousePermissions.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var itemIds = request.ItemIds.Distinct().ToList();
        if (itemIds.Count == 0)
        {
            return Result.Ok<IReadOnlyList<ItemStockDto>>([]);
        }

        var balances = new List<StockBalance>();
        foreach (var chunk in itemIds.Chunk(StructureSupport.ChunkSize))
        {
            balances.AddRange(await stock.ListOfItemsAsync(chunk, cancellationToken).ConfigureAwait(false));
        }

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var department = request.DepartmentId
            ?? await StructureSupport.UserDepartmentAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        return Result.Ok(ItemStockCalculator.Compute(itemIds, balances, tree, department));
    }
}

// ---------------------------------------------------------------------------
// Fähigkeiten
// ---------------------------------------------------------------------------

/// <summary>Welche Teile des Hosts angeschlossen sind (Oberfläche, V M-7).</summary>
public sealed record GetWarehouseCapabilities : IQuery<WarehouseCapabilitiesDto>;

/// <summary>Liest die Fähigkeiten aus den Ports.</summary>
public sealed class GetWarehouseCapabilitiesHandler(
    IWarehouseOrderGateway orders,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<GetWarehouseCapabilities, WarehouseCapabilitiesDto>
{
    /// <inheritdoc />
    public Task<Result<WarehouseCapabilitiesDto>> Handle(GetWarehouseCapabilities request, CancellationToken cancellationToken)
    {
        var signedIn = WarehousePermissions.EnsureSignedIn(currentUser);
        return Task.FromResult(signedIn.IsFailed
            ? signedIn.ToResult<WarehouseCapabilitiesDto>()
            : Result.Ok(new WarehouseCapabilitiesDto(orders.IsAvailable, names.IsAvailable)));
    }
}
