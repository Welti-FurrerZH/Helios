using FluentAssertions;
using Helios.Modules.Invoice.Application.Ledger;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Ledger;

/// <summary>
/// Die Zeilen der Zwischendatenbank der Buchhaltung, Feld für Feld wie das Original sie schreibt
/// (Reg. C-070; <c>usp_INVO_SaveInvoice.sql:1174-1289</c>, <c>:1397-1529</c>, <c>:1560-1660</c>), mit
/// den Berichtigungen aus F-21.
/// </summary>
public sealed class LedgerInterfaceRowsTests
{
    private static readonly LedgerInterfaceOptions _options = new() { ClientNumber = 77 };

    [Fact]
    public void Kopfzeile_einer_Rechnung_in_Hauswaehrung()
    {
        var record = Record(LedgerTestData.Final(valueDate: new DateOnly(2026, 11, 18)));

        var head = LedgerInterfaceRows.Build(record, _options).Value.Head;

        head.Status.Should().Be(1);
        head.TAart.Should().Be(150);
        head.ExpTArt.Should().Be(151);
        head.Mandant.Should().Be(77, "F-14: der Mandant ist eine Einstellung der Schnittstelle");
        head.GB.Should().Be(0);
        head.BelegArt.Should().Be("R");
        head.RechnungsNr.Should().Be(LedgerTestData.Number);
        head.DebitorenNr.Should().Be(20_000_001);
        head.DebitorenAdrNr.Should().Be(4711);
        head.KontaktDebitor.Should().Be(0);
        head.FakturaAdressNr.Should().Be(4712);
        head.KontaktFakturaAdr.Should().Be(3);
        head.KontierungsVorschlag.Should().Be(10);
        head.ProjektNrBelastung.Should().Be(1_500_001);
        head.FakturaDatum.Should().Be(new DateTime(2026, 11, 20));
        head.FibuDatum.Should().Be(new DateTime(2026, 11, 18));
        head.DispoDatum.Should().Be(new DateTime(2026, 11, 20));
        head.ZahlkonditionNr.Should().Be(3);
        head.ISO.Should().Be("CHF");
        head.BelegTotalBW.Should().Be(687.05m);
        head.BelegTotalLW.Should().Be(687.05m);
        head.Kurs.Should().Be(100m);
        head.Bereich.Should().Be(150);
        head.ESRVerfahren.Should().Be(0);
        head.Bemerkung.Should().Be("1500001", "Dossier-Nummer, weil die Rechnung Positionen aus Aufträgen trägt");
        head.Referenz.Should().Be("Beispiel Handels GmbH");
        head.AbaVersion.Should().Be(0);
        head.BiUpdateMode.Should().Be(0);
        head.BiLocked.Should().Be(0);
        head.BiCheck.Should().Be(0);
        head.CreatedBy.Should().Be(12);
        head.ModifiedBy.Should().Be(12, "ohne Nummer des abschliessenden Benutzers gilt die des Erstellers");
        head.Modified.Should().Be(new DateTime(2026, 11, 20, 10, 30, 0), "Ortszeit wie im Original, nicht UTC");
    }

    [Fact]
    public void Die_QR_Referenz_steht_in_der_Kopfzeile_das_ESR_Verfahren_bleibt_0()
    {
        // Reg. C-002, F-21: Das Original schreibt die Referenz nur bei IsISR = 1.
        var head = LedgerInterfaceRows.Build(Record(LedgerTestData.Final()), _options).Value.Head;

        head.ESRNr.Should().Be(LedgerTestData.QrReference);
        head.ESRVerfahren.Should().Be(0);
    }

    [Fact]
    public void Ohne_Valutadatum_bleibt_das_Fibu_Datum_leer()
    {
        var head = LedgerInterfaceRows.Build(Record(LedgerTestData.Final()), _options).Value.Head;

        head.FibuDatum.Should().BeNull();
    }

