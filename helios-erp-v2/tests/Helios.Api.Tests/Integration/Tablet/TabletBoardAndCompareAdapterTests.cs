using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Order.Application.Integration.Tablet;
using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Application.Monitoring;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Tablet;

/// <summary>
/// Adapter der Schlussprüfung Welle 8 (Befunde 2 und 11) nach dem Muster <c>UserNameLookupAdapterTests</c>:
/// «Transfer manuell» und «Transferstatus» der Tafel (Disposition → Tablet) und die Werte der Ist-Zeilen für
/// den Vergleich V4 (Tablet → Auftrag). Alle Nummern und Texte sind erfunden.
/// </summary>
public sealed class TabletBoardAndCompareAdapterTests : IDisposable
{
    private static readonly Guid Task1 = Guid.Parse("7b000000-0000-4000-8000-000000000001");
    private static readonly Guid Row1 = Guid.Parse("7b000000-0000-4000-8000-000000000002");
    private static readonly Guid Assignment1 = Guid.Parse("7b000000-0000-4000-8000-000000000003");
    private static readonly Guid Employee1 = Guid.Parse("7b000000-0000-4000-8000-000000000004");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public TabletBoardAndCompareAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private T Port<T>()
        where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private void TransferAnswers(TaskTransferResultDto outcome) =>
        _sender.Send(Arg.Any<TransferTaskNow>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(outcome)));

    [Fact]
    public void Die_Ports_der_Tafel_und_des_Vergleichs_sind_die_Adapter_des_Hosts()
    {
        Port<IMobilePaperTransfer>().GetType().Name.Should().Be("MobilePaperTransferAdapter");
        Port<IMobileTransferLog>().GetType().Name.Should().Be("MobileTransferLogAdapter");
        Port<ITabletReportRowSource>().GetType().Name.Should().Be("TabletReportRowSourceAdapter");
        Port<IMobilePaperTransfer>().IsAvailable.Should().BeTrue("Befund 2: die Knöpfe der Tafel sind angeschlossen");
        Port<IMobileTransferLog>().IsAvailable.Should().BeTrue();
        Port<ITabletReportRowSource>().IsAvailable.Should().BeTrue("Befund 11: V4 vergleicht Stunden, Kilometer und Pause");
    }

    [Fact]
    public async Task Transfer_manuell_gelingt_nur_wenn_die_Datei_im_Ordner_liegt()
    {
        TransferAnswers(new TaskTransferResultDto(true, "300-00001-A2", "300-00001-A2 erfolgreich übermittelt!", null));

        var result = await Port<IMobilePaperTransfer>().SendAsync(Task1, null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _sender.Received(1).Send(Arg.Is<TransferTaskNow>(command => command.TaskId == Task1), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Befund2_Ablehnung_des_Moduls_Tablet_wird_ein_Fehler_mit_Grund_statt_einer_Erfolgsmeldung()
    {
        TransferAnswers(new TaskTransferResultDto(false, "300-00001-A2", "300-00001-A2: Kein Teamleiter mit Personalnummer.", "tablet.transfer.no_leader"));

        var result = await Port<IMobilePaperTransfer>().SendAsync(Task1, null, CancellationToken.None);

        result.IsFailed.Should().BeTrue("Sent = false heisst: nichts übermittelt");
        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Message.Should().Be("300-00001-A2: Kein Teamleiter mit Personalnummer.");
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("tablet.transfer.no_leader");
    }

    [Theory]
    [InlineData("Probelauf: 300-00001-A2 in den Probeordner geschrieben (Import_1_200001.xml); der Status bleibt.")]
    [InlineData("300-00001-A2: Wartet auf die Abholung der Mitarbeiterliste; der Auftrag folgt spätestens in 5 Minuten.")]
    public async Task Befund2_Probelauf_und_Warten_ohne_Regelname_sind_kein_Erfolg(string message)
    {
        TransferAnswers(new TaskTransferResultDto(false, "300-00001-A2", message, null));

        var result = await Port<IMobilePaperTransfer>().SendAsync(Task1, null, CancellationToken.None);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Message.Should().Be(message);
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("tablet.transfer.not_sent");
    }

    [Fact]
    public async Task Transfer_manuell_reicht_Fehler_des_Moduls_unveraendert_durch()
    {
        _sender.Send(Arg.Any<TransferTaskNow>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<TaskTransferResultDto>(new ForbiddenError())));

        var result = await Port<IMobilePaperTransfer>().SendAsync(Task1, null, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Transferstatus_uebernimmt_die_Zeilen_Feld_fuer_Feld()
    {
        var at = new DateTime(2026, 11, 26, 9, 30, 0, DateTimeKind.Utc);
        _sender.Send(Arg.Is<ListTaskTransferEvents>(query => query.TaskId == Task1), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<TaskTransferEventDto>>(
                [new TaskTransferEventDto(200_007, "300-00001-A2", at, "300-00001-A2 erfolgreich übermittelt!", "gesendet", string.Empty)])));

        var result = await Port<IMobileTransferLog>().ListAsync(Task1, CancellationToken.None);

        result.Value.Should().Equal(new MobileTransferLogRow(200_007, "300-00001-A2", at, "300-00001-A2 erfolgreich übermittelt!", "gesendet", string.Empty));

        _sender.Send(Arg.Any<ListTaskTransferEvents>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<TaskTransferEventDto>>(new ForbiddenError())));
        (await Port<IMobileTransferLog>().ListAsync(Task1, CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Befund11_Werte_der_Ist_Zeilen_fuer_V4_aus_FindTabletTask()
    {
        var day = new DateOnly(2026, 11, 26);
        _sender.Send(Arg.Is<FindTabletTask>(query => query.OrderNumber == 30_000_001 && query.TaskNumber == 2), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<TabletTaskStateDto?>(new TabletTaskStateDto
            {
                TaskId = Task1,
                OrderId = Guid.NewGuid(),
                OrderNumber = 30_000_001,
                TaskNumber = 2,
                TaskStatus = 25,
                TransferStatus = 5,
                DateFrom = day,
                IsReportable = true,
                IsReportLocked = false,
                Assignments = [],
                Positions = [],
                ReportRows = [new TabletStateReportRowDto(Row1, Assignment1, 1, Employee1, day, 8.5m, 0m, 0.5m, 2, true)],
            })));

        var result = await Port<ITabletReportRowSource>().ListAsync(30_000_001, 2, CancellationToken.None);

        result.Value.Should().Equal(new TabletReportRowValues(Row1, Assignment1, 1, Employee1, day, 8.5m, 0m, 0.5m, 2, true));
    }

    [Fact]
    public async Task Befund11_Unbekannte_Etappe_ergibt_keine_Werte_Fehler_kommen_unveraendert()
    {
        _sender.Send(Arg.Any<FindTabletTask>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<TabletTaskStateDto?>(null)));
        (await Port<ITabletReportRowSource>().ListAsync(30_000_001, 9, CancellationToken.None)).Value.Should().BeEmpty();

        _sender.Send(Arg.Any<FindTabletTask>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<TabletTaskStateDto?>(new ForbiddenError())));
        (await Port<ITabletReportRowSource>().ListAsync(30_000_001, 9, CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }
}
