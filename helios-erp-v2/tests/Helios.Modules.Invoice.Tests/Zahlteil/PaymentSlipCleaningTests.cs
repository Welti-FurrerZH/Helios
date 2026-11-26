using FluentAssertions;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Domain;
using Helios.Modules.Invoice.Tests.Invoices;

namespace Helios.Modules.Invoice.Tests.Zahlteil;

/// <summary>
/// Prüfung zahlteil/B1: Abschliessen, Vorprüfung und Druck verwenden dieselben bereinigten Angaben des
/// Zahlteils (<see cref="QrBillPayload.Clean"/>); eine Adresse mit typografischen Zeichen verhindert das
/// Abschliessen nicht mehr.
/// </summary>
public sealed class PaymentSlipCleaningTests
{
    private const string TypographicName = "Müller\x2019s Bäckerei \x2013 Café";

    [Fact]
    public void Abschliessen_im_Kern_nimmt_typografische_Zeichen_und_Zeilenumbrueche_an()
    {
        var invoice = InvoiceTestData.Draft(InvoiceTestData.Line());
        var amounts = InvoiceAmounts.Calculate(invoice.ToAmountsInput(true), InvoiceTestData.Options);
        var debtor = InvoiceTestData.Debtor() with { AddressLines = [TypographicName, "Testweg 3", "3000 Bern"], Street = "Testweg\r\n3" };
        var payment = InvoiceTestData.Payment() with { CreditorName = "Beispiel\x2019s Transporte \x2013 AG" };

        invoice.Finalize(1256965, InvoiceTestData.Today, PaymentReferenceType.Qrr, InvoiceTestData.ValidQrr, debtor, payment, amounts, InvoiceTestData.ClerkId, InvoiceTestData.Now, true);

        invoice.IsFinal.Should().BeTrue("der Druck ersetzt ’ und – und macht aus dem Zeilenumbruch ein Leerzeichen");
        var snapshot = invoice.DebtorSnapshot!;
        snapshot.AddressLines[0].Should().Be(TypographicName, "die gedruckte Anschrift behält die Zeichen");
        snapshot.Street.Should().Be("Testweg\r\n3", "die Momentaufnahme wird nicht überschrieben");
    }

    [Fact]
    public void Die_Angaben_werden_bereinigt_aber_nicht_gekuerzt_zu_lange_werden_weiter_gemeldet()
    {
        var longName = new string('M', 70) + "\x2019s";
        var debtor = InvoiceTestData.Debtor() with { AddressLines = [longName], Street = "Testweg\n3", City = "Bern \x2013 Bümpliz" };

        var data = PaymentSlipData.FromSnapshots(debtor, InvoiceTestData.Payment() with { Account = " CH00 3000 0000 0000 0000 0 " });

        data.Account.Should().Be("CH0030000000000000000");
        data.Debtor.Name.Should().Be(new string('M', 70) + "'s");
        data.Debtor.Street.Should().Be("Testweg 3");
        data.Debtor.City.Should().Be("Bern - Bümpliz");
        QrBillPayload.Validate(data).Should().Equal("Zahlungspflichtiger: Der Name ist länger als 70 Zeichen (72).");
    }

    [Fact]
    public void Die_Vorpruefung_des_Kerns_sieht_dieselben_Werte()
    {
        var debtor = InvoiceTestData.Debtor() with { AddressLines = [TypographicName] };
        var payment = InvoiceTestData.Payment() with { CreditorName = "Beispiel \x201ETransporte\x201C AG", Reference = string.Empty };

        InvoiceStatusRules.PaymentSlipObstacles(InvoiceKind.Invoice, PaymentSlipKind.Qr, debtor, payment, includeReference: false)
            .Should().BeEmpty();
    }

    [Fact]
    public void Bereinigung_der_Domaene_und_des_Drucks_ist_dieselbe()
    {
        string[] samples = ["Müller\x2019s Bäckerei", "\x201ESonne\x201C GmbH", "Bern \x2013 Thun \x2014 Spiez", "Umzug\x2026", "  Testweg\r\n3\tA  ", "Dvo\x0159\x00E1k", "Tokio \x6771\x4EAC"];

        foreach (var sample in samples)
        {
            QrBillPayload.Clean(sample, 70).Should().Be(PaymentSlipText.Clean(sample, 70));
            QrBillPayload.Clean(sample).ToCharArray().Should().OnlyContain(character => QrBillPayload.IsAllowedCharacter(character));
        }
    }

    [Fact]
    public async Task Abschliessen_mit_typografischen_Zeichen_gelingt_und_Pruefung_und_Druck_sehen_dieselben_Werte()
    {
        var world = new InvoiceWorld();
        world.Organisation.Company = world.Organisation.Company! with { Name = "Muster\x2019s Transporte \x2013 AG" };
        world.Addresses.Items[0] = world.Addresses.Items[0] with
        {
            Name = TypographicName,
            BlockLines = [TypographicName, "Beispiel\nweg 1", "9999 Musterhausen"],
            StreetAndNumber = "Beispiel\nweg 1",
        };

        var invoice = await world.SaveAndFinalizeAsync(null, world.ManualLine(world.SalesItemId, 2m, 10m));

        invoice.IsFinal.Should().BeTrue();
        var debtor = invoice.DebtorSnapshot!;
        var payment = invoice.PaymentSnapshot!;
        debtor.AddressLines[0].Should().Be(TypographicName);
        var printed = InvoicePrintModelLoader.PaymentSlip(invoice, debtor, payment)!;
        var checkedSlip = InvoicePaymentSlipCheck.Build(invoice.Kind, invoice.PaymentSlipKind, debtor, payment)!;
        printed.Debtor!.Name.Should().Be("Müller's Bäckerei - Café");
        printed.Debtor.Street.Should().Be("Beispiel weg");
        printed.Creditor.Name.Should().Be("Muster's Transporte - AG");
        checkedSlip.Debtor.Should().BeEquivalentTo(printed.Debtor);
        checkedSlip.Creditor.Should().BeEquivalentTo(printed.Creditor);
        new PrintPaymentSlipSource().Create(printed).Findings.Should().BeEmpty("der Druckbaustein nimmt den Zahlteil an");
    }
}
