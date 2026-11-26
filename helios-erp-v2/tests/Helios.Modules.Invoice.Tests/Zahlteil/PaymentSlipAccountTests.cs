using FluentAssertions;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Modules.Invoice.Tests.Printing;

namespace Helios.Modules.Invoice.Tests.Zahlteil;

/// <summary>
/// Prüfungen zahlteil/B3 und zahlteil/B6: Konto des Zahlteils je Währung (die QR-IBAN der Firma nur in CHF)
/// und dieselbe Kontoauswahl im Abschliessen und im Druck von Entwurf und übernommener Rechnung.
/// </summary>
public sealed class PaymentSlipAccountTests
{
    private const string BankQrIban = "CH0430000000000000002";
    private const string BankIban = "CH0900000000000000001";
    private const string CompanyQrIban = "CH0930000000000000009";
    private const string LegacyQrReference = "123456000125696500200000017";
    private static readonly CancellationToken None = CancellationToken.None;

    private static PaymentSlipAccount Choose(
        string currency = "CHF",
        string bankQrIban = "",
        string bankIban = BankIban,
        string bankCurrency = "CHF",
        string companyQrIban = CompanyQrIban,
        InvoiceKind kind = InvoiceKind.Invoice,
        PaymentSlipKind slipKind = PaymentSlipKind.Qr,
        decimal payable = 100m) =>
        PaymentSlipData.ChooseAccount(kind, slipKind, payable, currency, bankQrIban, bankIban, bankCurrency, companyQrIban);

    // ---- Auswahl (Kern) -------------------------------------------------------------------

    [Fact]
    public void QR_IBAN_der_Bank_geht_vor()
    {
        var account = Choose(bankQrIban: BankQrIban);

        account.Should().Be(new PaymentSlipAccount(BankQrIban, PaymentReferenceType.Qrr, BankQrIban, BankIban, false));
    }

    [Theory]
    [InlineData("CHF")]
    [InlineData("")]
    public void QR_IBAN_der_Firma_gilt_ersatzweise_fuer_CHF(string bankCurrency)
    {
        var account = Choose(bankCurrency: bankCurrency);

        account.ReferenceType.Should().Be(PaymentReferenceType.Qrr);
        account.Account.Should().Be(CompanyQrIban);
        account.IsCompanyQrIban.Should().BeTrue();
    }

    [Fact]
    public void EUR_Rechnung_ueber_die_EUR_Bank_ohne_QR_IBAN_ergibt_SCOR_mit_deren_IBAN()
    {
        var account = Choose(currency: "eur", bankCurrency: "EUR");

        account.Should().Be(new PaymentSlipAccount(BankIban, PaymentReferenceType.Scor, string.Empty, BankIban, false));
    }

    [Fact]
    public void CHF_Rechnung_ueber_eine_Bank_in_EUR_nimmt_die_QR_IBAN_der_Firma_nicht()
    {
        Choose(bankCurrency: "EUR").ReferenceType.Should().Be(PaymentReferenceType.Scor);
    }

    [Fact]
    public void EUR_Rechnung_mit_eigener_QR_IBAN_der_Bank_bleibt_QRR()
    {
        Choose(currency: "EUR", bankQrIban: BankQrIban, bankCurrency: "EUR").Account.Should().Be(BankQrIban);
    }

    [Fact]
    public void Ohne_Zahlteil_gilt_die_IBAN_der_Bank()
    {
        Choose(kind: InvoiceKind.CreditNote).Should().Be(new PaymentSlipAccount(BankIban, PaymentReferenceType.None, CompanyQrIban, BankIban, false));
        Choose(slipKind: PaymentSlipKind.None).ReferenceType.Should().Be(PaymentReferenceType.None);
        Choose(payable: 0m).ReferenceType.Should().Be(PaymentReferenceType.None);
        Choose(currency: "USD").Account.Should().Be(BankIban);
        Choose(bankIban: string.Empty, companyQrIban: string.Empty).Should().Be(new PaymentSlipAccount(string.Empty, PaymentReferenceType.None, string.Empty, string.Empty, false));
    }

