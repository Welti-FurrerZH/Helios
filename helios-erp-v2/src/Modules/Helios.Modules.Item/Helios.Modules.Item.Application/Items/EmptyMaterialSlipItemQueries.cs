using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Application.Items;

// Angebot der Artikel an den Auftrag für den leeren Materialschein (Entwurf Materialschein 6.2, 8.4,
// Regel MS-11; Paket PZ der Lager-Welle W3). Ohne Route, nur über ISender (Adapter
// EmptySlipItemCatalogAdapter im Host, Paket PL):
//
//   var items = await sender.Send(new ListEmptyMaterialSlipItems("de"), cancellationToken);
//
// Original: usp_ORDE_GetOrderDetailSalesRent mit @IsDelivery = 2 (Zeilen 101-117): alle nicht
// gelöschten Artikel mit «drucken auf Materialschein (leer)» (tblItem.IsMultiQty) einer Gruppe der Art
// Verkauf (1) oder Miete (3), ohne Lagermiete. Der Nachbau nimmt nur aktive Artikel (Annahme An-02,
// Abweichung A-Ms-04) und ordnet nach Bezeichnung.

/// <summary>
/// Die Artikel, die der leere Materialschein zum Ausfüllen von Hand aufführt (MS-11), sortiert nach
/// Bezeichnung (de-CH, ohne Rücksicht auf Gross- und Kleinschreibung), dann Nummer.
/// </summary>
/// <remarks>
/// Verlangt nur eine Anmeldung (Auswahl-Abfrage wie <see cref="SearchItemOptions"/>, Vertrag M-9); die
/// Rechte prüft die Maske «Materialschein (leer) drucken». Hilfsartikel (mit 4. Nummer) zählen mit, wie
/// im Original. Artikel einer gelöschten Gruppe fehlen (die Suche nach Gruppenart sieht nur nicht
/// gelöschte Gruppen).
/// </remarks>
/// <param name="Language">
/// Sprache der Bezeichnung (de, fr, it, en); ohne Angabe Deutsch. Ist sie in der Sprache nicht erfasst,
/// gilt die deutsche (<see cref="ItemOptionDto.IsNameTranslated"/>).
/// </param>
public sealed record ListEmptyMaterialSlipItems(string? Language = null) : IQuery<IReadOnlyList<ItemOptionDto>>;

public sealed class ListEmptyMaterialSlipItemsValidator : AbstractValidator<ListEmptyMaterialSlipItems>
{
    public ListEmptyMaterialSlipItemsValidator()
    {
        RuleFor(query => query.Language).SupportedItemLanguage();
    }
}

/// <summary>Regeln von <see cref="ListEmptyMaterialSlipItems"/>, rein und getestet.</summary>
public static class EmptyMaterialSlipItemRules
{
    /// <summary>Gruppenart «Verkauf» (Typ 1078).</summary>
    public const int SaleTypeNumber = 1;

    /// <summary>Gruppenart «Miete» (Typ 1078).</summary>
    public const int RentTypeNumber = 3;

    /// <summary>Seitengrösse der Suche je Gruppenart; weitere Seiten werden nachgelesen.</summary>
    public const int PageSize = 1000;

    /// <summary>Die Gruppenarten des Materials, in der Reihenfolge der Suche.</summary>
    public static IReadOnlyList<int> GroupTypeNumbers { get; } = [SaleTypeNumber, RentTypeNumber];

    /// <summary>
    /// MS-11: Ob <paramref name="item"/> auf den leeren Materialschein gehört: Kennzeichen «drucken auf
    /// Materialschein (leer)», aktiv, nicht gelöscht, in einer Gruppe der Art Verkauf oder Miete, die
    /// nicht Lagermiete ist.
    /// </summary>
    /// <param name="item">Der Artikel.</param>
    /// <param name="group">Seine Gruppe; <c>null</c>, wenn er keine (nicht gelöschte) hat.</param>
    public static bool IsOnEmptySlip(ItemDefinition item, ItemGroup? group)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.PrintOnEmptyMaterialSlip
            && item.IsActive
            && !item.IsDeleted
            && group is not null
            && !group.IsWarehouseRent
            && (group.TypeNumber == SaleTypeNumber || group.TypeNumber == RentTypeNumber);
    }
}

public sealed class ListEmptyMaterialSlipItemsHandler(
    IItemRepository repository,
    IItemGroupRepository groups,
    ICurrentUser currentUser)
    : IQueryHandler<ListEmptyMaterialSlipItems, IReadOnlyList<ItemOptionDto>>
{
    private static readonly StringComparer ByName = StringComparer.Create(CultureInfo.GetCultureInfo("de-CH"), ignoreCase: true);

    public async Task<Result<IReadOnlyList<ItemOptionDto>>> Handle(ListEmptyMaterialSlipItems query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<ItemOptionDto>>(new UnauthorizedError());
        }

        var groupsById = (await groups.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(group => group.Id);
        var found = new Dictionary<ItemId, ItemDefinition>();
        foreach (var typeNumber in EmptyMaterialSlipItemRules.GroupTypeNumbers)
        {
            await CollectAsync(typeNumber, groupsById, found, cancellationToken).ConfigureAwait(false);
        }

        var language = ItemSupport.LanguageOrDefault(query.Language);
        IReadOnlyList<ItemOptionDto> result =
        [
            .. found.Values
                .Select(item => item.ToOption(groupsById, language))
                .OrderBy(option => option.Name.Trim(), ByName)
                .ThenBy(option => option.Number, StringComparer.Ordinal)
                .ThenBy(option => option.Id),
        ];
        return Result.Ok(result);
    }

    /// <summary>Alle aktiven Artikel einer Gruppenart, Seite für Seite; behält die des leeren Scheins.</summary>
    private async Task CollectAsync(
        int typeNumber,
        IReadOnlyDictionary<ItemGroupId, ItemGroup> groupsById,
        Dictionary<ItemId, ItemDefinition> found,
        CancellationToken cancellationToken)
    {
        var skip = 0;
        while (true)
        {
            var page = await repository.SearchAsync(
                new ItemSearchCriteria(
                    Text: null,
                    IsActive: true,
                    GroupId: null,
                    CategoryId: null,
                    GroupTypeNumber: typeNumber,
                    ExcludeHelperItems: false,
                    Skip: skip,
                    Take: EmptyMaterialSlipItemRules.PageSize),
                cancellationToken).ConfigureAwait(false);

            foreach (var item in page.Items)
            {
                var group = item.GroupId is { } groupId ? groupsById.GetValueOrDefault(groupId) : null;
                if (EmptyMaterialSlipItemRules.IsOnEmptySlip(item, group))
                {
                    found.TryAdd(item.Id, item);
                }
            }

            skip += page.Items.Count;
            if (page.Items.Count == 0 || skip >= page.TotalCount)
            {
                return;
            }
        }
    }
}
