using FluentAssertions;
using Helios.Modules.Invoice.Application.Printing;

namespace Helios.Modules.Invoice.Tests.Printing;

public sealed class InvoicePrintFormatTests
{
    [Theory]
    [InlineData(0, "0.00")]
    [InlineData(5, "5.00")]
    [InlineData(1234.5, "1'234.50")]
    [InlineData(-12, "-12.00")]
    [InlineData(1234567.891, "1'234'567.89")]
    public void Betrag_hat_Hochkomma_und_zwei_Stellen(double value, string expected) =>
        InvoicePrintFormat.Amount((decimal)value).Should().Be(expected);

    [Theory]
    [InlineData(1, "1.00")]
    [InlineData(3.5, "3.50")]
    [InlineData(1250, "1'250.00")]
    public void Menge_hat_zwei_Stellen_wie_im_Muster(double value, string expected) =>
        InvoicePrintFormat.Quantity((decimal)value).Should().Be(expected);

    [Theory]
    [InlineData(8.1, "8.1")]
    [InlineData(10, "10")]
    [InlineData(2.55, "2.55")]
    public void Prozentsatz_ohne_überflüssige_Nullen(double value, string expected) =>
        InvoicePrintFormat.Percent((decimal)value).Should().Be(expected);

    [Theory]
    [InlineData("de", 20, "20. November 2026")]
    [InlineData("fr", 20, "20 novembre 2026")]
    [InlineData("it", 20, "20 novembre 2026")]
    [InlineData("en", 20, "20 November 2026")]
    [InlineData("fr", 1, "1er novembre 2026")]
    [InlineData("it", 1, "1º novembre 2026")]
    [InlineData("xx", 1, "1. November 2026")]
    [InlineData(null, 3, "3. November 2026")]
    public void Ausgeschriebenes_Datum_in_der_Sprache_der_Rechnung(string? language, int day, string expected) =>
        InvoicePrintFormat.LongDate(new DateOnly(2026, 11, day), language).Should().Be(expected);

    [Fact]
    public void Monatsnamen_mit_Sonderzeichen()
    {
        InvoicePrintFormat.LongDate(new DateOnly(2027, 3, 5), "de").Should().Be("5. März 2027");
        InvoicePrintFormat.LongDate(new DateOnly(2027, 2, 5), "fr").Should().Be("5 février 2027");
        InvoicePrintFormat.LongDate(new DateOnly(2027, 8, 5), "fr").Should().Be("5 août 2027");
        InvoicePrintFormat.LongDate(new DateOnly(2027, 12, 31), "fr").Should().Be("31 décembre 2027");
    }

    [Fact]
    public void Ort_und_Datum()
    {
        var date = new DateOnly(2026, 11, 20);

        InvoicePrintFormat.PlaceAndDate("Musterwil", date, "de").Should().Be("Musterwil, 20. November 2026");
        InvoicePrintFormat.PlaceAndDate("Musterwil", date, "fr").Should().Be("Musterwil, le 20 novembre 2026");
        InvoicePrintFormat.PlaceAndDate(" ", date, "de").Should().Be("20. November 2026");
        InvoicePrintFormat.PlaceAndDate(null, date, "en").Should().Be("20 November 2026");
    }

    [Theory]
    [InlineData(2261104003L, "226.11.04.003")]
    [InlineData(1500001L, "150.00.01")]
    [InlineData(99999L, "99999")]
    [InlineData(0L, "")]
    [InlineData(-5L, "")]
    public void Dossier_Nummer_mit_Punkten(long number, string expected) =>
        InvoicePrintFormat.DossierNumber(number).Should().Be(expected);

    [Fact]
    public void Dossier_Nummer_ohne_Wert_ist_leer() => InvoicePrintFormat.DossierNumber(null).Should().BeEmpty();

    [Theory]
    [InlineData(30000001, "300-00001")]
    [InlineData(15012345, "150-12345")]
    [InlineData(42, "0-00042")]
    [InlineData(0, "")]
    public void Auftragsnummer_wie_in_der_Maske(int number, string expected) =>
        InvoicePrintFormat.OrderNumber(number).Should().Be(expected);

    [Theory]
    [InlineData("CH4431999123000889012", "CH44 3199 9123 0008 8901 2")]
    [InlineData("CH44 3199 9123 0008 8901 2", "CH44 3199 9123 0008 8901 2")]
    [InlineData("12-345-6", "12-345-6")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Konto_in_Vierergruppen(string? account, string expected) =>
        InvoicePrintFormat.Account(account).Should().Be(expected);

    [Fact]
    public void Datum_des_Altsystems_gilt_als_leer()
    {
        InvoicePrintFormat.Date(new DateOnly(2026, 11, 5)).Should().Be("05.11.2026");
        InvoicePrintFormat.Date(new DateOnly(1900, 1, 1)).Should().BeEmpty();
        InvoicePrintFormat.Date(null).Should().BeEmpty();
    }

    [Theory]
    [InlineData("FR", "fr")]
    [InlineData(" it ", "it")]
    [InlineData("en", "en")]
    [InlineData("rm", "de")]
    [InlineData("", "de")]
    [InlineData(null, "de")]
    public void Unbekannte_Sprachen_gelten_als_Deutsch(string? language, string expected) =>
        InvoicePrintFormat.Language(language).Should().Be(expected);

    [Fact]
    public void Marken_tragen_die_Werte_der_Rechnung_und_null_wo_nichts_bekannt_ist()
    {
        var values = InvoicePlaceholders.Values(InvoicePrintTestData.Model() with { LetterSalutation = "" });

        values.Keys.Should().BeEquivalentTo(InvoicePlaceholders.All);
        values[InvoicePlaceholders.InvoiceNumber].Should().Be("1256965");
        values[InvoicePlaceholders.InvoiceDate].Should().Be("20.11.2026");
        values[InvoicePlaceholders.ClerkName].Should().Be("Petra Beispiel");
        values[InvoicePlaceholders.DirectPhone].Should().Be("+41 00 000 00 01");
        values[InvoicePlaceholders.Email].Should().Be("petra.beispiel@example.ch");
        values[InvoicePlaceholders.PaymentTerms].Should().Be("30 Tage netto");
        values[InvoicePlaceholders.CustomerNumber].Should().Be("20000001");
        values[InvoicePlaceholders.DossierNumber].Should().Be("226.11.04.003");
        values[InvoicePlaceholders.Amount].Should().Be("CHF 1'081.00");
        values[InvoicePlaceholders.LetterSalutation].Should().BeNull();
    }
}