    [Fact]
    public void Positionszeilen_tragen_den_Betrag_mit_MwSt_und_die_MwSt_mit_umgekehrtem_Vorzeichen()
    {
        var rows = LedgerInterfaceRows.Build(Record(LedgerTestData.Final()), _options).Value;

        rows.Positions.Should().HaveCount(3);
        var first = rows.Positions[0];
        first.Status.Should().Be(1);
        first.TArt.Should().Be(160);
        first.ExpTArt.Should().Be(161);
        first.Mandant.Should().Be(77);
        first.GB.Should().Be(0);
        first.RechnungsNr.Should().Be(LedgerTestData.Number);
        first.PosNr.Should().Be(1);
        first.Konto.Should().Be(3400);
        first.Kostenstelle.Should().Be(150_003);
        first.Projekt.Should().Be(1_500_001);
        first.BetragPositionBW.Should().Be(646.98m);
        first.BetragPositionLW.Should().Be(646.98m);
        first.BetragMWStBW.Should().Be(-48.48m);
        first.BetragMWStLW.Should().Be(-48.48m);
        first.MWStCode.Should().Be("V81");
        first.MWStSatz.Should().Be(8.1m);
        first.Lieferdatum.Should().Be(new DateTime(2026, 11, 20));
        first.Bemerkung.Should().Be("Zügelmann, Stunden gemäss Rapp");
        first.CreatedBy.Should().Be(12);
        rows.Positions.Select(position => position.PosNr).Should().Equal(1, 2, 3);
        rows.Positions.Sum(position => position.BetragPositionLW).Should().Be(rows.Head.BelegTotalLW, "Kopf und Positionen stimmen überein");
    }

    [Fact]
    public void Die_Rundungszeile_traegt_den_Betrag_ohne_MwSt_und_auf_Wunsch_ein_eigenes_Konto()
    {
        var record = Record(LedgerTestData.Final());

        var asOriginal = LedgerInterfaceRows.Build(record, _options).Value.Positions[2];
        var ownAccount = LedgerInterfaceRows.Build(record, _options with { RoundingAccountNumber = "6990" }).Value.Positions[2];

        asOriginal.Bemerkung.Should().Be("Rundungsdifferenz");
        asOriginal.BetragPositionBW.Should().Be(0.02m);
        asOriginal.BetragPositionLW.Should().Be(0.02m);
        asOriginal.BetragMWStBW.Should().Be(0m);
        asOriginal.BetragMWStLW.Should().Be(0m);
        asOriginal.Konto.Should().Be(3400, "wie das Original: Konto der ersten Position");
        ownAccount.Konto.Should().Be(6990, "Reg. C-070: das Konto der Rundung legt die Schnittstelle fest");
    }

    [Fact]
    public void Mit_eigenem_Konto_der_Rundung_gilt_die_Regel_des_Bilanzkontos_fuer_dieses_Konto()
    {
        // Erste Position auf einem Bilanzkonto (unter 3000): Kostenstelle und Projekt 0.
        var record = Record(LedgerTestData.Final(LedgerTestData.Tr01Lines(firstAccount: "2010")));

        var asOriginal = LedgerInterfaceRows.Build(record, _options).Value.Positions[2];
        var ownAccount = LedgerInterfaceRows.Build(record, _options with { RoundingAccountNumber = "6990" }).Value.Positions[2];
        var ownBalanceAccount = LedgerInterfaceRows.Build(record, _options with { RoundingAccountNumber = "1090" }).Value.Positions[2];

        (asOriginal.Konto, asOriginal.Kostenstelle, asOriginal.Projekt).Should().Be((2010, 0, 0L), "wie das Original");
        (ownAccount.Konto, ownAccount.Kostenstelle, ownAccount.Projekt).Should().Be((6990, 150_003, 1_500_001L));
        (ownBalanceAccount.Kostenstelle, ownBalanceAccount.Projekt).Should().Be((0, 0L));
    }