    [Fact]
    public void Konten_sind_ohne_Leerraum()
    {
        Choose(bankQrIban: " ch04 3000 0000 0000 0000 2 ").Account.Should().Be(BankQrIban);
    }

    // ---- Abschliessen (B3) ------------------------------------------------------------------

    [Fact]
    public async Task B3_EUR_Rechnung_erhaelt_nicht_die_QR_IBAN_der_Firma_sondern_SCOR_mit_der_IBAN_der_EUR_Bank()
    {
        var world = new InvoiceWorld();
        world.Finance.Banks[world.BankId] = world.Finance.Banks[world.BankId] with { QrIban = string.Empty, CurrencyIsoCode = "EUR" };
        world.Organisation.Company = world.Organisation.Company! with { QrIban = InvoiceWorld.CompanyQrIban };

        var invoice = await world.SaveAndFinalizeAsync(world.Header() with { CurrencyId = world.EurId }, world.ManualLine(world.SalesItemId, 1m, 100m));

        invoice.PaymentReferenceType.Should().Be(PaymentReferenceType.Scor);
        invoice.PaymentReference.Should().Be("RF6000012300000001256965");
        var payment = invoice.PaymentSnapshot!;
        payment.Account.Should().Be(InvoiceWorld.BankIban);
        payment.CurrencyIsoCode.Should().Be("EUR");
    }

    [Fact]
    public async Task B3_Mit_der_QR_IBAN_der_Firma_beginnt_die_Referenz_nicht_mit_der_ESR_Kundennummer_der_Bank()
    {
        var world = new InvoiceWorld();
        world.Finance.Banks[world.BankId] = world.Finance.Banks[world.BankId] with { QrIban = string.Empty };
        world.Organisation.Company = world.Organisation.Company! with { QrIban = InvoiceWorld.CompanyQrIban };

        var invoice = await world.SaveAndFinalizeAsync(null, world.ManualLine(world.SalesItemId, 1m, 100m));

        invoice.PaymentReferenceType.Should().Be(PaymentReferenceType.Qrr);
        invoice.PaymentSnapshot!.Account.Should().Be(InvoiceWorld.CompanyQrIban);
        invoice.PaymentReference.Should().StartWith("000000" + "0001256965", "die ESR-Kundennummer 123456 gehört zum Konto der Bank");
        PaymentReference.IsValidQrr(invoice.PaymentReference).Should().BeTrue();
    }

    [Fact]
    public async Task B3_Mit_der_QR_IBAN_der_Bank_bleibt_die_ESR_Kundennummer_der_Bank()
    {
        var world = new InvoiceWorld();
        world.Organisation.Company = world.Organisation.Company! with { QrIban = InvoiceWorld.CompanyQrIban };

        var invoice = await world.SaveAndFinalizeAsync(null, world.ManualLine(world.SalesItemId, 1m, 100m));

        invoice.PaymentSnapshot!.Account.Should().Be(InvoiceWorld.BankQrIban);
        invoice.PaymentReference.Should().StartWith("123456");
    }

    // ---- Druck von Entwurf und übernommener Rechnung (B6) -------------------------------------

    private static InvoicePrintModelLoader Loader(InvoiceWorld world) =>
        new(world.Repository, world.Organisation, world.Dossiers, world.Customers, world.Addresses, world.Finance);

