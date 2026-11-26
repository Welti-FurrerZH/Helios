using FluentAssertions;
using FluentResults;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Disposition.Tests.Board;

/// <summary>
/// Knöpfe «Transfer manuell» und «Transferstatus» der Tafel (Entwurf XOR 5.6, 8.4; Paket X5):
/// <see cref="TransferTaskToTablet"/> und <see cref="GetTaskTransferLog"/> über die Ports
/// <see cref="IMobilePaperTransfer"/> und <see cref="IMobileTransferLog"/>.
/// </summary>
public sealed class TabletTransferTests
{
    private readonly BoardWorld _world = new();
    private readonly FakeMobileTransfer _transfer = new();
    private readonly FakeTransferLog _log = new();

    private TransferTaskToTabletHandler TransferHandler() => new(_transfer, _world.Orders, _world.Names, _world.User);

    private GetTaskTransferLogHandler LogHandler(IMobileTransferLog? log = null) => new(log ?? _log, _world.User);

    private Task<Result<string>> TransferAsync(Guid taskId) => TransferHandler().Handle(new TransferTaskToTablet(taskId), CancellationToken.None);

    private DispoTask MarkedTask(Guid? department = null) =>
        _world.Replace(_world.AddTask(status: 25, locked: true, department: department), task => task with { OrderNumber = 30_000_001, TaskNumber = 2, TransferStatus = 1 });

    // ---- Transfer manuell ----------------------------------------------------------------------

    [Fact]
    public async Task Transfer_manuell_sendet_die_Etappe_an_den_Teamleiter_und_meldet_den_Text_des_Originals()
    {
        var task = MarkedTask();

        var result = await TransferAsync(task.TaskId);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("300-00001-A2 erfolgreich übermittelt!");
        _transfer.Calls.Should().Equal([(task.TaskId, (Guid?)null)], "ohne Zuteilung geht das Papier an den Teamleiter");
    }

    [Fact]
    public async Task Transfer_manuell_gibt_die_Ablehnung_des_Moduls_Tablet_mit_Grund_weiter()
    {
        var task = MarkedTask();
        var rejection = new BusinessRuleError("Kein Teamleiter mit Personalnummer.");
        rejection.WithMetadata(BusinessRuleError.RuleMetadataKey, "tablet.transfer.no_leader");
        _transfer.Result = Result.Fail(rejection);

        var result = await TransferAsync(task.TaskId);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Message.Should().Be("Kein Teamleiter mit Personalnummer.");
        BoardWorld.RuleOf(result).Should().Be("tablet.transfer.no_leader");
    }

