using FluentAssertions;
using FluentResults;
using Helios.Modules.Quotation.Application.OfferMailing;
using Helios.Modules.Quotation.Infrastructure.OfferMailing;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Api.Tests.Background.OfferMailing;

/// <summary>
/// Hintergrunddienst des Nachfassens (Entwurf «Offerte» 5.9 und 8.5): Einstellung, Werktag und
/// Versandfenster (C-043 vorläufig: Montag bis Freitag 08:00–17:00), Lauf je Mandant über
/// <see cref="IBackgroundRunner"/> (V-09).
/// </summary>
public sealed class OfferFollowUpWorkerTests : IDisposable
{
    private static readonly Guid TenantA = Guid.Parse("a0000000-0000-4000-8000-0000000000a1");
    private static readonly Guid TenantB = Guid.Parse("a0000000-0000-4000-8000-0000000000b1");

    private static readonly OfferFollowUpSettings Enabled = OfferFollowUpSettings.Default with { Enabled = true };

    private readonly BackgroundTestHost _host = new();
    private readonly SwissClock _clock = new(new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.FromHours(1)));

    public void Dispose() => _host.Dispose();

    private OfferFollowUpWorker Worker(OfferFollowUpSettings? settings = null, IBackgroundRunner? runner = null) =>
        new(runner ?? _host.Runner, settings ?? Enabled, _clock, NullLogger<OfferFollowUpWorker>.Instance);

    private void RunsSucceed() =>
        _host.Sender.Send(Arg.Any<RunOfferFollowUp>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => Task.FromResult(Result.Ok(new OfferFollowUpRunDto(callInfo.Arg<RunOfferFollowUp>().Today, false, true, 0, 0, []))));

    [Fact]
    public async Task Ausgeschaltet_laeuft_nichts()
    {
        var runner = Substitute.For<IBackgroundRunner>();

        var tick = await Worker(OfferFollowUpSettings.Default, runner).RunOnceAsync(CancellationToken.None);

        tick.Should().Be(OfferFollowUpTick.Disabled);
        runner.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Am_Wochenende_laeuft_nichts()
    {
        var runner = Substitute.For<IBackgroundRunner>();
        _clock.Now = new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.FromHours(1));

        var tick = await Worker(runner: runner).RunOnceAsync(CancellationToken.None);

        tick.Should().Be(OfferFollowUpTick.OutsideWindow);
        runner.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData(7, 59)]
    [InlineData(17, 0)]
    [InlineData(22, 30)]
    public async Task Ausserhalb_des_Versandfensters_laeuft_nichts(int hour, int minute)
    {
        var runner = Substitute.For<IBackgroundRunner>();
        _clock.Now = new DateTimeOffset(2026, 11, 25, hour, minute, 0, TimeSpan.FromHours(1));

        var tick = await Worker(runner: runner).RunOnceAsync(CancellationToken.None);

        tick.Should().Be(OfferFollowUpTick.OutsideWindow);
        runner.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Das_Fenster_ist_einstellbar()
    {
        var runner = Substitute.For<IBackgroundRunner>();
        _clock.Now = new DateTimeOffset(2026, 11, 25, 7, 30, 0, TimeSpan.FromHours(1));

        var tick = await Worker(Enabled with { WindowFrom = new TimeOnly(7, 0) }, runner).RunOnceAsync(CancellationToken.None);

        tick.Should().Be(OfferFollowUpTick.Completed);
    }

    [Fact]
    public async Task Im_Fenster_laeuft_der_Dienst_mit_seinem_Namen_und_genau_seinen_Rechten()
    {
        var runner = Substitute.For<IBackgroundRunner>();

        await Worker(runner: runner).RunOnceAsync(CancellationToken.None);

        await runner.Received(1).RunForEachTenantAsync(
            "offer-follow-up",
            Arg.Is<IReadOnlyCollection<string>>(permissions =>
                permissions.Count == 3
                && permissions.Contains("quotation.offers.view")
                && permissions.Contains("quotation.offers.edit")
                && permissions.Contains(OfferMailPermissions.RunFollowUp)),
            Arg.Any<Func<IServiceProvider, CancellationToken, Task>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Je_Mandant_wird_der_Lauf_mit_dem_Schweizer_Datum_gestartet()
    {
        _host.TenantsAre(TenantA, TenantB);
        RunsSucceed();
        // 00:30 Schweizer Zeit ist in UTC noch der Vortag; massgebend ist das Schweizer Datum.
        _clock.Now = new DateTimeOffset(2026, 11, 25, 0, 30, 0, TimeSpan.FromHours(1));

        var tick = await Worker(Enabled with { WindowFrom = new TimeOnly(0, 0), WindowTo = new TimeOnly(23, 59) }).RunOnceAsync(CancellationToken.None);

        tick.Should().Be(OfferFollowUpTick.Completed);
        await _host.Sender.Received(2).Send(
            Arg.Is<RunOfferFollowUp>(command => command.Today == new DateOnly(2026, 11, 25) && !command.DryRun),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Scheitert_ein_Mandant_laufen_die_uebrigen_weiter_und_der_Schritt_meldet_es()
    {
        _host.TenantsAre(TenantA, TenantB);
        var calls = 0;
        _host.Sender.Send(Arg.Any<RunOfferFollowUp>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(++calls == 1
                ? Result.Fail<OfferFollowUpRunDto>(new ForbiddenError("Fehlendes Recht."))
                : Result.Ok(new OfferFollowUpRunDto(new DateOnly(2026, 11, 25), false, true, 0, 0, []))));

        var tick = await Worker().RunOnceAsync(CancellationToken.None);

        tick.Should().Be(OfferFollowUpTick.CompletedWithFailures);
        calls.Should().Be(2);
        _host.Logs.AllText.Should().NotContain("Fehlendes Recht", "Meldungen können Inhalte tragen; ins Protokoll kommen nur Codes und Typen");
    }

    [Fact]
    public async Task Ein_abgeschalteter_Dienst_beendet_sich_sofort()
    {
        using var worker = Worker(OfferFollowUpSettings.Default);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await worker.StartAsync(cancellation.Token);
        var execution = worker.ExecuteTask;

        execution.Should().NotBeNull();
        await execution!.WaitAsync(TimeSpan.FromSeconds(5));
        execution.IsCompletedSuccessfully.Should().BeTrue();
        await worker.StopAsync(CancellationToken.None);
    }

    private sealed class SwissClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public DateTimeOffset UtcNow => Now.ToUniversalTime();

        public DateOnly Today => DateOnly.FromDateTime(Now.DateTime);

        public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

        public DateTimeOffset NowInSwitzerland => Now;
    }
}
