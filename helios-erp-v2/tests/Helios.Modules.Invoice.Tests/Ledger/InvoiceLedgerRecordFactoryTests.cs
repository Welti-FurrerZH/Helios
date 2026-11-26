using FluentAssertions;
using Helios.Modules.Invoice.Application.Ledger;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Ledger;

/// <summary>
/// Der Übergabesatz an die Buchhaltung (Paket R8; Entwurf Rechnung 4.13 und 8.4): gebildet aus der
/// unveränderlichen Rechnung und ihrer Momentaufnahme, mit den Berichtigungen aus F-21.
/// </summary>
public sealed class InvoiceLedgerRecordFactoryTests
{
    private const int ProfitAccountFrom = 3000;

    [Fact]
    public void Der_Satz_traegt_Kopf_und_Momentaufnahme_der_definitiven_Rechnung()
    {
        var invoice = LedgerTestData.Final(valueDate: new DateOnly(2026, 11, 18));

        var record = InvoiceLedgerRecordFactory.Create(invoice, ProfitAccountFrom).Value;

        record.InvoiceId.Should().Be(invoice.Id.Value);
        record.Number.Should().Be(LedgerTestData.Number);
        record.Kind.Should().Be(InvoiceKind.Invoice);
        record.InvoiceDate.Should().Be(LedgerTestData.InvoiceDate);
        record.ValueDate.Should().Be(new DateOnly(2026, 11, 18));
        record.CustomerNumber.Should().Be(20_000_001);
        record.CustomerAddressNumber.Should().Be(4711);
        record.InvoiceAddressNumber.Should().Be(4712);
        record.InvoiceContactNumber.Should().Be(3);
        record.AccountProposalNumber.Should().Be(10);
        record.CustomerName.Should().Be("Beispiel Handels GmbH");
        record.DossierNumber.Should().Be(1_500_001);
        record.TargetDossierNumber.Should().BeNull();
        record.DepartmentNumber.Should().Be(150);
        record.BranchNumber.Should().Be(3);
        record.PaymentTermNumber.Should().Be(3);
        record.CurrencyIsoCode.Should().Be("CHF");
        record.IsBaseCurrency.Should().BeTrue();
        record.ExchangeRate.Should().Be(1m);
        record.CreatedByUserId.Should().Be(LedgerTestData.FinalizerId);
        record.FinalizedAt.Should().Be(LedgerTestData.FinalizedAt);
        record.CreatorLedgerNumber.Should().Be(12);
        record.PaymentSlipKind.Should().Be(PaymentSlipKind.Qr);
        record.HasOrderLines.Should().BeTrue();
    }

    [Fact]
    public void Belegtotal_ist_die_Summe_der_Zeilen_samt_Rundung_ohne_Abzug_des_Akontos()
    {
        // TR-01: Zeilen 646.98 und 40.05, Rundung 0.02, Gesamtbetrag 687.05.
        var invoice = LedgerTestData.Final();

        var record = InvoiceLedgerRecordFactory.Create(invoice, ProfitAccountFrom).Value;

        record.RoundingDifference.Should().Be(0.02m);
        record.GrossAmount.Should().Be(687.05m);
        record.GrossAmount.Should().Be(invoice.Lines.Sum(line => line.GrossAmount) + invoice.RoundingDifference);
        record.GrossAmount.Should().Be(invoice.GrossAmount, "Kopf und Übergabe nennen denselben Gesamtbetrag");
        record.Lines.Sum(line => line.GrossAmount).Should().Be(record.GrossAmount, "die Zeilen samt Rundungszeile ergeben das Belegtotal");
    }

    [Fact]
    public void Die_Positionsnummer_zaehlt_die_gespeicherten_Zeilen_in_ihrer_Reihenfolge()
    {
        // F-21: Das Original zählt die übergebenen Zeilen im Lauf eines Cursors ohne Sortierung.
        IReadOnlyList<InvoiceLineData> lines =
        [
            LedgerTestData.Line(30, PriceLineKind.Sales, 1m, 1m, 30m, "3200", name: "Dritte"),
            LedgerTestData.Line(10, PriceLineKind.Sales, 1m, 1m, 10m, "3200", name: "Erste"),
            LedgerTestData.Line(20, PriceLineKind.Sales, 1m, 1m, 20m, "3200", name: "Zweite"),
        ];

        var record = InvoiceLedgerRecordFactory.Create(LedgerTestData.Final(lines), ProfitAccountFrom).Value;

        record.Lines.Where(line => !line.IsRounding).Select(line => (line.PositionNumber, line.Text))
            .Should().Equal((1, "Erste"), (2, "Zweite"), (3, "Dritte"));
    }

