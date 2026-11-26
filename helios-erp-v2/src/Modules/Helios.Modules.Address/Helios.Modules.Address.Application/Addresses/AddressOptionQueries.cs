using FluentResults;
using Helios.Modules.Address.Domain.Addresses;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Address.Application.Addresses;

// Lesezugriff für andere Masken und Module (Kunde, Mitarbeiter, Offerte, Auftrag, Rechnung):
//
//   var found   = await sender.Send(new SearchAddressOptions("muster zürich"), cancellationToken);
//   var agents  = await sender.Send(new SearchAddressOptions(null, AddressRole.Agent), cancellationToken);
//   var address = await sender.Send(new GetAddressOption(addressId), cancellationToken);   // mit Kontaktpersonen
//   var names   = await sender.Send(new ListAddressOptionsByIds(addressIds), cancellationToken);   // höchstens 200 Ids
//
// Im Altsystem laden die Masken «Kunde», «Offerte», «Auftrag» und «Rechnung» die Adressen über
// usp_COMM_GetAddressFormated, unabhängig vom Recht auf die Maske «Adresse». Die Abfragen hier
// verlangen deshalb nur eine Anmeldung. Sie liefern nie alle Adressen, sondern die ersten
// Treffer einer Suche: Die Tabelle ist gross (im Altsystem über 70 000 Zeilen).

/// <summary>Rolle einer Adresse, nach der andere Masken die Auswahl einschränken.</summary>
public enum AddressRole
{
    /// <summary>Keine Einschränkung.</summary>
    Any = 0,

    /// <summary>«Agent» (Altsystem: <c>IsAgent</c>).</summary>
    Agent = 1,

    /// <summary>«Reederei» (Altsystem: <c>IsShipper</c>).</summary>
    ShippingCompany = 2,

    /// <summary>«Reinigungsfirma» (Altsystem: <c>IsCleaning</c>).</summary>
    CleaningCompany = 3,

    /// <summary>«Fluglinie» (Altsystem: <c>IsAirline</c>).</summary>
    Airline = 4,

    /// <summary>«Kreditor» (Altsystem: <c>IsCreditor</c>).</summary>
    Creditor = 5,
}

/// <summary>
/// Sucht Adressen für die Auswahl in anderen Masken, sortiert nach Name, Vorname und
/// Adressnummer. Gelöschte Adressen erscheinen nie.
/// </summary>
/// <param name="Search">
/// Freie Suche: Jedes Wort muss in Name, Vorname, Kurzname, Ort oder Postleitzahl vorkommen
/// oder der Adressnummer entsprechen. Ohne Angabe die ersten Adressen nach dem Namen.
/// </param>
/// <param name="Role">Nur Adressen mit dieser Rolle.</param>
/// <param name="IncludeInactive">Auch Adressen ohne das Kennzeichen «Aktiv» liefern.</param>
/// <param name="Take">Anzahl Treffer; höchstens <see cref="SearchAddressOptions.MaxTake"/>.</param>
public sealed record SearchAddressOptions(
    string? Search = null,
    AddressRole Role = AddressRole.Any,
    bool IncludeInactive = false,
    int Take = SearchAddressOptions.DefaultTake) : IQuery<IReadOnlyList<AddressOptionDto>>
{
    public const int DefaultTake = 25;

    public const int MaxTake = 100;
}

