using FluentResults;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Address.Application.Countries;
using Helios.Modules.Address.Application.Salutations;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Shared.Domain.ValueObjects;
using MediatR;

namespace Helios.Api.Integration.Quotation.OfferPrinting;

/// <summary>
/// Adapter des Ports <see cref="IOfferAddressBook"/> (Offerte → Adressen, Kunden; Geschäftskern-Vertrag
/// M-4): Adresse mit Kontaktpersonen über <see cref="GetAddressOption"/>, Anreden in einem Aufruf über
/// <see cref="ListSalutationOptions"/>, Land über <see cref="GetCountryOption"/>, Ländernamen über
/// <see cref="ListCountryOptions"/>, Kundennummer über <see cref="GetCustomerOption"/>. Die Texte
/// stehen in der verlangten Sprache, ersatzweise Deutsch (wie die Optionen des Anbieters sie liefern).
/// </summary>
internal sealed class OfferAddressBookAdapter(ISender sender) : IOfferAddressBook
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<OfferAddressEntry?>> GetAddressAsync(Guid addressId, Guid? contactId, string language, CancellationToken cancellationToken)
    {
        var found = await sender.Send(new GetAddressOption(addressId), cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail<OfferAddressEntry?>(found.Errors);
        }

        var address = found.Value;
        var code = LanguageCode.TryParse(language, out var parsed) ? parsed : LanguageCode.Default;
        var contact = contactId is { } wantedContact
            ? address.Contacts.FirstOrDefault(candidate => candidate.Id == wantedContact)
            : null;

        IReadOnlyList<SalutationOptionDto> salutations = [];
        if (address.SalutationId is not null || contact?.SalutationId is not null)
        {
            var listed = await sender.Send(new ListSalutationOptions(IncludeDeleted: true), cancellationToken);
            if (listed.IsFailed)
            {
                return Result.Fail<OfferAddressEntry?>(listed.Errors);
            }

            salutations = listed.Value;
        }

        var (countryCode, countryName) = ("", "");
        if (address.CountryId is { } countryId)
        {
            var country = await sender.Send(new GetCountryOption(countryId, code.Value), cancellationToken);
            if (country.IsFailed)
            {
                return Result.Fail<OfferAddressEntry?>(country.Errors);
            }

            (countryCode, countryName) = (country.Value.IsoAlpha2, country.Value.Name);
        }

        var addressSalutation = Find(salutations, address.SalutationId);
        OfferAddressContact? contactEntry = null;
        if (contact is not null)
        {
            var contactSalutation = Find(salutations, contact.SalutationId);
            contactEntry = new OfferAddressContact(
                contact.Id,
                contactSalutation?.NameIn(code) ?? "",
                contactSalutation?.LetterFormIn(code) ?? "",
                contactSalutation?.IsImpersonal ?? false,
                contact.Title,
                contact.Name,
                contact.FirstName,
                contact.Department,
                contact.Phone,
                contact.Mobile,
                contact.Email);
        }

        return Result.Ok<OfferAddressEntry?>(new OfferAddressEntry(
            address.Id,
            addressSalutation?.NameIn(code) ?? "",
            addressSalutation?.LetterFormIn(code) ?? "",
            addressSalutation?.IsImpersonal ?? false,
            address.Title,
            address.Name,
            address.FirstName,
            address.AddressLine1,
            address.AddressLine2,
            address.StreetAndNumber,
            address.PostBox,
            address.Zip,
            address.City,
            countryCode,
            countryName,
            address.Language,
            address.Phone,
            address.Mobile,
            address.Email,
            contactEntry));
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> GetCountryNamesAsync(
        IReadOnlyCollection<Guid> countryIds,
        string language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(countryIds);
        if (countryIds.Count == 0)
        {
            return Result.Ok<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
        }

        var code = LanguageCode.TryParse(language, out var parsed) ? parsed : LanguageCode.Default;
        var countries = await sender.Send(new ListCountryOptions(code.Value, IncludeDeleted: true), cancellationToken);
        if (countries.IsFailed)
        {
            return Result.Fail<IReadOnlyDictionary<Guid, string>>(countries.Errors);
        }

        var wanted = countryIds.ToHashSet();
        var names = new Dictionary<Guid, string>();
        foreach (var country in countries.Value.Where(country => wanted.Contains(country.Id)))
        {
            names.TryAdd(country.Id, country.Name);
        }

        return Result.Ok<IReadOnlyDictionary<Guid, string>>(names);
    }

    /// <inheritdoc />
    public async Task<Result<int?>> GetCustomerNumberAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var customer = await sender.Send(new GetCustomerOption(customerId), cancellationToken);
        return customer.IsFailed
            ? Result.Fail<int?>(customer.Errors)
            : Result.Ok<int?>(customer.Value.Number);
    }

    private static SalutationOptionDto? Find(IReadOnlyList<SalutationOptionDto> salutations, Guid? id) =>
        id is { } wanted ? salutations.FirstOrDefault(salutation => salutation.Id == wanted) : null;
}
