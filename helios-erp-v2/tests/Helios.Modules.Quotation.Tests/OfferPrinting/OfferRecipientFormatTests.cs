using FluentAssertions;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPrinting;

namespace Helios.Modules.Quotation.Tests.OfferPrinting;

public sealed class OfferRecipientFormatTests
{
    private static OfferAddressEntry Address(OfferAddressContact? contact = null, bool impersonal = false) =>
        new(
            Guid.NewGuid(),
            impersonal ? "" : "Herr",
            impersonal ? "Sehr geehrte Damen und Herren" : "Sehr geehrter Herr",
            impersonal,
            "Dr.",
            "Muster",
            "Hans",
            "c/o Beispiel AG",
            "",
            "Bahnhofstrasse 10",
            "Postfach 12",
            "5210",
            "Windisch",
            "CH",
            "Schweiz",
            "de",
            "056 000 00 00",
            "",
            "hans@example.ch",
            contact);

    private static OfferAddressContact Contact() =>
        new(Guid.NewGuid(), "Frau", "Sehr geehrte Frau", false, "", "Meier", "Eva", "Einkauf", "", "", "eva.meier@example.ch");

    [Fact]
    public void Adressblock_wie_im_Original()
    {
        OfferRecipientFormat.AddressLines(Address()).Should().Equal(
            "Herr",
            "Dr. Hans Muster",
            "c/o Beispiel AG",
            "Bahnhofstrasse 10",
            "Postfach 12",
            "CH-5210 Windisch");
    }

    [Fact]
    public void Mit_Kontaktperson_deren_Abteilung_und_Name()
    {
        var lines = OfferRecipientFormat.AddressLines(Address(Contact()));

        lines.Take(4).Should().Equal("Herr", "Dr. Hans Muster", "Einkauf", "Frau Eva Meier");
    }

    [Fact]
    public void Briefanrede_der_Kontaktperson_sonst_der_Adresse()
    {
        OfferRecipientFormat.LetterSalutation(Address()).Should().Be("Sehr geehrter Herr Muster");
        OfferRecipientFormat.LetterSalutation(Address(Contact())).Should().Be("Sehr geehrte Frau Meier");
    }

    [Fact]
    public void Unpersoenliche_Anrede_ohne_Namen_und_ohne_Anrede_im_Adressblock()
    {
        var address = Address(impersonal: true);

        OfferRecipientFormat.LetterSalutation(address).Should().Be("Sehr geehrte Damen und Herren");
        OfferRecipientFormat.AddressLines(address)[0].Should().Be("Dr. Hans Muster");
    }

    [Fact]
    public void Ohne_Land_ohne_Kennzeichen_und_ohne_Anrede_keine_Briefanrede()
    {
        var address = Address() with { CountryCode = "", LetterSalutation = "", SalutationName = "" };

        OfferRecipientFormat.AddressLines(address)[^1].Should().Be("5210 Windisch");
        OfferRecipientFormat.LetterSalutation(address).Should().BeEmpty();
    }

    [Fact]
    public void Empfaenger_mit_E_Mail_der_Kontaktperson()
    {
        var recipient = OfferRecipientFormat.ToRecipient(Address(Contact()));

        recipient.Name.Should().Be("Muster");
        recipient.FirstName.Should().Be("Hans");
        recipient.ContactFirstName.Should().Be("Eva");
        recipient.ContactName.Should().Be("Meier");
        recipient.Email.Should().Be("eva.meier@example.ch");
        OfferRecipientFormat.ToRecipient(Address()).Email.Should().Be("hans@example.ch");
    }
}
