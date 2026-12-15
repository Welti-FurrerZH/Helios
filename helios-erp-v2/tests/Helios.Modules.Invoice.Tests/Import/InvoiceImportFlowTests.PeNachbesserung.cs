#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;

namespace Helios.Modules.Invoice.Tests.Import;

/// <summary>
/// Paket PE, Nachbesserung nach der Nachprüfung (Fehler E, Perioden ohne Position im Altsystem): je Zeile und
/// Mietkonto-Position nur die passende verwaiste Periode (offen 1), nicht zugeordnete Perioden übernommener Entwürfe und
/// verbuchter Rechnungen (offen 2), gescheiterter Aufbau (offen 3), Vergleich mit allen Perioden der Rechnung (offen 4),
/// Detailausgabe (offen 5) und Rechnung ohne Schlüssel (Hinweis). Daten aus <see cref="PePeriodRows"/>; alles erfunden.
/// </summary>
public sealed partial class InvoiceImportFlowTests
{
    private const string BuildFailedReason = $"Rechnung nicht übernommen ({InvoiceImportFlow.BuildFailed})";

    private const string RebuildFailedReason = $"Rechnung nicht übernommen ({InvoiceImportFlow.RebuildFailed})";

    // ----- offen 1: mehrere verwaiste derselben Mietkonto-Position an einer Zeile -----

    [Fact]
    public void PE_Nachbesserung_Regel_Von_mehreren_verwaisten_einer_Mietkonto_Position_kommt_nur_die_passende_an_die_Zeile()
    {
        var lines = new[]
        {
            PeLine(1, item: 52, from: "2025-11-16", to: "2025-11-30", quantity: 2m),
            PeLine(2, item: 53, from: "2025-11-16", to: "2025-11-30", quantity: 2m),
            PeLine(3, item: 54, from: "2025-11-01", to: "2025-11-30", quantity: 1m),
        };
        var orphans = new[]
        {
            // Speichern 1 legte 10 an, Speichern 2 ermittelte die Miete neu (11 beginnt nach 10), Speichern 3 machte 11 verwaist.
            PeOrphan(10, item: 52, from: "2025-11-01", to: "2025-11-15", quantity: 2m, rentAccount: 880),
            PeOrphan(11, item: 52, from: "2025-11-16", to: "2025-11-30", quantity: 2m, rentAccount: 880),
            PeOrphan(12, item: 52, from: "2025-11-01", to: "2025-11-15", quantity: 2m, rentAccount: 0), // ohne Mietkonto-Position
            PeOrphan(20, item: 53, from: "2025-11-01", to: "2025-11-15", quantity: 2m, rentAccount: 881),
            PeOrphan(21, item: 53, from: "2025-11-16", to: "2025-11-30", quantity: 3m, rentAccount: 881), // Menge danach von Hand geändert
            PeOrphan(30, item: 54, from: "2025-11-01", to: "2025-11-30", quantity: 1m, rentAccount: 882),
            PeOrphan(31, item: 54, from: "2025-11-01", to: "2025-11-30", quantity: 1m, rentAccount: 882), // zwei gleiche passen
            PeOrphan(32, item: 54, from: "2025-10-01", to: "2025-10-31", quantity: 1m, rentAccount: 883), // allein für ihre Position
        };

        // Entscheid C-096 (4): 30 und 31 sind gleich, die jüngere kommt an die Zeile, die ältere ist ihr Doppel (früher
        // beide mehrdeutig).
        Match(lines, orphans).Should().Equal(
            new InvoiceLegacyOrphanMatch(10, InvoiceLegacyOrphanOutcome.SupersededByOrphan, 1),
            new InvoiceLegacyOrphanMatch(11, InvoiceLegacyOrphanOutcome.Assigned, 1),
            new InvoiceLegacyOrphanMatch(12, InvoiceLegacyOrphanOutcome.Assigned, 1),
            new InvoiceLegacyOrphanMatch(20, InvoiceLegacyOrphanOutcome.AmbiguousRentLine, 2),
            new InvoiceLegacyOrphanMatch(21, InvoiceLegacyOrphanOutcome.AmbiguousRentLine, 2),
            new InvoiceLegacyOrphanMatch(30, InvoiceLegacyOrphanOutcome.Duplicate, 3),
            new InvoiceLegacyOrphanMatch(31, InvoiceLegacyOrphanOutcome.Assigned, 3),
            new InvoiceLegacyOrphanMatch(32, InvoiceLegacyOrphanOutcome.Assigned, 3));
        InvoiceLegacyOrphanPeriods.IsSuperseded(InvoiceLegacyOrphanOutcome.SupersededByOrphan).Should().BeTrue();
        InvoiceLegacyOrphanPeriods.IsSuperseded(InvoiceLegacyOrphanOutcome.Superseded).Should().BeTrue();
        InvoiceLegacyOrphanPeriods.IsSuperseded(InvoiceLegacyOrphanOutcome.AmbiguousRentLine).Should().BeFalse();
    }

