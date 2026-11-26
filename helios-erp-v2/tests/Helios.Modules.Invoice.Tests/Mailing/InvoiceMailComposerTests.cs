using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Mailing;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Tests.Printing;

namespace Helios.Modules.Invoice.Tests.Mailing;

public sealed class InvoiceMailComposerTests
{
    [Fact]
    public void Mailtext_wird_mit_den_Werten_der_Rechnung_gefüllt()
    {
        var body = "<p>[[BriefAnrede]]</p><p>Anbei die Rechnung [[RechnungNr]] vom [[RechnungsDatum]], zahlbar [[Zahlungskondition]].</p>"
            + "<p>[[Sachbearbeiter]], [[TelDirekt]], [[EMail]]</p>";

        var fill = InvoiceMailComposer.Fill(body, InvoicePrintTestData.Model());

        fill.Body.Should().Be(
            "<p>Sehr geehrter Herr Muster</p><p>Anbei die Rechnung 1256965 vom 20.11.2026, zahlbar 30 Tage netto.</p>"
            + "<p>Petra Beispiel, +41 00 000 00 01, petra.beispiel@example.ch</p>");
        fill.Unresolved.Should().BeEmpty();
        fill.Split.Should().BeEmpty();
    }

    [Fact]
    public void Marke_ohne_Wert_und_unbekannte_Marke_bleiben_stehen_und_werden_gemeldet()
    {
        var model = InvoicePrintTestData.Model() with { LetterSalutation = "", Clerk = null };

        var fill = InvoiceMailComposer.Fill("<p>[[BriefAnrede]]</p><p>[[TelDirekt]] [[Gibtsnicht]] [[RechnungNr]]</p>", model);

        fill.Body.Should().Be("<p>[[BriefAnrede]]</p><p>[[TelDirekt]] [[Gibtsnicht]] 1256965</p>");
        fill.Unresolved.Should().Equal("BriefAnrede", "TelDirekt", "Gibtsnicht");
    }

    [Fact]
    public void Werte_werden_im_Text_maskiert()
    {
        var model = InvoicePrintTestData.Model() with { PaymentTermText = "<script>x</script> & Co." };

        InvoiceMailComposer.Fill("<p>[[Zahlungskondition]]</p>", model).Body
            .Should().Be("<p>&lt;script&gt;x&lt;/script&gt; &amp; Co.</p>");
    }

    [Fact]
    public void Durch_Formatierung_zerrissene_Marke_wird_gemeldet_und_nicht_ersetzt()
    {
        var fill = InvoiceMailComposer.Fill("<p>[[Rechnung<strong>Nr</strong>]] und [[EMail]]</p>", InvoicePrintTestData.Model());

        fill.Split.Should().Equal("RechnungNr");
        fill.Body.Should().Contain("petra.beispiel@example.ch").And.Contain("[[Rechnung<strong>Nr</strong>]]");
    }

    [Fact]
    public void Leerer_Mailtext_bleibt_leer()
    {
        InvoiceMailComposer.Fill(null, InvoicePrintTestData.Model()).Should().BeEquivalentTo(new InvoiceMailFill(string.Empty, [], []));
        InvoiceMailComposer.Fill("<p> </p>", InvoicePrintTestData.Model()).Body.Should().BeEmpty();
    }

    [Theory]
    [InlineData("de", "Rechnung 1256965")]
    [InlineData("fr", "Facture 1256965")]
    [InlineData("it", "Fattura 1256965")]
    [InlineData("en", "Invoice 1256965")]
    public void Betreff_in_der_Sprache_der_Rechnung(string language, string expected) =>
        InvoiceMailComposer.Subject(InvoicePrintTestData.Model() with { Language = language }).Should().Be(expected);

    [Fact]
    public void Betreff_der_Gutschrift() =>
        InvoiceMailComposer.Subject(InvoicePrintTestData.Model() with { IsCreditNote = true, Number = 77 }).Should().Be("Gutschrift 77");

    [Fact]
    public void Absender_ist_die_Vorgabe_des_Servers_mit_Antwort_an_den_Sachbearbeiter()
    {
        InvoiceMailComposer.Sender(new InvoiceMailSettings(), " petra.beispiel@example.ch ")
            .Should().Be(new InvoiceMailSender(string.Empty, "petra.beispiel@example.ch"));
        InvoiceMailComposer.Sender(new InvoiceMailSettings(), null).Should().Be(new InvoiceMailSender(string.Empty, null));
        InvoiceMailComposer.SenderMode(new InvoiceMailSettings()).Should().Be("shared");
    }

    [Fact]
    public void Mit_der_Einstellung_sendet_der_Sachbearbeiter_ohne_E_Mail_gilt_die_Vorgabe()
    {
        var settings = new InvoiceMailSettings(SendAsClerk: true);

        InvoiceMailComposer.Sender(settings, "petra.beispiel@example.ch").Should().Be(new InvoiceMailSender("petra.beispiel@example.ch", null));
        InvoiceMailComposer.Sender(settings, " ").Should().Be(new InvoiceMailSender(string.Empty, null));
        InvoiceMailComposer.SenderMode(settings).Should().Be("clerk");
    }

    [Fact]
    public void Verbleibende_Marken_werden_in_Betreff_und_Text_gefunden_auch_zerrissene()
    {
        InvoiceMailComposer.RemainingPlaceholders("Rechnung [[RechnungNr]]", "<p>[[Brief<em>Anrede</em>]] und [[VerkäuferName]] und [[RechnungNr]]</p>")
            .Should().Equal("RechnungNr", "BriefAnrede", "VerkäuferName");
        InvoiceMailComposer.RemainingPlaceholders("Rechnung 1", "<p>Text mit [eckigen] Klammern [[ ]]</p>").Should().BeEmpty();
    }

    [Fact]
    public void Betreff_ist_einzeilig_und_Empfänger_sind_bereinigt()
    {
        InvoiceMailComposer.SubjectLine(" Rechnung\r\n1256965\t(Kopie) ").Should().Be("Rechnung 1256965 (Kopie)");
        InvoiceMailComposer.Recipients([" a@example.ch ", "", "A@example.ch", "b@example.ch"]).Should().Equal("a@example.ch", "b@example.ch");
        InvoiceMailComposer.Recipients(null).Should().BeEmpty();
    }

    [Fact]
    public void Html_trägt_die_Sprache_und_nur_geprüften_Text()
    {
        var html = InvoiceMailComposer.HtmlDocument("<p onclick=\"x()\">Guten Tag</p><script>alert(1)</script>", "fr");

        html.Should().StartWith("<!DOCTYPE html><html lang=\"fr\">");
        html.Should().Contain("<p>Guten Tag</p>").And.NotContain("script").And.NotContain("onclick");
        html.Should().EndWith("</body></html>");
    }

    [Fact]
    public void Für_die_Mail_fehlen_Marken_ohne_Wert_im_Verzeichnis()
    {
        var placeholders = InvoiceMailComposer.Placeholders(InvoicePrintTestData.Model() with { LetterSalutation = " ", PaymentTermText = "" });

        placeholders.Keys.Should().NotContain([InvoicePlaceholders.LetterSalutation, InvoicePlaceholders.PaymentTerms]);
        placeholders[InvoicePlaceholders.InvoiceNumber].Should().Be("1256965");
    }
}
