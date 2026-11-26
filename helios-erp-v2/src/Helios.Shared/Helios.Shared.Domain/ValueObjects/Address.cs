using System.Text;
using System.Text.RegularExpressions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Domain.ValueObjects;

/// <summary>
/// Postalische Adresse als Value Object. Nicht zu verwechseln mit der Entität
/// des Adress-Moduls – dieses Objekt beschreibt lediglich einen unveränderlichen
/// Adresswert (z. B. Be- oder Entladeort eines Umzugsauftrags).
/// </summary>
public sealed partial record Address
{
    private Address(
        string street,
        string? streetNumber,
        string postalCode,
        string city,
        string? region,
        CountryCode country)
    {
        Street = street;
        StreetNumber = streetNumber;
        PostalCode = postalCode;
        City = city;
        Region = region;
        Country = country;
    }

    /// <summary>Strassenname.</summary>
    public string Street { get; }

    /// <summary>Hausnummer, sofern bekannt.</summary>
    public string? StreetNumber { get; }

    /// <summary>Postleitzahl.</summary>
    public string PostalCode { get; }

    /// <summary>Ort.</summary>
    public string City { get; }

    /// <summary>Kanton, Region oder Bundesland, sofern relevant.</summary>
    public string? Region { get; }

    /// <summary>Land der Adresse.</summary>
    public CountryCode Country { get; }

    /// <summary>Strasse inklusive Hausnummer.</summary>
    public string StreetLine =>
        string.IsNullOrWhiteSpace(StreetNumber) ? Street : $"{Street} {StreetNumber}";

    /// <summary>Adresse als einzeilige Darstellung im schweizerischen Format.</summary>
    public string FormattedSingleLine
    {
        get
        {
            var parts = new List<string> { StreetLine, $"{PostalCode} {City}" };

            if (!Country.IsSwitzerland)
            {
                parts.Add(Country.Value);
            }

            return string.Join(", ", parts);
        }
    }

    /// <summary>Adresse als mehrzeilige Darstellung im schweizerischen Format.</summary>
    public string FormattedMultiLine
    {
        get
        {
            var builder = new StringBuilder();
            builder.AppendLine(StreetLine);
            builder.Append(PostalCode).Append(' ').Append(City);

            if (!Country.IsSwitzerland)
            {
                builder.AppendLine();
                builder.Append(Country.Value);
            }

            return builder.ToString();
        }
    }

    /// <summary>Erzeugt eine validierte Adresse.</summary>
    /// <param name="street">Strassenname (Pflicht).</param>
    /// <param name="postalCode">Postleitzahl (Pflicht).</param>
    /// <param name="city">Ort (Pflicht).</param>
    /// <param name="country">Land.</param>
    /// <param name="streetNumber">Hausnummer (optional).</param>
    /// <param name="region">Kanton/Region (optional).</param>
    /// <returns>Die Adresse.</returns>
    /// <exception cref="InvalidValueObjectException">Bei fehlenden oder ungültigen Angaben.</exception>
    public static Address Create(
        string? street,
        string? postalCode,
        string? city,
        CountryCode country,
        string? streetNumber = null,
        string? region = null)
    {
        if (string.IsNullOrWhiteSpace(street))
        {
            throw new InvalidValueObjectException(nameof(Address), "Strasse darf nicht leer sein.");
        }

        if (string.IsNullOrWhiteSpace(postalCode))
        {
            throw new InvalidValueObjectException(nameof(Address), "Postleitzahl darf nicht leer sein.");
        }

        if (string.IsNullOrWhiteSpace(city))
        {
            throw new InvalidValueObjectException(nameof(Address), "Ort darf nicht leer sein.");
        }

        if (country.IsEmpty)
        {
            throw new InvalidValueObjectException(nameof(Address), "Land darf nicht leer sein.");
        }

        var normalizedPostalCode = postalCode.Trim();

        if (country.IsSwitzerland && !SwissPostalCodePattern().IsMatch(normalizedPostalCode))
        {
            throw new InvalidValueObjectException(
                nameof(Address),
                $"'{postalCode}' ist keine gültige schweizerische Postleitzahl (erwartet: 4 Ziffern, 1000-9999).");
        }

        return new Address(
            street.Trim(),
            string.IsNullOrWhiteSpace(streetNumber) ? null : streetNumber.Trim(),
            normalizedPostalCode,
            city.Trim(),
            string.IsNullOrWhiteSpace(region) ? null : region.Trim(),
            country);
    }

    /// <summary>Erzeugt eine schweizerische Adresse.</summary>
    /// <param name="street">Strassenname.</param>
    /// <param name="postalCode">Vierstellige Postleitzahl.</param>
    /// <param name="city">Ort.</param>
    /// <param name="streetNumber">Hausnummer (optional).</param>
    /// <param name="region">Kanton (optional).</param>
    /// <returns>Die Adresse.</returns>
    public static Address Swiss(
        string? street,
        string? postalCode,
        string? city,
        string? streetNumber = null,
        string? region = null) =>
        Create(street, postalCode, city, CountryCode.CH, streetNumber, region);

    /// <inheritdoc />
    public override string ToString() => FormattedSingleLine;

    [GeneratedRegex("^[1-9][0-9]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex SwissPostalCodePattern();
}