    // ----- offen 2: nicht zugeordnete Perioden von Entwürfen und verbuchten Rechnungen -----

    [Fact]
    public async Task PE_Nachbesserung_Nicht_zugeordnete_Perioden_eines_Entwurfs_stehen_als_nicht_gesperrt_im_Bericht_die_einer_verbuchten_Rechnung_zaehlen_als_verbucht()
    {
        var run = await RunPeAsync();

        // 6002 (mehrdeutig) und 6006 (keine Zeile); nicht 6004 (ohne Mietkonto-Position) und nicht 6005 (überholt).
        run.Report.Issues.Should().Contain($"2 × {InvoiceImportFlow.DraftOrphanNotLocked} (intInvoiceItemPeriodID: 6002, 6006).");
        run.Report.Counts[InvoiceImportFlow.DraftOrphanNotLockedCount].Should().Be(2);

        // 6502 der verbuchten Rechnung 65 hat keine Zeile und überschneidet 6003 des Entwurfs; 6101 und 6102 (überholt)
        // zählen nicht, sonst stünde 6007 des Entwurfs (Oktober, Position 896) auch in der Liste.
        run.Report.Counts[InvoiceImportFlow.BookedOrphanSpans].Should().Be(1);
        run.Report.Issues.Should().Contain($"2 × {InvoiceImportFlow.DraftPeriodOverlapsBooked} (intInvoiceItemPeriodID: 6001, 6003).");
    }

    [Fact]
    public async Task PE_Nachbesserung_Ein_im_neuen_System_geaenderter_Entwurf_meldet_keine_nicht_gesperrte_Zeit()
    {
        var first = await RunPeAsync();
        ((Helios.Shared.Domain.Primitives.IAuditStamp)first.Invoices.Single(invoice => invoice.LegacyId == 60))
            .SetModified(new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero), "pbeispiel");

        var second = await RunPeAsync(existing: first.Invoices, dryRun: false);