    [Fact]
    public void Die_Kennung_der_Uebergabe_ist_Mandant_und_Rechnungsnummer()
    {
        // usp_LazyAdminReexportInvoice.sql:25-27 erkennt eine doppelte Übergabe an diesem Schlüssel.
        var head = LedgerInterfaceRows.Build(Record(LedgerTestData.Final()), _options).Value.Head;

        LedgerInterfaceRows.ExternalReference(head).Should().Be("77-1256965");
    }

    [Fact]
    public void Die_Gutschrift_kehrt_alle_Betraege_um()
    {
        var rows = LedgerInterfaceRows.Build(Record(LedgerTestData.Final(kind: InvoiceKind.CreditNote)), _options).Value;

        rows.Head.BelegArt.Should().Be("G");
        rows.Head.BelegTotalBW.Should().Be(-687.05m);
        rows.Head.BelegTotalLW.Should().Be(-687.05m);
        rows.Head.ESRNr.Should().BeEmpty();
        rows.Positions[0].BetragPositionBW.Should().Be(-646.98m);
        rows.Positions[0].BetragPositionLW.Should().Be(-646.98m);
        rows.Positions[0].BetragMWStBW.Should().Be(48.48m);
        rows.Positions[0].BetragMWStLW.Should().Be(48.48m);
        rows.Positions[2].BetragPositionLW.Should().Be(-0.02m);
    }

    [Fact]
    public void In_Fremdwaehrung_steht_die_Belegwaehrung_neben_der_Landeswaehrung_und_der_Kurs_traegt_alle_Stellen()
    {
        // TR-04: Kurs 0.9345; T 630.00, MwSt. 51.03; T_F 674.16, MwSt_F 54.61.
        var invoice = LedgerTestData.Final(
            [LedgerTestData.Line(10, PriceLineKind.Sales, 7m, 1m, 100m, "3200", discountPercent: 10m, priceForeign: 107.01m)],
            LedgerTestData.Debtor(isBaseCurrency: false),
            exchangeRate: 0.9345m);

        var rows = LedgerInterfaceRows.Build(Record(invoice), _options).Value;

        rows.Head.ISO.Should().Be("EUR");
        rows.Head.Kurs.Should().Be(93.45m, "F-21: das Original schreibt 93.00");
        rows.Head.BelegTotalBW.Should().Be(728.77m);
        rows.Head.BelegTotalLW.Should().Be(681.03m, "ohne Rundung: sie gilt nur in Hauswährung");
        rows.Positions.Should().ContainSingle();
        rows.Positions[0].BetragPositionBW.Should().Be(728.77m);
        rows.Positions[0].BetragPositionLW.Should().Be(681.03m);
        rows.Positions[0].BetragMWStBW.Should().Be(-54.61m);
        rows.Positions[0].BetragMWStLW.Should().Be(-51.03m);
    }

    [Theory]
    [InlineData(true, 10, null, null, 150, 1_500_001L)] // Auftrag, gewöhnlicher Kunde: Dossier der Rechnung
    [InlineData(true, 20, null, null, 150, 150L)] // Auftrag, interner Kunde ohne Belastungs-Dossier: Bereich des Kunden
    [InlineData(true, 30, null, null, 150, 150L)] // seit 07.07.2025 auch Kontierungsvorschlag 30
    [InlineData(true, 20, 1_600_002L, null, 150, 1_600_002L)] // das Belastungs-Dossier gilt immer
    [InlineData(true, 10, null, 1_700_003L, 150, 1_700_003L)] // ohne Belastungs-Dossier das Dossier des Referenzauftrags
    [InlineData(true, 10, 1_600_002L, 1_700_003L, 150, 1_600_002L)]
    [InlineData(false, 20, null, null, 150, 1_500_001L)] // ohne Auftrag zählt der Kontierungsvorschlag nicht
    [InlineData(false, 10, 1_600_002L, null, 150, 1_600_002L)]
    public void Projekt_Belastung_folgt_der_Regelkette_des_Originals(
        bool hasOrderLines,
        int accountProposal,
        long? targetDossier,
        long? referenceOrderDossier,
        int customerDepartment,
        long expected)
    {
        LedgerInterfaceRows.ChargedProject(hasOrderLines, accountProposal, targetDossier, referenceOrderDossier, customerDepartment, 1_500_001)
            .Should().Be(expected);
    }

