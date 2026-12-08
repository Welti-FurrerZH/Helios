#if HELIOS_LEGACY_IMPORT
using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Import;

/// <summary>
/// Der Ablauf des Befehls «invoices» ohne Datenbank (Paket R8; Entwurf Rechnung, Abschnitt 7): Die
/// drei Exporte liegen als Dateien vor und werden als Strom in kleinen Blöcken gelesen, die
/// Nachschlagetabellen kommen aus dem Test, gespeichert wird nichts. Geprüft werden: Belege bleiben
/// unverändert (nichts wird neu gerechnet), Stichjahr, Zählung je Grund und die Wiederholbarkeit.
/// Alle Namen, Nummern und Beträge sind frei erfunden.
/// </summary>
public sealed partial class InvoiceImportFlowTests : IDisposable
{
    private const string QrReference = "123456000125696500200000017";

    private static readonly Guid _tenant = Id(1);
    private static readonly Guid _dossier500 = Id(500);
    private static readonly Guid _user12 = Id(12);
    private static readonly Guid _customer300 = Id(300);
    private static readonly Guid _customer399 = Id(399);
    private static readonly Guid _address900 = Id(900);
    private static readonly Guid _address910 = Id(910);
    private static readonly Guid _contact950 = Id(950);
    private static readonly Guid _chf = Id(1001);
    private static readonly Guid _eur = Id(1002);
    private static readonly Guid _vat40 = Id(40);
    private static readonly Guid _vat41 = Id(41);
    private static readonly Guid _bank7 = Id(7);
    private static readonly Guid _department15 = Id(15);
    private static readonly Guid _branch3 = Id(3);
    private static readonly Guid _item50 = Id(50);
    private static readonly Guid _item51 = Id(51);
    private static readonly Guid _item52 = Id(52);
    private static readonly Guid _order700 = Id(700);
    private static readonly Guid _task800 = Id(800);
    private static readonly Guid _position7000 = Id(7000);
    private static readonly Guid _account3400 = Id(3400);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "helios-inv-r8-" + Guid.NewGuid().ToString("N"));

    public InvoiceImportFlowTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    // ----- Erster Lauf -----

    [Fact]
    public async Task Rechnungen_Positionen_und_Perioden_werden_uebernommen_und_je_Grund_gezaehlt()
    {
        var run = await RunAsync();
        var report = run.Report;

        report.DryRun.Should().BeTrue();
        report.SourceRows.Should().Be(22);
        report.Counts["tblInvoice: Quellzeilen"].Should().Be(7);
        report.Counts["tblInvoiceDetail: Quellzeilen"].Should().Be(10);
        report.Counts["tblInvoiceItemPeriod: Quellzeilen"].Should().Be(5);
        report.Counts["Stichjahr (--from-year)"].Should().Be(2020);

        report.Imported.Should().Be(4);
        report.OtherCompany.Should().Be(1);
        report.SkippedDeleted.Should().Be(1);
        report.NotImported.Should().Be(1);
        report.Failed.Should().Be(0);
        report.Updated.Should().Be(0);
        run.Persisted.Should().BeEmpty("im Probelauf wird nichts gespeichert");
        run.Invoices.Select(invoice => invoice.LegacyId).Should().BeEquivalentTo(new int?[] { 2, 3, 6, 7 });

        // Was nicht übernommen wird, je Grund.
        report.Counts["tblInvoice nicht übernommen: " + InvoiceImportFlow.BeforeYear].Should().Be(1);
        report.Counts["tblInvoice nicht übernommen: " + InvoiceImportFlow.Deleted].Should().Be(1);
        report.Counts["tblInvoiceDetail: übernommen"].Should().Be(4);
        report.Counts["tblInvoiceDetail nicht übernommen: " + InvoiceImportFlow.InvoiceMissing].Should().Be(2);
        report.Counts["tblInvoiceDetail nicht übernommen: " + InvoiceImportFlow.BeforeYear].Should().Be(1);
        report.Counts["tblInvoiceDetail nicht übernommen: " + InvoiceImportFlow.Deleted].Should().Be(1);
        report.Counts["tblInvoiceDetail nicht übernommen: " + InvoiceImportFlow.OtherCompany].Should().Be(1);
        report.Counts["tblInvoiceDetail nicht übernommen: " + InvoiceImportFlow.RowDeleted].Should().Be(1);
        report.Counts["tblInvoiceItemPeriod: übernommen"].Should().Be(2);
        report.Counts["tblInvoiceItemPeriod nicht übernommen: " + InvoiceImportFlow.RowDeleted].Should().Be(1);
        report.Counts[$"tblInvoiceItemPeriod nicht übernommen: Position nicht übernommen ({InvoiceImportFlow.BeforeYear})"].Should().Be(1);
        report.Counts["tblInvoiceItemPeriod nicht übernommen: Position fehlt im Altsystem"].Should().Be(1);

        // Anzahl je Status und Jahr (nicht gelöschte Rechnungen der Firma).
        report.Counts["Altsystem 2019: Status 45"].Should().Be(1);
        report.Counts["Altsystem 2021: Status 45"].Should().Be(2);
        report.Counts["Altsystem 2022: Status 35"].Should().Be(1);
        report.Counts["Altsystem 2023: Status 40"].Should().Be(1);
        report.Counts["übernommen: Status 45"].Should().Be(2);
        report.Counts["übernommen: Status 35"].Should().Be(1);
        report.Counts["übernommen: Status 40"].Should().Be(1);
    }

    [Fact]
    public async Task Der_Bericht_nennt_die_Pruefungen_mit_alten_Schluesseln_und_ohne_Namen_oder_Betraege()
    {
        var report = (await RunAsync()).Report;

        report.Issues.Should().Contain("1 × gelöschte Rechnung mit Rechnungsnummer (definitive Rechnung gelöscht, F-10); nicht übernommen (intInvoiceID: 4).");
        report.Issues.Should().Contain("2 × Rechnungsnummer mehrfach vergeben; unverändert übernommen (intInvoiceID: 2, 7).");
        report.Issues.Should().Contain("1 × Entwurf älter als ein Jahr (intInvoiceID: 3).");
        report.Issues.Should().Contain(issue =>
            issue.StartsWith("intCustomerID: 1 Schlüssel ohne Kunde im neuen System (intCustomerID: 399)", StringComparison.Ordinal)
            && issue.EndsWith("(intInvoiceID: 3).", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue =>
            issue.StartsWith("intItemID: 1 Schlüssel ohne Artikel im neuen System (intItemID: 59)", StringComparison.Ordinal)
            && issue.EndsWith("(intInvoiceDID: 71).", StringComparison.Ordinal));
        report.Issues.Should().Contain("2 × Summe der Zeilen-Gesamtbeträge minus Rundung weicht um mehr als 0.05 vom Gesamtbetrag des Kopfs ab (intInvoiceID: 3, 7).");
        report.Issues.Should().Contain("1 × Satz 0 bei einem MwSt.-Code, der am Stichtag einen Satz hatte (Reg. C-011); unverändert übernommen (intInvoiceDID: 71).");
        report.Issues.Should().Contain("2 × Position: Rechnung fehlt im Export; nicht übernommen (intInvoiceDID: 5, 91).");
        report.Issues.Should().Contain("1 × Periode ohne Position im Altsystem nicht übernommen (Fehler E): Rechnung nicht übernommen (Rechnung fehlt im Export) (intInvoiceItemPeriodID: 3105).");
        report.Issues.Should().Contain("1 × Debitorennummer der Rechnung (intSesamID) weicht von der heutigen Kundennummer ab (intInvoiceID: 7).");
        report.Issues.Should().Contain(issue => issue.StartsWith("Akonto: Ohne --advance-accounts", StringComparison.Ordinal));

        report.Counts["Rechnungen ohne Dossier (intProjectID)"].Should().Be(1);
        report.Counts["Rechnungen ohne Position"].Should().Be(1);
        report.Counts["Serienrechnungen (IsInvoiceSeries); übernommen ohne Lauf"].Should().Be(1);
        report.Counts["Kontonummer ohne eindeutiges Buchungskonto der Kontoart 1; nur die Nummer übernommen"].Should().Be(1);
        report.Counts["nicht übernommene Spalte mit Wert: IsCashInvoice"].Should().Be(1);
        report.Counts["nicht übernommene Spalte mit Wert: decKm"].Should().Be(1);

        // Abweichungen zur Neuberechnung nur als Zahl je Grund.
        report.Counts["Neuberechnung weicht um mehr als 0.05 ab (Belege); gespeicherte Beträge unverändert"].Should().Be(2);
        report.Counts["Neuberechnung (Belege): Gesamtbetrag weicht ab"].Should().Be(2);
        report.Counts["Neuberechnung (Belege): MwSt. weicht ab"].Should().Be(1, "Rechnung 2: gespeichert 10.29, zum Satz 7.7 % wären es 9.78");
        report.Counts["Neuberechnung weicht um mehr als 0.05 ab (Entwürfe); gespeicherte Beträge unverändert"].Should().Be(1);

        var text = string.Join('\n', report.Issues) + string.Join('\n', report.Counts.Keys);
        text.Should().NotContainAny("mstuder", "dkeller", "Klavier", "Buchhaltung Kunde", "137.35", "Umzugskarton", QrReference);
    }

    [Fact]
    public async Task Ein_Beleg_traegt_Kopf_Nummer_und_Betraege_wie_im_Altsystem_gespeichert()
    {
        var invoice = (await RunAsync()).Invoices.Single(entry => entry.LegacyId == 2);

        invoice.IsLegacy.Should().BeTrue();
        invoice.TenantId.Should().Be(_tenant);
        invoice.Number.Should().Be(1_200_002);
        invoice.Status.Should().Be(InvoiceStatus.Final);
        invoice.Kind.Should().Be(InvoiceKind.Invoice);
        invoice.LedgerExportState.Should().Be(LedgerExportState.LegacyAssumed, "übernommene Rechnungen werden nie erneut an die Buchhaltung geliefert");
        invoice.LedgerExport.Should().BeNull();
        invoice.DebtorSnapshot.Should().BeNull("Momentaufnahmen übernommener Rechnungen bleiben leer");

        invoice.DossierId.Should().Be(_dossier500);
        invoice.DepartmentId.Should().Be(_department15);
        invoice.BranchId.Should().Be(_branch3);
        invoice.ResponsibleUserId.Should().Be(_user12);
        invoice.CustomerId.Should().Be(_customer300);
        invoice.InvoiceAddressId.Should().Be(_address910);
        invoice.InvoiceContactId.Should().Be(_contact950);
        invoice.CurrencyId.Should().Be(_chf);
        invoice.VatCodeId.Should().Be(_vat40);
        invoice.BankId.Should().Be(_bank7);
        invoice.Language.Should().Be("fr", "Sprache der Rechnungsadresse");
        invoice.InvoiceDate.Should().Be(new DateOnly(2021, 3, 10));
        invoice.ValueDate.Should().BeNull("01.01.1900 heisst «kein Datum»");
        invoice.PeriodEndDate.Should().Be(new DateOnly(2021, 3, 31));
        invoice.PaymentTermNumber.Should().Be(3);
        invoice.ExchangeRate.Should().Be(1m);
        invoice.PaymentSlipKind.Should().Be(PaymentSlipKind.Qr);
        invoice.PaymentReferenceType.Should().Be(PaymentReferenceType.Qrr);
        invoice.PaymentReference.Should().Be(QrReference);
        invoice.AddressText.Should().Be("Buchhaltung Kunde\nPostfach", "die CDATA-Hülle entfällt");
        invoice.HeaderText.Should().Contain("Rechnung für Ihren Umzug");
        invoice.DiscountPercent.Should().Be(0m);

        // Beträge wie gespeichert; nur die Rundung wechselt das Vorzeichen (R-36).
        invoice.NetAmount.Should().Be(137.05m);
        invoice.DiscountAmount.Should().Be(10m);
        invoice.VatAmount.Should().Be(10.29m);
        invoice.GrossAmount.Should().Be(137.35m);
        invoice.RoundingDifference.Should().Be(0.01m);
        invoice.AdvanceAmount.Should().Be(0m);

        invoice.CreatedBy.Should().Be("mstuder");
        invoice.ModifiedBy.Should().Be("altsystem:dkeller");
        invoice.CreatedAt.Should().Be(new DateTimeOffset(2021, 3, 10, 8, 0, 0, TimeSpan.Zero), "09:00 Ortszeit im Winter");
    }

    [Fact]
    public async Task Die_Positionen_tragen_Betraege_Satz_und_Verweise_ohne_Neuberechnung()
    {
        var invoice = (await RunAsync()).Invoices.Single(entry => entry.LegacyId == 2);

        invoice.Lines.Select(line => line.LegacyId).Should().Equal(21, 22);
        invoice.Lines.Select(line => line.Sequence).Should().Equal(1, 2);
        invoice.Lines.Should().OnlyContain(line => line.TenantId == _tenant && line.InvoiceId == invoice.Id);

        var fromOrder = invoice.Lines[0];
        fromOrder.Origin.Should().Be(InvoiceLineOrigin.OrderPosition);
        fromOrder.OrderId.Should().Be(_order700);
        fromOrder.OrderNumber.Should().Be(15_000_123);
        fromOrder.OrderReference.Should().Be("Ref. 4711");
        fromOrder.OrderTaskId.Should().Be(_task800, "die Etappe der Rückmeldung");
        fromOrder.OrderPositionId.Should().Be(_position7000);
        fromOrder.DocumentNumber.Should().Be(2);
        fromOrder.ItemId.Should().Be(_item50);
        fromOrder.ItemNumber.Should().Be("A-50");
        fromOrder.ItemName.Should().Be("Carton de déménagement", "Bezeichnung in der Sprache der Rechnung");
        fromOrder.Kind.Should().Be(PriceLineKind.Sales);
        fromOrder.LedgerAccountNumber.Should().Be("3400");
        fromOrder.LedgerAccountId.Should().Be(_account3400);
        fromOrder.Quantity.Should().Be(3m);
        fromOrder.UnitPrice.Should().Be(12.35m);
        fromOrder.VatCodeId.Should().Be(_vat40);
        fromOrder.VatKey.Should().Be("V81");
        fromOrder.VatRatePercent.Should().Be(7.7m, "der gespeicherte Satz, nicht der heutige");
        fromOrder.ServiceDate.Should().Be(new DateOnly(2021, 3, 4), "Datum der Rückmeldung");
        fromOrder.NetAmount.Should().Be(37.05m);
        fromOrder.VatAmount.Should().Be(3.01m, "wie gespeichert, auch wenn eine Neuberechnung 2.85 ergäbe");
        fromOrder.GrossAmount.Should().Be(40.06m);
        fromOrder.IsAdvance.Should().BeFalse();
        fromOrder.CreatedBy.Should().Be("mstuder");
        fromOrder.ModifiedBy.Should().Be("altsystem:dkeller");

        var manual = invoice.Lines[1];
        manual.Origin.Should().Be(InvoiceLineOrigin.Manual);
        manual.OrderId.Should().BeNull();
        manual.OrderPositionId.Should().BeNull();
        manual.ItemId.Should().Be(_item51);
        manual.ItemName.Should().Be("Spezialtransport Klavier", "der Text des Benutzers geht der Bezeichnung des Artikels vor");
        manual.IsOverwritable.Should().BeTrue();
        manual.LedgerAccountNumber.Should().Be("3999");
        manual.LedgerAccountId.Should().BeNull("die Nummer ist kein eindeutiges Buchungskonto");
        manual.DiscountPercent.Should().Be(10m);
        manual.NetAmount.Should().Be(100m);
        manual.Discount1Amount.Should().Be(10m);
        manual.VatAmount.Should().Be(7.28m);
        manual.GrossAmount.Should().Be(97.28m);
        manual.ServiceDate.Should().BeNull();

        // MwSt.-Summen je Code und Satz, summiert aus den Zeilen wie gespeichert.
        var total = invoice.VatTotals.Should().ContainSingle().Subject;
        total.VatCodeId.Should().Be(_vat40);
        total.RatePercent.Should().Be(7.7m);
        total.BaseAmount.Should().Be(127.05m);
        total.VatAmount.Should().Be(10.29m);
        total.VatKey.Should().Be("V81");
        total.TenantId.Should().Be(_tenant);
    }

    [Fact]
    public async Task Ein_Entwurf_bleibt_Entwurf_und_die_Mietposition_traegt_ihre_Perioden()
    {
        var invoice = (await RunAsync()).Invoices.Single(entry => entry.LegacyId == 3);

        invoice.Status.Should().Be(InvoiceStatus.Draft);
        invoice.Number.Should().BeNull();
        invoice.IsSeries.Should().BeTrue();
        invoice.SeriesRunId.Should().BeNull("das Altsystem kennt keinen Lauf");
        invoice.LedgerExportState.Should().Be(LedgerExportState.NotRequired);
        invoice.DossierId.Should().Be(Guid.Empty, "leere Verweise sind bei übernommenen Rechnungen zulässig");
        invoice.CustomerId.Should().Be(Guid.Empty);
        invoice.Language.Should().Be("de");
        invoice.GrossAmount.Should().Be(99m, "wie gespeichert, obwohl die Zeile 60.00 trägt");

        var line = invoice.Lines.Should().ContainSingle().Subject;
        line.Origin.Should().Be(InvoiceLineOrigin.RentAccount);
        line.Kind.Should().Be(PriceLineKind.Rent);
        line.Factor.Should().Be(3m);
        line.VatCodeId.Should().Be(_vat41);
        line.VatRatePercent.Should().BeNull();
        line.DateFrom.Should().Be(new DateOnly(2022, 1, 1));
        line.DateTo.Should().Be(new DateOnly(2022, 3, 31));
        line.IsFinalInvoice.Should().BeTrue();
        line.HasReturns.Should().BeTrue();

        line.Periods.Select(period => period.LegacyId).Should().BeEquivalentTo(new int?[] { 3101, 3102 });
        var period = line.Periods.Single(entry => entry.LegacyId == 3101);
        period.TenantId.Should().Be(_tenant);
        period.InvoiceId.Should().Be(invoice.Id);
        period.LineId.Should().Be(line.Id);
        period.ItemId.Should().Be(_item52);
        period.LegacyRentAccountLineId.Should().Be(880);
        period.RentAccountLineId.Should().BeNull("die Id folgt mit dem Mietkonto");
        period.Period.Should().Be(2m);
        period.Quantity.Should().Be(1.5m);
        period.DateFrom.Should().Be(new DateOnly(2022, 1, 1));
        period.DateTo.Should().Be(new DateOnly(2022, 2, 28));
    }

    [Fact]
    public async Task Gutschrift_in_Fremdwaehrung_und_Rechnung_ohne_Artikel()
    {
        var run = await RunAsync();
        var creditNote = run.Invoices.Single(entry => entry.LegacyId == 6);
        var withoutItem = run.Invoices.Single(entry => entry.LegacyId == 7);

        creditNote.Kind.Should().Be(InvoiceKind.CreditNote);
        creditNote.Status.Should().Be(InvoiceStatus.LegacyClosed);
        creditNote.LedgerExportState.Should().Be(LedgerExportState.NotRequired);
        creditNote.CurrencyId.Should().Be(_eur);
        creditNote.ExchangeRate.Should().Be(0.9345m);
        creditNote.PaymentSlipKind.Should().Be(PaymentSlipKind.None);
        creditNote.Lines.Should().BeEmpty();

        withoutItem.Number.Should().Be(1_200_002, "doppelte Nummern bleiben erhalten und stehen im Bericht");
        var line = withoutItem.Lines.Should().ContainSingle().Subject;
        line.ItemId.Should().Be(Guid.Empty);
        line.ItemName.Should().Be("Artikel 59");
        line.Kind.Should().Be(PriceLineKind.Other);
        line.VatRatePercent.Should().Be(0m);
    }

    [Fact]
    public async Task Das_Stichjahr_bestimmt_was_im_Altsystem_bleibt()
    {
        var all = await RunAsync(options: InvoiceImportOptions.Default with { FromYear = 1900 });
        var late = await RunAsync(options: InvoiceImportOptions.Default with { FromYear = 2022 });

        all.Invoices.Select(invoice => invoice.LegacyId).Should().BeEquivalentTo(new int?[] { 1, 2, 3, 6, 7 });
        all.Report.Counts.Should().NotContainKey("tblInvoice nicht übernommen: " + InvoiceImportFlow.BeforeYear);
        late.Invoices.Select(invoice => invoice.LegacyId).Should().BeEquivalentTo(new int?[] { 3, 6 });
        late.Report.Counts["tblInvoice nicht übernommen: " + InvoiceImportFlow.BeforeYear].Should().Be(3);
    }

    [Fact]
    public async Task Akontokonten_kennzeichnen_die_Positionen()
    {
        var run = await RunAsync(options: InvoiceImportOptions.Default with { AdvanceAccountNumbers = ["3999"] });

        var lines = run.Invoices.Single(entry => entry.LegacyId == 2).Lines;
        lines[0].IsAdvance.Should().BeFalse();
        lines[1].IsAdvance.Should().BeTrue();
        run.Report.Counts["Akontopositionen (Konto aus --advance-accounts)"].Should().Be(1);
        run.Report.Issues.Should().NotContain(issue => issue.StartsWith("Akonto:", StringComparison.Ordinal));
    }

    // ----- Wiederholung -----

    [Fact]
    public async Task Ein_zweiter_Lauf_legt_nichts_neu_an()
    {
        var first = await RunAsync();

        var second = await RunAsync(existing: first.Invoices, dryRun: false);

        second.Report.Imported.Should().Be(0);
        second.Report.Updated.Should().Be(0);
        second.Report.Unchanged.Should().Be(4);
        second.Invoices.Should().BeEmpty();
        second.Persisted.Should().OnlyContain(removeIds => removeIds.Count == 0, "nichts wird entfernt");
        second.Report.Counts["tblInvoiceDetail: unverändert (Rechnung bereits übernommen)"].Should().Be(4);
        second.Report.Counts.Should().NotContainKey("tblInvoiceDetail: übernommen");
        second.Report.Counts.Should().NotContainKey("tblInvoiceItemPeriod nicht übernommen: Position im Altsystem gelöscht oder nicht im Export der Positionen");
        second.Report.Issues.Should().Contain("2 × Rechnungsnummer mehrfach vergeben; unverändert übernommen (intInvoiceID: 2, 7).");
    }

    [Fact]
    public async Task Eine_im_Altsystem_erneut_gespeicherte_unberuehrte_Rechnung_wird_mit_derselben_Id_neu_aufgebaut()
    {
        var first = await RunAsync();
        var before = first.Invoices.Single(invoice => invoice.LegacyId == 3);
        var rows = InvoiceRows();
        rows.Single(row => (int)row["intInvoiceID"]! == 3)["dtmUpdatedDate"] = "2026-11-20 14:00:00";
        rows.Single(row => (int)row["intInvoiceID"]! == 3)["intStatus"] = 45;
        rows.Single(row => (int)row["intInvoiceID"]! == 3)["intInvoiceNo"] = 1_256_970;

        var second = await RunAsync(invoiceRows: rows, existing: first.Invoices, dryRun: false);

        second.Report.Updated.Should().Be(1);
        second.Report.Unchanged.Should().Be(3);
        second.Report.Imported.Should().Be(0);
        var rebuilt = second.Invoices.Should().ContainSingle().Subject;
        rebuilt.Id.Should().Be(before.Id, "Verweise der Auftragspositionen bleiben gültig");
        rebuilt.Status.Should().Be(InvoiceStatus.Final);
        rebuilt.Number.Should().Be(1_256_970);
        rebuilt.Lines.Should().ContainSingle();
        second.Persisted.SelectMany(removeIds => removeIds).Should().Equal(before.Id.Value);
    }

    [Fact]
    public async Task Ein_nachtraeglich_zuordenbarer_Verweis_des_Kopfs_fuehrt_zum_Neuaufbau()
    {
        var first = await RunAsync();
        var targets = Targets(withCustomer399: true);

        var second = await RunAsync(existing: first.Invoices, dryRun: false, targets: targets);

        second.Report.Updated.Should().Be(1);
        second.Invoices.Should().ContainSingle().Which.CustomerId.Should().Be(_customer399);
    }

    [Fact]
    public async Task Mit_rebuild_werden_alle_unberuehrten_Rechnungen_neu_aufgebaut()
    {
        var first = await RunAsync();

        var second = await RunAsync(existing: first.Invoices, dryRun: false, options: InvoiceImportOptions.Default with { Rebuild = true });

        second.Report.Updated.Should().Be(4);
        second.Report.Unchanged.Should().Be(0);
        second.Invoices.Select(invoice => invoice.Id).Should().BeEquivalentTo(first.Invoices.Select(invoice => invoice.Id));
        second.Persisted.SelectMany(removeIds => removeIds).Should().BeEquivalentTo(first.Invoices.Select(invoice => invoice.Id.Value));
    }

    [Fact]
    public async Task Eine_im_neuen_System_geaenderte_Rechnung_bleibt_unberuehrt()
    {
        var first = await RunAsync();
        var changed = first.Invoices.Single(invoice => invoice.LegacyId == 3);
        ((IAuditStamp)changed).SetModified(new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero), "pbeispiel");
        var rows = InvoiceRows();
        rows.Single(row => (int)row["intInvoiceID"]! == 3)["dtmUpdatedDate"] = "2026-11-26 07:00:00";

        var second = await RunAsync(invoiceRows: rows, existing: first.Invoices, dryRun: false, options: InvoiceImportOptions.Default with { Rebuild = true });

        second.Report.NotUpdatedChanged.Should().Be(1);
        second.Report.Updated.Should().Be(3);
        second.Invoices.Should().NotContain(invoice => invoice.LegacyId == 3);
        second.Persisted.SelectMany(removeIds => removeIds).Should().NotContain(changed.Id.Value);
        second.Report.Issues.Should().Contain("1 × im neuen System seit der Übernahme geändert; nicht nachgeführt (intInvoiceID: 3).");
    }

    [Fact]
    public async Task Eine_im_Altsystem_inzwischen_geloeschte_unberuehrte_Rechnung_wird_entfernt()
    {
        var first = await RunAsync();
        var deleted = first.Invoices.Single(invoice => invoice.LegacyId == 2);
        var rows = InvoiceRows();
        rows.Single(row => (int)row["intInvoiceID"]! == 2)["dbStatus"] = "D";

        var second = await RunAsync(invoiceRows: rows, existing: first.Invoices, dryRun: false);

        second.Report.MarkedDeleted.Should().Be(1);
        second.Report.Unchanged.Should().Be(3);
        second.Invoices.Should().BeEmpty();
        second.Persisted.SelectMany(removeIds => removeIds).Should().Equal(deleted.Id.Value);
        second.Report.Issues.Should().Contain("1 × definitive Rechnung im Altsystem inzwischen gelöscht (F-10); im neuen System entfernt (intInvoiceID: 2).");
    }

    [Fact]
    public async Task Eine_im_neuen_System_als_Akonto_angerechnete_Rechnung_wird_nie_entfernt_oder_neu_aufgebaut()
    {
        var first = await RunAsync();
        var advance = first.Invoices.Single(invoice => invoice.LegacyId == 2);
        var rows = InvoiceRows();
        rows.Single(row => (int)row["intInvoiceID"]! == 2)["dbStatus"] = "D";

        var rebuilt = await RunAsync(existing: first.Invoices, dryRun: false, options: InvoiceImportOptions.Default with { Rebuild = true }, usedAsAdvance: [advance.Id.Value]);
        var deleted = await RunAsync(invoiceRows: rows, existing: first.Invoices, dryRun: false, usedAsAdvance: [advance.Id.Value]);
        var unchanged = await RunAsync(existing: first.Invoices, dryRun: false, usedAsAdvance: [advance.Id.Value]);

        rebuilt.Report.NotUpdatedChanged.Should().Be(1);
        rebuilt.Report.Updated.Should().Be(3);
        rebuilt.Persisted.SelectMany(removeIds => removeIds).Should().NotContain(advance.Id.Value, "der Abzug der anderen Rechnung verweist auf sie");
        rebuilt.Report.Issues.Should().Contain($"1 × {InvoiceImportFlow.UsedAsAdvance} (intInvoiceID: 2).");
        deleted.Report.MarkedDeleted.Should().Be(0);
        deleted.Report.NotUpdatedChanged.Should().Be(1);
        deleted.Persisted.SelectMany(removeIds => removeIds).Should().BeEmpty();
        unchanged.Report.Unchanged.Should().Be(4, "ohne Änderung im Altsystem ist nichts zu melden");
    }

    // ----- Exporte -----

    [Fact]
    public async Task Ein_unsortierter_Export_bricht_ab()
    {
        var lines = LineRows();
        lines.Reverse();
        var invoices = InvoiceRows();
        invoices.Reverse();

        var unsortedLines = () => RunAsync(lineRows: lines);
        var unsortedInvoices = () => RunAsync(invoiceRows: invoices);

        (await unsortedLines.Should().ThrowAsync<InvalidDataException>()).Which.Message.Should().Contain("nicht nach intInvoiceID sortiert");
        (await unsortedInvoices.Should().ThrowAsync<InvalidDataException>()).Which.Message.Should().Contain("nicht nach intInvoiceID sortiert");
    }

    [Fact]
    public async Task Die_hoechste_Rechnungsnummer_des_Exports_zaehlt_auch_geloeschte_und_alte_Rechnungen()
    {
        var path = Write("tblInvoice.json", InvoiceRows());

        var (highest, rows) = await InvoiceNumberCounterImport.HighestNumberAsync(path, legacyCompanyId: 1, CancellationToken.None);

        rows.Should().Be(7);
        highest.Should().Be(1_200_006, "die Nummer 1'299'999 gehört einer anderen Firma");
    }

    [Fact]
    public async Task Der_Zaehler_INVOICE_NO_wird_aus_xst_AutoId_gelesen()
    {
        var path = Write("xst_AutoId.json",
        [
            new() { ["strTableName"] = "ORDER_NO_150", ["intTableId"] = 123 },
            new() { ["strTableName"] = "INVOICE_NO", ["intTableId"] = 1_256_964 },
        ]);
        var empty = Write("leer.json", []);

        (await InvoiceExports.ReadCounterAsync(path, CancellationToken.None)).Should().Be(1_256_964);
        (await InvoiceExports.ReadCounterAsync(empty, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public void Die_Abfragen_der_Uebernahme_lassen_sich_nach_SQL_uebersetzen()
    {
        using var context = CreateContext();

        InvoiceImportStore.KnownQuery(context, _tenant).Select(invoice => new { invoice.Id, invoice.LegacyId }).ToQueryString()
            .Should().Contain("invoices").And.Contain("legacy_id").And.Contain("tenant_id");
        InvoiceImportStore.HeadsQuery(context, _tenant, [2, 3]).ToQueryString()
            .Should().Contain("invoices").And.Contain("legacy_id").And.NotContain("invoice_lines", "die Köpfe werden ohne Zeilen geladen");
        InvoiceImportStore.AdvanceUseQuery(context, _tenant, [Id(2), Id(3)]).Select(deduction => deduction.AdvanceInvoiceId).ToQueryString()
            .Should().Contain("invoice_advance_deductions").And.Contain("advance_invoice_id");
    }

    // ----- Aufbau -----

    private async Task<FlowRun> RunAsync(
        List<Dictionary<string, object?>>? invoiceRows = null,
        List<Dictionary<string, object?>>? lineRows = null,
        IReadOnlyList<InvoiceDocument>? existing = null,
        bool dryRun = true,
        InvoiceImportOptions? options = null,
        InvoiceImportTargets? targets = null,
        IReadOnlyCollection<Guid>? usedAsAdvance = null,
        List<Dictionary<string, object?>>? periodRows = null)
    {
        var invoicePath = Write("tblInvoice.json", invoiceRows ?? InvoiceRows());
        var linePath = Write("tblInvoiceDetail.json", lineRows ?? LineRows());
        var periodPath = Write("tblInvoiceItemPeriod.json", periodRows ?? PeriodRows());

        using var context = CreateContext();
        var created = new List<InvoiceDocument>();
        context.ChangeTracker.Tracked += (_, args) =>
        {
            if (args.Entry.State == EntityState.Added && args.Entry.Entity is InvoiceDocument invoice)
            {
                created.Add(invoice);
            }
        };

        var known = existing ?? [];
        var persisted = new List<IReadOnlyCollection<Guid>>();
        var report = new OrderImportReport { Command = InvoiceImport.Command, DryRun = dryRun, LegacyCompanyId = 1 };
        var positions = new Dictionary<int, OrderReportPositionTarget> { [7000] = new(_position7000, _task800, IsDeleted: false) };
        var flow = new InvoiceImportFlow
        {
            Run = new OrderImportRun(_tenant, dryRun, legacyCompanyId: 1, report),
            Context = context,
            Targets = targets ?? Targets(),
            Options = options ?? InvoiceImportOptions.Default,
            Today = new DateOnly(2026, 11, 26),
            BlockSize = 2,
            Known = known.ToDictionary(invoice => invoice.LegacyId!.Value, invoice => invoice.Id.Value),
            LoadExisting = (ids, _) => Task.FromResult(known.Where(invoice => ids.Contains(invoice.LegacyId!.Value)).ToList()),
            LoadPositions = (ids, _) => Task.FromResult(positions.Where(entry => ids.Contains(entry.Key)).ToDictionary(entry => entry.Key, entry => entry.Value)),
            LoadAdvanceUse = (ids, _) => Task.FromResult(ids.Where(id => usedAsAdvance?.Contains(id) == true).ToHashSet()),
            Persist = (removeIds, _) =>
            {
                persisted.Add([.. removeIds]);
                return Task.CompletedTask;
            },
        };

        await flow.RunAsync(invoicePath, linePath, periodPath, CancellationToken.None);

        context.ChangeTracker.Entries().Should().BeEmpty("nach jedem Block ist der Kontext leer");
        return new FlowRun(report, created, persisted);
    }

    private static InvoiceImportTargets Targets(bool withCustomer399 = false)
    {
        var customers = new Dictionary<int, InvoiceCustomerTarget>
        {
            [300] = new(_customer300, 20_000_001, _address900),
        };
        if (withCustomer399)
        {
            customers[399] = new InvoiceCustomerTarget(_customer399, 20_000_099, null);
        }

        var vat40 = new InvoiceVatTarget(
            _vat40,
            "V81",
            [
                new InvoiceVatRatePeriod(new DateOnly(2018, 1, 1), new DateOnly(2023, 12, 31), 7.7m),
                new InvoiceVatRatePeriod(new DateOnly(2024, 1, 1), new DateOnly(2099, 12, 31), 8.1m),
            ]);
        return new InvoiceImportTargets
        {
            Dossiers = new Dictionary<int, Guid> { [500] = _dossier500 },
            Users = new Dictionary<int, Guid> { [12] = _user12 },
            Customers = customers,
            Addresses = new Dictionary<int, Guid> { [900] = _address900, [910] = _address910 },
            AddressLanguages = new Dictionary<Guid, string> { [_address900] = "de", [_address910] = "fr" },
            Contacts = new Dictionary<int, Guid> { [950] = _contact950 },
            Currencies = new Dictionary<int, Guid> { [1] = _chf, [2] = _eur },
            RoundTotalsToFiveCentimes = true,
            VatCodes = new Dictionary<int, InvoiceVatTarget> { [40] = vat40, [41] = new InvoiceVatTarget(_vat41, "V00", []) },
            Banks = new Dictionary<int, Guid> { [7] = _bank7 },
            Departments = new Dictionary<int, Guid> { [15] = _department15 },
            Branches = new Dictionary<int, Guid> { [3] = _branch3 },
            Items = new Dictionary<int, InvoiceItemTarget>
            {
                [50] = new(_item50, "A-50", "Umzugskarton", "Carton de déménagement", string.Empty, "Moving box", 1, PriceLineKind.Sales, false, true, false),
                [51] = new(_item51, "A-51", "Diverses", string.Empty, string.Empty, string.Empty, 1, PriceLineKind.Other, true, true, false),
                [52] = new(_item52, "A-52", "Kleiderbox Miete", string.Empty, string.Empty, string.Empty, 4, PriceLineKind.Rent, false, true, false),
            },
            Orders = new Dictionary<int, InvoiceOrderTarget> { [700] = new(_order700, 15_000_123, "Ref. 4711") },
            Tasks = new Dictionary<int, Guid> { [800] = _task800 },
            LedgerAccounts = new Dictionary<string, Guid>(StringComparer.Ordinal) { ["3400"] = _account3400 },
        };
    }

    private static Guid Id(int number) => new(string.Create(CultureInfo.InvariantCulture, $"00000000-0000-7000-8000-{number:D12}"));

    private static InvoiceDbContext CreateContext()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(_tenant));
        var options = new DbContextOptionsBuilder<InvoiceDbContext>()
            .UseNpgsql("Host=localhost;Database=helios_model_only")
            .Options;
        return new InvoiceDbContext(options, tenantContext);
    }

    private string Write(string fileName, List<Dictionary<string, object?>> rows)
    {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllText(path, JsonSerializer.Serialize(rows));
        return path;
    }

    private sealed record FlowRun(OrderImportReport Report, List<InvoiceDocument> Invoices, List<IReadOnlyCollection<Guid>> Persisted);

    // ----- Exporte, wie das Export-Script sie schreibt (Dezimalzahlen und Daten als Text) -----

    private static Dictionary<string, object?> InvoiceRow(
        int id,
        int number,
        int? status,
        string invoiceDate,
        int customer = 300,
        int dossier = 500,
        int company = 1,
        string dbStatus = "U",
        int paymentType = 1,
        int currency = 1,
        string rate = "1.0000",
        string net = "0.00",
        string discount = "0.00",
        string vat = "0.00",
        string gross = "0.00",
        string rounding = "0.00",
        int slip = 0,
        string? slipLine = null,
        int address = 0,
        int contact = 0,
        int debtorNumber = 20_000_001,
        bool isSeries = false,
        bool isCash = false) => new()
        {
            ["intInvoiceID"] = id,
            ["intInvoiceNo"] = number,
            ["intProjectID"] = dossier,
            ["intTargetProjectID"] = 0,
            ["intTargetCompDepID"] = 0,
            ["intTargetCompDepBraID"] = 0,
            ["dtmInvoiceDate"] = invoiceDate,
            ["dtmValueDate"] = "1900-01-01 00:00:00",
            ["dtmPeriodEndDate"] = "2021-03-31 00:00:00",
            ["intInvoiceUserID"] = 12,
            ["intCustomerID"] = customer,
            ["intSesamID"] = debtorNumber,
            ["intConditionID"] = 3,
            ["intCurrencyID"] = currency,
            ["intInvoiceAddrID"] = address,
            ["intInvoiceAddrDID"] = contact,
            ["strAddressText"] = id == 2 ? "<![CDATA[Buchhaltung Kunde\r\nPostfach]]>" : null,
            ["decDiscount"] = "0.00",
            ["decDiscount2"] = "0.00",
            ["decDiscount3"] = "0.00",
            ["decDiscount4"] = "0.00",
            ["strHeader"] = id == 2 ? "Rechnung für Ihren Umzug" : null,
            ["strFooter"] = null,
            ["decNetAmount"] = net,
            ["decDisAmount"] = discount,
            ["decVATAmount"] = vat,
            ["decGrossAmount"] = gross,
            ["decAkonto"] = "0.00",
            ["decRoundingDifference"] = rounding,
            ["decNetAmountFC"] = net,
            ["decDisAmountFC"] = discount,
            ["decVATAmountFC"] = vat,
            ["decGrossAmountFC"] = gross,
            ["decAkontoFC"] = "0.00",
            ["intPaymentType"] = paymentType,
            ["IsReadyForTransfer"] = status == 45 ? 1 : 0,
            ["IsSesamTransferDateFilled"] = 0,
            ["IsPrintedDateFilled"] = 0,
            ["intStatus"] = status,
            ["IsISR"] = slip,
            ["strISRNumber"] = slipLine,
            ["IsCashInvoice"] = isCash ? 1 : 0,
            ["intVATID"] = 40,
            ["intBankID"] = 7,
            ["intConversionRate"] = rate,
            ["IsExport"] = 0,
            ["intAlternateCompanyID"] = 0,
            ["IsInvoiceSeries"] = isSeries ? 1 : 0,
            ["intCompDepID"] = 15,
            ["intCompDepBraID"] = 3,
            ["intCompanyID"] = company,
            ["dbStatus"] = dbStatus,
            ["intCreatedBy"] = 12,
            ["strCreatedByName"] = "mstuder",
            ["dtmCreatedDate"] = "2021-03-10 09:00:00",
            ["intUpdatedBy"] = 17,
            ["strUpdatedByName"] = "dkeller",
            ["dtmUpdatedDate"] = "2021-03-11 10:00:00",
        };

    /// <summary>Sieben Rechnungen: 2, 3, 6 und 7 werden übernommen (siehe Erwartungen im ersten Test).</summary>
    private static List<Dictionary<string, object?>> InvoiceRows() =>
    [
        InvoiceRow(1, 1_100_001, 45, "2019-06-03 00:00:00", gross: "50.00"), // vor dem Stichjahr
        InvoiceRow(
            2, 1_200_002, 45, "2021-03-10 00:00:00", net: "137.05", discount: "10.00", vat: "10.29", gross: "137.35", rounding: "-0.01",
            slip: 2, slipLine: $"0100000137355>{QrReference}+ 010001628>", address: 910, contact: 950, isCash: true),
        InvoiceRow(3, 0, 35, "2022-01-31 00:00:00", customer: 399, dossier: 0, net: "60.00", gross: "99.00", isSeries: true), // Entwurf, Kunde fehlt
        InvoiceRow(4, 1_200_004, 45, "2021-04-01 00:00:00", dbStatus: "D"), // gelöscht, mit Nummer
        InvoiceRow(5, 1_299_999, 45, "2021-04-02 00:00:00", company: 2), // andere Firma
        InvoiceRow(6, 1_200_006, 40, "2023-02-01 00:00:00", paymentType: 2, currency: 2, rate: "0.9345"), // Gutschrift ohne Position
        InvoiceRow(7, 1_200_002, 45, "2021-05-10 00:00:00", net: "50.00", gross: "500.00", debtorNumber: 20_000_555), // Nummer doppelt
    ];

    private static Dictionary<string, object?> LineRow(
        int id,
        int invoice,
        int item = 50,
        int order = 0,
        int position = 0,
        int report = 0,
        int task = 0,
        string? reportDate = null,
        string account = "3400",
        string quantity = "1.00",
        string factor = "0.00",
        string price = "0.00",
        string discountPercent = "0.00",
        int vatCode = 40,
        string? tax = "7.70",
        string net = "0.00",
        string discount1 = "0.00",
        string vat = "0.00",
        string gross = "0.00",
        string? itemText = null,
        string dbStatus = "U",
        string km = "0.00",
        bool isRent = false) => new()
        {
            ["intInvoiceDID"] = id,
            ["intInvoiceID"] = invoice,
            ["IsInvoiceMissing"] = invoice is 0 or 9 ? 1 : 0,
            ["IsInvoiceDeleted"] = invoice == 4 ? 1 : 0,
            ["dtmHeadInvoiceDate"] = "2021-03-10 00:00:00",
            ["dtmHeadCreatedDate"] = "2021-03-10 09:00:00",
            ["intOrderID"] = order,
            ["intOrderDID"] = position,
            ["intPostOrderTaskID"] = report,
            ["intPostTaskOrderTaskID"] = task == 0 ? null : task,
            ["dtmPostTaskDateFrom"] = reportDate,
            ["intDocumentNo"] = order == 0 ? 0 : 2,
            ["intItemID"] = item,
            ["strAccountNo"] = account,
            ["decHRPeriod"] = factor,
            ["strDummyItemDesc"] = itemText,
            ["strTextBlock"] = null,
            ["decQty"] = quantity,
            ["decPrice"] = price,
            ["decPriceFC"] = price,
            ["decDiscount"] = discountPercent,
            ["intVATID"] = vatCode,
            ["decTax"] = tax,
            ["decRate"] = "1.0000",
            ["decItemNetAmount"] = net,
            ["decItemDiscAmount"] = discount1,
            ["decItemDiscAmount2"] = "0.00",
            ["decItemDiscAmount3"] = "0.00",
            ["decItemDiscAmount4"] = "0.00",
            ["decItemVATAmount"] = vat,
            ["deItemGrossAmount"] = gross,
            ["decItemNetAmountFC"] = net,
            ["decItemDiscAmountFC"] = discount1,
            ["decItemDiscAmountFC2"] = "0.00",
            ["decItemDiscAmountFC3"] = "0.00",
            ["decItemDiscAmountFC4"] = "0.00",
            ["decItemVATAmountFC"] = vat,
            ["deItemGrossAmountFC"] = gross,
            ["dtmDateFrom"] = isRent ? "2022-01-01 00:00:00" : "1900-01-01 00:00:00",
            ["dtmDateTo"] = isRent ? "2022-03-31 00:00:00" : "1900-01-01 00:00:00",
            ["strReturnDeliveries"] = isRent ? "*" : string.Empty,
            ["IsLastInvoice"] = isRent ? 1 : 0,
            ["decKm"] = km,
            ["intCompDepID"] = 15,
            ["intCompDepBraID"] = 3,
            ["intCompanyID"] = 1,
            ["dbStatus"] = dbStatus,
            ["intCreatedBy"] = 12,
            ["strCreatedByName"] = "mstuder",
            ["dtmCreatedDate"] = "2021-03-10 09:05:00",
            ["intUpdatedBy"] = 17,
            ["strUpdatedByName"] = "dkeller",
            ["dtmUpdatedDate"] = "2021-03-11 10:00:00",
        };

    /// <summary>Zehn Positionen, sortiert nach Rechnung: 21, 22, 31 und 71 werden übernommen.</summary>
    private static List<Dictionary<string, object?>> LineRows() =>
    [
        LineRow(5, 0), // ohne Rechnung
        LineRow(11, 1, net: "46.43", vat: "3.57", gross: "50.00"), // Rechnung vor dem Stichjahr
        LineRow(
            21, 2, order: 700, position: 7000, report: 600, task: 800, reportDate: "2021-03-04 00:00:00", quantity: "3.00", price: "12.35",
            net: "37.05", vat: "3.01", gross: "40.06", km: "12.50"),
        LineRow(
            22, 2, item: 51, account: "3999", price: "100.00", discountPercent: "10.00", net: "100.00", discount1: "10.00", vat: "7.28", gross: "97.28",
            itemText: "<![CDATA[Spezialtransport Klavier]]>"),
        LineRow(23, 2, dbStatus: "D"), // gelöschte Position
        LineRow(31, 3, item: 52, quantity: "2.00", factor: "3.00", price: "10.00", vatCode: 41, tax: null, net: "60.00", gross: "60.00", isRent: true),
        LineRow(41, 4), // Rechnung gelöscht
        LineRow(51, 5), // Rechnung einer anderen Firma
        LineRow(71, 7, item: 59, price: "50.00", tax: "0.00", net: "50.00", gross: "50.00"), // Artikel fehlt, Satz 0
        LineRow(91, 9), // Rechnung fehlt im Export
    ];

    private static Dictionary<string, object?> PeriodRow(
        int id,
        int line,
        string period = "2",
        string quantity = "1.50",
        string from = "2022-01-01 00:00:00",
        string to = "2022-02-28 00:00:00",
        string dbStatus = "U",
        bool isLineMissing = false) => new()
        {
            ["intInvoiceItemPeriodID"] = id,
            ["intInvoiceDID"] = line,
            ["intInvoiceID"] = line / 10,
            ["IsLineMissing"] = isLineMissing ? 1 : 0,
            ["IsLineDeleted"] = 0,
            ["intOrderID"] = 0,
            ["intItemID"] = 52,
            ["intRentAccountDID"] = 880,
            ["intPeriod"] = period,
            ["decQty"] = quantity,
            ["dtmDateFrom"] = from,
            ["dtmDateTo"] = to,
            ["IsLastInvoice"] = 0,
            ["intCompanyID"] = 1,
            ["dbStatus"] = dbStatus,
            ["intCreatedBy"] = 12,
            ["strCreatedByName"] = "mstuder",
            ["dtmCreatedDate"] = "2022-01-31 09:00:00",
            ["intUpdatedBy"] = 17,
            ["strUpdatedByName"] = "dkeller",
            ["dtmUpdatedDate"] = "2022-01-31 10:00:00",
        };

    private static List<Dictionary<string, object?>> PeriodRows() =>
    [
        PeriodRow(3101, 31),
        PeriodRow(3102, 31, period: "1", from: "2022-03-01 00:00:00", to: "2022-03-31 00:00:00"),
        PeriodRow(3103, 31, dbStatus: "D"),
        PeriodRow(3104, 11), // Position einer Rechnung vor dem Stichjahr
        PeriodRow(3105, 999, isLineMissing: true),
    ];
}
#endif