    [Fact]
    public async Task Transfer_manuell_verlangt_das_Recht_die_Tafel_zu_aendern()
    {
        _world.User = BoardTestUser.Viewer();
        var task = MarkedTask();

        var result = await TransferAsync(task.TaskId);

        result.HasError<ForbiddenError>().Should().BeTrue();
        _transfer.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Transfer_manuell_ohne_angeschlossene_Schnittstelle_scheitert_ohne_Aufruf()
    {
        _transfer.IsAvailable = false;
        var task = MarkedTask();

        var result = await TransferAsync(task.TaskId);

        BoardWorld.RuleOf(result).Should().Be("integration.mobile_paper_transfer.unavailable");
        _transfer.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Transfer_manuell_in_einem_fremden_Bereich_ist_nur_dem_Administrator_erlaubt()
    {
        var task = MarkedTask(BoardWorld.Foreign);

        var refused = await TransferAsync(task.TaskId);

        BoardWorld.RuleOf(refused).Should().Be(DispositionPermissions.DepartmentNotAllowedRule);
        _transfer.Calls.Should().BeEmpty();

        _world.User = BoardTestUser.Administrator();
        var allowed = await TransferAsync(task.TaskId);

        allowed.IsSuccess.Should().BeTrue();
        _transfer.Calls.Should().ContainSingle();
    }

    [Fact]
    public async Task Transfer_manuell_fuer_eine_unbekannte_Etappe_meldet_nicht_gefunden()
    {
        var result = await TransferAsync(Guid.NewGuid());

        result.HasError<NotFoundError>().Should().BeTrue();
        _transfer.Calls.Should().BeEmpty();
    }

    [Fact]
    public void Kennung_auf_dem_Tablet_folgt_der_Schreibweise_des_Originals()
    {
        TabletTransferText.ExternalOrderId(30_000_001, 1).Should().Be("300-00001-A1");
        TabletTransferText.ExternalOrderId(33_052_648, 181).Should().Be("330-52648-A181");
    }

    // ---- Transferstatus ------------------------------------------------------------------------

    [Fact]
    public async Task Transferstatus_zeigt_die_Zeilen_des_Protokolls_juengste_zuerst()
    {
        _world.User = BoardTestUser.Viewer();
        var taskId = Guid.NewGuid();
        var older = new MobileTransferLogRow(200_001, "300-00001-A1", new DateTime(2026, 11, 25, 17, 0, 0, DateTimeKind.Utc), "nicht gesendet", "nicht gesendet", "Kein Teamleiter mit Personalnummer.");
        var newer = new MobileTransferLogRow(200_007, "300-00001-A1", new DateTime(2026, 11, 26, 9, 30, 0, DateTimeKind.Utc), "300-00001-A1 erfolgreich übermittelt!", "gesendet", string.Empty);
        _log.Rows.AddRange([older, newer]);

        var result = await LogHandler().Handle(new GetTaskTransferLog(taskId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(newer, older);
        _log.Calls.Should().Equal(taskId);
    }

    [Fact]
    public async Task Transferstatus_ohne_angeschlossene_Schnittstelle_ist_leer()
    {
        var result = await LogHandler(new UnavailableMobileTransferLog()).Handle(new GetTaskTransferLog(Guid.NewGuid()), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Transferstatus_verlangt_das_Recht_die_Tafel_zu_sehen()
    {
        _world.User = new BoardTestUser();

        var result = await LogHandler().Handle(new GetTaskTransferLog(Guid.NewGuid()), CancellationToken.None);

        result.HasError<ForbiddenError>().Should().BeTrue();
        _log.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Die_Knoepfe_erscheinen_erst_mit_angeschlossener_Schnittstelle()
    {
        GetBoardCapabilitiesHandler Capabilities() =>
            new(_world.Orders, _world.Resources, _world.Names, new UnavailableSmsDispatch(), _transfer, _world.User);

        _transfer.IsAvailable = false;
        (await Capabilities().Handle(new GetBoardCapabilities(), CancellationToken.None)).Value.MobileTransfer.Should().BeFalse();

        _transfer.IsAvailable = true;
        (await Capabilities().Handle(new GetBoardCapabilities(), CancellationToken.None)).Value.MobileTransfer.Should().BeTrue();
    }

    private sealed class FakeMobileTransfer : IMobilePaperTransfer
    {
        public bool IsAvailable { get; set; } = true;

        public Result Result { get; set; } = Result.Ok();

        public List<(Guid TaskId, Guid? AssignmentId)> Calls { get; } = [];

        public Task<Result> SendAsync(Guid taskId, Guid? assignmentId, CancellationToken cancellationToken)
        {
            Calls.Add((taskId, assignmentId));
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeTransferLog : IMobileTransferLog
    {
        public bool IsAvailable => true;

        public List<MobileTransferLogRow> Rows { get; } = [];

        public List<Guid> Calls { get; } = [];

        public Task<Result<IReadOnlyList<MobileTransferLogRow>>> ListAsync(Guid taskId, CancellationToken cancellationToken)
        {
            Calls.Add(taskId);
            return Task.FromResult(Result.Ok<IReadOnlyList<MobileTransferLogRow>>(Rows.ToList()));
        }
    }
}