    [Fact]
    public void Projekt_Belastung_bleibt_leer_wenn_der_interne_Kunde_keinen_Bereich_hat()
    {
        LedgerInterfaceRows.ChargedProject(true, 20, null, null, null, 1_500_001).Should().BeNull();
    }

    [Fact]
    public void Ohne_Auftragspositionen_bleibt_die_Bemerkung_leer_und_fehlende_Angaben_erhalten_die_Vorgaben_des_Originals()
    {
        var record = Record(LedgerTestData.Final(
            [LedgerTestData.Line(10, PriceLineKind.Sales, 1m, 1m, 100m, "3200", fromOrder: false)],
            LedgerTestData.Debtor(accountProposal: 0)));
        record = record with { InvoiceAddressNumber = 0, Lines = [record.Lines[0] with { AccountNumber = string.Empty }] };

        var rows = LedgerInterfaceRows.Build(record, _options).Value;

        rows.Head.Bemerkung.Should().BeEmpty();
        rows.Head.KontierungsVorschlag.Should().Be(1, "ohne Kontierungsvorschlag schreibt das Original 1");
        rows.Head.FakturaAdressNr.Should().Be(4711, "ohne eigene Rechnungsadresse gilt die Adresse des Kunden");
        rows.Positions[0].Konto.Should().Be(0, "ohne Kontonummer schreibt das Original 0");
    }

    [Fact]
    public void Lange_Texte_werden_auf_die_Spalten_gekuerzt()
    {
        var record = Record(LedgerTestData.Final()) with { CustomerName = new string('K', 80), CurrencyIsoCode = "CHFX" };

        var head = LedgerInterfaceRows.Build(record, _options).Value.Head;

        head.Referenz.Should().HaveLength(60);
        head.ISO.Should().Be("CHF");
    }

    [Fact]
    public void Ohne_Mandant_ohne_Nummer_oder_mit_einer_Kontonummer_die_keine_Zahl_ist_entsteht_nichts()
    {
        var record = Record(LedgerTestData.Final());
        var first = record.Lines[0];

        var withoutClient = LedgerInterfaceRows.Build(record, new LedgerInterfaceOptions());
        var withoutNumber = LedgerInterfaceRows.Build(record with { Number = 0 }, _options);
        var badAccount = LedgerInterfaceRows.Build(record with { Lines = [first with { AccountNumber = "34A0" }] }, _options);

        RuleOf(withoutClient).Should().Be(LedgerInterfaceRows.ClientMissingRule);
        RuleOf(withoutNumber).Should().Be(LedgerInterfaceRows.NumberMissingRule);
        RuleOf(badAccount).Should().Be(LedgerInterfaceRows.AccountInvalidRule);
    }

    [Fact]
    public void Der_alte_ESR_setzt_das_Verfahren_auf_1()
    {
        var record = Record(LedgerTestData.Final()) with { PaymentSlipKind = PaymentSlipKind.LegacyEsr };

        LedgerInterfaceRows.Build(record, _options).Value.Head.ESRVerfahren.Should().Be(1);
    }

    private static InvoiceLedgerRecordDto Record(InvoiceDocument invoice) => InvoiceLedgerRecordFactory.Create(invoice, 3000).Value;

    private static string? RuleOf(FluentResults.Result<LedgerInterfaceRowSet> result)
    {
        result.IsFailed.Should().BeTrue();
        return result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;
    }
}
