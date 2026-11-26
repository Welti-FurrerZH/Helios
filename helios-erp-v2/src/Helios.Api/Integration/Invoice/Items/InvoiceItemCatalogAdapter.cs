using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Application.Prices;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;
using MediatR;

namespace Helios.Api.Integration.Invoice.Items;

/// <summary>
/// Adapter des Ports <see cref="IInvoiceItemCatalog"/> (P-R5, Rechnung → Artikel; Entwurf Rechnung
/// 6.1): Artikel gebündelt über <see cref="ListItemOptionsByIds"/> (VR-3) und
/// <see cref="ListItemOptionsByNumbers"/> (Standardpositionen, R-09), Preis über die vorhandene
/// Preisfindung <see cref="FindItemPrice"/> mit der Standardpreisliste aus
/// <see cref="GetCompanyPricingDefaults"/>. Eine Fachregel enthält er nicht: Welche Liste gilt und
/// welcher Preis am Stichtag zählt, entscheidet das Modul Artikel.
/// </summary>
/// <remarks>
/// <para>
/// Artikel in einem Aufruf mit allen Ids, über 200 aufgeteilt (Vertrag K-2, K-6); unbekannte fehlen.
/// Die Art der Preiszeile entsteht mit <see cref="PriceLineKinds.FromItemGroup"/> aus Artikelgruppe
/// und «Lagermiete», wie bei Offerte und Auftrag.
/// </para>
/// <para>
/// «Kein Preis» ist kein Fehler: Ein unbekannter Artikel und eine Preisfindung, die an einer Regel
/// scheitert (etwa eine nicht mehr vorhandene Preisliste), ergeben <c>null</c>. Jeder andere Fehler
/// ist unerwartet und bricht mit einer Ausnahme ab.
/// </para>
/// <para>
/// Der Port fragt den Preis je Artikel. Die Standardpreisliste eines Bereichs liest der Adapter
/// deshalb nur einmal je Geltungsbereich (Anfrage) und hält sie fest, statt sie je Position neu zu
/// lesen (Vertrag K-2).
/// </para>
/// </remarks>
internal sealed class InvoiceItemCatalogAdapter(ISender sender) : IInvoiceItemCatalog
{
    private readonly Dictionary<Guid, CompanyPricingDefaultsDto> _defaultsByDepartment = [];
    private CompanyPricingDefaultsDto? _defaultsWithoutDepartment;

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvoiceItem>> GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken)
    {
        var result = new List<InvoiceItem>();
        foreach (var chunk in InvoiceIntegrationIds.Chunks(itemIds))
        {
            var items = await sender.Send(new ListItemOptionsByIds(chunk, language), cancellationToken);
            if (items.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(ListItemOptionsByIds), items);
            }

            result.AddRange(items.Value.Select(ToItem));
        }

        return result;
    }

    /// <inheritdoc />
    /// <remarks>Standardpositionen je Bereich (R-09) über <see cref="ListItemOptionsByNumbers"/>; über 200 Nummern aufgeteilt.</remarks>
    public async Task<IReadOnlyList<InvoiceItem>> FindByNumbersAsync(
        IReadOnlyCollection<string> itemNumbers,
        string language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemNumbers);

        var wanted = itemNumbers
            .Where(number => !string.IsNullOrWhiteSpace(number))
            .Select(number => number.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var result = new List<InvoiceItem>();
        foreach (var chunk in wanted.Chunk(InvoiceIntegrationIds.MaxIds))
        {
            var items = await sender.Send(new ListItemOptionsByNumbers(chunk, language), cancellationToken);
            if (items.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(ListItemOptionsByNumbers), items);
            }

            result.AddRange(items.Value.Select(ToItem));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<decimal?> FindPriceAsync(InvoicePriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var defaults = await DefaultsAsync(request.DepartmentId, cancellationToken);
        var quote = await sender.Send(
            new FindItemPrice(
                request.ItemId,
                request.Date,
                request.Quantity,
                PriceListId: request.PriceListId,
                FallbackPriceListId: defaults.FallbackPriceListId,
                FallbackPriceListLegacyId: defaults.FallbackPriceListLegacyId),
            cancellationToken);
        if (quote.IsSuccess)
        {
            return quote.Value.HasPrice ? quote.Value.UnitPrice : null;
        }

        return quote.HasError<NotFoundError>() || quote.HasError<BusinessRuleError>()
            ? null
            : throw InvoiceIntegrationFailure.Of(nameof(FindItemPrice), quote);
    }

    /// <summary>Die Vorgaben der Preisliste des Bereichs, einmal je Geltungsbereich gelesen.</summary>
    private async Task<CompanyPricingDefaultsDto> DefaultsAsync(Guid? departmentId, CancellationToken cancellationToken)
    {
        var key = departmentId is { } id && id != Guid.Empty ? id : (Guid?)null;
        var known = key is { } department ? _defaultsByDepartment.GetValueOrDefault(department) : _defaultsWithoutDepartment;
        if (known is not null)
        {
            return known;
        }

        var defaults = await sender.Send(new GetCompanyPricingDefaults(key), cancellationToken);
        if (defaults.IsFailed)
        {
            throw InvoiceIntegrationFailure.Of(nameof(GetCompanyPricingDefaults), defaults);
        }

        if (key is { } wanted)
        {
            _defaultsByDepartment[wanted] = defaults.Value;
        }
        else
        {
            _defaultsWithoutDepartment = defaults.Value;
        }

        return defaults.Value;
    }

    private static InvoiceItem ToItem(ItemOptionDto item) =>
        new(
            item.Id,
            item.Number,
            item.Name,
            item.UnitNumber,
            PriceLineKinds.FromItemGroup(item.GroupTypeNumber, item.IsWarehouseRent),
            item.LedgerAccountDomesticId,
            item.IsDiscountAllowed,
            item.IsFlatPrice,
            item.IsOverwritable,
            item.IsHelperItem,
            item.IsActive,
            // R-82: Mindestmenge der Mietposition in Serie und Einzelrechnung (Befund serie/B4).
            item.MinQuantity);
}
