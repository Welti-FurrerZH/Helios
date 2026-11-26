#if HELIOS_TABLET_INFRASTRUCTURE
using FluentAssertions;
using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Modules.Tablet.Infrastructure;
using Helios.Modules.Tablet.Infrastructure.Inbound;
using Helios.Modules.Tablet.Infrastructure.Outbound;
using Helios.Modules.Tablet.Infrastructure.Persistence;
using Helios.Modules.Tablet.Tests.Outbound.Fakes;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Tablet.Tests.Outbound;

/// <summary>Verwerfen nach einem gescheiterten Speichern im echten Datenbankkontext (ohne Datenbank).</summary>
public sealed class TabletOutboundChangeResetTests
{
    [Fact]
    public void Verwirft_neue_und_setzt_geaenderte_Eintraege_zurueck()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        var options = new DbContextOptionsBuilder<TabletDbContext>().UseNpgsql("Host=model-only.invalid;Database=helios_model_only").Options;
        using var context = new TabletDbContext(options, tenantContext);
        var kept = TabletTaskTransfer.Create(Guid.NewGuid(), Guid.NewGuid(), 30000017, 1);
        context.Attach(kept);
        kept.SetPending(Guid.NewGuid());
        var added = TabletTaskTransfer.Create(Guid.NewGuid(), Guid.NewGuid(), 30000017, 2);
        context.Add(added);

        var discarded = new TabletOutboundChangeReset(context).DiscardUnsaved();

        discarded.Should().Be(2);
        context.Entry(added).State.Should().Be(EntityState.Detached);
        context.Entry(kept).State.Should().Be(EntityState.Unchanged);
        kept.PendingFileId.Should().BeNull("die Änderung ist verworfen");
        context.ChangeTracker.HasChanges().Should().BeFalse();
    }

    [Fact]
    public void Der_Ausgang_loest_Kern_lesende_Schluessel_und_Verwerfen_auf()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Substitute.For<ITenantContext>());
        services.AddSingleton(Substitute.For<ICurrentUser>());
        services.AddSingleton(Substitute.For<IDateTimeProvider>());
        services.AddSingleton<AuditingInterceptor>();
        services.AddTabletInfrastructure("Host=model-only.invalid;Database=helios_model_only");

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<TabletOutboundEngine>().Should().NotBeNull();
        scope.ServiceProvider.GetRequiredService<IExternalKeyLookup>().Should().BeOfType<ExternalKeyStore>();
        scope.ServiceProvider.GetRequiredService<IOutboundChangeReset>().Should().BeOfType<TabletOutboundChangeReset>();
    }
}

/// <summary>Beide Hintergrunddienste arbeiten nur für den Mandanten aus <c>Helios:Tablet:TenantId</c>.</summary>
public sealed class TabletWorkerTenantTests
{
    private static readonly DateTime _evening = new(2026, 11, 26, 17, 0, 0, DateTimeKind.Utc);

    private static TabletOptions Outbound(Guid tenantId) => new()
    {
        Enabled = true,
        OutboundEnabled = true,
        DryRun = true,
        CompanyFileKey = "1",
        PortalCompanyId = 1,
        TenantId = tenantId,
    };

    [Fact]
    public async Task Der_Ausgang_laeuft_ohne_eingestellten_Mandanten_nicht()
    {
        var runner = Substitute.For<IBackgroundRunner>();
        var worker = new TabletOutboundWorker(runner, Outbound(Guid.Empty), new FakeClock(_evening), NullLogger<TabletOutboundWorker>.Instance);

        (await worker.RunOnceAsync(CancellationToken.None)).Should().Be(TabletOutboundTick.Disabled);

        await runner.DidNotReceiveWithAnyArgs().RunForEachTenantAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task Der_Ausgang_laesst_die_uebrigen_Firmen_der_Anmeldung_unberuehrt()
    {
        var work = Capture(out var runner);
        var worker = new TabletOutboundWorker(runner, Outbound(OutboundSamples.TenantId), new FakeClock(_evening), NullLogger<TabletOutboundWorker>.Instance);
        await worker.RunOnceAsync(CancellationToken.None);
        var (other, otherSender) = TenantScope(OutboundSamples.OtherTenantId);
        var (own, ownSender) = TenantScope(OutboundSamples.TenantId);

        await work()(other, CancellationToken.None);
        await work()(own, CancellationToken.None);

        otherSender.ReceivedCalls().Should().BeEmpty("die Ordner gehören der eingestellten Firma");
        await ownSender.Received(1).Send(Arg.Any<ProcessOutboundQueue>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Der_Eingang_liest_nur_fuer_den_eingestellten_Mandanten()
    {
        var options = new TabletOptions { Enabled = true, InboundEnabled = true, DryRun = false, TenantId = OutboundSamples.TenantId };
        var work = Capture(out var runner);
        await new TabletInboundWorker(runner, options, NullLogger<TabletInboundWorker>.Instance).RunOnceAsync(CancellationToken.None);
        var unset = Capture(out var unsetRunner);
        await new TabletInboundWorker(unsetRunner, options with { TenantId = Guid.Empty }, NullLogger<TabletInboundWorker>.Instance).RunOnceAsync(CancellationToken.None);

        // Ohne Verbucher im Scope scheitert jeder begonnene Schritt; ein übersprungener nicht.
        using var other = new ServiceCollection().AddSingleton<ITenantContext>(new FakeTenantContext(OutboundSamples.OtherTenantId)).BuildServiceProvider();
        using var own = new ServiceCollection().AddSingleton<ITenantContext>(new FakeTenantContext(OutboundSamples.TenantId)).BuildServiceProvider();

        await work()(other, CancellationToken.None);
        await unset()(own, CancellationToken.None);
        await FluentActions.Awaiting(() => work()(own, CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>("für den eingestellten Mandanten beginnt der Schritt");
    }

    private static Func<Func<IServiceProvider, CancellationToken, Task>> Capture(out IBackgroundRunner runner)
    {
        Func<IServiceProvider, CancellationToken, Task>? work = null;
        runner = Substitute.For<IBackgroundRunner>();
        runner.When(call => call.RunForEachTenantAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<Func<IServiceProvider, CancellationToken, Task>>(), Arg.Any<CancellationToken>()))
            .Do(call => work = call.ArgAt<Func<IServiceProvider, CancellationToken, Task>>(2));
        return () => work ?? throw new InvalidOperationException("Der Dienst hat keinen Lauf begonnen.");
    }

    private static (IServiceProvider Services, ISender Sender) TenantScope(Guid tenantId)
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<ProcessOutboundQueue>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(0)));
        sender.Send(Arg.Any<RunNightlyTransfer>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(Guid.NewGuid())));
        var stepLock = Substitute.For<ITabletStepLock>();
        stepLock.TryAcquireAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IAsyncDisposable?>(Substitute.For<IAsyncDisposable>()));
        var services = new ServiceCollection()
            .AddSingleton(sender)
            .AddSingleton(stepLock)
            .AddSingleton<ITenantContext>(new FakeTenantContext(tenantId))
            .BuildServiceProvider();
        return (services, sender);
    }
}
#endif
