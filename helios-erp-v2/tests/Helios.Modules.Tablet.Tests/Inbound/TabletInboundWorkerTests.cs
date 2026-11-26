using FluentAssertions;
using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Infrastructure.Inbound;
using Helios.Shared.Application.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Tablet.Tests.Inbound;

/// <summary>Hintergrunddienst <c>tablet-inbound</c> (Entwurf 5, 5.5; XF-08).</summary>
public sealed class TabletInboundWorkerTests
{
    private static readonly Guid _first = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid _second = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid _third = Guid.Parse("00000000-0000-0000-0000-000000000003");

    [Fact]
    public async Task Ausgeschaltet_und_Probelauf_tun_nichts()
    {
        var runner = Substitute.For<IBackgroundRunner>();

        (await Worker(runner, new TabletOptions()).RunOnceAsync(CancellationToken.None)).Should().Be(TabletInboundTick.Disabled);
        (await Worker(runner, new TabletOptions { Enabled = true, InboundEnabled = true }).RunOnceAsync(CancellationToken.None))
            .Should().Be(TabletInboundTick.DryRun, "Vorgabe ist der Probelauf");

        await runner.DidNotReceiveWithAnyArgs().RunForEachTenantAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task Ein_Schritt_laeuft_je_Mandant_als_Systembenutzer_mit_genau_dem_Recht_run()
    {
        var runner = Substitute.For<IBackgroundRunner>();
        var options = new InboundHost().Options;

        (await Worker(runner, options).RunOnceAsync(CancellationToken.None)).Should().Be(TabletInboundTick.Completed);

        await runner.Received(1).RunForEachTenantAsync(
            "tablet-inbound",
            Arg.Is<IReadOnlyCollection<string>>(permissions => permissions.SequenceEqual(new[] { TabletPermissions.Run })),
            Arg.Any<Func<IServiceProvider, CancellationToken, Task>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Liest_ein_und_verbucht_bis_der_Auftrag_ablehnt_dann_endet_der_Schritt()
    {
        var host = new InboundHost();
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<ReceiveReturnFiles>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(3));
        sender.Send(Arg.Is<BookReturnMessage>(command => command.MessageId == _first), Arg.Any<CancellationToken>()).Returns(Result.Ok(Dto(_first, booked: true)));
        sender.Send(Arg.Is<BookReturnMessage>(command => command.MessageId == _second), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<ReturnBookingDto>("Der Auftrag lehnt die Verbuchung ab."));
        var queue = new FakeQueue(_first, _second, _third);

        await Worker(Substitute.For<IBackgroundRunner>(), host.Options).RunForTenantAsync(Services(host, sender, queue), CancellationToken.None);

        await sender.Received(1).Send(Arg.Any<ReceiveReturnFiles>(), Arg.Any<CancellationToken>());
        await sender.Received(1).Send(Arg.Is<BookReturnMessage>(command => command.MessageId == _second), Arg.Any<CancellationToken>());
        await sender.DidNotReceive().Send(Arg.Is<BookReturnMessage>(command => command.MessageId == _third), Arg.Any<CancellationToken>());
        queue.MaxAttempts.Should().Be(3);
        host.StepLock.Acquired.Should().Be(1);
        host.StepLock.Released.Should().Be(1);
    }

    [Fact]
    public async Task Eine_unbekannte_Etappe_haelt_die_uebrigen_nicht_auf()
    {
        var host = new InboundHost();
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<ReceiveReturnFiles>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(0));
        sender.Send(Arg.Is<BookReturnMessage>(command => command.MessageId == _first), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(Dto(_first, booked: false) with { State = TabletInboundStates.Failed }));
        sender.Send(Arg.Is<BookReturnMessage>(command => command.MessageId == _second), Arg.Any<CancellationToken>()).Returns(Result.Ok(Dto(_second, booked: true)));

        await Worker(Substitute.For<IBackgroundRunner>(), host.Options).RunForTenantAsync(Services(host, sender, new FakeQueue(_first, _second)), CancellationToken.None);

        await sender.Received(1).Send(Arg.Is<BookReturnMessage>(command => command.MessageId == _second), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Besetzte_Sperre_ueberspringt_den_Schritt()
    {
        var host = new InboundHost();
        host.StepLock.HeldElsewhere = true;
        var sender = Substitute.For<ISender>();

        await Worker(Substitute.For<IBackgroundRunner>(), host.Options).RunForTenantAsync(Services(host, sender, new FakeQueue(_first)), CancellationToken.None);

        sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_angeschlossene_Ports_liest_der_Dienst_nichts()
    {
        var host = new InboundHost();
        host.Resources.IsAvailable = false;
        var sender = Substitute.For<ISender>();

        await Worker(Substitute.For<IBackgroundRunner>(), host.Options).RunForTenantAsync(Services(host, sender, new FakeQueue(_first)), CancellationToken.None);

        sender.ReceivedCalls().Should().BeEmpty();
        host.StepLock.Acquired.Should().Be(0);
    }

    private static TabletInboundWorker Worker(IBackgroundRunner runner, TabletOptions options) =>
        new(runner, options, NullLogger<TabletInboundWorker>.Instance);

    private static ServiceProvider Services(InboundHost host, ISender sender, FakeQueue queue)
    {
        var services = new ServiceCollection();
        services.AddSingleton(host.Booker());
        services.AddSingleton<ITabletStepLock>(host.StepLock);
        services.AddSingleton(sender);
        services.AddSingleton<ITabletInboundQueue>(queue);
        return services.BuildServiceProvider();
    }

    private static ReturnBookingDto Dto(Guid id, bool booked) =>
        new(id, InboundHost.OrderId, InboundHost.TaskId, booked ? TabletInboundStates.Booked : TabletInboundStates.Read, 0, booked, "ok", null, [], 1);

    private sealed class FakeQueue(params Guid[] ids) : ITabletInboundQueue
    {
        public int MaxAttempts { get; private set; }

        public Task<IReadOnlyList<Guid>> ListPendingAsync(int maxAttempts, int take, CancellationToken cancellationToken)
        {
            MaxAttempts = maxAttempts;
            return Task.FromResult<IReadOnlyList<Guid>>(ids);
        }
    }
}
