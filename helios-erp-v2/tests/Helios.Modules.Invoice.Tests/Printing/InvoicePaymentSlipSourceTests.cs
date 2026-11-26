using FluentAssertions;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Shared.Application.Printing;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Invoice.Tests.Printing;

/// <summary>Die Naht zum Druckbaustein des Zahlteils (Paket R3, Entwurf 8.5).</summary>
public sealed class InvoicePaymentSlipSourceTests
{
    [Fact]
    public void Ersatz_Umsetzung_liefert_keinen_Zahlteil_und_nennt_den_Grund()
    {
        var source = new UnavailableInvoicePaymentSlipSource();

        var created = source.Create(InvoicePrintTestData.Slip());

        source.IsAvailable.Should().BeFalse();
        created.Block.Should().BeNull();
        created.Findings.Should().Equal(UnavailableInvoicePaymentSlipSource.Finding);
    }

    [Fact]
    public void Umsetzung_mit_dem_Druckbaustein_übergibt_die_Angaben_Feld_für_Feld()
    {
        var source = new PrintPaymentSlipSource();
        var slip = InvoicePrintTestData.Slip();

        var created = source.Create(slip);

        source.IsAvailable.Should().BeTrue();
        created.Findings.Should().BeEmpty("die Angaben genügen der Prüfung des Pakets R3");
        created.Block.Should().BeOfType<PrintPaymentSlip>().Which.Should().Be(new PrintPaymentSlip(
            InvoicePrintTestData.QrIban,
            new PrintPaymentParty("Muster Umzüge AG", "Beispielstrasse", "12", "8999", "Musterwil", "CH"),
            new PrintPaymentParty("Beispiel Handels GmbH", "Testweg 3", string.Empty, "3999", "Probedorf", "CH"),
            1_081m,
            "CHF",
            "QRR",
            InvoicePrintTestData.QrReference,
            "12 34560 00125 69650 02000 00017",
            string.Empty,
            slip.QrPayload));
        source.Create(slip with { Debtor = null }).Block.Should().BeOfType<PrintPaymentSlip>().Which.Debtor.Should().BeNull();
    }

    [Fact]
    public void Angaben_die_die_Norm_nicht_zulässt_ergeben_keinen_Baustein_sondern_die_Befunde()
    {
        // Der Renderer lehnte einen solchen Zahlteil mit einer Ausnahme ab, und das ganze PDF fiele aus.
        var source = new PrintPaymentSlipSource();

        var wrongAccount = source.Create(InvoicePrintTestData.Slip() with { Account = "CH9300762011623852957" });
        wrongAccount.Block.Should().BeNull();
        wrongAccount.Findings.Should().Contain(finding => finding.Contains("QR-IBAN"));

        var dollar = source.Create(InvoicePrintTestData.Slip() with { CurrencyIsoCode = "USD" });
        dollar.Block.Should().BeNull();
        dollar.Findings.Should().NotBeEmpty();
    }

    [Fact]
    public void Registrierung_schaltet_den_Zahlteil_ein_und_lässt_eine_eigene_Umsetzung_stehen()
    {
        var services = new ServiceCollection().AddInvoicePrintAndMail();
        services.Single(descriptor => descriptor.ServiceType == typeof(IInvoicePaymentSlipSource))
            .ImplementationType.Should().Be<PrintPaymentSlipSource>("Paket R3 ist gebaut");

        var withoutSlip = new ServiceCollection();
        withoutSlip.AddSingleton<IInvoicePaymentSlipSource, UnavailableInvoicePaymentSlipSource>();
        withoutSlip.AddInvoicePrintAndMail();
        withoutSlip.Single(descriptor => descriptor.ServiceType == typeof(IInvoicePaymentSlipSource))
            .ImplementationType.Should().Be<UnavailableInvoicePaymentSlipSource>();

        services.Select(descriptor => descriptor.ServiceType).Should().Contain(
        [
            typeof(IInvoicePrintModelLoader), typeof(IInvoicePdfBuilder), typeof(IInvoicePdfArchive),
            typeof(Helios.Modules.Invoice.Application.Mailing.IInvoiceMailer),
            typeof(Helios.Modules.Invoice.Application.Common.InvoiceMailSettings),
        ]);
    }
}
