using FluentAssertions;
using Helios.Shared.Application.Printing;
using Helios.Shared.Printing.PaymentSlip;

namespace Helios.Shared.Printing.Tests.PaymentSlip;

/// <summary>
/// Muster-Rechnungen mit Zahlteil aus erfundenen Daten. Mit der Umgebungsvariable <c>HELIOS_PRINT_SAMPLES</c> werden die
/// PDF-Dateien in diesen Ordner geschrieben (wie die übrigen Musterdokumente).
/// </summary>
public sealed class PaymentSlipSampleTests
{
    private const string HeaderRichText =
        "<p><strong>Helios Muster AG</strong></p>"
        + "<p>Werkstrasse 5 - 8000 Zürich - Telefon 000 000 00 00</p>";

    private const string FooterRichText =
        "<p>Helios Muster AG · Werkstrasse 5 · 8000 Zürich · MWST-Nr. CHE-000.000.000 MWST</p>";

    private static readonly PrintTableColumn[] Columns =
    [
        new("Menge", 16, PrintAlignment.Right),
        new("Bezeichnung", 0),
        new("Einheit", 22, PrintAlignment.Right),
        new("Preis", 20, PrintAlignment.Right),
        new("Betrag", 24, PrintAlignment.Right),
        new("MwSt", 14, PrintAlignment.Right),
    ];

    [Fact]
    public async Task Rechnung_mit_QR_Referenz_auf_einer_Seite()
    {
        var pdf = await PrintTestKit.RenderAsync(Invoice("de", "Rechnungs-Nr.: 1256965", "CHF", 3, PaymentSlipSamples.Qrr));

        pdf.PageCount.Should().Be(1);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().Contain("Rechnungs-Nr.:1256965").And.Contain("Zahlteil").And.Contain("WährungBetragCHF681.03").And.Contain("Seite1von1");
        PrintSamples.WriteIfRequested("zahlteil-1-qrr-chf-de.pdf", pdf.Content);
    }

    [Fact]
    public async Task Rechnung_mit_Creditor_Reference_in_EUR_franzoesisch_Zahlteil_auf_neuer_Seite()
    {
        var pdf = await PrintTestKit.RenderAsync(Invoice("fr", "Facture n° 1256965", "EUR", 22, PaymentSlipSamples.Scor));

        pdf.PageCount.Should().Be(2);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().NotContain("Sectionpaiement").And.Contain("Page1sur2");
        probe.PageText(2).Should().Contain("Sectionpaiement").And.Contain("Récépissé").And.Contain("DE-10115Berlin").And.Contain("Page2sur2");
        PrintSamples.WriteIfRequested("zahlteil-2-scor-eur-ausland-fr-neue-seite.pdf", pdf.Content);
    }

    [Fact]
    public async Task Zahlteil_ohne_Betrag_und_ohne_Zahlungspflichtigen_italienisch()
    {
        var document = PrintTestKit.Document(
            new PrintHeading("Polizza di versamento"),
            new PrintRichText("<p>Esempio senza importo e senza debitore: i campi vuoti hanno i contrassegni agli angoli.</p>"),
            PaymentSlipSamples.Blank) with { Language = "it", Title = "Esempio" };

        var pdf = await PrintTestKit.RenderAsync(document);

        pdf.PageCount.Should().Be(1);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().Contain("Sezionepagamento").And.Contain("Pagabileda(nome/indirizzo)");
        PrintSamples.WriteIfRequested("zahlteil-3-ohne-betrag-ohne-zahler-it.pdf", pdf.Content);
    }

    [Fact]
    public async Task Zahlteil_mit_Angaben_an_der_Hoechstlaenge_englisch()
    {
        var creditor = new PrintPaymentParty(
            "Helios Muster Gebäudetechnik und Anlagenbau Aktiengesellschaft Zürich",
            "Obere Industrie- und Gewerbestrasse beim alten Güterbahnhof Nordwest",
            "125a-127c", "8000", "Zürich-Oberwinterthur b. Winterthur", "CH");
        var debtor = new PrintPaymentParty(
            "Muster Immobilien Verwaltungs- und Beteiligungsgesellschaft mbH & Co.",
            "Lange Beispielstrasse am oberen Stadtrand hinter dem Rathausplatz",
            "1000/22", "10115", "Berlin-Mitte an der Spree", "DE");
        var slip = PaymentSlipSamples.Qrr with
        {
            Creditor = creditor,
            Debtor = debtor,
            Amount = 999_999_999.99m,
            ReferenceDisplay = "",
            Message = "Rechnung 1256965 vom 26.11.2026, Dossier 15.00001, zahlbar innert 30 Tagen netto",
        };
        slip = slip with
        {
            QrPayload = SwissQrPayload.Build(slip) + "\r\n//S1/10/1256965/11/261126/30/000000000\r\nMUSTER/Verfahren/eins\r\nMUSTER/Verfahren/zwei",
        };
        var document = PrintTestKit.Document(new PrintHeading("Payment slip with the longest details"), slip) with { Language = "en" };

        var pdf = await PrintTestKit.RenderAsync(document);

        pdf.PageCount.Should().Be(1);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().Contain("Paymentpart").And.Contain("999999999.99").And.Contain("MUSTER/Verfahren/eins").And.Contain("//S1/10/1256965");
        PrintSamples.WriteIfRequested("zahlteil-4-lange-angaben-en.pdf", pdf.Content);
    }

