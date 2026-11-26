using FluentAssertions;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Invoice.Tests.Printing;

/// <summary>Schreibweise der Angaben des QR-Zahlteils nach der Norm (Zeichenvorrat und Längen).</summary>
public sealed class PaymentSlipTextTests
{
    [Theory]
    [InlineData("Müller\x2019s Bäckerei", "Müller's Bäckerei")]
    [InlineData("\x201ESonne\x201C GmbH", "\"Sonne\" GmbH")]
    [InlineData("Bern \x2013 Thun \x2014 Spiez", "Bern - Thun - Spiez")]
    [InlineData("Umzug\x2026", "Umzug...")]
    [InlineData("  Testweg\r\n3\tA  ", "Testweg 3 A")]
    [InlineData("Zürich, Genève, Ștefan, €", "Zürich, Genève, Ștefan, €")]
    [InlineData("Dvo\x0159\x00E1k", "Dvořák")]
    [InlineData("\x01A0ng", "Ong")]
    [InlineData("Haus \xD83C\xDFE0 Nr. 1", "Haus Nr. 1")]
    [InlineData("Tokio \x6771\x4EAC", "Tokio")]
    public void Zeichen_ausserhalb_des_Vorrats_der_Norm_werden_ersetzt(string value, string expected)
    {
        var cleaned = PaymentSlipText.Clean(value, 70);

        cleaned.Should().Be(expected);
        cleaned.ToCharArray().Should().OnlyContain(character => PrintPaymentSlipRules.IsAllowedCharacter(character));
    }

    [Fact]
    public void Überlange_Angaben_werden_gekürzt_ohne_Leerzeichen_am_Ende()
    {
        PaymentSlipText.Clean(new string('x', 40), 35).Should().HaveLength(35);
        PaymentSlipText.Clean("abc def", 4).Should().Be("abc");
    }

    [Fact]
    public void Leere_Angaben_bleiben_leer_und_Konten_verlieren_jeden_Leerraum()
    {
        PaymentSlipText.Clean(null, 10).Should().BeEmpty();
        PaymentSlipText.Clean(" \r\n ", 10).Should().BeEmpty();
        PaymentSlipText.Compact(" CH44 3199 9123\t0008 8901 2 ").Should().Be("CH4431999123000889012");
        PaymentSlipText.Compact(null).Should().BeEmpty();
    }
}
