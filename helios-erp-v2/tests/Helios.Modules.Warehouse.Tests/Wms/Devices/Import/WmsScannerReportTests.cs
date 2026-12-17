#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Tests.Wms.Import;
using static Helios.Modules.Warehouse.Tests.Wms.Import.WmsImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Import;

/// <summary>
/// Berichte der Scanner-Übernahme ohne Datenbank (Paket S5, Entwurf «WMS-Scanner» 7.1, 7.2): <c>wms-scanner-users</c>
/// und <c>wms-scan-drafts-check</c>. Alle Nummern sind frei erfunden.
/// </summary>
public sealed class WmsScannerReportTests : IDisposable
{
    private readonly WmsImportTestFiles _files = new();

    public void Dispose() => _files.Dispose();

    [Fact]
    public async Task Scanner_Benutzer_Zuordnung_ueber_die_Personal_Nr_und_Recht_der_Aktiven()
    {
        var users = _files.Write(WmsScannerUserCheck.UserFile,
        [
            User(1, abacus: 501, site: "ZH", links: 1),
            User(2, abacus: 0, site: "ZH", links: 1),
            User(3, abacus: 777, site: "IET", links: 1),
            User(4, abacus: 600, site: null, links: 0),
            User(5, abacus: 502, site: "ZH", links: 1),
            User(6, abacus: 503, site: "BE", links: 1, deleted: true),
        ]);
        var usage = _files.Write(WmsScannerUserCheck.UsageFile,
        [
            Usage(1, rows: 40, last: "2026-10-01T08:00:00"),
            Usage(2, rows: 3, last: "2019-01-01T08:00:00"),
            Usage(5, rows: 12, last: "2026-11-30T08:00:00"),
        ]);
        var (run, report) = NewRun(WmsScannerUserCheck.Command, dryRun: true);
        var flow = new WmsScannerUserCheckFlow
        {
            Run = run,
            HeliosUsers = [HeliosUser(11, 501), HeliosUser(12, 600), HeliosUser(13, 600), HeliosUser(15, 502)],
            UserKeys = new Dictionary<int, Guid> { [1] = Id(11), [5] = Id(12) },
            PermittedUsers = new HashSet<Guid> { Id(11) },
        };

        await flow.RunAsync(users, usage, CancellationToken.None);

        report.Counts["WMS-Benutzer gesamt"].Should().Be(6);
        report.Counts["WMS-Benutzer aktiv"].Should().Be(5);
        report.Counts["aktiv mit Personal-Nr."].Should().Be(4);
        report.Counts["aktiv und über die Personal-Nr. eindeutig zugeordnet"].Should().Be(2);
        report.Counts["aktiv ohne Firmenzuordnung (tblUserCompany)"].Should().Be(1);
        report.Counts["Standort «ZH»"].Should().Be(3, "gelöschte Benutzer zählen nicht");
        report.Counts["Standort «IET» (alle Daten, ohne Datumsgrenze)"].Should().Be(1);
        report.Counts.Keys.Should().Contain(key => key.StartsWith("Standort (leer)", StringComparison.Ordinal));
        report.Counts["Scanner-Benutzer mit Buchungen «von Scanner»"].Should().Be(3);
        report.Counts["Scanner-Benutzer, letzte Buchung «von Scanner» im Jahr 2026"].Should().Be(2);
        run.Findings.CountOf(WmsScannerUserCheckFlow.NoPersonnelNumber).Should().Be(1);
        run.Findings.CountOf(WmsScannerUserCheckFlow.NoHeliosUser).Should().Be(1, "Personal-Nr. 777 hat kein Helios-Konto");
        run.Findings.CountOf(WmsScannerUserCheckFlow.SharedNumber).Should().Be(1, "Personal-Nr. 600 gehört zwei Helios-Benutzern (WR-S01)");
        run.Findings.CountOf(WmsScannerUserCheckFlow.OtherPerson).Should().Be(1, "wms-clients ordnete Benutzer 5 einem anderen Konto zu");
        run.Findings.CountOf(WmsScannerUserCheckFlow.ActiveWithoutUser).Should().Be(1, "Benutzer 2 hat keine Personal-Nr.");
        run.Findings.CountOf(WmsScannerUserCheckFlow.ActiveWithoutRight).Should().Be(1, "nur Benutzer 1 hat das Recht");
        report.Issues.Should().Contain(issue => issue.Contains(WmsScannerUserCheckFlow.ActiveWithoutRight, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Scanner_Benutzer_zaehlt_wie_die_Anmeldung_nur_nicht_gesperrte_Mitglieder_der_Firma()
    {
        // Nachprüfung W6 (WR-S01, SignInWithPinHandler): gesperrte Mitglieder und Benutzer ohne Mitgliedschaft zählen
        // nicht mit, werden aber getrennt gezählt und gemeldet. Alle Nummern frei erfunden.
        var users = _files.Write(WmsScannerUserCheck.UserFile,
        [
            User(1, abacus: 701, site: "ZH", links: 1),
            User(2, abacus: 702, site: "ZH", links: 1),
            User(3, abacus: 703, site: "ZH", links: 1),
            User(4, abacus: 704, site: "ZH", links: 1),
            User(5, abacus: 705, site: "ZH", links: 1),
        ]);
        var usage = _files.Write(WmsScannerUserCheck.UsageFile, [Usage(1, rows: 5, last: "2026-12-01T08:00:00")]);
        var (run, report) = NewRun(WmsScannerUserCheck.Command, dryRun: true);
        var flow = new WmsScannerUserCheckFlow
        {
            Run = run,
            HeliosUsers =
            [
                HeliosUser(21, 701),
                HeliosUser(31, 701, locked: true),
                HeliosUser(32, 702, locked: true),
                HeliosUser(33, 703, member: false),
                HeliosUser(24, 704),
                HeliosUser(34, 704, member: false),
                HeliosUser(35, 705, locked: true, member: false),
            ],
            UserKeys = new Dictionary<int, Guid>(),
            PermittedUsers = new HashSet<Guid> { Id(21) },
        };

        await flow.RunAsync(users, usage, CancellationToken.None);

        report.Counts["aktiv und über die Personal-Nr. eindeutig zugeordnet"].Should().Be(2, "701 und 704 haben je genau ein aktives Mitglied");
        report.Counts["aktiv: Personal-Nr. auch bei gesperrten Helios-Benutzern der Firma (zählen bei der Anmeldung nicht)"].Should().Be(2);
        report.Counts["aktiv: Personal-Nr. auch bei Helios-Benutzern ohne Mitgliedschaft in der Firma (zählen bei der Anmeldung nicht)"].Should().Be(3);
        run.Findings.CountOf(WmsScannerUserCheckFlow.SharedNumber).Should().Be(0, "das gesperrte Altkonto mit 701 sperrt den aktiven Benutzer nicht aus");
        run.Findings.CountOf(WmsScannerUserCheckFlow.LockedOnly).Should().Be(1, "702 gehört nur einem gesperrten Konto");
        run.Findings.CountOf(WmsScannerUserCheckFlow.NotMember).Should().Be(2, "703 und 705 gehören nur Benutzern ohne Mitgliedschaft");
        run.Findings.CountOf(WmsScannerUserCheckFlow.NoHeliosUser).Should().Be(0);
        run.Findings.CountOf(WmsScannerUserCheckFlow.ActiveWithoutUser).Should().Be(0);
        run.Findings.CountOf(WmsScannerUserCheckFlow.ActiveWithoutRight).Should().Be(0, "das Recht des aktiven Kontos wird geprüft");
    }

    [Fact]
    public async Task Scanner_Benutzer_ohne_Nutzungsdatei_nennt_die_fehlende_Pruefung()
    {
        var users = _files.Write(WmsScannerUserCheck.UserFile, [User(1, abacus: 501, site: "ZH", links: 1)]);
        var (run, report) = NewRun(WmsScannerUserCheck.Command, dryRun: true);
        var flow = new WmsScannerUserCheckFlow
        {
            Run = run,
            HeliosUsers = [HeliosUser(11, 501)],
            UserKeys = new Dictionary<int, Guid>(),
            PermittedUsers = new HashSet<Guid>(),
        };

        await flow.RunAsync(users, null, CancellationToken.None);

        report.Issues.Should().Contain(issue => issue.StartsWith(WmsScannerUserCheck.UsageFile, StringComparison.Ordinal));
        report.Counts["aktiv und über die Personal-Nr. eindeutig zugeordnet"].Should().Be(1);
    }

    [Fact]
    public async Task Scanner_Benutzer_aus_der_falschen_Datenbank_bricht_ab()
    {
        var users = _files.Write(WmsScannerUserCheck.UserFile, [User(1, abacus: 501, site: "ZH", links: 1, source: WmsImportSource.ErpDatabase)]);
        var (run, _) = NewRun(WmsScannerUserCheck.Command, dryRun: true);
        var flow = new WmsScannerUserCheckFlow
        {
            Run = run,
            HeliosUsers = [],
            UserKeys = new Dictionary<int, Guid>(),
            PermittedUsers = new HashSet<Guid>(),
        };

        var act = () => flow.RunAsync(users, null, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task Zwischenstaende_offen_mit_und_ohne_Sperre_und_Reste_abgeschlossener_Etappen()
    {
        var issue = _files.Write(WmsScanDraftCheck.IssueFile,
        [
            Draft(10, lines: 4, open: 4, locked: 501, maxStatus: 21, last: "2026-12-01T09:00:00"),
            Draft(11, lines: 2, open: 1, locked: 0, maxStatus: 10, last: "2025-03-01T09:00:00"),
            Draft(12, lines: 9, open: 0, locked: 0, maxStatus: 30, last: "2023-03-01T09:00:00"),
            Draft(13, lines: 1, open: 1, locked: 0, maxStatus: null, last: null),
        ]);
        var receipt = _files.Write(WmsScanDraftCheck.ReceiptFile, [Draft(20, lines: 1, open: 1, locked: 502, maxStatus: 21, last: "2026-12-02T09:00:00")]);
        var (run, report) = NewRun(WmsScanDraftCheck.Command, dryRun: true);
        var flow = new WmsScanDraftCheckFlow { Run = run };

        await flow.RunAsync(issue, receipt, CancellationToken.None);

        report.Counts["Auslagern: Etappen mit Zwischenstand"].Should().Be(4);
        report.Counts["Auslagern: gescannte Zeilen"].Should().Be(16);
        report.Counts["Auslagern: davon nicht erledigt (IsDone = 0)"].Should().Be(6);
        report.Counts["Auslagern: Rest einer abgeschlossenen Etappe (VF-S19), nicht übernommen"].Should().Be(1);
        report.Counts.Keys.Should().Contain(key => key.StartsWith("Auslagern: Rest ohne Positionen", StringComparison.Ordinal));
        report.Counts["Auslagern: offen, letzte Änderung im Jahr 2026"].Should().Be(1);
        run.Findings.CountOf("Auslagern: " + WmsScanDraftCheckFlow.OpenLocked).Should().Be(1);
        run.Findings.CountOf("Auslagern: " + WmsScanDraftCheckFlow.OpenUnlocked).Should().Be(1);
        run.Findings.CountOf("Einlagern: " + WmsScanDraftCheckFlow.OpenLocked).Should().Be(1);
        report.SourceRows.Should().Be(5);
        report.Issues.Should().Contain(text => text.Contains("C-079", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Zwischenstaende_je_Richtung_offene_Einlagerung_bleibt_Befund_obwohl_das_Auslagern_abgeschlossen_ist()
    {
        // Nachprüfung W6: Etappe 30 hat Positionen in beiden Richtungen; der Export liefert den Zustand je Richtung
        // (Auslagern 30 abgeschlossen, Einlagern 21 offen). Die offene Einlager-Liste darf nicht als Rest gelten.
        var issue = _files.Write(WmsScanDraftCheck.IssueFile, [Draft(30, lines: 3, open: 0, locked: 0, maxStatus: 30, last: "2026-11-01T09:00:00")]);
        var receipt = _files.Write(WmsScanDraftCheck.ReceiptFile, [Draft(30, lines: 2, open: 2, locked: 503, maxStatus: 21, last: "2026-12-03T09:00:00")]);
        var (run, report) = NewRun(WmsScanDraftCheck.Command, dryRun: true);

        await new WmsScanDraftCheckFlow { Run = run }.RunAsync(issue, receipt, CancellationToken.None);

        report.Counts["Auslagern: Rest einer abgeschlossenen Etappe (VF-S19), nicht übernommen"].Should().Be(1);
        report.Counts.Should().NotContainKey("Einlagern: Rest einer abgeschlossenen Etappe (VF-S19), nicht übernommen");
        report.Counts["Einlagern: offen, letzte Änderung im Jahr 2026"].Should().Be(1);
        run.Findings.CountOf("Einlagern: " + WmsScanDraftCheckFlow.OpenLocked).Should().Be(1);
        run.Findings.CountOf("Auslagern: " + WmsScanDraftCheckFlow.OpenLocked).Should().Be(0);
        run.Findings.CountOf("Auslagern: " + WmsScanDraftCheckFlow.OpenUnlocked).Should().Be(0);
    }

    [Fact]
    public async Task Zwischenstaende_ohne_Einlagerungsdatei_pruefen_nur_das_Auslagern()
    {
        var issue = _files.Write(WmsScanDraftCheck.IssueFile, []);
        var (run, report) = NewRun(WmsScanDraftCheck.Command, dryRun: true);

        await new WmsScanDraftCheckFlow { Run = run }.RunAsync(issue, null, CancellationToken.None);

        report.Issues.Should().Contain(text => text.StartsWith(WmsScanDraftCheck.ReceiptFile, StringComparison.Ordinal));
        report.Counts["Auslagern: Etappen mit Zwischenstand"].Should().Be(0);
    }

    private static WmsScannerHeliosUser HeliosUser(int id, int abacus, bool locked = false, bool member = true) => new(Id(id), abacus, locked, member);

    private static Dictionary<string, object?> User(int id, int abacus, string? site, int links, bool deleted = false, string source = WmsImportSource.WmsDatabase) => new()
    {
        [WmsImportSource.Column] = source,
        ["intUserID"] = id,
        ["intAbacusID"] = abacus,
        ["strOccupation"] = site,
        ["dbStatus"] = deleted ? "D" : "A",
        ["intCompanyLinks"] = links,
    };

    private static Dictionary<string, object?> Usage(int id, int rows, string last) => new()
    {
        [WmsImportSource.Column] = WmsImportSource.WmsDatabase,
        ["intUserID"] = id,
        ["intRows"] = rows,
        ["dtmLast"] = last,
    };

    private static Dictionary<string, object?> Draft(int taskId, int lines, int open, int locked, int? maxStatus, string? last) => new()
    {
        [WmsImportSource.Column] = WmsImportSource.WmsDatabase,
        ["intOrderTaskID"] = taskId,
        ["intLines"] = lines,
        ["intOpenLines"] = open,
        ["dtmLast"] = last,
        ["intLockedBy"] = locked,
        ["intMaxStatus"] = maxStatus,
    };
}
#endif