    [Fact]
    public async Task Sammeldruck_zwei_Rechnungen_mit_je_einem_Zahlteil()
    {
        var first = Invoice("de", "Rechnungs-Nr.: 1256965", "CHF", 3, PaymentSlipSamples.Qrr);
        var second = Invoice("de", "Rechnungs-Nr.: 1256966", "CHF", 2, PaymentSlipSamples.Blank);
        var document = first with { Blocks = [.. first.Blocks, new PrintPageBreak(), .. second.Blocks] };

        var pdf = await PrintTestKit.RenderAsync(document);

        pdf.PageCount.Should().Be(2);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().Contain("1256965").And.Contain("Zahlteil");
        probe.PageText(2).Should().Contain("1256966").And.Contain("Zahlteil");
        PrintSamples.WriteIfRequested("zahlteil-5-sammeldruck-de.pdf", pdf.Content);
    }

    /// <summary>
    /// Rechnung nach dem Aufbau der Muster-Rechnung: Briefkopf, Anschrift, Angaben, Positionen, Summenblock, Zahlteil.
    /// Ein Zahlteil mit Betrag erhält den Gesamtbetrag der Rechnung.
    /// </summary>
    private static PrintDocument Invoice(string language, string title, string currency, int positions, PrintPaymentSlip slip)
    {
        var rows = new List<PrintTableRow>();
        decimal net = 0;
        for (var index = 0; index < positions; index++)
        {
            var quantity = 1 + (index % 4);
            var price = 95m + (index * 7.5m);
            var amount = quantity * price;
            net += amount;
            rows.Add(new PrintTableRow(
            [
                quantity.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                positions > 5 ? $"Musterleistung {index + 1}\nArbeit nach Aufwand, erfundene Position" : $"Musterleistung {index + 1}",
                "1.00 Std.",
                PrintSamples.Amount(price),
                PrintSamples.Amount(amount),
                "8.1",
            ]));
        }

        var vat = Math.Round(net * 0.081m, 2);
        rows.Add(new PrintTableRow(["", "Fakturawert netto", "", "", PrintSamples.Amount(net), ""], PrintRowStyle.Subtotal));
        rows.Add(new PrintTableRow(["", $"8.1% MwSt von {PrintSamples.Amount(net)}", "", "", PrintSamples.Amount(vat), ""]));
        rows.Add(new PrintTableRow(["", currency, "", "", PrintSamples.Amount(net + vat), ""], PrintRowStyle.Total));

        return new PrintDocument
        {
            Title = title,
            Language = language,
            Page = PrintPageSetup.A4Portrait with { AddressWindowSide = PrintAddressWindowSide.Right },
            Letterhead = new PrintLetterhead
            {
                HeaderRichText = HeaderRichText,
                FooterRichText = FooterRichText,
                SenderLine = "Helios Muster AG · Werkstrasse 5 · 8000 Zürich",
                ShowPageNumbers = true,
            },
            Address = new PrintAddressBlock([.. PreparedPaymentSlip.PartyLines(slip.Debtor ?? PaymentSlipSamples.Debtor)]),
            Info =
            [
                new PrintInfoLine("Bereich", "Service"),
                new PrintInfoLine("Sachbearbeiter", "Muster Sachbearbeiter"),
                new PrintInfoLine("MwSt-Nr.", "CHE-000.000.000 MWST"),
                new PrintInfoLine("Ort und Datum", "Zürich, 26. November 2026"),
                new PrintInfoLine("Kunden-Nr.", "20000001"),
                new PrintInfoLine("Dossier-Nr.", "15.00001"),
            ],
            Blocks =
            [
                new PrintHeading(title),
                new PrintRichText("<p>Betrifft: Musterauftrag (erfundene Daten)</p>"),
                new PrintTable(Columns, rows),
                new PrintKeyValues([new PrintInfoLine("Zahlungskonditionen", "30 Tage netto")]),
                slip with { Amount = slip.Amount is null ? null : net + vat },
            ],
        };
    }
}