    [Fact]
    public void Die_Position_traegt_Betrag_mit_MwSt_Schluessel_Satz_und_30_Zeichen_Text()
    {
        var invoice = LedgerTestData.Final();
        var first = invoice.Lines[0];

        var line = InvoiceLedgerRecordFactory.Create(invoice, ProfitAccountFrom).Value.Lines[0];

        line.PositionNumber.Should().Be(1);
        line.AccountNumber.Should().Be("3400");
        line.GrossAmount.Should().Be(first.GrossAmount).And.Be(646.98m, "Gesamtbetrag der Zeile mit MwSt.");
        line.VatAmount.Should().Be(48.48m, "positiv; das Vorzeichen setzt die Schnittstelle");
        line.VatKey.Should().Be("V81");
        line.VatRatePercent.Should().Be(8.1m);
        line.Text.Should().Be("Zügelmann, Stunden gemäss Rapp").And.HaveLength(30);
        line.IsRounding.Should().BeFalse();
    }

    [Theory]
    [InlineData(1_500_001, "3400", 150_003, 1_500_001)] // TR-10: Dossier über 999 → Bereich und dreistellige Sparte
    [InlineData(999, "3400", 150, 999)] // Dossier bis 999 → nur der Bereich
    [InlineData(0, "3400", 150, 150)] // ohne Dossier ist das Projekt die Kostenstelle
    [InlineData(1_500_001, "1100", 0, 0)] // Bilanzkonto (unter 3000): Projekt und Kostenstelle 0
    [InlineData(1_500_001, "3000", 150_003, 1_500_001)] // die Grenze selbst ist Erfolgsrechnung
    public void Kostenstelle_und_Projekt_folgen_Bereich_Sparte_Dossier_und_Konto(long dossierNumber, string account, int costCenter, long project)
    {
        var invoice = LedgerTestData.Final(
            [LedgerTestData.Line(10, PriceLineKind.Sales, 1m, 1m, 100m, account)],
            LedgerTestData.Debtor(dossierNumber: dossierNumber));

        var line = InvoiceLedgerRecordFactory.Create(invoice, ProfitAccountFrom).Value.Lines[0];

        line.CostCenter.Should().Be(costCenter);
        line.Project.Should().Be(project);
    }

    [Fact]
    public void Die_Kontogrenze_ist_eine_Einstellung()
    {
        var invoice = LedgerTestData.Final([LedgerTestData.Line(10, PriceLineKind.Sales, 1m, 1m, 100m, "3400")]);

        var line = InvoiceLedgerRecordFactory.Create(invoice, profitAccountFrom: 4000).Value.Lines[0];

        line.CostCenter.Should().Be(0, "F-14: die Grenze 3000 des Originals ist nicht fest eingebaut");
        line.Project.Should().Be(0);
    }

    [Fact]
    public void Die_Rundung_ist_ein_eigenes_Feld_und_eine_gekennzeichnete_Zeile_mit_den_Angaben_der_ersten_Position()
    {
        var record = InvoiceLedgerRecordFactory.Create(LedgerTestData.Final(), ProfitAccountFrom).Value;

        record.Lines.Should().HaveCount(3);
        var first = record.Lines[0];
        var rounding = record.Lines[2];
        rounding.IsRounding.Should().BeTrue();
        rounding.PositionNumber.Should().Be(3);
        rounding.GrossAmount.Should().Be(0.02m);
        rounding.VatAmount.Should().Be(0m);
        rounding.VatAmountForeign.Should().Be(0m);
        rounding.Text.Should().Be("Rundungsdifferenz");
        rounding.AccountNumber.Should().Be(first.AccountNumber);
        rounding.CostCenter.Should().Be(first.CostCenter);
        rounding.Project.Should().Be(first.Project);
        rounding.VatKey.Should().Be(first.VatKey);
        rounding.VatRatePercent.Should().Be(first.VatRatePercent);
        rounding.ServiceDate.Should().Be(first.ServiceDate);
        record.Lines.Count(line => line.IsRounding).Should().Be(1);
    }

