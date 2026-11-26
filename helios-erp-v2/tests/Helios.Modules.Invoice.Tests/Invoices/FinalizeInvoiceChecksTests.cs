using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>
/// «Abschliessen»: Prüfung des künftigen QR-Zahlteils (Abstimmung mit Paket R3; F-19, F-20), Land
/// des Zahlungspflichtigen, Belastungs-Dossier (R-71, R-74) und Ablage des PDF (5.5 Schritt 5).
/// </summary>
public sealed class FinalizeInvoiceChecksTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InvoiceWorld _world = new();

    private static string Rule(IError error) => (string)error.Metadata[BusinessRuleError.RuleMetadataKey];

    private async Task<(Guid Id, Result<InvoiceFinalizedDto> Result)> SaveAndTryFinalizeAsync(InvoiceHeaderInput? header = null)
    {
        var saved = await _world.SaveAsync(header, _world.ManualLine(_world.SalesItemId, 2m, 10m));
        return (saved.Id, await _world.Finalizer.FinalizeAsync(saved.Id, 0, None));
    }

    private void AssertNothingFinalized(Guid id)
    {
        _world.Repository.Stored[InvoiceDocumentId.From(id)].IsDraft.Should().BeTrue("eine Rechnung, deren Zahlteil sich nicht drucken liesse, bleibt Entwurf");
        _world.Numbers.Committed.Should().Be(1256964, "die Nummer wird nicht verbraucht (R-60)");
        _world.Transaction.Rollbacks.Should().Be(1);
        _world.Orders.MarkCalls.Should().BeEmpty();
        _world.PdfArchive.Archived.Should().BeEmpty();
    }

    [Fact]
    public async Task Fuehrt_die_Rechnungsadresse_kein_Land_gilt_das_Land_der_Firma()
    {
        // Heute schrieb der Abschluss dann einen leeren Text, und der Zahlteil hätte den Zahlungspflichtigen abgelehnt.
        _world.Addresses.Items[0] = _world.Addresses.Items[0] with { CountryIsoCode = string.Empty };

        var (id, result) = await SaveAndTryFinalizeAsync();

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        var invoice = _world.Repository.Stored[InvoiceDocumentId.From(id)];
        invoice.DebtorSnapshot!.CountryIsoCode.Should().Be(InvoiceFinalizer.CompanyCountryIsoCode);
        invoice.PaymentSnapshot!.CreditorCountryIsoCode.Should().Be(InvoiceFinalizer.CompanyCountryIsoCode);
    }

    [Fact]
    public async Task Land_der_Rechnungsadresse_bleibt_wenn_es_gefuehrt_ist()
    {
        _world.Addresses.Items[0] = _world.Addresses.Items[0] with { CountryIsoCode = "li" };

        var (id, result) = await SaveAndTryFinalizeAsync();

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        _world.Repository.Stored[InvoiceDocumentId.From(id)].DebtorSnapshot!.CountryIsoCode.Should().Be("LI");
    }

    [Fact]
    public async Task Zu_langer_Name_des_Zahlungspflichtigen_verhindert_das_Abschliessen()
    {
        var longName = new string('A', 75);
        _world.Addresses.Items[0] = _world.Addresses.Items[0] with { Name = longName, BlockLines = [longName, "Beispielweg 1", "9999 Musterhausen"] };

        var (id, result) = await SaveAndTryFinalizeAsync();

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle();
        Rule(result.Errors[0]).Should().Be(InvoiceRuleNames.PaymentSlipInvalid);
        result.Errors[0].Message.Should().StartWith(InvoiceMessages.PaymentSlipInvalid)
            .And.Contain("Zahlungspflichtiger: Der Name ist länger als 70 Zeichen (75).")
            .And.Contain("Rechnungsadresse");
        result.Errors[0].Metadata[InvoicePaymentSlipCheck.FindingMetadataKey].Should().Be("Zahlungspflichtiger: Der Name ist länger als 70 Zeichen (75).");
        AssertNothingFinalized(id);
    }

    [Fact]
    public async Task Zahlungspflichtiger_ohne_Namen_wird_abgelehnt()
    {
        _world.Addresses.Items[0] = _world.Addresses.Items[0] with { Name = string.Empty, BlockLines = [] };
        _world.Customers.Items[0] = _world.Customer() with { Name = " " };

        var (id, result) = await SaveAndTryFinalizeAsync();

        result.IsFailed.Should().BeTrue();
        result.Errors.Select(error => error.Message).Should().ContainMatch("*Zahlungspflichtiger: Der Name fehlt.*");
        AssertNothingFinalized(id);
    }

    [Fact]
    public async Task Ungueltige_IBAN_der_Bank_wird_vor_dem_Abschliessen_erkannt()
    {
        _world.Finance.Banks[_world.BankId] = _world.Finance.Banks[_world.BankId] with { Iban = InvoiceWorld.BrokenIban, QrIban = string.Empty };

        var (id, result) = await SaveAndTryFinalizeAsync();

        result.IsFailed.Should().BeTrue();
        Rule(result.Errors[0]).Should().Be(InvoiceRuleNames.PaymentSlipInvalid);
        result.Errors[0].Message.Should().Contain("Die Prüfziffern der IBAN stimmen nicht.").And.Contain("Bank");
        AssertNothingFinalized(id);
    }

    [Fact]
    public async Task QR_Referenz_verlangt_eine_QR_IBAN()
    {
        // Die Bank führt im Feld «QR-IBAN» eine gewöhnliche IBAN: Der Zahlteil mit QR-Referenz wäre ungültig (F-20).
        _world.Finance.Banks[_world.BankId] = _world.Finance.Banks[_world.BankId] with { QrIban = InvoiceWorld.BankIban };

        var (id, result) = await SaveAndTryFinalizeAsync();

        result.IsFailed.Should().BeTrue();
        result.Errors.Select(error => error.Message).Should().ContainMatch("*Die QR-Referenz (QRR) verlangt eine QR-IBAN*");
        AssertNothingFinalized(id);
    }

    [Fact]
    public async Task Zu_lange_Angaben_der_Firma_und_des_Zahlungspflichtigen_werden_alle_gemeldet()
    {
        _world.Organisation.Company = _world.Organisation.Company! with { City = new string('O', 40) };
        _world.Addresses.Items[0] = _world.Addresses.Items[0] with { StreetAndNumber = new string('S', 71) };

        var (id, result) = await SaveAndTryFinalizeAsync();

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().HaveCount(2).And.OnlyContain(error => Rule(error) == InvoiceRuleNames.PaymentSlipInvalid);
        result.Errors.Select(error => error.Message).Should().ContainMatch("*Zahlungsempfänger: Der Ort ist länger als 35 Zeichen (40).*Firma*");
        result.Errors.Select(error => error.Message).Should().ContainMatch("*Zahlungspflichtiger: Die Strasse ist länger als 70 Zeichen (71).*");
        AssertNothingFinalized(id);
    }

    [Fact]
    public async Task Nach_der_Berichtigung_der_Stammdaten_gelingt_das_Abschliessen_ohne_Luecke()
    {
        var longName = new string('A', 75);
        _world.Addresses.Items[0] = _world.Addresses.Items[0] with { Name = longName, BlockLines = [longName] };
        var (id, failed) = await SaveAndTryFinalizeAsync();
        failed.IsFailed.Should().BeTrue();

        _world.Addresses.Items[0] = _world.Addresses.Items[0] with { Name = "Muster AG", BlockLines = ["Muster AG", "Beispielweg 1", "9999 Musterhausen"] };
        var repeated = await _world.Finalizer.FinalizeAsync(id, 0, None);

        repeated.IsSuccess.Should().BeTrue(string.Join("; ", repeated.Errors.Select(error => error.Message)));
        repeated.Value.Number.Should().Be(1256965);
    }

    [Fact]
    public async Task Ohne_Zahlteil_wird_der_Zahlteil_nicht_geprueft()
    {
        var longName = new string('A', 75);
        _world.Addresses.Items[0] = _world.Addresses.Items[0] with { Name = longName, BlockLines = [longName] };
        _world.Finance.Banks[_world.BankId] = _world.Finance.Banks[_world.BankId] with { Iban = InvoiceWorld.BrokenIban, QrIban = string.Empty };

        var (id, result) = await SaveAndTryFinalizeAsync(_world.Header() with { PaymentSlipKind = PaymentSlipKind.None });

        result.IsSuccess.Should().BeTrue("ohne Zahlteil stehen die Bankangaben nur als Text auf der Rechnung (R-61)");
        _world.Repository.Stored[InvoiceDocumentId.From(id)].PaymentReferenceType.Should().Be(PaymentReferenceType.None);
    }

    [Fact]
    public async Task Gepruefter_Zahlteil_entspricht_dem_gedruckten()
    {
        // Die Prüfung bildet den Zahlteil wie der Druck (Paket R4) aus denselben Momentaufnahmen.
        var invoice = await _world.SaveAndFinalizeAsync(null, _world.ManualLine(_world.SalesItemId, 2m, 10m));

        var printed = InvoicePrintModelLoader.PaymentSlip(invoice, invoice.DebtorSnapshot!, invoice.PaymentSnapshot!);
        var checkedSlip = InvoicePaymentSlipCheck.Build(invoice.Kind, invoice.PaymentSlipKind, invoice.DebtorSnapshot!, invoice.PaymentSnapshot!);

        printed.Should().NotBeNull();
        checkedSlip.Should().NotBeNull();
        checkedSlip!.Account.Should().Be(printed!.Account);
        checkedSlip.Amount.Should().Be(printed.Amount);
        checkedSlip.CurrencyIsoCode.Should().Be(printed.CurrencyIsoCode);
        checkedSlip.ReferenceType.Should().Be(printed.ReferenceType);
        checkedSlip.Reference.Should().Be(printed.Reference);
        checkedSlip.ReferenceDisplay.Should().Be(printed.ReferenceDisplay);
        checkedSlip.Creditor.Should().BeEquivalentTo(printed.Creditor);
        checkedSlip.Debtor.Should().BeEquivalentTo(printed.Debtor);
    }

    [Fact]
    public async Task Gutschrift_und_Zahlbetrag_null_erhalten_keinen_Zahlteil()
    {
        var invoice = await _world.SaveAndFinalizeAsync(null, _world.ManualLine(_world.SalesItemId, 2m, 10m));

        InvoicePaymentSlipCheck.Build(InvoiceKind.CreditNote, PaymentSlipKind.Qr, invoice.DebtorSnapshot!, invoice.PaymentSnapshot!).Should().BeNull();
        InvoicePaymentSlipCheck.Build(InvoiceKind.Invoice, PaymentSlipKind.Qr, invoice.DebtorSnapshot!, invoice.PaymentSnapshot! with { PayableAmount = 0m }).Should().BeNull();
        InvoicePaymentSlipCheck.Build(InvoiceKind.Invoice, PaymentSlipKind.Qr, invoice.DebtorSnapshot!, invoice.PaymentSnapshot! with { CurrencyIsoCode = "USD" }).Should().BeNull();
        InvoicePaymentSlipCheck.Validate(InvoiceKind.Invoice, PaymentSlipKind.Qr, invoice.DebtorSnapshot!, invoice.PaymentSnapshot!).Should().BeEmpty();
    }

    [Fact]
    public async Task Gesperrtes_Belastungs_Dossier_verhindert_das_Abschliessen()
    {
        var target = Guid.NewGuid();
        _world.Dossiers.Items.Add(new InvoiceDossier(target, 2609999, "Intern", _world.DepartmentId, null, null, new BusinessResponsibles(null, null, null), false, null, false));
        _world.Customers.Items[0] = _world.Customer(accountProposal: 30);
        var saved = await _world.SaveAsync(_world.Header() with { TargetDossierId = target }, _world.ManualLine(_world.SalesItemId, 1m, 10m));

        _world.Dossiers.Items[^1] = _world.Dossiers.Items[^1] with { IsLocked = true };
        var result = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);

        result.IsFailed.Should().BeTrue();
        Rule(result.Errors[0]).Should().Be(InvoiceRuleNames.TargetDossierInvalid);
        result.Errors[0].Message.Should().StartWith("Kein gültiges oder aktives Belastungs-Dossier!");
        _world.Numbers.Committed.Should().Be(1256964);

        _world.Dossiers.Items[^1] = _world.Dossiers.Items[^1] with { IsLocked = false };
        var repeated = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);
        repeated.IsSuccess.Should().BeTrue(string.Join("; ", repeated.Errors.Select(error => error.Message)));
        _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].DebtorSnapshot!.TargetDossierNumber.Should().Be(2609999);
    }

    [Fact]
    public async Task Das_PDF_wird_nach_dem_Abschliessen_abgelegt_und_ein_Fehler_ist_nur_eine_Warnung()
    {
        var invoice = await _world.SaveAndFinalizeAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        _world.PdfArchive.Archived.Should().Equal(invoice.Id.Value);

        var saved = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        _world.PdfArchive.ArchiveResult = Result.Fail<InvoicePdf>("Die Ablage antwortet nicht.");
        var failedArchive = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);

        failedArchive.IsSuccess.Should().BeTrue("die Rechnung ist definitiv; nur die Ablage fehlt (5.5 Schritt 5)");
        failedArchive.Value.Warnings.Should().Equal(InvoiceFinalizer.ArchiveWarning);
        _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].IsFinal.Should().BeTrue();

        var third = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        _world.PdfArchive.ArchiveResult = Result.Ok(new InvoicePdf([1], "Rechnung-1256967.pdf", 1, ["Der Briefkopf fehlt."]));
        var withHint = await _world.Finalizer.FinalizeAsync(third.Id, 0, None);

        withHint.Value.Warnings.Should().Equal("Der Briefkopf fehlt.");
    }
}
