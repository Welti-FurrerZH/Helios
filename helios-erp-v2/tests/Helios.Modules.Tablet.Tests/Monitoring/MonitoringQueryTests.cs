using System.Text.Json;
using FluentAssertions;
using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Monitoring;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Helios.Modules.Tablet.Tests.Monitoring;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen.</summary>
internal sealed class MonitoringTestUser(params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id => new UserId(Guid.Parse("0193a5c0-0000-7000-8000-0000000000c5"));

    public string? UserName => "betrieb";

    public TenantId? TenantId => null;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    public static MonitoringTestUser Viewer() => new(TabletPermissions.View);

    public static MonitoringTestUser Administrator() => new(TabletPermissions.View, TabletPermissions.Send, TabletPermissions.Admin);
}

/// <summary>
/// Abfragen des Protokolls (Paket X5, Entwurf 5.6, 8.4): Läufe, Ereignisse, Hindateien, Rückdateien,
/// Dialog «Transferstatus» und Einstellungen. Die Repositories sind Attrappen; geprüft wird, was die
/// Abfragen weitergeben, und dass weder Inhalte noch Zugangsdaten hinausgehen.
/// </summary>
public sealed class MonitoringQueryTests
{
    private const string SecretUser = "FIRMA\\dienst-geheim";
    private const string SecretPassword = "Passwort-darf-nie-erscheinen";
    private const string RootSecret = "Portal-Geheimnis";

    private static readonly TimeZoneInfo Swiss = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");
    private static readonly Guid RunA = Guid.Parse("0193a5c0-0000-7000-8000-00000000a001");
    private static readonly Guid RunB = Guid.Parse("0193a5c0-0000-7000-8000-00000000a002");
    private static readonly Guid Task1 = Guid.Parse("0193a5c0-0000-7000-8000-00000000e001");

    private readonly ITabletRunRepository _runs = Substitute.For<ITabletRunRepository>();
    private readonly ITabletEventRepository _events = Substitute.For<ITabletEventRepository>();
    private readonly ITabletOutboundFileRepository _files = Substitute.For<ITabletOutboundFileRepository>();
    private readonly ITabletInboundRepository _messages = Substitute.For<ITabletInboundRepository>();
    private readonly ITabletFolder _folder = Substitute.For<ITabletFolder>();
    private readonly IDateTimeProvider _clock = Substitute.For<IDateTimeProvider>();

    public MonitoringQueryTests()
    {
        _clock.SwissTimeZone.Returns(Swiss);
        // Lauf A heisst 200001, Lauf B 200002; andere Läufe gibt es nicht (mehr).
        _runs.GetRunNumbersAsync(Arg.Any<IReadOnlyList<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyDictionary<Guid, int>>(call.Arg<IReadOnlyList<Guid>>()
                .Where(id => id == RunA || id == RunB)
                .ToDictionary(id => id, id => id == RunA ? 200_001 : 200_002)));
    }

    private ICurrentUser User { get; set; } = MonitoringTestUser.Viewer();

    private static TabletRun Run(int number, int kind = TabletRunKinds.MasterData, int trigger = TabletRunTriggers.User) =>
        TabletRun.Start(Guid.NewGuid(), number, kind, trigger, trigger == TabletRunTriggers.Schedule ? new DateOnly(2026, 11, 26) : null, new DateTime(2026, 11, 26, 17, 0, 0, DateTimeKind.Utc), null);

    private static TabletTransferEvent Event(Guid runId, DateTime at, int kind, string text, string? rule = null, Guid? taskId = null) =>
        TabletTransferEvent.Record(Guid.NewGuid(), runId, taskId ?? Task1, "300-00001-A1", at, kind, text, rule);

    // ---- Läufe ---------------------------------------------------------------------------------

