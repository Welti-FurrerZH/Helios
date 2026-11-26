#if HELIOS_INVOICE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;
using Helios.Modules.Invoice.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Invoice.Tests.Uebernahme;

/// <summary>
/// Rest der Akontorechnung im Dialog «Akonto» (R-52), berichtigt nach betraege/B5 und uebernahme/B3:
/// Gutschriften der Akontorechnung und die Anrechnung im Altsystem (<c>decAkonto</c>) zählen mit. Der
/// Abzug einer per Gutschrift stornierten Rechnung zählt weiter voll (Nachprüfung zu betraege/B5 b).
/// Ohne Datenbank; alle Beträge sind frei erfunden.
/// </summary>
public sealed class AdvanceBalancesTests
{
    private static readonly Guid _tenant = Guid.Parse("7e000000-0000-0000-0000-000000000001");
    private static readonly Guid _chf = Guid.Parse("0193b000-0000-7000-8000-000000000007");

    [Fact]
    public void B5a_Eine_definitive_Gutschrift_der_Akontorechnung_mindert_ihren_Rest()
    {
        var advance = Head(5001, new DateOnly(2026, 3, 1), 10_000m);
        var partial = Head(5002, new DateOnly(2026, 3, 2), 10_000m);

        var rows = AdvanceBalances.Compute(
            [advance, partial],
            [],
            [new AdvanceCredited(advance.Id.Value, 10_000m, 10_000m), new AdvanceCredited(partial.Id.Value, 4_000m, 4_000m)],
            []);

        rows[0].RemainingAmount.Should().Be(0m, "die stornierte Akontorechnung lässt sich nicht mehr abziehen");
        rows[1].RemainingAmount.Should().Be(6_000m, "eine Teilgutschrift mindert nur um ihren Betrag");
        rows[1].RemainingAmountForeign.Should().Be(6_000m);
    }

    [Fact]
    public void B5b_Der_Abzug_einer_per_Gutschrift_stornierten_Schlussrechnung_zaehlt_weiter_voll()
    {
        // Akontorechnung A 10'000; Schlussrechnung F 50'000 mit Abzug 10'000 (Zahlbetrag 40'000);
        // Storno-Gutschrift C 50'000 ohne Akonto (R-76). Bezahlt sind 10'000 + 40'000 − 50'000 = 0:
        // C hat das Akonto zurückgegeben. Die korrigierte Rechnung F2 verlangt die vollen 50'000.
        var advance = Head(5001, new DateOnly(2026, 3, 1), 10_000m);
        var final = InvoiceDocumentId.New();

        var rows = AdvanceBalances.Compute(
            [advance],
            [new AdvanceDeducted(advance.Id, final, 10_000m, 10_000m)],
            [new AdvanceCredited(final.Value, 50_000m, 50_000m)],
            []);

        rows[0].DeductedAmount.Should().Be(10_000m);
        rows[0].RemainingAmount.Should().Be(0m, "mit erneutem Abzug bezahlte der Kunde 40'000 für 50'000 Leistung");
    }

    [Fact]
    public void B5b_Auch_eine_Teilgutschrift_der_abziehenden_Rechnung_gibt_kein_Akonto_frei()
    {
        var advance = Head(5001, new DateOnly(2026, 3, 1), 10_000m);
        var final = InvoiceDocumentId.New();
        var other = InvoiceDocumentId.New();

        var rows = AdvanceBalances.Compute(
            [advance],
            [new AdvanceDeducted(advance.Id, final, 6_000m, 6_000m), new AdvanceDeducted(advance.Id, other, 1_000m, 1_000m)],
            [new AdvanceCredited(final.Value, 25_000m, 25_000m)],
            []);

        rows[0].DeductedAmount.Should().Be(7_000m, "die Teilgutschrift schreibt Leistung gut, nicht das Akonto");
        rows[0].RemainingAmount.Should().Be(3_000m);
    }

    [Fact]
    public void B5b_Ohne_Gutschrift_zaehlt_der_Abzug_voll()
    {
        var advance = Head(5001, new DateOnly(2026, 3, 1), 10_000m);

        var rows = AdvanceBalances.Compute([advance], [new AdvanceDeducted(advance.Id, InvoiceDocumentId.New(), 2_500m, 2_400m)], [], []);

        rows[0].DeductedAmount.Should().Be(2_500m);
        rows[0].DeductedAmountForeign.Should().Be(2_400m);
        rows[0].RemainingAmount.Should().Be(7_500m);
    }

    [Fact]
    public void B3_Das_Akonto_spaeterer_uebernommener_Rechnungen_gilt_bei_uebernommenen_Akontorechnungen_als_angerechnet()
    {
        var advance = Head(2301, new DateOnly(2023, 2, 1), 20_000m, isLegacy: true);
        var final = new LegacyAdvanceUse(InvoiceDocumentId.New(), new DateOnly(2024, 5, 1), 20_000m, 20_000m);

        var rows = AdvanceBalances.Compute([advance], [], [], [final]);

        rows[0].DeductedAmount.Should().Be(20_000m);
        rows[0].RemainingAmount.Should().Be(0m, "im Altsystem schon über decAkonto angerechnet: kein zweiter Abzug");
    }

