using FluentResults;
using Helios.Modules.Item.Application.Integration.Tablet;
using Helios.Modules.Tablet.Application.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Tablet.Items;

/// <summary>
/// Adapter des Ports <see cref="ITabletItemSource"/> (Tablet → Artikel; Entwurf XOR 6.1): Artikelliste
/// über <see cref="ListTabletItems"/>, Suche über <see cref="FindTabletItems"/> (je höchstens 200
/// Schlüssel bzw. Nummern), Text der Einheit über die Systemverwaltung. Keine Fachregel.
/// </summary>
internal sealed class TabletItemSourceAdapter(ISender sender) : ITabletItemSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<TabletItemSource>>> ListItemsAsync(CancellationToken cancellationToken)
    {
        var items = await sender.Send(new ListTabletItems(), cancellationToken);
        if (items.IsFailed)
        {
            return Result.Fail<IReadOnlyList<TabletItemSource>>(items.Errors);
        }

        return await MapAsync(items.Value, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<TabletItemSource>>> FindAsync(
        IReadOnlyList<int> legacyIds,
        IReadOnlyList<string> numbers,
        CancellationToken cancellationToken)
    {
        var found = new List<TabletItemDto>();
        foreach (var chunk in TabletIntegrationSupport.Chunks(legacyIds))
        {
            var page = await sender.Send(new FindTabletItems(chunk, []), cancellationToken);
            if (page.IsFailed)
            {
                return Result.Fail<IReadOnlyList<TabletItemSource>>(page.Errors);
            }

            found.AddRange(page.Value);
        }

        foreach (var chunk in TabletIntegrationSupport.Chunks(numbers))
        {
            var page = await sender.Send(new FindTabletItems([], chunk), cancellationToken);
            if (page.IsFailed)
            {
                return Result.Fail<IReadOnlyList<TabletItemSource>>(page.Errors);
            }

            found.AddRange(page.Value);
        }

        return found.Count == 0
            ? Result.Ok<IReadOnlyList<TabletItemSource>>([])
            : await MapAsync(found.DistinctBy(item => item.Id).ToList(), cancellationToken);
    }

    private async Task<Result<IReadOnlyList<TabletItemSource>>> MapAsync(IReadOnlyList<TabletItemDto> items, CancellationToken cancellationToken)
    {
        var units = await TabletIntegrationSupport.TypeTextsAsync(sender, TabletIntegrationSupport.UnitTypeGroup, cancellationToken);
        if (units.IsFailed)
        {
            return Result.Fail<IReadOnlyList<TabletItemSource>>(units.Errors);
        }

        IReadOnlyList<TabletItemSource> result = items
            .Select(item => new TabletItemSource(
                item.Id,
                item.LegacyId,
                item.Number,
                item.Name,
                TabletIntegrationSupport.TextOf(units.Value, item.UnitNumber),
                item.GroupTypeNumber,
                item.GroupName,
                item.IsActive))
            .ToList();
        return Result.Ok(result);
    }
}