    [Theory]
    [InlineData(2026, 11, 26, "2026-11-25T23:00:00Z", "2026-11-26T23:00:00Z")]
    [InlineData(2026, 7, 1, "2026-06-30T22:00:00Z", "2026-07-01T22:00:00Z")]
    public async Task Laeufe_nach_Tagen_in_Schweizer_Zeit_bis_einschliesslich_und_auf_dem_Server_geblaettert(int year, int month, int day, string from, string to)
    {
        TabletRunFilter? filter = null;
        var run = Run(200_010);
        run.Finish(new DateTime(2026, 11, 26, 17, 1, 0, DateTimeKind.Utc), "Mitarbeiterliste: 1593", withErrors: false);
        _runs.ListAsync(Arg.Do<TabletRunFilter>(value => filter = value), Arg.Is(20), Arg.Is(20), Arg.Any<CancellationToken>())
            .Returns(new TabletPage<TabletRun>([run], 21));
        var date = new DateOnly(year, month, day);

        var result = await new ListTabletRunsHandler(_runs, _clock, User)
            .Handle(new ListTabletRuns(date, date, TabletRunKinds.MasterData, Page: 2, PageSize: 20), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        filter.Should().Be(new TabletRunFilter(DateTime.Parse(from, null, System.Globalization.DateTimeStyles.AdjustToUniversal), DateTime.Parse(to, null, System.Globalization.DateTimeStyles.AdjustToUniversal), TabletRunKinds.MasterData));
        filter!.From!.Value.Kind.Should().Be(DateTimeKind.Utc);
        result.Value.TotalCount.Should().Be(21);
        result.Value.Page.Should().Be(2);
        var row = result.Value.Items.Should().ContainSingle().Subject;
        row.RunNumber.Should().Be(200_010);
        row.KindLabel.Should().Be("Stammdaten");
        row.TriggerLabel.Should().Be("Benutzer");
        row.StateLabel.Should().Be("beendet");
        row.Remarks.Should().Be("Mitarbeiterliste: 1593");
    }

    [Fact]
    public async Task Laeufe_ohne_Grenzen_lesen_ohne_Filter()
    {
        _runs.ListAsync(Arg.Any<TabletRunFilter>(), Arg.Is(0), Arg.Is(50), Arg.Any<CancellationToken>()).Returns(new TabletPage<TabletRun>([], 0));

        var result = await new ListTabletRunsHandler(_runs, _clock, User).Handle(new ListTabletRuns(null, null, null), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _runs.Received(1).ListAsync(Arg.Is(new TabletRunFilter(null, null, null)), Arg.Is(0), Arg.Is(50), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(9, null, 1, 50)]
    [InlineData(null, -1, 1, 50)]
    [InlineData(null, null, 0, 50)]
    [InlineData(null, null, 1, 201)]
    public async Task Ungueltige_Angaben_der_Laeufe_werden_abgewiesen_ohne_zu_lesen(int? kind, int? toOffset, int page, int pageSize)
    {
        var from = new DateOnly(2026, 11, 26);
        DateOnly? to = toOffset is { } offset ? from.AddDays(offset) : null;

        var result = await new ListTabletRunsHandler(_runs, _clock, User).Handle(new ListTabletRuns(from, to, kind, page, pageSize), CancellationToken.None);

        result.HasError<ValidationError>().Should().BeTrue();
        await _runs.DidNotReceiveWithAnyArgs().ListAsync(default!, default, default, default);
    }

    [Fact]
    public async Task Ein_Lauf_und_seine_Ereignisse()
    {
        var run = Run(200_011, TabletRunKinds.OrdersNightly, TabletRunTriggers.Schedule);
        _runs.FindAsync(run.Id, Arg.Any<CancellationToken>()).Returns(run);
        var sent = Event(run.Id, new DateTime(2026, 11, 26, 17, 5, 0, DateTimeKind.Utc), TabletTransferEventKinds.NotSent, "300-00001-A1 nicht gesendet", TabletRules.TransferNoLeader);
        _events.ListByRunAsync(run.Id, Arg.Is(0), Arg.Is(50), Arg.Any<CancellationToken>()).Returns(new TabletPage<TabletTransferEvent>([sent], 1));

        var found = await new GetTabletRunHandler(_runs, User).Handle(new GetTabletRun(run.Id), CancellationToken.None);
        var missing = await new GetTabletRunHandler(_runs, User).Handle(new GetTabletRun(Guid.NewGuid()), CancellationToken.None);
        var events = await new ListTabletRunEventsHandler(_events, User).Handle(new ListTabletRunEvents(run.Id), CancellationToken.None);

        found.Value.KindLabel.Should().Be("Aufträge (Abend)");
        found.Value.TriggerLabel.Should().Be("Zeitplan");
        found.Value.StateLabel.Should().Be("läuft");
        found.Value.BusinessDate.Should().Be(new DateOnly(2026, 11, 26));
        missing.HasError<NotFoundError>().Should().BeTrue();
        var row = events.Value.Items.Should().ContainSingle().Subject;
        row.KindLabel.Should().Be("nicht gesendet");
        row.ExternalOrderId.Should().Be("300-00001-A1");
        row.Rule.Should().Be(TabletRules.TransferNoLeader);
        row.RuleText.Should().Be("Kein Teamleiter mit Personalnummer.");
    }

    // ---- Hindateien ----------------------------------------------------------------------------

    [Fact]
    public async Task Hindateien_mit_Lauf_Nr_und_Zurueckziehen_nur_fuer_geschriebene_oder_haengende()
    {
        var created = new DateTimeOffset(2026, 11, 26, 17, 0, 0, TimeSpan.Zero);
        var stuck = new TabletOutboundFileSummary(Guid.NewGuid(), RunA, TabletFileKinds.Order, 200_005, "Import_1_200005.xml", 6290, 1, false,
            TabletOutboundFileStates.Stuck, created.UtcDateTime, null, "Import_1_200005retry.xml", null, created);
        var picked = new TabletOutboundFileSummary(Guid.NewGuid(), Guid.NewGuid(), TabletFileKinds.Users, 200_004, "Userlist_1_200004.xml", 412_000, 1593, false,
            TabletOutboundFileStates.PickedUp, created.UtcDateTime, created.UtcDateTime.AddMinutes(1), null, null, created);
        IReadOnlyList<int>? states = null;
        _files.ListSummariesAsync(Arg.Do<IReadOnlyList<int>?>(value => states = value), Arg.Is(0), Arg.Is(50), Arg.Any<CancellationToken>())
            .Returns(new TabletPage<TabletOutboundFileSummary>([stuck, picked], 2));

        var result = await new ListTabletOutboundFilesHandler(_files, _runs, User).Handle(new ListTabletOutboundFiles(TabletOutboundFileStates.Stuck), CancellationToken.None);

        states.Should().Equal(TabletOutboundFileStates.Stuck);
        result.Value.Items.Select(file => (file.FileName, file.RunNumber, file.StateLabel, file.FileKindLabel, file.CanWithdraw)).Should().Equal(
            ("Import_1_200005.xml", (int?)200_001, "hängt", "Auftrag", true),
            ("Userlist_1_200004.xml", (int?)null, "abgeholt", "Mitarbeiter", false));
        result.Value.Items[0].CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public async Task Unbekannter_Zustand_einer_Hindatei_wird_abgewiesen()
    {
        var result = await new ListTabletOutboundFilesHandler(_files, _runs, User).Handle(new ListTabletOutboundFiles(9), CancellationToken.None);

        result.HasError<ValidationError>().Should().BeTrue();
        await _files.DidNotReceiveWithAnyArgs().ListSummariesAsync(default, default, default, default);
    }

    // ---- Rückdateien ---------------------------------------------------------------------------

    [Fact]
    public async Task Rueckdateien_mit_uebersetzten_Warnungen_und_erneut_verbuchen_nur_bei_gelesen_oder_Fehler()
    {
        var received = new DateTime(2026, 11, 26, 9, 0, 0, DateTimeKind.Utc);
        var warned = new TabletInboundMessageSummary(Guid.NewGuid(), RunB, "export_300-00001-A1.xml", "300-00001-A1", Task1, TabletInboundStates.BookedWithWarnings, 0, received, received,
            $"{TabletRules.ReturnUnknownResource},{TabletRules.ReturnRowLocked},eigene.regel,{TabletRules.ReturnUnknownResource}", null);
        var failed = new TabletInboundMessageSummary(Guid.NewGuid(), Guid.NewGuid(), "export_300-00002-A1.xml", "300-00002-A1", null, TabletInboundStates.Failed, 2, received, null,
            null, "Die Etappe der Rückdatei ist nicht zu finden.");
        _messages.ListSummariesAsync(Arg.Is<IReadOnlyList<int>?>(value => value == null), Arg.Is(0), Arg.Is(50), Arg.Any<CancellationToken>()).Returns(new TabletPage<TabletInboundMessageSummary>([warned, failed], 2));

        var result = await new ListTabletReturnMessagesHandler(_messages, _runs, User).Handle(new ListTabletReturnMessages(null), CancellationToken.None);

        var (first, second) = (result.Value.Items[0], result.Value.Items[1]);
        first.RunNumber.Should().Be(200_002);
        first.StateLabel.Should().Be("verbucht mit Warnungen");
        first.CanRetry.Should().BeFalse();
        first.Warnings.Should().Equal(
            new TabletRuleDto(TabletRules.ReturnUnknownResource, "Ressource unbekannt; Position übersprungen."),
            new TabletRuleDto(TabletRules.ReturnRowLocked, "Verrechnete oder an den Lohn übertragene Zeile blieb unverändert."),
            new TabletRuleDto("eigene.regel", "eigene.regel"));
        second.RunNumber.Should().BeNull();
        second.StateLabel.Should().Be("Fehler");
        second.CanRetry.Should().BeTrue();
        second.Warnings.Should().BeEmpty();
        second.LastError.Should().Be("Die Etappe der Rückdatei ist nicht zu finden.");
    }

    // ---- Dialog «Transferstatus» ---------------------------------------------------------------

    [Fact]
    public async Task Transferstatus_zeigt_die_Spalten_des_Originals_juengste_zuerst()
    {
        var older = Event(RunA, new DateTime(2026, 11, 25, 17, 0, 0, DateTimeKind.Utc), TabletTransferEventKinds.NotSent, "300-00001-A1 nicht gesendet", TabletRules.TransferNoLeader);
        var newer = Event(RunB, new DateTime(2026, 11, 26, 9, 30, 0, DateTimeKind.Utc), TabletTransferEventKinds.Sent, "300-00001-A1 erfolgreich übermittelt!");
        var orphan = Event(Guid.NewGuid(), new DateTime(2026, 11, 24, 8, 0, 0, DateTimeKind.Utc), TabletTransferEventKinds.Stuck, "Import_1_200003.xml hängt");
        _events.ListByTaskAsync(Task1, TabletMonitoringLimits.MaxTaskEvents, Arg.Any<CancellationToken>()).Returns(new List<TabletTransferEvent> { older, orphan, newer });

        var result = await new ListTaskTransferEventsHandler(_events, _runs, User).Handle(new ListTaskTransferEvents(Task1), CancellationToken.None);

        result.Value.Should().Equal(
            new TaskTransferEventDto(200_002, "300-00001-A1", newer.OccurredAt, "300-00001-A1 erfolgreich übermittelt!", "gesendet", string.Empty),
            new TaskTransferEventDto(200_001, "300-00001-A1", older.OccurredAt, "300-00001-A1 nicht gesendet", "nicht gesendet", "Kein Teamleiter mit Personalnummer."),
            new TaskTransferEventDto(0, "300-00001-A1", orphan.OccurredAt, "Import_1_200003.xml hängt", "hängt", string.Empty));
    }

    [Fact]
    public async Task Ohne_Recht_zu_sehen_liefert_keine_Abfrage_etwas()
    {
        User = new MonitoringTestUser(TabletPermissions.Send);

        var runs = await new ListTabletRunsHandler(_runs, _clock, User).Handle(new ListTabletRuns(null, null, null), CancellationToken.None);
        var events = await new ListTaskTransferEventsHandler(_events, _runs, User).Handle(new ListTaskTransferEvents(Task1), CancellationToken.None);
        var files = await new ListTabletOutboundFilesHandler(_files, _runs, User).Handle(new ListTabletOutboundFiles(null), CancellationToken.None);
        var messages = await new ListTabletReturnMessagesHandler(_messages, _runs, User).Handle(new ListTabletReturnMessages(null), CancellationToken.None);
        var settings = await new GetTabletSettingsHandler(new TabletOptions(), _folder, User).Handle(new GetTabletSettings(), CancellationToken.None);

        new IResultBase[] { runs, events, files, messages, settings }.Should().OnlyContain(result => result.Errors.OfType<ForbiddenError>().Any());
        await _events.DidNotReceiveWithAnyArgs().ListByTaskAsync(default, default, default);
        await _folder.DidNotReceiveWithAnyArgs().ListAsync(default, default);
    }

    // ---- Einstellungen -------------------------------------------------------------------------

    private static TabletOptions Options(bool enabled) => new()
    {
        Enabled = enabled,
        OutboundEnabled = true,
        InboundEnabled = false,
        DryRun = true,
        OutboundFolder = @"\\ablage.invalid\transfer\Firma\Dispo2XOR",
        InboundFolder = @"\\ablage.invalid\transfer\Firma\XOR2Dispo",
        DryRunFolder = @"D:\Helios\Tablet\Probe",
        CompanyFileKey = "1",
        PortalCompanyId = 4711,
        RootLoginName = RootSecret,
        RootPassword = RootSecret,
        ShareUserName = SecretUser,
        SharePassword = SecretPassword,
        NightlyTime = new TimeOnly(18, 0),
    };

    [Fact]
    public async Task Ausgeschaltet_wird_kein_Ordner_angeruehrt_und_ohne_Einfuehrungsrecht_kein_Pfad_gezeigt()
    {
        var result = await new GetTabletSettingsHandler(Options(enabled: false), _folder, User).Handle(new GetTabletSettings(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var settings = result.Value;
        settings.Enabled.Should().BeFalse();
        settings.DryRun.Should().BeTrue();
        settings.OutboundActive.Should().BeFalse();
        settings.NightlyTime.Should().Be("18:00");
        settings.ShowsAdministration.Should().BeFalse();
        settings.Folders.Select(folder => (folder.Label, folder.Configured, folder.Reachable, folder.Path)).Should().Equal(
            ("Dispo2XOR", true, (bool?)null, (string?)null),
            ("XOR2Dispo", true, null, null),
            ("Archiv", false, null, null),
            ("Fehlerordner", false, null, null),
            ("Probeordner", true, null, null),
            ("Vergleich Dispo2XOR", false, null, null),
            ("Vergleich XOR2Dispo", false, null, null));
        settings.CompanyFileKey.Should().BeNull();
        settings.PortalCompanyId.Should().BeNull();
        settings.HasShareAccount.Should().BeNull();
        await _folder.DidNotReceiveWithAnyArgs().ListAsync(default, default);

        var json = JsonSerializer.Serialize(settings);
        json.Should().NotContain("ablage.invalid").And.NotContain("Helios").And.NotContain(SecretUser.Split('\\')[1]).And.NotContain(SecretPassword).And.NotContain(RootSecret);
    }

    [Fact]
    public async Task Eingeschaltet_wird_jeder_eingestellte_Ordner_geprueft_und_der_Administrator_sieht_die_Pfade()
    {
        _folder.ListAsync(TabletFolderKind.Outbound, Arg.Any<CancellationToken>()).Returns(new List<TabletFolderEntry>());
        _folder.ListAsync(TabletFolderKind.Inbound, Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("Zugriff verweigert: \\\\ablage.invalid"));
        _folder.ListAsync(TabletFolderKind.DryRun, Arg.Any<CancellationToken>()).Returns(new List<TabletFolderEntry>());
        User = MonitoringTestUser.Administrator();

        var result = await new GetTabletSettingsHandler(Options(enabled: true), _folder, User).Handle(new GetTabletSettings(), CancellationToken.None);

        var settings = result.Value;
        settings.ShowsAdministration.Should().BeTrue();
        settings.Folders.Select(folder => (folder.Folder, folder.Reachable)).Should().Equal(
            ("Outbound", (bool?)true), ("Inbound", false), ("Archive", null), ("Error", null), ("DryRun", true), ("CompareOutbound", null), ("CompareInbound", null));
        settings.Folders[0].Path.Should().Be(@"\\ablage.invalid\transfer\Firma\Dispo2XOR");
        settings.Folders[2].Path.Should().BeNull("ein nicht eingestellter Ordner hat keinen Pfad");
        settings.CompanyFileKey.Should().Be("1");
        settings.PortalCompanyId.Should().Be(4711u);
        settings.HasShareAccount.Should().BeTrue();
        await _folder.DidNotReceive().ListAsync(TabletFolderKind.Archive, Arg.Any<CancellationToken>());

        var json = JsonSerializer.Serialize(settings);
        json.Should().NotContain(SecretPassword).And.NotContain(SecretUser.Split('\\')[1]).And.NotContain(RootSecret).And.NotContain("Zugriff verweigert");
    }

    [Fact]
    public async Task Ein_haengender_Netzpfad_gilt_nach_der_Frist_als_nicht_erreichbar()
    {
        var never = new TaskCompletionSource<IReadOnlyList<TabletFolderEntry>>();
        _folder.ListAsync(Arg.Any<TabletFolderKind>(), Arg.Any<CancellationToken>()).Returns(never.Task);
        var options = new TabletOptions { Enabled = true, OutboundFolder = @"\\ablage.invalid\transfer\Firma\Dispo2XOR" };
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var result = await new GetTabletSettingsHandler(options, _folder, User).Handle(new GetTabletSettings(), CancellationToken.None);

        watch.Elapsed.Should().BeLessThan(TabletMonitoringLimits.FolderProbeTimeout + TimeSpan.FromSeconds(5));
        result.Value.Folders[0].Reachable.Should().BeFalse();
    }

    // ---- Bezeichnungen -------------------------------------------------------------------------

    [Fact]
    public void Jeder_Regelname_des_Moduls_hat_einen_deutschen_Text()
    {
        var rules = typeof(TabletRules).GetFields().Where(field => field.IsLiteral).Select(field => (string)field.GetValue(null)!).ToList();

        rules.Should().NotBeEmpty();
        rules.Should().OnlyContain(rule => TabletLabels.Rule(rule) != rule && TabletLabels.Rule(rule).Length > 0);
        TabletLabels.Rule(null).Should().BeEmpty();
        TabletLabels.Rule(" unbekannt.regel ").Should().Be("unbekannt.regel");
        TabletLabels.SplitRules("a, b;a,,").Should().Equal("a", "b");
    }

    [Fact]
    public void Jede_Art_und_jeder_Zustand_hat_eine_Bezeichnung()
    {
        Enumerable.Range(1, 6).Select(TabletLabels.RunKind).Should().OnlyContain(text => text.Length > 0);
        Enumerable.Range(1, 3).Select(TabletLabels.RunTrigger).Should().OnlyContain(text => text.Length > 0);
        Enumerable.Range(1, 4).Select(TabletLabels.RunState).Should().OnlyContain(text => text.Length > 0);
        Enumerable.Range(1, 4).Select(TabletLabels.FileKind).Should().OnlyContain(text => text.Length > 0);
        Enumerable.Range(1, 6).Select(TabletLabels.OutboundFileState).Should().OnlyContain(text => text.Length > 0);
        Enumerable.Range(1, 6).Select(TabletLabels.InboundState).Should().OnlyContain(text => text.Length > 0);
        Enumerable.Range(1, 9).Select(TabletLabels.EventKind).Should().OnlyContain(text => text.Length > 0);
    }
}