    [Fact]
    public void Ohne_Rundung_gibt_es_keine_Rundungszeile()
    {
        var invoice = LedgerTestData.Final([LedgerTestData.Line(10, PriceLineKind.Sales, 1m, 1m, 100m, "3200")]);

        var record = InvoiceLedgerRecordFactory.Create(invoice, ProfitAccountFrom).Value;

        invoice.RoundingDifference.Should().Be(0m);
        record.Lines.Should().ContainSingle().Which.IsRounding.Should().BeFalse();
    }

    [Fact]
    public void In_Fremdwaehrung_gibt_es_keine_Rundungszeile_und_der_Kurs_traegt_alle_Stellen()
    {
        // TR-04: Kurs 0.9345, Gross 681.05 (roh 681.03), GrossForeign 728.77.
        var invoice = LedgerTestData.Final(
            [LedgerTestData.Line(10, PriceLineKind.Sales, 7m, 1m, 100m, "3200", discountPercent: 10m, priceForeign: 107.01m)],
            LedgerTestData.Debtor(isBaseCurrency: false),
            exchangeRate: 0.9345m);

        var record = InvoiceLedgerRecordFactory.Create(invoice, ProfitAccountFrom).Value;

        invoice.RoundingDifference.Should().NotBe(0m);
        record.ExchangeRate.Should().Be(0.9345m, "F-21: das Original kürzt den Kurs auf zwei Stellen");
        record.IsBaseCurrency.Should().BeFalse();
        record.CurrencyIsoCode.Should().Be("EUR");
        record.Lines.Should().ContainSingle().Which.IsRounding.Should().BeFalse();
        record.GrossAmount.Should().Be(invoice.Lines.Sum(line => line.GrossAmount), "Rundung nur in Hauswährung");
        record.GrossAmountForeign.Should().Be(invoice.Lines.Sum(line => line.GrossAmountForeign)).And.Be(728.77m);
    }

    [Fact]
    public void Lieferdatum_ist_der_Stichtag_des_Satzes_Position_sonst_Valutadatum_sonst_Periodendatum()
    {
        // R-41: Am Stichtag wurde der Satz gewählt; damit liegt das Lieferdatum in dessen Gültigkeit,
        // was das Original erst nachträglich erzwingt (usp_INVO_SaveInvoice.sql:1480-1491).
        var serviceDate = new DateOnly(2026, 11, 3);
        var valueDate = new DateOnly(2026, 11, 18);
        var periodEndDate = new DateOnly(2026, 10, 31);
        IReadOnlyList<InvoiceLineData> lines =
        [
            LedgerTestData.Line(10, PriceLineKind.Sales, 1m, 1m, 10m, "3200", serviceDate: serviceDate),
            LedgerTestData.Line(20, PriceLineKind.Sales, 1m, 1m, 10m, "3200"),
        ];

        var withValueDate = InvoiceLedgerRecordFactory.Create(
            LedgerTestData.Final(lines, valueDate: valueDate, periodEndDate: periodEndDate), ProfitAccountFrom).Value;
        var withoutValueDate = InvoiceLedgerRecordFactory.Create(
            LedgerTestData.Final(lines, periodEndDate: periodEndDate), ProfitAccountFrom).Value;

        withValueDate.Lines[0].ServiceDate.Should().Be(serviceDate);
        withValueDate.Lines[1].ServiceDate.Should().Be(valueDate);
        withoutValueDate.Lines[1].ServiceDate.Should().Be(periodEndDate, "nicht das Rechnungsdatum: dort gilt allenfalls ein anderer Satz");
    }

    [Fact]
    public void Ohne_Sparte_ist_die_Kostenstelle_wie_im_Original_nur_der_Bereich()
    {
        // usp_INVO_SaveInvoice.sql:1430-1442: Ohne Sparte fällt ihr Teil weg, die Kostenstelle ist 150, nicht 150000.
        var invoice = LedgerTestData.Final(
            [LedgerTestData.Line(10, PriceLineKind.Sales, 1m, 1m, 100m, "3400")],
            LedgerTestData.Debtor(branchNumber: null));

        var record = InvoiceLedgerRecordFactory.Create(invoice, ProfitAccountFrom).Value;

        record.CostCenter.Should().Be(150);
        record.Lines[0].CostCenter.Should().Be(150);
        record.Lines[0].Project.Should().Be(1_500_001);
    }

