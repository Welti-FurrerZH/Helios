using FluentResults;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Shared.Domain.Pricing;
using MediatR;

namespace Helios.Api.Integration.Order.PaperLists;

/// <summary>
/// Adapter des Ports <see cref="IEmptySlipItemCatalog"/> (Auftrag → Artikel; Entwurf Materialschein
/// MS-11, 6.2): die Artikel mit «drucken auf Materialschein (leer)» über
/// <see cref="ListEmptyMaterialSlipItems"/>, in der Reihenfolge der Abfrage. Eine Fachregel enthält er
/// nicht; die Art folgt wie überall aus Gruppenart und Lagermiete
/// (<see cref="PriceLineKinds.FromItemGroup"/>).
/// </summary>
internal sealed class EmptySlipItemCatalogAdapter(ISender sender) : IEmptySlipItemCatalog
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<EmptySlipItem>>> ListAsync(string language, CancellationToken cancellationToken)
    {
        var listed = await sender.Send(new ListEmptyMaterialSlipItems(string.IsNullOrWhiteSpace(language) ? null : language), cancellationToken);
        if (listed.IsFailed)
        {
            return Result.Fail<IReadOnlyList<EmptySlipItem>>(listed.Errors);
        }

        IReadOnlyList<EmptySlipItem> items = listed.Value
            .Select(item => new EmptySlipItem(
                item.Id,
                item.Number,
                item.Name,
                PriceLineKinds.FromItemGroup(item.GroupTypeNumber, item.IsWarehouseRent)))
            .ToList();
        return Result.Ok(items);
    }
}