    [Fact]
    public async Task B6_Entwurf_und_definitive_Rechnung_zeigen_dasselbe_Konto()
    {
        var world = new InvoiceWorld();
        world.Finance.Banks[world.BankId] = world.Finance.Banks[world.BankId] with { QrIban = string.Empty };
        world.Organisation.Company = world.Organisation.Company! with { QrIban = InvoiceWorld.CompanyQrIban };
        var saved = await world.SaveAsync(null, world.ManualLine(world.SalesItemId, 1m, 100m));

        var draft = await Loader(world).LoadAsync(saved.Id, false, None);
        var finalized = await world.Finalizer.FinalizeAsync(saved.Id, 0, None);

        finalized.IsSuccess.Should().BeTrue(string.Join("; ", finalized.Errors.Select(error => error.Message)));
        var draftBank = draft.Value.Model.Bank!;
        draftBank.Account.Should().Be(InvoiceWorld.CompanyQrIban, "wie beim Abschliessen (R-63)");
        world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].PaymentSnapshot!.Account.Should().Be(draftBank.Account);
    }

    [Fact]
    public async Task B6_EUR_Entwurf_zeigt_die_IBAN_der_EUR_Bank_wie_die_definitive_Rechnung()
    {
        var world = new InvoiceWorld();
        world.Finance.Banks[world.BankId] = world.Finance.Banks[world.BankId] with { QrIban = string.Empty, CurrencyIsoCode = "EUR" };
        world.Organisation.Company = world.Organisation.Company! with { QrIban = InvoiceWorld.CompanyQrIban };
        var saved = await world.SaveAsync(world.Header() with { CurrencyId = world.EurId }, world.ManualLine(world.SalesItemId, 1m, 100m));

        var draft = await Loader(world).LoadAsync(saved.Id, false, None);

        draft.Value.Model.Bank!.Account.Should().Be(InvoiceWorld.BankIban);
    }

    private static InvoiceDocument Legacy(InvoiceWorld world, PaymentReferenceType referenceType = PaymentReferenceType.Qrr, string reference = LegacyQrReference)
    {
        var header = InvoicePrintTestData.Header() with
        {
            DossierId = world.DossierId,
            DepartmentId = world.DepartmentId,
            ResponsibleUserId = world.UserId,
            CustomerId = world.CustomerId,
            InvoiceAddressId = world.AddressId,
            InvoiceContactId = null,
            CurrencyId = world.ChfId,
            BankId = world.BankId,
        };
        var legacy = InvoiceDocument.ImportLegacy(new InvoiceLegacyData
        {
            Id = InvoiceDocumentId.New(),
            LegacyId = 4711,
            Number = 1_100_001,
            Status = InvoiceStatus.Final,
            Header = header,
            NetAmount = 100m,
            VatAmount = 8.1m,
            GrossAmount = 108.1m,
            PaymentReferenceType = referenceType,
            PaymentReference = reference,
        });
        world.Repository.Stored[legacy.Id] = legacy;
        return legacy;
    }

    [Fact]
    public async Task B6_Uebernommene_QR_Rechnung_ohne_QR_IBAN_druckt_die_Referenz_nicht_neben_der_IBAN()
    {
        var world = new InvoiceWorld();
        world.Finance.Banks[world.BankId] = world.Finance.Banks[world.BankId] with { QrIban = string.Empty };
        var legacy = Legacy(world);

        var source = await Loader(world).LoadAsync(legacy.Id.Value, false, None);

        source.Value.Model.Bank.Should().Be(new InvoicePrintBank("Musterbank", InvoiceWorld.BankIban, "Muster Transporte AG, 9999 Musterhausen", string.Empty));
        source.Value.Warnings.Should().Contain(InvoicePrintModelLoader.LegacyReferenceWarning);
    }

    [Fact]
    public async Task B6_Uebernommene_QR_Rechnung_laeuft_wie_im_Original_ueber_die_QR_IBAN_der_Firma()
    {
        var world = new InvoiceWorld();
        world.Finance.Banks[world.BankId] = world.Finance.Banks[world.BankId] with { QrIban = string.Empty };
        world.Organisation.Company = world.Organisation.Company! with { QrIban = InvoiceWorld.CompanyQrIban };
        var legacy = Legacy(world);

        var source = await Loader(world).LoadAsync(legacy.Id.Value, false, None);

        var bank = source.Value.Model.Bank!;
        bank.Account.Should().Be(InvoiceWorld.CompanyQrIban);
        bank.ReferenceDisplay.Should().Be(PaymentReference.Format(LegacyQrReference, PaymentReferenceType.Qrr));
        source.Value.Warnings.Should().NotContain(InvoicePrintModelLoader.LegacyReferenceWarning);
    }

    // Nachprüfung zahlteil/B6: Die Übernahme setzt Art «keine» und eine leere Referenz, wenn die Codierzeile
    // leer oder ungültig war. Eine QR-IBAN ohne QR-Referenz weist die Bank ab.
    [Theory]
    [InlineData(PaymentReferenceType.None, "", false)]
    [InlineData(PaymentReferenceType.None, "", true)]
    [InlineData(PaymentReferenceType.Qrr, "  ", false)]
    public async Task B6_Uebernommene_Rechnung_ohne_Referenz_zeigt_die_IBAN_der_Bank_statt_einer_QR_IBAN(
        PaymentReferenceType referenceType,
        string reference,
        bool bankHasQrIban)
    {
        var world = new InvoiceWorld();
        if (!bankHasQrIban)
        {
            world.Finance.Banks[world.BankId] = world.Finance.Banks[world.BankId] with { QrIban = string.Empty };
        }

        world.Organisation.Company = world.Organisation.Company! with { QrIban = InvoiceWorld.CompanyQrIban };
        var legacy = Legacy(world, referenceType, reference);

        var source = await Loader(world).LoadAsync(legacy.Id.Value, false, None);

        var bank = source.Value.Model.Bank!;
        bank.Account.Should().Be(InvoiceWorld.BankIban);
        bank.ReferenceDisplay.Should().BeEmpty();
        source.Value.Warnings.Should().NotContain(InvoicePrintModelLoader.QrIbanWithoutReferenceWarning);
    }

    [Fact]
    public async Task B6_Uebernommene_Rechnung_ohne_Referenz_und_ohne_IBAN_zeigt_die_QR_IBAN_mit_Hinweis()
    {
        var world = new InvoiceWorld();
        world.Finance.Banks[world.BankId] = world.Finance.Banks[world.BankId] with { Iban = string.Empty };
        var legacy = Legacy(world, PaymentReferenceType.None, string.Empty);

        var source = await Loader(world).LoadAsync(legacy.Id.Value, false, None);

        source.Value.Model.Bank!.Account.Should().Be(InvoiceWorld.BankQrIban);
        source.Value.Warnings.Should().Contain(InvoicePrintModelLoader.QrIbanWithoutReferenceWarning);
    }

    [Fact]
    public async Task B6_Der_Entwurf_ohne_Referenz_zeigt_weiterhin_die_QR_IBAN_des_Abschliessens()
    {
        var world = new InvoiceWorld();
        var saved = await world.SaveAsync(null, world.ManualLine(world.SalesItemId, 1m, 100m));

        var draft = await Loader(world).LoadAsync(saved.Id, false, None);

        draft.Value.Model.Bank!.Account.Should().Be(InvoiceWorld.BankQrIban);
        draft.Value.Warnings.Should().NotContain(InvoicePrintModelLoader.QrIbanWithoutReferenceWarning);
    }

    [Fact]
    public async Task B6_Uebernommene_QR_Rechnung_mit_QR_IBAN_der_Bank_bleibt_unveraendert()
    {
        var world = new InvoiceWorld();
        var legacy = Legacy(world);

        var source = await Loader(world).LoadAsync(legacy.Id.Value, false, None);

        var bank = source.Value.Model.Bank!;
        bank.Account.Should().Be(InvoiceWorld.BankQrIban);
        bank.ReferenceDisplay.Should().NotBeEmpty();
        source.Value.Warnings.Should().NotContain(InvoicePrintModelLoader.LegacyReferenceWarning);
    }
}