        second.Report.Counts.Should().NotContainKey(InvoiceImportFlow.DraftOrphanNotLockedCount, "Helios führt den Entwurf, seine Perioden gelten");
    }

    // ----- offen 3: Aufbau oder Neuaufbau scheitert -----

    [Fact]
    public async Task PE_Nachbesserung_Scheitert_der_Aufbau_gilt_keine_verwaiste_Periode_der_Rechnung_als_zugeordnet()
    {
        var run = await RunPeAsync(rejected: [61]);

        run.Report.Failed.Should().Be(1);
        run.Invoices.Select(invoice => invoice.LegacyId).Should().BeEquivalentTo(new int?[] { 60, 65 });
        run.Report.Counts[InvoiceImportFlow.OrphanAssigned].Should().Be(3);
        run.Report.Counts.Should().NotContainKey(InvoiceImportFlow.OrphanKept);
        run.Report.Issues.Should().Contain(
            $"3 × {InvoiceImportFlow.OrphanReassigned} (intInvoiceItemPeriodID → intInvoiceDID: 6001 → 602, 6003 → 603, 6007 → 603).");
        run.Report.Issues.Should().Contain(NotTaken(BuildFailedReason, "6101, 6102, 6103, 6104"));
        run.Report.Counts[InvoiceImportFlow.OrphanNotTakenCount + BuildFailedReason].Should().Be(4);
    }

    [Fact]
    public async Task PE_Nachbesserung_Scheitert_der_Neuaufbau_gelten_nur_die_Perioden_als_zugeordnet_die_die_bestehende_Rechnung_traegt()
    {
        var first = await RunPeAsync();
        var kept = first.Invoices.Single(invoice => invoice.LegacyId == 61);

        // Die bestehende 61 trägt 6104 nicht (Lauf vor Fehler E); --rebuild scheitert an 61.
        var second = await RunPeAsync(
            existing: first.Invoices,
            dryRun: false,
            options: InvoiceImportOptions.Default with { Rebuild = true },
            rejected: [61],
            adjustPeriods: (invoice, ids) => Change(invoice, 61, () => ids.Remove(6104)));

        second.Report.Updated.Should().Be(2);
        second.Report.Failed.Should().Be(1);
        second.Persisted.SelectMany(removeIds => removeIds).Should().NotContain(kept.Id.Value, "die bestehende bleibt");
        second.Report.Counts[InvoiceImportFlow.OrphanAssigned].Should().Be(3);
        second.Report.Counts[InvoiceImportFlow.OrphanKept].Should().Be(1, "6103 trägt die bestehende Rechnung");
        second.Report.Issues.Should().Contain(
            $"4 × {InvoiceImportFlow.OrphanReassigned} (intInvoiceItemPeriodID → intInvoiceDID: 6001 → 602, 6003 → 603, 6007 → 603, 6103 → 611).");
        second.Report.Issues.Should().Contain(NotTaken(RebuildFailedReason, "6101, 6102, 6104"));
    }

    [Fact]
    public async Task PE_Nachbesserung_Scheitert_der_Neuaufbau_eines_Entwurfs_ist_eine_nicht_getragene_Periode_nicht_gesperrt()
    {
        var first = await RunPeAsync();

        var second = await RunPeAsync(
            existing: first.Invoices,
            dryRun: false,
            options: InvoiceImportOptions.Default with { Rebuild = true },
            rejected: [60],
            adjustPeriods: (invoice, ids) => Change(invoice, 60, () => ids.Remove(6003)));

        second.Report.Issues.Should().Contain(NotTaken(RebuildFailedReason, "6002, 6003, 6004, 6005, 6006"));
        second.Report.Issues.Should().Contain($"3 × {InvoiceImportFlow.DraftOrphanNotLocked} (intInvoiceItemPeriodID: 6002, 6003, 6006).");
        second.Report.Counts[InvoiceImportFlow.OrphanKept].Should().Be(2, "6001 und 6007 trägt der bestehende Entwurf");
    }

    // ----- offen 4: Vergleich mit allen Perioden der Rechnung -----

    [Fact]
    public async Task PE_Nachbesserung_Traegt_eine_unberuehrte_Rechnung_eine_Periode_die_der_Export_nicht_mehr_gibt_wird_sie_neu_aufgebaut()
    {
        var first = await RunPeAsync();
        var before = first.Invoices.Single(invoice => invoice.LegacyId == 61);

        // 6104 im Altsystem von Hand gelöscht, ohne die Rechnung zu speichern: 6101 und 6102 passen nicht zur Zeile.
        var periods = PePeriodRows()
            .Select(row => (int)row["intInvoiceItemPeriodID"]! == 6104 ? With(row, ("dbStatus", "D")) : row)
            .ToList();
        var second = await RunPeAsync(existing: first.Invoices, dryRun: false, periodRows: periods);

        second.Report.Updated.Should().Be(1);
        second.Report.Counts[InvoiceImportFlow.PeriodsRebuild].Should().Be(1);
        var rebuilt = second.Invoices.Should().ContainSingle().Subject;
        rebuilt.Id.Should().Be(before.Id);
        PeriodKeys(rebuilt).Should().BeEquivalentTo(new Dictionary<int, int[]> { [611] = [6103] });
        second.Report.Issues.Should().Contain(NotTaken(InvoiceLegacyOrphanOutcome.AmbiguousRentLine, "6101, 6102"));

        // Fehlt eine eigene Periode, ebenso.
        var third = await RunPeAsync(existing: first.Invoices, dryRun: false, adjustPeriods: (invoice, ids) => Change(invoice, 60, () => ids.Remove(6040)));

        third.Report.Updated.Should().Be(1);
        third.Report.Counts[InvoiceImportFlow.PeriodsRebuild].Should().Be(1);
        PeriodKeys(third.Invoices.Single()).Should().BeEquivalentTo(PeriodKeys(first.Invoices.Single(invoice => invoice.LegacyId == 60)));
    }

    // ----- offen 5: Detailausgabe -----

    [Fact]
    public async Task PE_Nachbesserung_Die_Detailausgabe_nennt_jede_Periode_ohne_Position_mit_Zustand_Ergebnis_Zeile_und_Grund()
    {
        IReadOnlyList<InvoiceLegacyOrphanDetail> details = [];
        await RunPeAsync(inspect: flow => details = [.. flow.OrphanDetails]);

        var text = InvoiceLegacyOrphanPeriods.DetailsText(details);

        var rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        rows[0].Should().Be(InvoiceLegacyOrphanPeriods.DetailsHeader);
        rows.Skip(1).Select(row => row.Split(';')[0]).Should().Equal(
            "6001", "6002", "6003", "6004", "6005", "6006", "6007", "6101", "6102", "6103", "6104", "6201", "6301", "6502", "6901");
        rows.Should().Contain("6001;60;891;52;Entwurf;zugeordnet;602;zugeordnet");
        rows.Should().Contain("6101;61;896;52;verbucht;nicht übernommen;611;" + InvoiceLegacyOrphanPeriods.Reason(InvoiceLegacyOrphanOutcome.SupersededByOrphan));
        rows.Should().Contain($"6201;62;898;52;verbucht;nicht übernommen;621;Rechnung nicht übernommen ({InvoiceImportFlow.BeforeYear})");
        rows.Should().Contain($"6301;63;899;52;;nicht übernommen;;Rechnung nicht übernommen ({InvoiceImportFlow.InvoiceMissing})");
        rows.Should().Contain($"6901;0;0;52;;nicht übernommen;;{InvoiceImportFlow.WithoutInvoice}");
        text.Should().NotContain("\r");
    }

    [Fact]
    public async Task PE_Nachbesserung_Ein_zweiter_Lauf_nennt_in_der_Detailausgabe_die_unveraenderten_Zuordnungen()
    {
        var first = await RunPeAsync();
        IReadOnlyList<InvoiceLegacyOrphanDetail> details = [];

        await RunPeAsync(existing: first.Invoices, dryRun: false, inspect: flow => details = [.. flow.OrphanDetails]);

        details.Where(detail => detail.Result == "zugeordnet, unverändert").Select(detail => detail.PeriodId)
            .Should().Equal(6001, 6003, 6007, 6103, 6104);
    }

    [Fact]
    public async Task PE_Nachbesserung_Die_Detailausgabe_wird_als_UTF8_ohne_BOM_mit_LF_geschrieben()
    {
        var path = Path.Combine(_directory, "details", "fehler-e.csv");
        var details = new[] { new InvoiceLegacyOrphanDetail(7001, 70, 880, 52, "Entwurf", "nicht übernommen", 0, "Grund; mit Semikolon") };

        await InvoiceLegacyOrphanPeriods.WriteDetailsAsync(path, details, CancellationToken.None);

        var bytes = await File.ReadAllBytesAsync(path);
        bytes.Take(3).Should().NotEqual(new byte[] { 0xEF, 0xBB, 0xBF });
        var text = await File.ReadAllTextAsync(path);
        text.Should().Be(InvoiceLegacyOrphanPeriods.DetailsHeader + "\n7001;70;880;52;Entwurf;nicht übernommen;;Grund, mit Semikolon\n");
    }

    [Fact]
    public void PE_Nachbesserung_Der_Schalter_der_Detailausgabe_verlangt_einen_Dateinamen()
    {
        InvoiceImportOptions.Parse(["invoices", InvoiceImportOptions.OrphanDetailsOption, "fehler-e.csv"]).OrphanDetailsPath.Should().Be("fehler-e.csv");
        InvoiceImportOptions.Parse(["invoices", "--rebuild"]).OrphanDetailsPath.Should().BeNull();

        var parse = () => InvoiceImportOptions.Parse(["invoices", InvoiceImportOptions.OrphanDetailsOption, "--rebuild"]);

        parse.Should().Throw<ArgumentException>().WithMessage("*--orphan-details*");
    }
}
#endif
