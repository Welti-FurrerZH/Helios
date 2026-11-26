using FluentAssertions;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;
using static Helios.Modules.Invoice.Tests.Domain.InvoiceTestData;

namespace Helios.Modules.Invoice.Tests.Domain;

/// <summary>
/// Das Aggregat <see cref="InvoiceDocument"/> (Entwurf 3.1 bis 3.7, 4.12, 8.3): Entwurf, Abschliessen,
/// Sperren, Übergabe und Übernahme; dazu die Berichtigungen F-10, F-18, F-21, F-23, F-25 und F-26.
/// </summary>
public sealed class InvoiceDocumentTests
{
    private static string RuleOf(Action act) =>
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    [Fact]
    public void Ein_neuer_Entwurf_hat_Status_35_keine_Nummer_und_alle_Betraege_0()
    {
        var invoice = InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), Header());

        invoice.Status.Should().Be(InvoiceStatus.Draft);
        invoice.IsDraft.Should().BeTrue();
        invoice.Number.Should().BeNull("Entwürfe haben keine Nummer (R-60)");
        invoice.GrossAmount.Should().Be(0m);
        invoice.LedgerExportState.Should().Be(LedgerExportState.NotRequired);
        invoice.IsLegacy.Should().BeFalse();
        invoice.Lines.Should().BeEmpty();
        invoice.ToHeaderData().Should().BeEquivalentTo(Header());
    }

    [Theory]
    [InlineData("dossier")]
    [InlineData("department")]
    [InlineData("responsible_user")]
    [InlineData("customer")]
    [InlineData("currency")]
    [InlineData("vat_code")]
    [InlineData("bank")]
    [InlineData("payment_term")]
    public void R71_Pflichtfelder_des_Kopfs_werden_verlangt(string field)
    {
        var header = field switch
        {
            "dossier" => Header() with { DossierId = Guid.Empty },
            "department" => Header() with { DepartmentId = Guid.Empty },
            "responsible_user" => Header() with { ResponsibleUserId = Guid.Empty },
            "customer" => Header() with { CustomerId = Guid.Empty },
            "currency" => Header() with { CurrencyId = Guid.Empty },
            "vat_code" => Header() with { VatCodeId = Guid.Empty },
            "bank" => Header() with { BankId = Guid.Empty },
            _ => Header() with { PaymentTermNumber = 0 },
        };

        RuleOf(() => InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), header)).Should().Be(InvoiceRules.RequiredPrefix + field);
    }

    [Fact]
    public void Der_Kopf_wird_bereinigt_und_geprueft()
    {
        var header = Header() with
        {
            Language = " FR ",
            AddressText = "  Muster Empfang AG\r\nPostfach\r\n3000 Bern  ",
            TargetDossierId = Guid.Empty,
            InvoiceAddressId = Guid.Empty,
            HeaderText = "<p>Guten Tag</p><script>alert(1)</script>",
        };

        var invoice = InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), header);

        invoice.Language.Should().Be("fr");
        invoice.AddressText.Should().Be("Muster Empfang AG\nPostfach\n3000 Bern");
        invoice.TargetDossierId.Should().BeNull("eine leere Id gilt als nicht gesetzt");
        invoice.InvoiceAddressId.Should().BeNull();
        invoice.HeaderText.Should().NotContain("<script").And.StartWith("<p>Guten Tag</p>");

        RuleOf(() => InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), Header() with { Language = "es" })).Should().Be("invoice.invoice.language_invalid");
        RuleOf(() => InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), Header() with { DiscountPercent = 101m })).Should().Be(InvoiceRules.ValueOutOfRange);
        RuleOf(() => InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), Header() with { ExchangeRate = 0m })).Should().Be(InvoiceRules.ValueOutOfRange);
        RuleOf(() => InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), Header() with { AdvanceAmount = -1m })).Should().Be(InvoiceRules.AdvanceNegative);
        RuleOf(() => InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), Header() with { AddressText = new string('x', 501) })).Should().Be(InvoiceRules.TextTooLong);
        RuleOf(() => InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), Header() with { PaymentSlipKind = PaymentSlipKind.LegacyEsr }))
            .Should().Be(InvoiceRules.ValueOutOfRange, "«ESR» gibt es nur in Altdaten");
    }

    [Fact]
    public void ReplaceDraft_uebernimmt_Zeilen_Betraege_und_MwSt_Summen_aus_dem_Rechenweg()
    {
        var service = Line(1, quantity: 2m, price: 95m, kind: PriceLineKind.Service) with { Factor = 3.5m, DiscountPercent = 10m };
        var sales = Line(2, quantity: 3m, price: 12.35m);

        var invoice = Draft(service, sales);

        invoice.Lines.Select(line => line.Id).Should().Equal(service.Id, sales.Id);
        invoice.NetAmount.Should().Be(702.05m);
        invoice.DiscountAmount.Should().Be(66.50m);
        invoice.VatAmount.Should().Be(51.48m);
        invoice.GrossAmount.Should().Be(687.05m);
        invoice.RoundingDifference.Should().Be(0.02m);
        invoice.PayableAmount.Should().Be(687.05m);
        invoice.Lines[0].NetAmount.Should().Be(665.00m);
        invoice.Lines[0].Discount1Amount.Should().Be(66.50m);
        invoice.Lines[0].TotalAmount.Should().Be(598.50m);
        invoice.Lines[0].VatAmount.Should().Be(48.48m);
        invoice.Lines[0].GrossAmount.Should().Be(646.98m);
        invoice.VatTotals.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { VatCodeId = (Guid?)VatCodeId, RatePercent = (decimal?)8.1m, VatKey = "A", BaseAmount = 635.55m, VatAmount = 51.48m });
        invoice.Revision.Should().Be(1);
        invoice.ToStoredAmounts().GrossAmount.Should().Be(687.05m);
    }

    [Fact]
    public void ReplaceDraft_aendert_bestehende_Zeilen_entfernt_fehlende_und_fuegt_neue_an()
    {
        var first = Line(1);
        var second = Line(2, price: 50m);
        var invoice = Draft(first, second);
        var firstInstance = invoice.Lines[0];

        var changed = first with { Quantity = 3m, Sequence = 2 };
        var added = Line(1, price: 10m);
        var header = Header() with { DiscountPercent = 10m };
        invoice.ReplaceDraft(header, [changed, added], [], Calculate(header, [changed, added]));

        invoice.Lines.Select(line => line.Id).Should().Equal(added.Id, first.Id);
        invoice.Lines[1].Should().BeSameAs(firstInstance, "die Zeile behält ihre Identität");
        invoice.Lines[1].Quantity.Should().Be(3m);
        invoice.Lines[1].DiscountPercent.Should().Be(10m, "gespeichert wird der wirksame Rabatt (V RK-4)");
        invoice.NetAmount.Should().Be(310m);
        invoice.DiscountAmount.Should().Be(31m);
        invoice.Revision.Should().Be(2, "jede Änderung wechselt die Versionsmarke der Rechnung");
    }

    [Fact]
    public void ReplaceDraft_lehnt_Betraege_ab_die_nicht_zu_den_Zeilen_passen()
    {
        var line = Line();
        var other = Line();
        var invoice = Draft(line);

        RuleOf(() => invoice.ReplaceDraft(Header(), [line], [], Calculate(Header(), [other]))).Should().Be(InvoiceRules.AmountsMismatch);
        RuleOf(() => invoice.ReplaceDraft(Header(), [line], [], Calculate(Header(), [line, other]))).Should().Be(InvoiceRules.AmountsMismatch);
        RuleOf(() => invoice.ReplaceDraft(Header(), [line, line], [], Calculate(Header(), [line]))).Should().Be(InvoiceRules.AmountsMismatch);
        RuleOf(() => invoice.ReplaceDraft(Header(), [line with { ItemId = Guid.Empty }], [], Calculate(Header(), [line])))
            .Should().Be(InvoiceRules.RequiredPrefix + "item");
    }

    [Fact]
    public void F25_R76_Die_Abschrift_einer_Gutschrift_haelt_die_Auftragsposition_nicht_besetzt()
    {
        var position = Guid.NewGuid();
        var copied = Guid.NewGuid();
        var invoice = Draft(
            Line(1, orderPositionId: position, origin: InvoiceLineOrigin.OrderPosition),
            Line(2, orderPositionId: position, origin: InvoiceLineOrigin.Feedback),
            Line(3, orderPositionId: copied, origin: InvoiceLineOrigin.Copy),
            Line(4));

        invoice.ReservedOrderPositionIds.Should().ContainSingle("der Bezug der kopierten Position bleibt bei der ursprünglichen Rechnung").Which.Should().Be(position);
    }

    [Fact]
    public void R52_F12_Akonto_Abzuege_werden_je_Akontorechnung_gefuehrt_statt_nur_als_Summe()
    {
        var line = Line(price: 1000m);
        var header = Header() with { AdvanceAmount = 400m, AdvanceAmountForeign = 400m };
        var invoice = InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), header);
        var advanceA = Guid.NewGuid();
        var advanceB = Guid.NewGuid();

        invoice.ReplaceDraft(header, [line], [new(advanceA, 300m, 300m), new(advanceB, 100m, 100m)], Calculate(header, [line]));
        var kept = invoice.AdvanceDeductions.Single(deduction => deduction.AdvanceInvoiceId.Value == advanceA);
        invoice.ReplaceDraft(header, [line], [new(advanceA, 250m, 250m)], Calculate(header, [line]));

        invoice.AdvanceDeductions.Should().ContainSingle().Which.Should().BeSameAs(kept);
        kept.Amount.Should().Be(250m);
        invoice.AdvanceAmount.Should().Be(400m);
        invoice.GrossAmount.Should().Be(1081.00m, "das Akonto mindert nur den Zahlbetrag (R-51)");
        invoice.PayableAmount.Should().Be(681.00m);

        RuleOf(() => invoice.ReplaceDraft(header, [line], [new(invoice.Id.Value, 1m, 1m)], Calculate(header, [line]))).Should().Be(InvoiceRules.AdvanceDeductionInvalid);
        RuleOf(() => invoice.ReplaceDraft(header, [line], [new(advanceA, 1m, 1m), new(advanceA, 1m, 1m)], Calculate(header, [line]))).Should().Be(InvoiceRules.AdvanceDeductionInvalid);
        RuleOf(() => invoice.ReplaceDraft(header, [line], [new(advanceA, -1m, 0m)], Calculate(header, [line]))).Should().Be(InvoiceRules.AdvanceDeductionInvalid);
    }

    [Fact]
    public void F23_Halbe_Mietperioden_bleiben_erhalten()
    {
        var rent = Line(kind: PriceLineKind.Rent) with
        {
            Factor = 2.5m,
            DateFrom = new DateOnly(2026, 9, 1),
            DateTo = new DateOnly(2026, 11, 15),
            Periods =
            [
                new InvoiceLinePeriodData { ItemId = ItemId, Period = 2.5m, Quantity = 4m, DateFrom = new DateOnly(2026, 9, 1), DateTo = new DateOnly(2026, 11, 15) },
            ],
        };

        var invoice = Draft(rent);

        var period = invoice.Lines.Single().Periods.Should().ContainSingle().Subject;
        period.Period.Should().Be(2.5m, "im Original war die Periode ganzzahlig");
        period.LineId.Should().Be(rent.Id);
        period.InvoiceId.Should().Be(invoice.Id);
        invoice.Lines.Single().NetAmount.Should().Be(250m);

        // Dieselbe Periode bleibt beim erneuten Speichern dieselbe Zeile.
        var again = invoice.Lines.Single().ToData();
        invoice.ReplaceDraft(Header(), [again], [], Calculate(Header(), [again]));
        invoice.Lines.Single().Periods.Should().ContainSingle().Which.Should().BeSameAs(period);
    }

    [Fact]
    public void R75_Abschliessen_setzt_Nummer_Datum_Referenz_Momentaufnahmen_Status_45_und_den_Uebergabesatz()
    {
        var invoice = Draft(Header() with { InvoiceDate = new DateOnly(2026, 11, 1) }, Line());

        FinalizeDraft(invoice);

        invoice.Status.Should().Be(InvoiceStatus.Final);
        invoice.IsFinal.Should().BeTrue();
        invoice.IsLocked.Should().BeTrue();
        invoice.Number.Should().Be(1256965);
        invoice.InvoiceDate.Should().Be(Today, "Rechnungsdatum = Tag des Abschliessens");
        invoice.PaymentReferenceType.Should().Be(PaymentReferenceType.Qrr);
        invoice.PaymentReference.Should().Be(ValidQrr);
        invoice.DebtorSnapshot.Should().BeEquivalentTo(Debtor());
        invoice.PaymentSnapshot.Should().BeEquivalentTo(Payment());
        invoice.FinalizedAt.Should().Be(Now);
        invoice.FinalizedByUserId.Should().Be(ClerkId);
        invoice.GrossAmount.Should().Be(108.10m);
        invoice.LedgerExportState.Should().Be(LedgerExportState.Pending);
        invoice.LedgerExport.Should().NotBeNull();
        invoice.LedgerExport!.State.Should().Be(LedgerExportState.Pending);
        invoice.LedgerExport.QueuedAt.Should().Be(Now);
        invoice.Journal.Select(entry => entry.Kind).Should().Equal(InvoiceJournalKind.Finalized, InvoiceJournalKind.LedgerQueued);
        invoice.Journal.First().Text.Should().Contain("1256965");
    }

    [Fact]
    public void F21_F26_Status_45_und_Uebergabe_sind_getrennt_ohne_Uebergabe_entsteht_kein_Satz()
    {
        var invoice = FinalizeDraft(Draft(Line()), queue: false);

        invoice.Status.Should().Be(InvoiceStatus.Final, "die Rechnung ist gesperrt, unabhängig von der Übergabe");
        invoice.LedgerExportState.Should().Be(LedgerExportState.NotRequired);
        invoice.LedgerExport.Should().BeNull();
        RuleOf(() => invoice.ConfirmLedgerExport(Now, "X")).Should().Be(InvoiceRules.LedgerNotQueued);
    }

    [Fact]
    public void F10_R70_Eine_definitive_Rechnung_laesst_sich_weder_aendern_noch_abschliessen_noch_loeschen()
    {
        var line = Line();
        var invoice = FinalizeDraft(Draft(line));

        RuleOf(() => invoice.ReplaceDraft(Header(), [line], [], Calculate(Header(), [line]))).Should().Be(InvoiceRules.NotEditable);
        RuleOf(() => FinalizeDraft(invoice, number: 2)).Should().Be(InvoiceRules.NotEditable);
        RuleOf(invoice.MarkDeleted).Should().Be(InvoiceRules.NotDeletable);
        RuleOf(() => invoice.MarkDeleted(Now, "tester")).Should().Be(InvoiceRules.NotDeletable);
        RuleOf(() => ((ISoftDeleteStamp)invoice).MarkDeleted(Now, "tester")).Should().Be(InvoiceRules.NotDeletable, "auch der Löschstempel der Persistenz prüft den Status");

        invoice.IsDeleted.Should().BeFalse();
        invoice.Number.Should().Be(1256965);
    }

    [Fact]
    public void R78_Ein_Entwurf_ist_loeschbar_und_verliert_dabei_seine_Akonto_Abzuege()
    {
        var line = Line(price: 1000m);
        var header = Header() with { AdvanceAmount = 100m, AdvanceAmountForeign = 100m };
        var invoice = InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), header);
        invoice.ReplaceDraft(header, [line], [new(Guid.NewGuid(), 100m, 100m)], Calculate(header, [line]));

        invoice.MarkDeleted();
        ((ISoftDeleteStamp)invoice).MarkDeleted(Now, "tester");

        invoice.AdvanceDeductions.Should().BeEmpty();
        invoice.IsDeleted.Should().BeTrue();
        invoice.DeletedBy.Should().Be("tester");
    }

    [Fact]
    public void F18_R60_Ohne_gueltige_Nummer_wird_nicht_abgeschlossen()
    {
        var invoice = Draft(Line());
        var amounts = InvoiceAmounts.Calculate(invoice.ToAmountsInput(true), Options);

        RuleOf(() => invoice.Finalize(0, Today, PaymentReferenceType.Qrr, ValidQrr, Debtor(), Payment(), amounts, ClerkId, Now, true))
            .Should().Be(InvoiceRules.NumberInvalid, "im Original war Status 45 mit Nummer 0 möglich");

        invoice.Status.Should().Be(InvoiceStatus.Draft);
        invoice.Number.Should().BeNull();
    }

    [Fact]
    public void R74_Abschliessen_verlangt_Positionen_Konto_MwSt_Code_und_Satz()
    {
        InvoiceStatusRules.FinalizeObstacles(Draft()).Select(obstacle => obstacle.Rule).Should().Equal(InvoiceRules.NoLines);
        InvoiceStatusRules.FinalizeObstacles(Draft(Line(account: " "))).Select(obstacle => obstacle.Rule).Should().Equal(InvoiceRules.LineWithoutAccount);
        InvoiceStatusRules.FinalizeObstacles(Draft(Line(withVatCode: false))).Select(obstacle => obstacle.Rule).Should().Equal(InvoiceRules.LineWithoutVatCode);
        InvoiceStatusRules.FinalizeObstacles(Draft(Line(rate: null))).Select(obstacle => obstacle.Rule).Should().Equal(InvoiceRules.LineWithoutVatRate);
        InvoiceStatusRules.FinalizeObstacles(Draft(Line(account: string.Empty, rate: null), Line(2, withVatCode: false)))
            .Select(obstacle => obstacle.Rule)
            .Should().Equal(InvoiceRules.LineWithoutAccount, InvoiceRules.LineWithoutVatCode, InvoiceRules.LineWithoutVatRate);
        InvoiceStatusRules.FinalizeObstacles(Draft(Line())).Should().BeEmpty();
        InvoiceStatusRules.FinalizeObstacles(FinalizeDraft(Draft(Line()))).Select(obstacle => obstacle.Rule).Should().Equal(InvoiceRules.NotEditable);

        RuleOf(() => FinalizeDraft(Draft())).Should().Be(InvoiceRules.NoLines);
        RuleOf(() => FinalizeDraft(Draft(Line(rate: null)))).Should().Be(InvoiceRules.LineWithoutVatRate, "ein Code ohne Satz verhindert das Abschliessen (R-43, F-17)");
    }

    [Fact]
    public void R62_R74_Abschliessen_prueft_die_Zahlungsreferenz()
    {
        var amounts = (InvoiceDocument invoice) => InvoiceAmounts.Calculate(invoice.ToAmountsInput(true), Options);
        var wrongCheckDigit = Draft(Line());
        var tooLong = Draft(Line());
        var withoutSlip = Draft(Header() with { PaymentSlipKind = PaymentSlipKind.None }, Line());
        var scor = Draft(Line());

        RuleOf(() => wrongCheckDigit.Finalize(1, Today, PaymentReferenceType.Qrr, "123456000125696500200000018", Debtor(), Payment(), amounts(wrongCheckDigit), ClerkId, Now, true))
            .Should().Be(InvoiceRules.PaymentReferenceInvalid);
        RuleOf(() => tooLong.Finalize(1, Today, PaymentReferenceType.Qrr, ValidQrr + "0", Debtor(), Payment(), amounts(tooLong), ClerkId, Now, true))
            .Should().Be(InvoiceRules.PaymentReferenceInvalid, "eine Referenz mit mehr als 27 Stellen wird nie gespeichert (F-19)");

        withoutSlip.Finalize(1, Today, PaymentReferenceType.None, "wird verworfen", Debtor(), Payment(string.Empty), amounts(withoutSlip), ClerkId, Now, true);
        withoutSlip.PaymentReference.Should().BeEmpty();
        withoutSlip.PaymentReferenceType.Should().Be(PaymentReferenceType.None);

        const string creditorReference = "RF6000012300000001256965";
        var scorPayment = Payment() with { Account = PlainIban, ReferenceType = PaymentReferenceType.Scor, Reference = creditorReference };
        scor.Finalize(2, Today, PaymentReferenceType.Scor, "RF60 0001 2300 0000 0125 6965", Debtor(), scorPayment, amounts(scor), ClerkId, Now, true);
        scor.PaymentReference.Should().Be(creditorReference, "gespeichert wird ohne Leerzeichen");
    }

    [Fact]
    public void F19_F20_Zu_lange_Angaben_des_Zahlteils_verhindern_das_Abschliessen_statt_still_gekuerzt_zu_werden()
    {
        var invoice = Draft(Line());
        var amounts = InvoiceAmounts.Calculate(invoice.ToAmountsInput(true), Options);
        var longName = new string('M', 71);
        var payment = Payment() with { CreditorName = longName };

        var act = () => invoice.Finalize(1, Today, PaymentReferenceType.Qrr, ValidQrr, Debtor(), payment, amounts, ClerkId, Now, true);

        var exception = act.Should().Throw<BusinessRuleViolationException>().Which;
        exception.Rule.Should().Be(InvoiceRules.PaymentSlipInvalid);
        exception.Message.Should().Contain("Zahlungsempfänger: Der Name ist länger als 70 Zeichen (71).");
        invoice.Status.Should().Be(InvoiceStatus.Draft, "die Rechnung bleibt änderbar, bis die Angaben stimmen");
        invoice.Number.Should().BeNull("ohne Abschluss ist keine Nummer verbraucht");
        invoice.PaymentSnapshot.Should().BeNull();

        InvoiceStatusRules.PaymentSlipObstacles(invoice.Kind, invoice.PaymentSlipKind, Debtor(), payment with { Reference = string.Empty }, includeReference: false)
            .Should().ContainSingle("die Vorprüfung vor der Nummernvergabe meldet denselben Befund")
            .Which.Rule.Should().Be(InvoiceRules.PaymentSlipInvalid);
    }

    [Fact]
    public void R61_Ohne_faelligen_Zahlteil_werden_die_Angaben_nicht_als_Zahlteil_geprueft()
    {
        var longName = new string('M', 71);
        var payment = Payment(string.Empty) with { CreditorName = longName, Account = PlainIban };

        InvoiceStatusRules.PaymentSlipObstacles(InvoiceKind.CreditNote, PaymentSlipKind.Qr, Debtor(), payment).Should().BeEmpty("eine Gutschrift erhält keinen Zahlteil");
        InvoiceStatusRules.PaymentSlipObstacles(InvoiceKind.Invoice, PaymentSlipKind.None, Debtor(), payment).Should().BeEmpty();
        InvoiceStatusRules.PaymentSlipObstacles(InvoiceKind.Invoice, PaymentSlipKind.Qr, Debtor(), payment with { PayableAmount = 0m }).Should().BeEmpty();
        InvoiceStatusRules.PaymentSlipObstacles(InvoiceKind.Invoice, PaymentSlipKind.Qr, Debtor(), payment with { CurrencyIsoCode = "USD" }).Should().BeEmpty();
        InvoiceStatusRules.PaymentSlipObstacles(InvoiceKind.Invoice, PaymentSlipKind.Qr, Debtor(), payment with { Account = " " }).Should().BeEmpty();

        var plain = Draft(Header() with { PaymentSlipKind = PaymentSlipKind.None }, Line());
        plain.Finalize(3, Today, PaymentReferenceType.None, string.Empty, Debtor(), payment, InvoiceAmounts.Calculate(plain.ToAmountsInput(true), Options), ClerkId, Now, true);
        plain.IsFinal.Should().BeTrue("ohne Zahlteil stehen die Bankangaben als Text auf der Rechnung (R-61)");
    }

    [Fact]
    public void F07_Die_Momentaufnahme_traegt_dieselbe_Referenz_wie_die_Rechnung()
    {
        var invoice = Draft(Line());
        var amounts = InvoiceAmounts.Calculate(invoice.ToAmountsInput(true), Options);
        var other = PaymentReference.BuildQrr("123456", 1256966, 20000001, null, false).Value;

        RuleOf(() => invoice.Finalize(1, Today, PaymentReferenceType.Qrr, ValidQrr, Debtor(), Payment(other), amounts, ClerkId, Now, true))
            .Should().Be(InvoiceRules.PaymentSlipInvalid, "Rechnung, Druck und Zahlteil tragen eine einzige Referenz");
        invoice.IsDraft.Should().BeTrue();

        invoice.Finalize(1, Today, PaymentReferenceType.Qrr, "12 34560 00125 69650 02000 00017", Debtor(), Payment(), amounts, ClerkId, Now, true);
        invoice.PaymentReference.Should().Be(ValidQrr);
    }

    [Fact]
    public void R76_Eine_Gutschrift_erhaelt_keinen_Zahlteil_und_keine_Referenz()
    {
        var header = Header(InvoiceKind.CreditNote) with { SourceInvoiceId = Guid.NewGuid() };
        var line = Line(orderPositionId: Guid.NewGuid(), origin: InvoiceLineOrigin.Copy);
        var withReference = InvoiceTestData.Draft(header, line);
        var plain = InvoiceTestData.Draft(header, line with { Id = InvoiceLineId.New() });
        var amounts = InvoiceAmounts.Calculate(plain.ToAmountsInput(true), Options);

        RuleOf(() => FinalizeDraft(withReference)).Should().Be(InvoiceRules.CreditNoteWithoutSlip);
        plain.Finalize(7, Today, PaymentReferenceType.None, string.Empty, Debtor(), Payment(string.Empty), amounts, ClerkId, Now, true);

        plain.Kind.Should().Be(InvoiceKind.CreditNote);
        plain.GrossAmount.Should().Be(108.10m, "Beträge der Gutschrift bleiben positiv; das Vorzeichen setzt die Übergabe");
        plain.SourceInvoiceId.Should().Be(header.SourceInvoiceId);
        plain.ReservedOrderPositionIds.Should().BeEmpty();
    }

    [Fact]
    public void Uebergabe_bestaetigen_melden_und_erneut_einstellen_ist_wiederholbar()
    {
        var invoice = FinalizeDraft(Draft(Line()));
        var later = Now.AddHours(1);

        invoice.FailLedgerExport("Zwischendatenbank nicht erreichbar", later);
        invoice.FailLedgerExport("Zwischendatenbank nicht erreichbar");
        invoice.LedgerExportState.Should().Be(LedgerExportState.Failed);
        invoice.LedgerExport!.Attempts.Should().Be(2);
        invoice.LedgerExport.LastError.Should().Be("Zwischendatenbank nicht erreichbar");

        invoice.ConfirmLedgerExport(later, " AB-77 ");
        invoice.ConfirmLedgerExport(later.AddMinutes(5), "AB-78");
        invoice.LedgerExportState.Should().Be(LedgerExportState.Exported);
        invoice.LedgerExportedAt.Should().Be(later);
        invoice.LedgerExport.ExternalReference.Should().Be("AB-77", "ein bestätigter Satz bleibt unverändert");
        invoice.LedgerExport.LastError.Should().BeEmpty();
        RuleOf(() => invoice.FailLedgerExport("zu spät")).Should().Be(InvoiceRules.LedgerAlreadyExported);

        invoice.RequeueLedgerExport(later.AddDays(1));
        invoice.LedgerExportState.Should().Be(LedgerExportState.Pending);
        invoice.LedgerExportedAt.Should().BeNull();
        invoice.LedgerExport.ExternalReference.Should().BeEmpty();
        invoice.Status.Should().Be(InvoiceStatus.Final, "die Übergabe ändert die Rechnung nicht");
        invoice.Journal.Select(entry => entry.Kind).Should().Equal(
            InvoiceJournalKind.Finalized,
            InvoiceJournalKind.LedgerQueued,
            InvoiceJournalKind.LedgerFailed,
            InvoiceJournalKind.LedgerExported,
            InvoiceJournalKind.LedgerQueued);
    }

    [Fact]
    public void Eine_ohne_Uebergabe_abgeschlossene_Rechnung_kann_nachtraeglich_eingestellt_werden_ein_Entwurf_nicht()
    {
        var final = FinalizeDraft(Draft(Line()), queue: false);
        var draft = Draft(Line());

        final.RequeueLedgerExport();

        final.LedgerExportState.Should().Be(LedgerExportState.Pending);
        final.LedgerExport!.QueuedAt.Should().Be(Now, "ohne Zeitpunkt gilt der des Abschliessens");
        RuleOf(() => draft.RequeueLedgerExport()).Should().Be(InvoiceRules.LedgerNotQueued);
        RuleOf(() => draft.FailLedgerExport("x")).Should().Be(InvoiceRules.LedgerNotQueued);
    }

    [Fact]
    public void Das_Journal_nimmt_in_jedem_Status_Eintraege_an_und_kuerzt_lange_Texte()
    {
        var invoice = FinalizeDraft(Draft(Line()));

        var entry = invoice.AddJournal(InvoiceJournalKind.Mailed, Now, ClerkId, new string('x', 600));

        entry.InvoiceId.Should().Be(invoice.Id);
        entry.Text.Should().HaveLength(500);
        entry.UserId.Should().Be(ClerkId);
        invoice.Journal.Should().Contain(entry);
    }

    [Fact]
    public void Uebernahme_legt_einen_unveraenderlichen_Beleg_mit_den_gespeicherten_Betraegen_an()
    {
        var line = new InvoiceLegacyLineData
        {
            LegacyId = 9001,
            Line = new InvoiceLineData
            {
                Id = InvoiceLineId.New(),
                Sequence = 1,
                ItemName = new string('n', 600),
                Kind = PriceLineKind.Other,
                Quantity = 2m,
                UnitPrice = 10.005m,
                DiscountPercent = 150m,
                VatRatePercent = 7.7m,
                Periods = [new InvoiceLinePeriodData { LegacyId = 31, Period = 3m, Quantity = 1m, LegacyRentAccountLineId = 88 }],
            },
            Home = new PriceAmounts(20.01m, 1.111m, 0m, 0m, 0m, 18.90m),
            Foreign = PriceAmounts.Zero,
            VatAmount = 1.46m,
            GrossAmount = 20.36m,
        };
        var data = new InvoiceLegacyData
        {
            LegacyId = 4711,
            Number = 990001,
            Status = InvoiceStatus.Final,
            Header = new InvoiceHeaderData { Language = "xx", ExchangeRate = 0m, PaymentSlipKind = PaymentSlipKind.LegacyEsr, AddressText = new string('a', 700) },
            NetAmount = 20.01m,
            GrossAmount = 20.35m,
            RoundingDifference = -0.01m,
            PaymentReference = "  " + ValidQrr + "  ",
            PaymentReferenceType = PaymentReferenceType.Qrr,
            Lines = [line],
            VatTotals = [new InvoiceVatGroup(null, 7.7m, 18.90m, 1.46m, 0m, 0m)],
        };

        var invoice = InvoiceDocument.ImportLegacy(data);

        invoice.IsLegacy.Should().BeTrue();
        invoice.LegacyId.Should().Be(4711);
        invoice.Id.IsEmpty.Should().BeFalse();
        invoice.Status.Should().Be(InvoiceStatus.Final);
        invoice.Number.Should().Be(990001);
        invoice.DossierId.Should().Be(Guid.Empty, "leere Verweise sind bei übernommenen Rechnungen zulässig (7.4)");
        invoice.Language.Should().Be("de");
        invoice.ExchangeRate.Should().Be(1m);
        invoice.PaymentSlipKind.Should().Be(PaymentSlipKind.LegacyEsr);
        invoice.AddressText.Should().HaveLength(500);
        invoice.GrossAmount.Should().Be(20.35m, "Beträge wie gespeichert, nichts wird neu gerechnet");
        invoice.RoundingDifference.Should().Be(-0.01m);
        invoice.PaymentReference.Should().Be(ValidQrr);
        invoice.LedgerExportState.Should().Be(LedgerExportState.LegacyAssumed);
        invoice.LedgerExport.Should().BeNull();
        invoice.DebtorSnapshot.Should().BeNull("Momentaufnahmen übernommener Rechnungen bleiben leer (7.2)");

        var imported = invoice.Lines.Single();
        imported.LegacyId.Should().Be(9001);
        imported.ItemId.Should().Be(Guid.Empty);
        imported.ItemName.Should().HaveLength(500);
        imported.DiscountPercent.Should().Be(150m, "alte Werte bleiben, soweit die Spalte sie fasst");
        imported.NetAmount.Should().Be(20.01m);
        imported.Discount1Amount.Should().Be(1.11m);
        imported.GrossAmount.Should().Be(20.36m);
        imported.Periods.Single().LegacyId.Should().Be(31);
        invoice.VatTotals.Single().VatAmount.Should().Be(1.46m);

        var act = () => invoice.ReplaceDraft(Header(), [], [], InvoiceAmountsResult.Empty);
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(InvoiceRules.NotEditable);
        RuleOf(() => invoice.RequeueLedgerExport(Now)).Should().Be(InvoiceRules.LedgerNotQueued, "übernommene Rechnungen werden nie erneut geliefert");
        RuleOf(invoice.MarkDeleted).Should().Be(InvoiceRules.NotDeletable);
    }

    [Theory]
    [InlineData(40, 5, 40, LedgerExportState.NotRequired)]
    [InlineData(45, 0, 45, LedgerExportState.LegacyAssumed)]
    [InlineData(20, 5, 45, LedgerExportState.LegacyAssumed)]
    [InlineData(20, 0, 35, LedgerExportState.NotRequired)]
    [InlineData(35, 0, 35, LedgerExportState.NotRequired)]
    public void Uebernahme_setzt_Status_und_Stand_der_Uebergabe_nach_7_4(int legacyStatus, long number, int status, LedgerExportState ledger)
    {
        var invoice = InvoiceDocument.ImportLegacy(new InvoiceLegacyData { LegacyId = 1, Status = legacyStatus, Number = number });

        invoice.Status.Should().Be(status);
        invoice.LedgerExportState.Should().Be(ledger);
        invoice.Number.Should().Be(number > 0 ? number : null);
    }

    [Fact]
    public void Ein_uebernommener_Entwurf_wird_beim_ersten_Speichern_eine_gewoehnliche_Rechnung()
    {
        var invoice = InvoiceDocument.ImportLegacy(new InvoiceLegacyData { LegacyId = 2, Status = InvoiceStatus.Draft, GrossAmount = 55.55m });
        var line = Line();

        invoice.IsLegacy.Should().BeTrue();
        invoice.ReplaceDraft(Header(), [line], [], Calculate(Header(), [line]));

        invoice.IsLegacy.Should().BeFalse("ab dann gilt die eindeutige Nummer und der Rechenweg des Nachbaus (7.2)");
        invoice.LegacyId.Should().Be(2);
        invoice.GrossAmount.Should().Be(108.10m);
    }
}
