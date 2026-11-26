using FluentAssertions;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Tests.Invoices;

namespace Helios.Modules.Invoice.Tests.Zahlteil;

/// <summary>
/// Prüfung zahlteil/B4: Die Hausnummer des Zahlungspflichtigen steht im eigenen Feld der strukturierten
/// Adresse «S» (wie im Original seit dem 30.11.2025), nicht im Feld der Strasse.
/// </summary>
public sealed class DebtorHouseNumberTests
{
    [Theory]
    [InlineData("Bahnhofstrasse 12", "Bahnhofstrasse", "12")]
    [InlineData("Rue de la Gare 12a", "Rue de la Gare", "12a")]
    [InlineData("Via Cantonale 10-14", "Via Cantonale", "10-14")]
    [InlineData("  Hauptstrasse   5 ", "Hauptstrasse", "5")]
    [InlineData("Rue du Lac 3 bis", "Rue du Lac 3 bis", "")]
    [InlineData("Postfach", "Postfach", "")]
    [InlineData("12", "12", "")]
    [InlineData("Weg 12345678901234567", "Weg 12345678901234567", "")]
    [InlineData("", "", "")]
    public void Strasse_und_Hausnummer_werden_getrennt(string streetAndNumber, string street, string houseNumber)
    {
        PaymentSlipData.SplitStreetAndNumber(streetAndNumber).Should().Be((street, houseNumber));
    }

    [Fact]
    public void Ohne_Angabe_bleibt_beides_leer()
    {
        PaymentSlipData.SplitStreetAndNumber(null).Should().Be((string.Empty, string.Empty));
    }

    [Fact]
    public async Task Die_Momentaufnahme_und_der_QR_Code_fuehren_die_Hausnummer_im_eigenen_Feld()
    {
        var world = new InvoiceWorld();
        world.Addresses.Items[0] = world.Addresses.Items[0] with
        {
            BlockLines = ["Muster AG", "Bahnhofstrasse 12", "9999 Musterhausen"],
            StreetAndNumber = "Bahnhofstrasse 12",
        };

        var invoice = await world.SaveAndFinalizeAsync(null, world.ManualLine(world.SalesItemId, 2m, 10m));

        var debtor = invoice.DebtorSnapshot!;
        debtor.Street.Should().Be("Bahnhofstrasse");
        debtor.HouseNumber.Should().Be("12");
        debtor.AddressLines.Should().Contain("Bahnhofstrasse 12", "der Adressblock bleibt, wie er gedruckt wird");
        var slip = InvoicePrintModelLoader.PaymentSlip(invoice, debtor, invoice.PaymentSnapshot!)!;
        slip.QrPayload.Split("\r\n")[20..27].Should().Equal("S", "Muster AG", "Bahnhofstrasse", "12", "9999", "Musterhausen", "CH");
    }

    [Fact]
    public async Task Strasse_und_Nummer_zusammen_ueber_70_Zeichen_verhindern_das_Abschliessen_nicht_mehr()
    {
        var world = new InvoiceWorld();
        var street = new string('S', 66);
        world.Addresses.Items[0] = world.Addresses.Items[0] with { StreetAndNumber = street + " 12345" };

        var invoice = await world.SaveAndFinalizeAsync(null, world.ManualLine(world.SalesItemId, 2m, 10m));

        invoice.IsFinal.Should().BeTrue("die Strasse (66) und die Hausnummer (5) sind je für sich gültig");
        invoice.DebtorSnapshot!.Street.Should().Be(street);
    }
}
