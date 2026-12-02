using Helios.Modules.Item.Application.Items;
using Helios.Modules.Warehouse.Application.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Core;

/// <summary><see cref="IWarehouseItemCatalog"/> (Gesamtplan 3.1): <c>ListItemOptionsByIds</c>, je Abfrage höchstens 200 Ids.</summary>
internal sealed class WarehouseItemCatalogAdapter(ISender sender) : IWarehouseItemCatalog
{
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<WarehouseItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken)
    {
        var wantedLanguage = string.IsNullOrWhiteSpace(language) ? null : language.Trim();
        var result = new List<WarehouseItem>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(itemIds))
        {
            var items = await sender.Send(new ListItemOptionsByIds(chunk, wantedLanguage), cancellationToken);
            if (items.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(ListItemOptionsByIds), items);
            }

            result.AddRange(items.Value.Select(item => new WarehouseItem(
                item.Id,
                item.Number,
                item.Name,
                item.GroupTypeNumber,
                item.IsWarehouseRent,
                item.GroupId,
                item.CategoryId,
                item.HasSerialNumbers,
                item.IsHelperItem,
                item.IsWarehouseBox,
                item.IsActive)));
        }

        return result;
    }
}
