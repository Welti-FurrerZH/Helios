using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Address.Application.Countries;
using Helios.Modules.Address.Application.Salutations;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Shared.Domain.ValueObjects;
using MediatR;

namespace Helios.Api.Integration.Invoice.Addresses;

/// <summary>
/// Adapter des Ports <see cref="IInvoiceAddressBook"/> (P-R4, Rechnung → Adresse; Entwurf Rechnung
/// 6.1): fragt das Modul Adressen nur über <see cref="ListAddressOptionsByIds"/>,
/// <see cref="ListCountryOptions"/> und <see cref="ListSalutationOptions"/> und übersetzt die
/// Einträge. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// <para>
/// Die Adressen kommen in einem Aufruf mit allen Ids (über 200 aufgeteilt; Vertrag K-2, K-6), Länder
/// und Anreden je einmal und nur, wenn eine der Adressen sie braucht. Inaktive und gelöschte Adressen
/// werden geliefert, unbekannte fehlen.
/// </para>
/// <para>
/// Der Adressblock reiht die Felder der Adresse von oben nach unten: Name, zwei Zusatzzeilen,
/// Strasse, Postfach, «PLZ Ort»; leere Zeilen fallen weg. Die Anrede einer Kontaktperson steht in
/// der Sprache der Adresse.
/// </para>
/// <para>
/// Der Port kennt kein <c>Result</c>: Ein Fehler der Abfragen ist unerwartet und bricht mit einer
/// Ausnahme ab.
/// </para>
/// </remarks>
internal sealed class InvoiceAddressBookAdapter(ISender sender) : IInvoiceAddressBook
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvoiceAddress>> GetManyAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken)
    {
        var addresses = new List<AddressOptionDto>();
        foreach (var chunk in InvoiceIntegrationIds.Chunks(addressIds))
        {
            var found = await sender.Send(new ListAddressOptionsByIds(chunk), cancellationToken);
            if (found.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(ListAddressOptionsByIds), found);
            }

            addresses.AddRange(found.Value);
        }

        if (addresses.Count == 0)
        {
            return [];
        }

        var isoByCountry = new Dictionary<Guid, string>();
        if (addresses.Exists(address => address.CountryId is not null))
        {
            var countries = await sender.Send(new ListCountryOptions(Language: null, IncludeDeleted: true), cancellationToken);
            if (countries.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(ListCountryOptions), countries);
            }

            foreach (var country in countries.Value)
            {
                isoByCountry.TryAdd(country.Id, country.IsoAlpha2);
            }
        }

        var salutations = new Dictionary<Guid, SalutationOptionDto>();
        if (addresses.Exists(address => address.Contacts.Any(contact => contact.SalutationId is not null)))
        {
            var listed = await sender.Send(new ListSalutationOptions(IncludeDeleted: true), cancellationToken);
            if (listed.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(ListSalutationOptions), listed);
            }

            foreach (var salutation in listed.Value)
            {
                salutations.TryAdd(salutation.Id, salutation);
            }
        }

        return addresses.Select(address => ToAddress(address, isoByCountry, salutations)).ToList();
    }

    private static InvoiceAddress ToAddress(
        AddressOptionDto address,
        Dictionary<Guid, string> isoByCountry,
        Dictionary<Guid, SalutationOptionDto> salutations)
    {
        var language = LanguageCode.TryParse(address.Language, out var parsed) ? parsed : LanguageCode.Default;
        var name = Join(address.FirstName, address.Name);
        string[] lines = [name, address.AddressLine1, address.AddressLine2, address.StreetAndNumber, address.PostBox, Join(address.Zip, address.City)];

        return new InvoiceAddress(
            address.Id,
            address.Number,
            name,
            lines.Where(line => !string.IsNullOrWhiteSpace(line)).Select(line => line.Trim()).ToList(),
            address.StreetAndNumber,
            address.Zip,
            address.City,
            address.CountryId is { } countryId && isoByCountry.TryGetValue(countryId, out var iso) ? iso : string.Empty,
            language.Value,
            address.Email,
            address.IsActive,
            address.IsDeleted,
            address.Contacts
                .Select(contact => new InvoiceAddressContact(
                    contact.Id,
                    contact.Number,
                    contact.SalutationId is { } salutationId && salutations.TryGetValue(salutationId, out var salutation)
                        ? salutation.NameIn(language)
                        : string.Empty,
                    Join(contact.FirstName, contact.Name),
                    contact.Email))
                .ToList())
        {
            // Nachzug N1 (zahlteil/B4): Strasse und Hausnummer getrennt, wie die Adresse sie führt.
            Street = address.Street.Trim(),
            HouseNumber = address.HouseNumber.Trim(),
        };
    }

    private static string Join(string? first, string? second) =>
        string.Join(' ', new[] { first, second }.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));
}