    [Fact]
    public void B3_Verteilt_wird_der_Reihe_nach_aelteste_Akontorechnung_zuerst_und_nur_auf_spaetere_Rechnungen()
    {
        var first = Head(2301, new DateOnly(2023, 2, 1), 10_000m, isLegacy: true);
        var second = Head(2302, new DateOnly(2023, 6, 1), 10_000m, isLegacy: true);
        var late = Head(2401, new DateOnly(2024, 8, 1), 5_000m, isLegacy: true);
        var nachbau = Head(2601, new DateOnly(2026, 1, 5), 3_000m);
        var uses = new[]
        {
            new LegacyAdvanceUse(InvoiceDocumentId.New(), new DateOnly(2022, 12, 1), 9_999m, 9_999m), // vor allen Akontorechnungen
            new LegacyAdvanceUse(InvoiceDocumentId.New(), new DateOnly(2024, 5, 1), 15_000m, 15_000m),
        };

        var rows = AdvanceBalances.Compute([first, second, late, nachbau], [], [], uses);

        rows.Select(row => row.RemainingAmount).Should().Equal(0m, 5_000m, 5_000m, 3_000m);
    }

    [Fact]
    public void B3_Die_Anrechnung_im_Altsystem_fuellt_nur_den_Rest_nach_Abzuegen_und_Gutschriften()
    {
        var advance = Head(2301, new DateOnly(2023, 2, 1), 10_000m, isLegacy: true);

        var rows = AdvanceBalances.Compute(
            [advance],
            [new AdvanceDeducted(advance.Id, InvoiceDocumentId.New(), 4_000m, 4_000m)],
            [],
            [new LegacyAdvanceUse(InvoiceDocumentId.New(), new DateOnly(2024, 5, 1), 20_000m, 20_000m)]);

        rows[0].DeductedAmount.Should().Be(10_000m);
        rows[0].RemainingAmount.Should().Be(0m);
    }

    [Fact]
    public void B5_Die_Abfragen_des_Rests_sind_uebersetzbar_und_laufen_ueber_Quelle_Dossier_und_Akontorechnung()
    {
        using var context = InvoiceModelTests.CreateContext(_tenant);
        var store = new InvoiceReadStore(context);
        var except = InvoiceDocumentId.New();

        var deducted = store.AdvanceDeductedQuery([InvoiceDocumentId.New()], except).ToQueryString();
        var credited = store.CreditedQuery([Guid.NewGuid(), Guid.NewGuid()]).ToQueryString();
        var legacy = store.LegacyAdvanceUseQuery(Guid.NewGuid(), Guid.NewGuid(), except).ToQueryString();
        var heads = store.AdvanceInvoicesQuery(Guid.NewGuid(), Guid.NewGuid(), except).ToQueryString();

        deducted.Should().Contain("invoice.invoice_advance_deductions").And.Contain("JOIN").And.Contain("GROUP BY");
        credited.Should().Contain("source_invoice_id").And.Contain("i.status >= 40").And.Contain("sum(").And.Contain("is_deleted").And.Contain("tenant_id");
        legacy.Should().Contain("legacy_id IS NOT NULL").And.Contain("advance_amount").And.Contain("dossier_id").And.Contain("is_deleted");
        heads.Should().Contain("is_legacy");
    }

    [Fact]
    public void B3_Das_Akonto_uebernommener_Rechnungen_zaehlt_auch_nach_dem_Speichern_im_Nachbau_abzueglich_eigener_Abzuege()
    {
        using var context = InvoiceModelTests.CreateContext(_tenant);
        var store = new InvoiceReadStore(context);

        var sql = store.LegacyAdvanceUseQuery(Guid.NewGuid(), Guid.NewGuid(), InvoiceDocumentId.New()).ToQueryString();

        sql.Should().Contain("legacy_id IS NOT NULL", "ein gespeicherter oder abgeschlossener Entwurf verliert IsLegacy, nicht LegacyId");
        sql.Should().NotContain("is_legacy");
        sql.Should().NotContain("status >= 40", "das Akonto eines übernommenen Entwurfs zählt wie die Abzüge von Entwürfen");
        sql.Should().Contain("invoice.invoice_advance_deductions", "Akonto minus eigene Abzüge");
        sql.Should().Contain("COALESCE");
    }

    private static AdvanceInvoiceHead Head(long number, DateOnly date, decimal gross, bool isLegacy = false) =>
        new(InvoiceDocumentId.New(), number, date, _chf, gross, gross, isLegacy);
}
#endif
