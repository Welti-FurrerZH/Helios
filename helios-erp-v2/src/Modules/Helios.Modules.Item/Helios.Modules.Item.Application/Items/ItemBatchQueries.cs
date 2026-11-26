using FluentResults;
using Helios.Modules.Item.Application.Prices;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Application.Items;

// Gebündelte Abfragen der Artikel für Belege mit vielen Positionen (Entwurf Rechnung 6.3, VR-3;
// Vertrag K-2: nie je Zeile; K-6: höchstens 200 Ids je Aufruf):
//
//   var items  = await sender.Send(new ListItemOptionsByIds(itemIds, "fr"), cancellationToken);
//   var byNo   = await sender.Send(new ListItemOptionsByNumbers(["D-100", "M-200"], "fr"), cancellationToken);
//   var prices = await sender.Send(new FindItemPrices(itemIds, date, PriceListId: listId, FallbackPriceListId: standardId), cancellationToken);
//   var byFunction = await sender.Send(new ListServiceItemsByFunctions(functionIds), cancellationToken);
//
// Jede Abfrage liest in einem Zugriff je Tabelle (IItemBatchReader) und setzt wie die Artikelsuche
// nur eine Anmeldung voraus, nicht das Leserecht der Maske «Artikel».

/// <summary>
/// Gebündelter Lesezugriff auf Artikel und ihre Preise. Nur Zeilen des aktuellen Mandanten, nur
/// nicht gelöschte; ohne Verfolgung.
/// </summary>
public interface IItemBatchReader
{
    /// <summary>Die Artikel mit diesen Ids in einer Abfrage; unbekannte fehlen.</summary>
    Task<IReadOnlyList<ItemDefinition>> ListByIdsAsync(IReadOnlyCollection<ItemId> ids, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die Artikel mit diesen Artikelnummern (genauer Vergleich) in einer Abfrage über den Index
    /// (Mandant, Nummer); unbekannte fehlen. Eine Nummer kann mehrere Artikel treffen.
    /// </summary>
    Task<IReadOnlyList<ItemDefinition>> ListByNumbersAsync(IReadOnlyCollection<string> numbers, CancellationToken cancellationToken = default);

    /// <summary>Die Preise dieser Artikel über alle Perioden in einer Abfrage (Index Mandant, Artikel).</summary>
    Task<IReadOnlyList<ItemPrice>> ListPricesByItemsAsync(IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die aktiven Artikel, die eine dieser Funktionen als Funktion des Mitarbeiters oder als
    /// Fahrzeugtyp tragen; nach Artikelnummer, dann Id.
    /// </summary>
    Task<IReadOnlyList<ItemDefinition>> ListActiveByFunctionsAsync(IReadOnlyCollection<Guid> functionIds, CancellationToken cancellationToken = default);
}

/// <summary>Grenzen und Meldungen der gebündelten Abfragen.</summary>
public static class ItemBatchLimits
{
    /// <summary>Obergrenze der Ids je Aufruf (Vertrag 2.1, K-6).</summary>
    public const int MaxIds = 200;

    public const string TooManyIdsMessage = "Es sind höchstens 200 Ids je Abfrage erlaubt; grössere Mengen bitte aufteilen.";

    internal static ValidationError TooManyIds(string property, int count) => new(property, TooManyIdsMessage, count);
}

/// <summary>
/// Die Artikel mit diesen Ids als Einträge der Auswahl (wie <see cref="GetItemOption"/>), gebündelt.
/// Die Antwort folgt der Reihenfolge der Anfrage, jede Id einmal; unbekannte Ids (auch die leere Id,
/// gelöschte Artikel und Artikel anderer Mandanten) fehlen. Inaktive Artikel werden geliefert.
/// </summary>
/// <param name="Ids">Höchstens <see cref="ItemBatchLimits.MaxIds"/> Ids, doppelte mitgezählt.</param>
/// <param name="Language">
/// Sprache von Bezeichnung und Beschreibung (de, fr, it, en); ohne Angabe oder bei einer unbekannten
/// Sprache Deutsch. Ist ein Text in der Sprache nicht erfasst, gilt für dieses Feld der deutsche.
/// </param>
public sealed record ListItemOptionsByIds(IReadOnlyList<Guid> Ids, string? Language = null) : IQuery<IReadOnlyList<ItemOptionDto>>;

public sealed class ListItemOptionsByIdsHandler(
    IItemBatchReader reader,
    IItemGroupRepository groups,
    ICurrentUser currentUser)
    : IQueryHandler<ListItemOptionsByIds, IReadOnlyList<ItemOptionDto>>
{
    public async Task<Result<IReadOnlyList<ItemOptionDto>>> Handle(ListItemOptionsByIds query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<ItemOptionDto>>(new UnauthorizedError());
        }

        var ids = query.Ids ?? [];
        if (ids.Count > ItemBatchLimits.MaxIds)
        {
            return Result.Fail<IReadOnlyList<ItemOptionDto>>(ItemBatchLimits.TooManyIds(nameof(ListItemOptionsByIds.Ids), ids.Count));
        }

        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<ItemOptionDto>>([]);
        }

        var found = (await reader.ListByIdsAsync(wanted.Select(ItemId.From).ToList(), cancellationToken))
            .ToDictionary(item => item.Id.Value);

        // Die Art des Artikels steht an seiner Gruppe; die wenigen Gruppen kommen in einem Zugriff.
        var groupsById = new Dictionary<ItemGroupId, ItemGroup>();
        if (found.Values.Any(item => item.GroupId is not null))
        {
            foreach (var group in await groups.ListAsync(cancellationToken))
            {
                groupsById[group.Id] = group;
            }
        }

        var language = ItemSupport.LanguageOrDefault(query.Language);
        IReadOnlyList<ItemOptionDto> result = wanted
            .Where(found.ContainsKey)
            .Select(id => found[id].ToOption(groupsById, language))
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>
/// Die Artikel mit diesen Artikelnummern als Einträge der Auswahl, gebündelt (Entwurf Rechnung R-09:
/// Standardpositionen je Bereich aus den Einstellungen). Verglichen wird die ganze Nummer ohne Rand,
/// Gross- und Kleinschreibung zählen. Die Antwort folgt der Reihenfolge der Anfrage, trifft eine
/// Nummer mehrere Artikel, nach Id; unbekannte Nummern, gelöschte Artikel und Artikel anderer
/// Mandanten fehlen. Inaktive Artikel werden geliefert.
/// </summary>
/// <param name="Numbers">Höchstens <see cref="ItemBatchLimits.MaxIds"/> Nummern, doppelte mitgezählt.</param>
/// <param name="Language">Sprache von Bezeichnung und Beschreibung wie bei <see cref="ListItemOptionsByIds"/>.</param>
public sealed record ListItemOptionsByNumbers(IReadOnlyList<string> Numbers, string? Language = null) : IQuery<IReadOnlyList<ItemOptionDto>>;

public sealed class ListItemOptionsByNumbersHandler(
    IItemBatchReader reader,
    IItemGroupRepository groups,
    ICurrentUser currentUser)
    : IQueryHandler<ListItemOptionsByNumbers, IReadOnlyList<ItemOptionDto>>
{
    public async Task<Result<IReadOnlyList<ItemOptionDto>>> Handle(ListItemOptionsByNumbers query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<ItemOptionDto>>(new UnauthorizedError());
        }

        var numbers = query.Numbers ?? [];
        if (numbers.Count > ItemBatchLimits.MaxIds)
        {
            return Result.Fail<IReadOnlyList<ItemOptionDto>>(ItemBatchLimits.TooManyIds(nameof(ListItemOptionsByNumbers.Numbers), numbers.Count));
        }

        var wanted = numbers
            .Where(number => !string.IsNullOrWhiteSpace(number))
            .Select(number => number.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<ItemOptionDto>>([]);
        }

        var found = (await reader.ListByNumbersAsync(wanted, cancellationToken))
            .Where(item => !item.IsDeleted)
            .ToLookup(item => item.Number, StringComparer.Ordinal);

        var groupsById = new Dictionary<ItemGroupId, ItemGroup>();
        if (wanted.Exists(number => found[number].Any(item => item.GroupId is not null)))
        {
            foreach (var group in await groups.ListAsync(cancellationToken))
            {
                groupsById[group.Id] = group;
            }
        }

        var language = ItemSupport.LanguageOrDefault(query.Language);
        IReadOnlyList<ItemOptionDto> result = wanted
            .SelectMany(number => found[number].OrderBy(item => item.Id.Value))
            .Select(item => item.ToOption(groupsById, language))
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>Preis eines Artikels aus der gebündelten Preisfindung.</summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="HasPrice">Eine der beiden Preislisten führt am Stichtag einen Preis.</param>
/// <param name="UnitPrice">Preis je Einheit in Hauswährung; 0 ohne Preis.</param>
/// <param name="Source">Herkunft wie bei <see cref="FindItemPrice"/>: Preisliste, Standardpreisliste oder keine.</param>
/// <param name="PriceListId">Preisliste, aus der der Preis stammt.</param>
public sealed record ItemPriceQuoteDto(Guid ItemId, bool HasPrice, decimal UnitPrice, string Source, Guid? PriceListId);

/// <summary>
/// Preisfindung für mehrere Artikel am selben Stichtag mit denselben Preislisten, Menge 1, in
/// Hauswährung: dieselbe Regel wie <see cref="FindItemPrice"/> (Preisliste, sonst Standardpreisliste),
/// aber ein Zugriff für alle Artikel. Die Antwort folgt der Reihenfolge der Anfrage, jede Id einmal;
/// unbekannte Artikel fehlen, Artikel ohne Preis tragen <c>HasPrice = false</c>.
/// </summary>
/// <param name="ItemIds">Höchstens <see cref="ItemBatchLimits.MaxIds"/> Ids, doppelte mitgezählt.</param>
/// <param name="Date">Stichtag.</param>
/// <param name="PriceListId">Preisliste des Belegs.</param>
/// <param name="PriceListLegacyId">Dieselbe Preisliste über den Schlüssel des Altsystems.</param>
/// <param name="FallbackPriceListId">Standardpreisliste.</param>
/// <param name="FallbackPriceListLegacyId">Dieselbe Standardpreisliste über den Schlüssel des Altsystems.</param>
public sealed record FindItemPrices(
    IReadOnlyList<Guid> ItemIds,
    DateOnly Date,
    Guid? PriceListId = null,
    int? PriceListLegacyId = null,
    Guid? FallbackPriceListId = null,
    int? FallbackPriceListLegacyId = null) : IQuery<IReadOnlyList<ItemPriceQuoteDto>>;

public sealed class FindItemPricesHandler(
    IItemBatchReader reader,
    IPriceListRepository lists,
    IPriceListPeriodRepository periods,
    ICurrentUser currentUser)
    : IQueryHandler<FindItemPrices, IReadOnlyList<ItemPriceQuoteDto>>
{
    public async Task<Result<IReadOnlyList<ItemPriceQuoteDto>>> Handle(FindItemPrices query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<ItemPriceQuoteDto>>(new UnauthorizedError());
        }

        if (query.Date == default)
        {
            return Result.Fail<IReadOnlyList<ItemPriceQuoteDto>>(ItemPriceSupport.Rule(FindItemPriceHandler.DateRequiredRule, "Der Stichtag ist erforderlich."));
        }

        var ids = query.ItemIds ?? [];
        if (ids.Count > ItemBatchLimits.MaxIds)
        {
            return Result.Fail<IReadOnlyList<ItemPriceQuoteDto>>(ItemBatchLimits.TooManyIds(nameof(FindItemPrices.ItemIds), ids.Count));
        }

        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<ItemPriceQuoteDto>>([]);
        }

        var (list, listMissing) = await ResolveAsync(query.PriceListId, query.PriceListLegacyId, cancellationToken);
        if (listMissing)
        {
            return Result.Fail<IReadOnlyList<ItemPriceQuoteDto>>(ItemPriceSupport.Rule(
                ItemPriceSupport.PriceListNotFoundRule, "Die Preisliste ist nicht (mehr) vorhanden."));
        }

        var (fallback, fallbackMissing) = await ResolveAsync(query.FallbackPriceListId, query.FallbackPriceListLegacyId, cancellationToken);
        if (fallbackMissing)
        {
            return Result.Fail<IReadOnlyList<ItemPriceQuoteDto>>(ItemPriceSupport.Rule(
                ItemPriceSupport.PriceListNotFoundRule, "Die Standardpreisliste ist nicht (mehr) vorhanden."));
        }

        var itemIds = wanted.Select(ItemId.From).ToList();
        var known = (await reader.ListByIdsAsync(itemIds, cancellationToken)).Select(item => item.Id).ToHashSet();

        // Nur Preise in nicht gelöschten Perioden zählen; das Repository liefert keine gelöschten.
        var periodsById = (await periods.ListAsync(cancellationToken)).ToDictionary(period => period.Id);
        var candidates = (await reader.ListPricesByItemsAsync(itemIds, cancellationToken))
            .Where(price => periodsById.ContainsKey(price.PeriodId))
            .ToLookup(
                price => price.ItemId,
                price =>
                {
                    var period = periodsById[price.PeriodId];
                    return new PriceCandidate(period.PriceListId, period.Id, period.ValidFrom, period.ValidTo, price.Price);
                });

        var request = new PriceRequest { Date = query.Date, PriceListId = list?.Id, FallbackPriceListId = fallback?.Id };
        var result = new List<ItemPriceQuoteDto>(wanted.Count);
        try
        {
            foreach (var itemId in itemIds.Where(known.Contains))
            {
                var quote = PriceFinder.Find(request, candidates[itemId]);
                result.Add(new ItemPriceQuoteDto(itemId.Value, quote.HasPrice, quote.UnitPrice, quote.Source.ToText(), quote.PriceListId?.Value));
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail<IReadOnlyList<ItemPriceQuoteDto>>(BusinessRuleError.FromException(exception));
        }

        return Result.Ok<IReadOnlyList<ItemPriceQuoteDto>>(result);
    }

    /// <summary>
    /// Die Preisliste zur Id oder zum Schlüssel des Altsystems. <c>Missing</c> ist gesetzt, wenn eine
    /// Liste verlangt, aber nicht gefunden wurde.
    /// </summary>
    private async Task<(PriceList? List, bool Missing)> ResolveAsync(Guid? id, int? legacyId, CancellationToken cancellationToken)
    {
        if (id is { } listId && listId != Guid.Empty)
        {
            var list = await lists.GetByIdAsync(PriceListId.From(listId), cancellationToken);
            return (list, list is null);
        }

        if (legacyId is > 0)
        {
            var list = await lists.FindByLegacyIdAsync(legacyId.Value, cancellationToken);
            return (list, list is null);
        }

        return (null, false);
    }
}

/// <summary>Der Artikel, mit dem die Stunden einer Funktion verrechnet werden.</summary>
/// <param name="FunctionId">Funktion des Mitarbeiters oder Fahrzeugtyp.</param>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="IsVehicleFunction">Der Artikel trägt die Funktion als Fahrzeugtyp.</param>
public sealed record FunctionServiceItemDto(Guid FunctionId, Guid ItemId, bool IsVehicleFunction);

/// <summary>
/// Je Funktion der Artikel, mit dem rückgemeldete Stunden dieser Funktion verrechnet werden (Entwurf
/// Rückmeldung 6.6; Entwurf Rechnung R-20, Stufe 1): der erste aktive Artikel – nach Artikelnummer,
/// dann Id –, der die Funktion als einzige trägt, zuerst als Funktion des Mitarbeiters, sonst als
/// Fahrzeugtyp (<c>usp_INVOv2_InitInvoiceMakeServiceItem.sql:221-250</c>: <c>TOP 1 … ORDER BY
/// intItemID</c>; die Artikelnummer ersetzt den Schlüssel des Altsystems). Funktionen ohne solchen
/// Artikel fehlen in der Antwort.
/// </summary>
/// <remarks>
/// Artikel mit zwei Funktionen (z. B. Fahrzeug mit Fahrer) führt das Original zusammen, indem es
/// Ist-Zeilen gleicher Stundenzahl paart (<c>:161-176</c>, <c>:330-420</c>). Das ist hier nicht
/// nachgebaut: Solche Artikel liefert die Abfrage nicht; die Rechnung nimmt für sie die
/// Auftragsposition (R-20, Stufe 5).
/// </remarks>
/// <param name="FunctionIds">Höchstens <see cref="ItemBatchLimits.MaxIds"/> Ids, doppelte mitgezählt.</param>
public sealed record ListServiceItemsByFunctions(IReadOnlyList<Guid> FunctionIds) : IQuery<IReadOnlyList<FunctionServiceItemDto>>;

public sealed class ListServiceItemsByFunctionsHandler(IItemBatchReader reader, ICurrentUser currentUser)
    : IQueryHandler<ListServiceItemsByFunctions, IReadOnlyList<FunctionServiceItemDto>>
{
    public async Task<Result<IReadOnlyList<FunctionServiceItemDto>>> Handle(ListServiceItemsByFunctions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<FunctionServiceItemDto>>(new UnauthorizedError());
        }

        var ids = query.FunctionIds ?? [];
        if (ids.Count > ItemBatchLimits.MaxIds)
        {
            return Result.Fail<IReadOnlyList<FunctionServiceItemDto>>(ItemBatchLimits.TooManyIds(nameof(ListServiceItemsByFunctions.FunctionIds), ids.Count));
        }

        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<FunctionServiceItemDto>>([]);
        }

        var items = await reader.ListActiveByFunctionsAsync(wanted, cancellationToken);
        return Result.Ok(Choose(wanted, items));
    }

    /// <summary>Die Auswahl je Funktion; rein, damit sie sich ohne Speicher prüfen lässt.</summary>
    internal static IReadOnlyList<FunctionServiceItemDto> Choose(IReadOnlyList<Guid> functionIds, IReadOnlyList<ItemDefinition> items)
    {
        var ordered = items
            .Where(item => item.IsActive && !item.IsDeleted)
            .OrderBy(item => item.Number, StringComparer.Ordinal)
            .ThenBy(item => item.Id.Value)
            .ToList();

        var result = new List<FunctionServiceItemDto>();
        foreach (var functionId in functionIds)
        {
            var asEmployee = ordered.FirstOrDefault(item => item.EmployeeFunctionId == functionId && item.VehicleFunctionId is null);
            if (asEmployee is not null)
            {
                result.Add(new FunctionServiceItemDto(functionId, asEmployee.Id.Value, IsVehicleFunction: false));
                continue;
            }

            var asVehicle = ordered.FirstOrDefault(item => item.VehicleFunctionId == functionId && item.EmployeeFunctionId is null);
            if (asVehicle is not null)
            {
                result.Add(new FunctionServiceItemDto(functionId, asVehicle.Id.Value, IsVehicleFunction: true));
            }
        }

        return result;
    }
}
