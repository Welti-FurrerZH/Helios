using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>«Abschliessen» (Entwurf 5.5; R-60 bis R-66, R-74, R-75): ein Schritt mit Nummer, Momentaufnahmen und Rückwirkung.</summary>
public sealed class FinalizeInvoiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InvoiceWorld _world = new();

    private static string Rule(IResultBase result) => (string)result.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey];

    [Fact]
    public async Task Abschliessen_vergibt_Nummer_Referenz_Momentaufnahmen_und_Status_45_in_einem_Schritt()
    {
        var position = Guid.NewGuid();
        var saved = await _world.SaveAsync(null, _world.OrderLine(position, _world.SalesItemId, 2m, 10m));

        var result = await new FinalizeInvoiceHandler(_world.Finalizer).Handle(new FinalizeInvoice(saved.Id, 0), None);

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        result.Value.Number.Should().Be(1256965);
        result.Value.Warnings.Should().BeEmpty();

        var invoice = _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)];
        invoice.Status.Should().Be(InvoiceStatus.Final);
        invoice.Number.Should().Be(1256965);
        invoice.InvoiceDate.Should().Be(InvoiceWorld.Today);
        invoice.FinalizedByUserId.Should().Be(_world.UserId);
        invoice.FinalizedAt.Should().Be(_world.Clock.UtcNow);

        // R-62, R-63: Die Bank führt eine QR-IBAN → QRR; Pflichtfall TR-07.
        invoice.PaymentReferenceType.Should().Be(PaymentReferenceType.Qrr);
        invoice.PaymentReference.Should().Be("123456000125696500200000017");

        // 3.6: Momentaufnahmen, damit sich die Rechnung nicht mehr ändert, wenn sich Stammdaten ändern.
        invoice.DebtorSnapshot.Should().NotBeNull();
        invoice.DebtorSnapshot!.CustomerNumber.Should().Be(20000001);
        invoice.DebtorSnapshot.CustomerName.Should().Be("Muster AG");
        invoice.DebtorSnapshot.InvoiceAddressNumber.Should().Be(4711);
        invoice.DebtorSnapshot.AddressLines.Should().Equal("Muster AG", "Beispielweg 1", "9999 Musterhausen");
        invoice.DebtorSnapshot.DossierNumber.Should().Be(2601234);
        invoice.DebtorSnapshot.DepartmentNumber.Should().Be(150);
        invoice.DebtorSnapshot.BranchNumber.Should().Be(3);
        invoice.DebtorSnapshot.CurrencyIsoCode.Should().Be("CHF");
        invoice.DebtorSnapshot.CreatorLedgerNumber.Should().Be(77);
        invoice.PaymentSnapshot.Should().NotBeNull();
        invoice.PaymentSnapshot!.CreditorName.Should().Be("Muster Transporte AG");
        invoice.PaymentSnapshot.Account.Should().Be(InvoiceWorld.BankQrIban);
        invoice.PaymentSnapshot.Reference.Should().Be(invoice.PaymentReference);
        invoice.PaymentSnapshot.PayableAmount.Should().Be(invoice.PayableAmount, "ein Betrag für Maske, Druck und Zahlteil (R-65)");
        invoice.PaymentSnapshot.PaymentTermText.Should().Be("30 Tage netto");

        // F-26: Status 45 und Stand der Übergabe sind getrennt geführt.
        invoice.LedgerExportState.Should().Be(LedgerExportState.Pending);

        // R-75: Auftragspositionen und Auftragskopf steigen auf 45 (Nachmeldung).
        _world.Orders.MarkCalls.Should().ContainSingle();
        _world.Orders.MarkCalls[0].Should().BeEquivalentTo(new MarkCall(saved.Id, [position], InvoiceStatus.Final));
        _world.Numbers.Committed.Should().Be(1256965);
    }

    [Fact]
    public async Task F26_Ohne_Uebergabe_an_die_Buchhaltung_ist_die_Rechnung_trotzdem_definitiv()
    {
        _world.Settings = InvoiceSettings.Default with { LedgerExportEnabled = false };

        var invoice = await _world.SaveAndFinalizeAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));

        invoice.Status.Should().Be(InvoiceStatus.Final);
        invoice.LedgerExportState.Should().Be(LedgerExportState.NotRequired);
    }

    [Fact]
    public async Task F18_F19_Scheitert_das_Abschliessen_ist_keine_Nummer_verbraucht_und_der_Entwurf_bleibt()
    {
        // Vorsatz 9 und eine achtstellige Kundennummer ergeben keine 27 Stellen (Pflichtfall TR-08).
        _world.Organisation.Company = _world.Organisation.Company! with { PaymentReferencePrefix = "9" };
        var saved = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));

        var failed = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);

        failed.IsFailed.Should().BeTrue();
        Rule(failed).Should().Be(InvoiceRuleNames.PaymentReferenceInvalid);
        failed.Errors[0].Message.Should().Contain("27 Stellen");
        _world.Transaction.Rollbacks.Should().Be(1);
        _world.Numbers.Committed.Should().Be(1256964, "die Nummer wird in derselben Transaktion vergeben wie der Statuswechsel (R-60)");
        _world.Orders.MarkCalls.Should().BeEmpty();

        // Nach der Berichtigung erhält die Rechnung die nächste Nummer ohne Lücke.
        _world.Organisation.Company = _world.Organisation.Company! with { PaymentReferencePrefix = string.Empty };
        var repeated = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);
        repeated.Value.Number.Should().Be(1256965);
    }

    [Fact]
    public async Task F20_Bank_ohne_QR_IBAN_ergibt_SCOR_mit_der_IBAN_und_die_Waehrung_ist_nicht_fest_CHF()
    {
        _world.Finance.Banks[_world.BankId] = _world.Finance.Banks[_world.BankId] with { QrIban = string.Empty, CurrencyIsoCode = "EUR" };
        var header = _world.Header() with { CurrencyId = _world.EurId };

        var invoice = await _world.SaveAndFinalizeAsync(header, _world.ManualLine(_world.SalesItemId, 1m, 100m));

        invoice.PaymentReferenceType.Should().Be(PaymentReferenceType.Scor);
        invoice.PaymentReference.Should().Be("RF6000012300000001256965", "Pflichtfall TR-09");
        invoice.PaymentSnapshot!.Account.Should().Be(InvoiceWorld.BankIban);
        invoice.PaymentSnapshot.CurrencyIsoCode.Should().Be("EUR");
        invoice.PaymentSnapshot.PayableAmount.Should().Be(invoice.PayableAmountForeign, "Betrag des Zahlteils in der Rechnungswährung (R-65)");
        invoice.DebtorSnapshot!.IsBaseCurrency.Should().BeFalse();
    }

    [Fact]
    public async Task QR_IBAN_der_Firma_gilt_ersatzweise_und_Postkonto_ergibt_sechs_Nullen()
    {
        _world.Finance.Banks[_world.BankId] = _world.Finance.Banks[_world.BankId] with { QrIban = string.Empty };
        _world.Organisation.Company = _world.Organisation.Company! with { QrIban = InvoiceWorld.CompanyQrIban, PostAccountNumber = 12345, OmitCustomerInPaymentReference = true };

        var invoice = await _world.SaveAndFinalizeAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 100m));

        invoice.PaymentReferenceType.Should().Be(PaymentReferenceType.Qrr);
        invoice.PaymentSnapshot!.Account.Should().Be(InvoiceWorld.CompanyQrIban);
        invoice.PaymentReference.Should().StartWith("0000000000000000" + "0001256965");
    }

    [Fact]
    public async Task Ohne_Zahlteil_bleibt_die_Referenz_leer()
    {
        var invoice = await _world.SaveAndFinalizeAsync(_world.Header() with { PaymentSlipKind = PaymentSlipKind.None }, _world.ManualLine(_world.SalesItemId, 1m, 100m));

        invoice.PaymentReferenceType.Should().Be(PaymentReferenceType.None);
        invoice.PaymentReference.Should().BeEmpty();
        invoice.PaymentSnapshot!.Account.Should().Be(InvoiceWorld.BankIban, "die Bankangaben stehen dann als Text auf der Rechnung (R-61)");
    }

    [Fact]
    public async Task Abschliessen_verlangt_Positionen_Konto_und_MwSt_Code()
    {
        var empty = await _world.SaveAsync();
        var noAccountItem = Guid.NewGuid();
        _world.Items.Items.Add(new InvoiceItem(noAccountItem, "4000", "ohne Konto", 1, Helios.Shared.Domain.Pricing.PriceLineKind.Sales, null, true, false, false, false, true));
        var withoutAccount = await _world.SaveAsync(null, _world.ManualLine(noAccountItem, 1m, 10m));
        var withoutCode = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m) with { VatCodeId = null });

        Rule(await _world.Finalizer.FinalizeAsync(empty.Id, 0, None)).Should().Be(InvoiceRuleNames.NoLines);
        Rule(await _world.Finalizer.FinalizeAsync(withoutAccount.Id, 0, None)).Should().Be(InvoiceRuleNames.LineWithoutAccount);
        Rule(await _world.Finalizer.FinalizeAsync(withoutCode.Id, 0, None)).Should().Be(InvoiceRuleNames.LineWithoutVatCode);
        _world.Numbers.Committed.Should().Be(1256964);
        _world.Repository.Stored.Values.Should().OnlyContain(invoice => invoice.IsDraft);
    }

    [Fact]
    public async Task Gesperrtes_Dossier_falsche_Versionsmarke_und_fehlendes_Recht_verhindern_das_Abschliessen()
    {
        var saved = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));

        (await _world.Finalizer.FinalizeAsync(saved.Id, 7, None)).Errors[0].Should().BeOfType<ConflictError>();
        (await _world.Finalizer.FinalizeAsync(Guid.NewGuid(), 0, None)).Errors[0].Should().BeOfType<NotFoundError>();

        _world.Dossiers.Items[0] = _world.Dossiers.Items[0] with { IsLocked = true };
        Rule(await _world.Finalizer.FinalizeAsync(saved.Id, 0, None)).Should().Be(InvoiceRuleNames.DossierInvalid);
        _world.Dossiers.Items[0] = _world.Dossiers.Items[0] with { IsLocked = false };

        _world.User.Granted.Remove(InvoicePermissions.Edit);
        (await _world.Finalizer.FinalizeAsync(saved.Id, 0, None)).Errors[0].Should().BeOfType<ForbiddenError>();
        _world.Numbers.Committed.Should().Be(1256964);
    }

    [Fact]
    public async Task Ohne_Adressen_wird_das_Abschliessen_abgelehnt()
    {
        var saved = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        _world.Addresses.IsAvailable = false;

        var result = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);

        Rule(result).Should().Be("integration.invoice_address_book.unavailable");
        _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].IsDraft.Should().BeTrue();
    }

    [Fact]
    public async Task Scheitert_die_Nachmeldung_bleibt_die_Rechnung_definitiv_und_meldet_eine_Warnung()
    {
        var saved = await _world.SaveAsync(null, _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 10m));
        _world.Orders.MarkResult = Result.Fail("Der Auftrag antwortet nicht.");

        var result = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);

        result.IsSuccess.Should().BeTrue("die Rechnung gilt trotzdem (Vertrag S-2); der Abgleich holt die Nachmeldung nach");
        result.Value.Warnings.Should().Equal(InvoiceFinalizer.OrderFollowUpWarning);
        _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)].Status.Should().Be(InvoiceStatus.Final);
    }

    [Fact]
    public async Task F10_Wiederholtes_Abschliessen_vergibt_keine_zweite_Nummer_und_wiederholt_nur_die_Nachmeldung()
    {
        var position = Guid.NewGuid();
        var invoice = await _world.SaveAndFinalizeAsync(null, _world.OrderLine(position, _world.SalesItemId, 1m, 10m));
        var reference = invoice.PaymentReference;

        var again = await _world.Finalizer.FinalizeAsync(invoice.Id.Value, 99, None);

        again.IsSuccess.Should().BeTrue();
        again.Value.Number.Should().Be(1256965);
        invoice.PaymentReference.Should().Be(reference);
        _world.Numbers.Committed.Should().Be(1256965);
        _world.Transaction.Commits.Should().Be(2, "ein Speichern und ein Abschliessen; die Wiederholung öffnet keine Transaktion");
        _world.Orders.MarkCalls.Should().HaveCount(2);
    }

    [Fact]
    public async Task Abschliessen_rechnet_neu_und_behaelt_den_Kurs_des_Entwurfs()
    {
        var header = _world.Header() with { CurrencyId = _world.EurId, PaymentSlipKind = PaymentSlipKind.None };
        var saved = await _world.SaveAsync(header, _world.ManualLine(_world.SalesItemId, 1m, 0m) with { UnitPriceForeign = 100m, IsForeignPriceLeading = true });
        var draft = _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)];
        var grossForeign = draft.GrossAmountForeign;

        // Der Tageskurs ändert zwischen Speichern und Abschliessen.
        _world.Finance.Rates[_world.EurId] = _world.Finance.Rates[_world.EurId] with { Rate = 0.99m };
        var result = await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        draft.ExchangeRate.Should().Be(0.9345m);
        draft.GrossAmountForeign.Should().Be(grossForeign);
        draft.Lines.Single().UnitPriceForeign.Should().Be(100m);
    }

    [Fact]
    public async Task Mietperioden_werden_dem_Mietkonto_nachgemeldet()
    {
        var rentItem = Guid.NewGuid();
        var rentLine = Guid.NewGuid();
        _world.Items.Items.Add(new InvoiceItem(rentItem, "5000", "Miete Kiste", 1, Helios.Shared.Domain.Pricing.PriceLineKind.Rent, _world.AccountId, true, false, false, false, true));
        var line = _world.ManualLine(rentItem, 10m, 2m, factor: 1m) with
        {
            Origin = InvoiceLineOrigin.RentAccount,
            DateFrom = new DateOnly(2026, 10, 1),
            DateTo = new DateOnly(2026, 10, 31),
            Periods = [new InvoiceLinePeriodInput(null, _world.OrderId, rentItem, rentLine, 1m, 10m, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), true)],
        };

        var invoice = await _world.SaveAndFinalizeAsync(null, line);

        _world.Rent.Confirmations.Should().ContainSingle();
        _world.Rent.Confirmations[0].InvoiceId.Should().Be(invoice.Id.Value);
        _world.Rent.Confirmations[0].Periods.Should().ContainSingle().Which.Should().Be(
            new InvoicedRentPeriod(rentLine, 10m, 1m, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), true));
    }
}