    [Fact]
    public void Der_Satz_traegt_die_Kostenstelle_der_Rechnung_und_die_Kontogrenze()
    {
        var record = InvoiceLedgerRecordFactory.Create(
            LedgerTestData.Final([LedgerTestData.Line(10, PriceLineKind.Sales, 1m, 1m, 100m, "1100")]),
            profitAccountFrom: 3000).Value;

        record.Lines[0].CostCenter.Should().Be(0, "Bilanzkonto");
        record.CostCenter.Should().Be(150_003, "vor der Regel des Bilanzkontos, für eine Rundungszeile mit eigenem Konto");
        record.ProfitAccountFrom.Should().Be(3000);
    }

    [Fact]
    public void Die_QR_Referenz_wird_mitgegeben()
    {
        // Reg. C-002, F-21: Das Original übergibt die Referenz nur beim alten ESR.
        var record = InvoiceLedgerRecordFactory.Create(LedgerTestData.Final(), ProfitAccountFrom).Value;

        record.ReferenceType.Should().Be(PaymentReferenceType.Qrr);
        record.PaymentReference.Should().Be(LedgerTestData.QrReference);
    }

    [Fact]
    public void Die_Gutschrift_traegt_positive_Betraege_und_keine_Referenz()
    {
        var invoice = LedgerTestData.Final(kind: InvoiceKind.CreditNote);

        var record = InvoiceLedgerRecordFactory.Create(invoice, ProfitAccountFrom).Value;

        record.Kind.Should().Be(InvoiceKind.CreditNote);
        record.GrossAmount.Should().Be(687.05m, "das Vorzeichen der Gutschrift setzt die Schnittstelle");
        record.Lines.Should().OnlyContain(line => line.GrossAmount > 0m);
        record.PaymentReference.Should().BeEmpty();
        record.PaymentSlipKind.Should().Be(PaymentSlipKind.None);
    }

    [Fact]
    public void Ohne_Auftragsposition_gilt_die_Rechnung_als_Rechnung_ohne_Auftrag()
    {
        var invoice = LedgerTestData.Final([LedgerTestData.Line(10, PriceLineKind.Sales, 1m, 1m, 100m, "3200", fromOrder: false)]);

        InvoiceLedgerRecordFactory.Create(invoice, ProfitAccountFrom).Value.HasOrderLines.Should().BeFalse();
    }

    [Fact]
    public void Eine_Position_mit_Auftrag_aber_ohne_Auftragsposition_zaehlt_als_Position_aus_einem_Auftrag()
    {
        // Positionen aus rückgemeldeten Stunden tragen nicht immer eine Auftragsposition (R2, Entwurf 4.4).
        var invoice = LedgerTestData.Final(
            [LedgerTestData.Line(10, PriceLineKind.Service, 1m, 2m, 95m, "3400", fromOrder: false, orderId: LedgerTestData.OrderId)]);

        InvoiceLedgerRecordFactory.Create(invoice, ProfitAccountFrom).Value.HasOrderLines.Should().BeTrue();
    }

    [Fact]
    public void Ein_Entwurf_wird_nicht_uebergeben()
    {
        var (draft, _) = LedgerTestData.Draft(LedgerTestData.Tr01Lines());

        var result = InvoiceLedgerRecordFactory.Create(draft, ProfitAccountFrom);

        result.IsFailed.Should().BeTrue();
        RuleOf(result.Errors[0]).Should().Be(LedgerErrors.NotFinalRule);
    }

    [Fact]
    public void Eine_uebernommene_Rechnung_wird_nie_erneut_uebergeben()
    {
        var result = InvoiceLedgerRecordFactory.Create(LedgerTestData.Legacy(), ProfitAccountFrom);

        result.IsFailed.Should().BeTrue();
        RuleOf(result.Errors[0]).Should().Be(LedgerErrors.LegacyRule);
    }

    [Fact]
    public void Eine_Sparte_mit_mehr_als_drei_Stellen_ist_ein_Fehler_statt_einer_falschen_Kostenstelle()
    {
        var invoice = LedgerTestData.Final(debtor: LedgerTestData.Debtor(branchNumber: 1234));

        var result = InvoiceLedgerRecordFactory.Create(invoice, ProfitAccountFrom);

        result.IsFailed.Should().BeTrue();
        RuleOf(result.Errors[0]).Should().Be(LedgerErrors.CostCenterInvalidRule);
    }

    private static string? RuleOf(FluentResults.IError error) =>
        error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;
}
