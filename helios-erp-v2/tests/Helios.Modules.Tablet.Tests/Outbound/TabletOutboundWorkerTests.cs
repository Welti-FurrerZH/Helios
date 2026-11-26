#if HELIOS_TABLET_INFRASTRUCTURE
using FluentAssertions;
using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Infrastructure.Outbound;
using Helios.Modules.Tablet.Tests.Outbound.Fakes;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Tablet.Tests.Outbound;

/// <summary>Hintergrunddienst <c>tablet-outbound</c> (Entwurf 5): Schalter, Systembenutzer, Sperre, Abendlauf ab <c>NightlyTime</c>.</summary>
public sealed class TabletOutboundWorkerTests
{
    private static TabletOptions Options(bool enabled = true) => new()
    {
        Enabled = enabled,
        OutboundEnabled = enabled,
        DryRun = true,
        CompanyFileKey = "1",
        PortalCompanyId = 1,
        TenantId = OutboundSamples.TenantId,
        NightlyTime = new TimeOnly(18, 0),
    };

    private static TabletOutboundWorker Worker(IBackgroundRunner runner, TabletOptions options, DateTime utcNow) =>
        new(runner, options, new FakeClock(utcNow), NullLogger<TabletOutboundWorker>.Instance);

    [Fact]
    public async Task Ausgeschaltet_tut_der_Dienst_nichts()
    {
        var runner = Substitute.For<IBackgroundRunner>();

        var tick = await Worker(runner, Options(enabled: false), new DateTime(2026, 11, 26, 17, 0, 0, DateTimeKind.Utc)).RunOnceAsync(CancellationToken.None);

        tick.Should().Be(TabletOutboundTick.Disabled);
        await runner.DidNotReceiveWithAnyArgs().RunForEachTenantAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task Laeuft_je_Mandant_als_system_tablet_outbound_nur_mit_dem_Recht_run()
    {
        var runner = Substitute.For<IBackgroundRunner>();

        var tick = await Worker(runner, Options(), new DateTime(2026, 11, 26, 17, 0, 0, DateTimeKind.Utc)).RunOnceAsync(CancellationToken.None);

        tick.Should().Be(TabletOutboundTick.Completed);
        await runner.Received(1).RunForEachTenantAsync(
            "tablet-outbound",
            Arg.Is<IReadOnlyCollection<string>>(permissions => permissions.SequenceEqual(new[] { TabletPermissions.Run })),
            Arg.Any<Func<IServiceProvider, CancellationToken, Task>>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(16, 59, false)]
    [InlineData(17, 0, true)]
    public async Task Ab_NightlyTime_Schweizer_Zeit_folgt_der_Abendlauf(int utcHour, int utcMinute, bool nightly)
    {
        Func<IServiceProvider, CancellationToken, Task>? work = null;
        var runner = Substitute.For<IBackgroundRunner>();
        runner.When(call => call.RunForEachTenantAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<Func<IServiceProvider, CancellationToken, Task>>(), Arg.Any<CancellationToken>()))
            .Do(call => work = call.ArgAt<Func<IServiceProvider, CancellationToken, Task>>(2));
        var (services, sender, _) = Tenant(acquired: true);

        await Worker(runner, Options(), new DateTime(2026, 11, 26, utcHour, utcMinute, 0, DateTimeKind.Utc)).RunOnceAsync(CancellationToken.None);
        await work!(services, CancellationToken.None);

        await sender.Received(1).Send(Arg.Any<ProcessOutboundQueue>(), Arg.Any<CancellationToken>());
        if (nightly)
        {
            await sender.Received(1).Send(Arg.Is<RunNightlyTransfer>(command => command.BusinessDate == new DateOnly(2026, 11, 26)), Arg.Any<CancellationToken>());
        }
        else
        {
            await sender.DidNotReceive().Send(Arg.Any<RunNightlyTransfer>(), Arg.Any<CancellationToken>());
        }
    }

    [Fact]
    public async Task Ohne_Sperre_wird_der_Schritt_uebersprungen()
    {
        var (services, sender, _) = Tenant(acquired: false);

        await TabletOutboundWorker.RunForTenantAsync(services, new DateOnly(2026, 11, 26), nightlyDue: true, CancellationToken.None);

        await sender.DidNotReceiveWithAnyArgs().Send(Arg.Any<ProcessOutboundQueue>(), default);
    }

    [Fact]
    public async Task Ein_Fehler_der_Warteschlange_meldet_nur_Codes_und_gibt_die_Sperre_frei()
    {
        var (services, sender, lease) = Tenant(acquired: true);
        sender.Send(Arg.Any<ProcessOutboundQueue>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<int>(TabletErrors.Rule("tablet.transfer.disabled", "Personalnummer 123456"))));

        var act = () => TabletOutboundWorker.RunForTenantAsync(services, new DateOnly(2026, 11, 26), nightlyDue: false, CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().NotContain("123456");
        await lease.Received(1).DisposeAsync();
    }

    private static (IServiceProvider Services, ISender Sender, IAsyncDisposable Lease) Tenant(bool acquired)
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<ProcessOutboundQueue>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(0)));
        sender.Send(Arg.Any<RunNightlyTransfer>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(Guid.NewGuid())));
        var lease = Substitute.For<IAsyncDisposable>();
        var stepLock = Substitute.For<ITabletStepLock>();
        stepLock.TryAcquireAsync(TabletOutboundJob.StepLockName, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IAsyncDisposable?>(acquired ? lease : null));
        var services = new ServiceCollection()
            .AddSingleton(sender)
            .AddSingleton(stepLock)
            .AddSingleton<ITenantContext>(new FakeTenantContext(OutboundSamples.TenantId))
            .BuildServiceProvider();
        return (services, sender, lease);
    }
}
#endif