public sealed class SearchAddressOptionsHandler(
    IAddressEntryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<SearchAddressOptions, IReadOnlyList<AddressOptionDto>>
{
    public async Task<Result<IReadOnlyList<AddressOptionDto>>> Handle(SearchAddressOptions query, CancellationToken cancellationToken)
    {
        var signedIn = AddressSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var criteria = new AddressSearchCriteria
        {
            Text = query.Search,
            IsActive = query.IncludeInactive ? null : true,
            IsAgent = query.Role == AddressRole.Agent ? true : null,
            IsShippingCompany = query.Role == AddressRole.ShippingCompany ? true : null,
            IsCleaningCompany = query.Role == AddressRole.CleaningCompany ? true : null,
            IsAirline = query.Role == AddressRole.Airline ? true : null,
            IsCreditor = query.Role == AddressRole.Creditor ? true : null,
        };

        var take = query.Take < 1 ? SearchAddressOptions.DefaultTake : Math.Min(query.Take, SearchAddressOptions.MaxTake);
        var found = await repository.SearchAsync(criteria, 0, take, cancellationToken);

        IReadOnlyList<AddressOptionDto> result = found.Items
            .Select(address => address.ToOptionDto(withContacts: false))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Eine Adresse anhand ihrer Id mit ihren Kontaktpersonen, auch wenn sie inzwischen gelöscht
/// ist (<see cref="AddressOptionDto.IsDeleted"/>): Kunde und Dokumente zeigen sie weiterhin.
/// </summary>
public sealed record GetAddressOption(Guid Id) : IQuery<AddressOptionDto>;

public sealed class GetAddressOptionHandler(
    IAddressEntryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetAddressOption, AddressOptionDto>
{
    public async Task<Result<AddressOptionDto>> Handle(GetAddressOption query, CancellationToken cancellationToken)
    {
        var signedIn = AddressSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var address = await repository.FindIncludingDeletedAsync(AddressEntryId.From(query.Id), cancellationToken);
        return address is null
            ? Result.Fail<AddressOptionDto>(AddressSupport.AddressNotFound(query.Id))
            : Result.Ok(address.ToOptionDto(withContacts: true));
    }
}

/// <summary>
/// Mehrere Adressen anhand ihrer Ids in einem einzigen Datenbankzugriff: Andere Module holen
/// damit die Adressen für ihre eigenen Listen gebündelt statt je Zeile (Vertrag 2.1, K-2).
/// Geliefert werden auch inaktive und gelöschte Adressen (<see cref="AddressOptionDto.IsDeleted"/>),
/// ohne Kontaktpersonen (dafür <see cref="GetAddressOption"/>).
/// </summary>
/// <remarks>
/// Jede gefundene Adresse erscheint genau einmal, in der Reihenfolge ihres ersten Vorkommens in
/// der Anfrage. Unbekannte Ids (auch die leere Id und Adressen anderer Mandanten) fehlen in der
/// Antwort, ohne Fehler: Was der Aufrufer nicht erhält, gibt es nicht (K-4). Eine leere Liste
/// ergibt eine leere Antwort ohne Datenbankzugriff.
/// </remarks>
/// <param name="Ids">
/// Höchstens <see cref="ListAddressOptionsByIds.MaxIds"/> Ids, doppelte mitgezählt; grössere
/// Mengen teilt der Aufrufer auf (K-6).
/// </param>
public sealed record ListAddressOptionsByIds(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<AddressOptionDto>>
{
    /// <summary>Obergrenze der Ids je Aufruf (Vertrag 2.1, K-6).</summary>
    public const int MaxIds = 200;
}

public sealed class ListAddressOptionsByIdsHandler(
    IAddressEntryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListAddressOptionsByIds, IReadOnlyList<AddressOptionDto>>
{
    public async Task<Result<IReadOnlyList<AddressOptionDto>>> Handle(ListAddressOptionsByIds query, CancellationToken cancellationToken)
    {
        var signedIn = AddressSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var ids = query.Ids ?? [];
        if (ids.Count > ListAddressOptionsByIds.MaxIds)
        {
            return Result.Fail<IReadOnlyList<AddressOptionDto>>(new ValidationError(
                nameof(ListAddressOptionsByIds.Ids),
                $"Es sind höchstens {ListAddressOptionsByIds.MaxIds} Ids je Abfrage erlaubt; grössere Mengen bitte aufteilen.",
                ids.Count));
        }

        // Jede Id einmal, in der Reihenfolge der Anfrage; ohne Ids kein Datenbankzugriff.
        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<AddressOptionDto>>([]);
        }

        var found = await repository.ListByIdsIncludingDeletedAsync(
            wanted.Select(AddressEntryId.From).ToList(),
            cancellationToken);
        var byId = new Dictionary<Guid, AddressEntry>(found.Count);
        foreach (var address in found)
        {
            byId.TryAdd(address.Id.Value, address);
        }

        IReadOnlyList<AddressOptionDto> result = wanted
            .Where(byId.ContainsKey)
            .Select(id => byId[id].ToOptionDto(withContacts: false))
            .ToList();

        return Result.Ok(result);
    }
}
