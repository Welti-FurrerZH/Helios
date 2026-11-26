using FluentResults;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Quotation.OfferPositions;

/// <summary>
/// Adapter des Ports <see cref="IOfferItemCatalog"/> (Offerte → Artikel; Geschäftskern-Vertrag
/// M-4): fragt <see cref="GetItemOption"/> in der Sprache der Offerte und übersetzt die Zeile.
/// </summary>
/// <remarks>
/// Das Modul Artikel bietet keine Abfrage nach mehreren Ids; der Adapter fragt deshalb je Artikel
/// einmal. Die Auswahl der Offerte schickt nur die angekreuzten Artikel (höchstens 200). Ein
/// Artikel, den es nicht gibt, fehlt in der Antwort; jeder andere Fehler geht unverändert zurück.
/// </remarks>
internal sealed class OfferItemCatalogAdapter(ISender sender) : IOfferItemCatalog
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<OfferCatalogItem>>> GetItemsAsync(
        IReadOnlyCollection<Guid> itemIds,
        string language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);

        var items = new List<OfferCatalogItem>();
        foreach (var itemId in itemIds.Distinct())
        {
            var option = await sender.Send(new GetItemOption(itemId, language), cancellationToken);
            if (option.IsFailed)
            {
                if (option.HasError<NotFoundError>())
                {
                    continue;
                }

                return Result.Fail<IReadOnlyList<OfferCatalogItem>>(option.Errors);
            }

            items.Add(ToItem(option.Value));
        }

        return Result.Ok<IReadOnlyList<OfferCatalogItem>>(items);
    }

    private static OfferCatalogItem ToItem(ItemOptionDto option) =>
        new(
            option.Id,
            option.Number,
            option.Name,
            option.GroupTypeNumber,
            option.IsWarehouseRent,
            option.UnitNumber,
            option.VatCodeDomesticId,
            option.IsDiscountAllowed,
            option.IsFlatPrice,
            option.IsActive,
            option.IsHelperItem);
}
