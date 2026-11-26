using Helios.Modules.Quotation.Application.Common.Ports;

namespace Helios.Modules.Quotation.Application.OfferPrinting;

/// <summary>
/// Adressblock und Briefanrede einer Adresse für den Druck (Original:
/// <c>SP/usp_COMM_GetAddressFormated_WithContact.sql:56-92</c> und
/// <c>SP/usp_QUOT_WORD_InitQuotation.sql:364-383</c>).
/// </summary>
public static class OfferRecipientFormat
{
    /// <summary>Der Empfänger einer Offerte aus seiner Anschrift.</summary>
    public static OfferPrintRecipient ToRecipient(OfferAddressEntry address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var contact = address.Contact;
        return new OfferPrintRecipient(
            AddressLines(address),
            address.Name.Trim(),
            address.FirstName.Trim(),
            LetterSalutation(address),
            contact?.FirstName.Trim() ?? "",
            contact?.Name.Trim() ?? "",
            contact is not null && !string.IsNullOrWhiteSpace(contact.Email) ? contact.Email.Trim() : address.Email.Trim());
    }

    /// <summary>
    /// Zeilen des Adressblocks: Anrede (nicht bei unpersönlicher Anrede); Titel, Vorname und Name;
    /// mit Kontaktperson deren Abteilung und «Anrede Vorname Name»; Zusatz, Zusatz 2, Strasse,
    /// Postfach; «CH-5210 Windisch» (Länderkennzeichen wie im Original vor der PLZ). Leere Zeilen
    /// entfallen.
    /// </summary>
    public static IReadOnlyList<string> AddressLines(OfferAddressEntry address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var lines = new List<string>();

        void Add(string? line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                lines.Add(line.Trim());
            }
        }

        if (!address.IsImpersonalSalutation)
        {
            Add(address.SalutationName);
        }

        Add(Join(address.Title, address.FirstName, address.Name));

        if (address.Contact is { } contact && !string.IsNullOrWhiteSpace(contact.Name))
        {
            Add(contact.Department);
            Add(Join(contact.IsImpersonalSalutation ? "" : contact.SalutationName, contact.FirstName, contact.Name));
        }

        Add(address.AddressLine1);
        Add(address.AddressLine2);
        Add(address.StreetAndNumber);
        Add(address.PostBox);

        if (!string.IsNullOrWhiteSpace(address.City))
        {
            var prefix = string.IsNullOrWhiteSpace(address.CountryCode) ? "" : address.CountryCode.Trim() + "-";
            Add(prefix + Join(address.Zip, address.City));
        }

        return lines;
    }

    /// <summary>
    /// Briefanrede der Kontaktperson, sonst der Adresse: «Sehr geehrter Herr» und der Name; bei
    /// unpersönlicher Anrede ohne Namen. Ohne Anrede leer.
    /// </summary>
    public static string LetterSalutation(OfferAddressEntry address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var (letter, impersonal, name) = address.Contact is { } contact
            ? (contact.LetterSalutation, contact.IsImpersonalSalutation, contact.Name)
            : (address.LetterSalutation, address.IsImpersonalSalutation, address.Name);
        if (string.IsNullOrWhiteSpace(letter))
        {
            return "";
        }

        return impersonal ? letter.Trim() : Join(letter, name);
    }

    private static string Join(params string?[] parts) =>
        string.Join(' ', parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));
}
