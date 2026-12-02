#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Jobs;
using Helios.Modules.Warehouse.Infrastructure.Rental.Jobs;
using Helios.Modules.Warehouse.Tests.Rental.Integration;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Primitives;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Jobs;

public sealed class RentalJobsWorkerTests
{
    private readonly IBackgroundRunner _runner = Substitute.For<IBackgroundRunner>();
    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly RentTestClock _clock = new();
    private readonly List<string> _started = [];
    private readonly List<object> _commands = [];

    public RentalJobsWorkerTests()
    {
        var services = new ServiceCollection().AddSingleton(_sender).BuildServiceProvider();
        _sender.Send(Arg.Any<IRequest<Result<RentJobResultDto>>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _commands.Add(call.Arg<IRequest<Result<RentJobResultDto>>>());
                return Result.Ok(new RentJobResultDto(1, 1, 0));
            });
        _runner.RunForEachTenantAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<Func<IServiceProvider, CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _started.Add(call.ArgAt<string>(0));
                call.ArgAt<IReadOnlyCollection<string>>(1).Should().Equal(RentalJobPermissions.Run);
                return call.ArgAt<Func<IServiceProvider, CancellationToken, Task>>(2)(services, CancellationToken.None);
            });
    }

    [Fact]
    public async Task Ausgeschaltete_Laeufe_starten_nicht()
    {
        var settings = RentalSettings.Default with
        {
            AutoClose = new RentJobSettings { Enabled = false, Time = new TimeOnly(1, 0) },
            History = new RentJobSettings { Enabled = false, Time = new TimeOnly(5, 0) },
            Refresh = new RentJobSettings { Enabled = false, Time = new TimeOnly(0, 30) },
        };
        _clock.SetSwiss(new DateTime(2026, 11, 20, 1, 5, 0));

        var ticks = await Worker(settings).RunOnceAsync(CancellationToken.None);

        ticks.Values.Should().OnlyContain(tick => tick == RentalJobTick.Disabled);
        _started.Should().BeEmpty();
    }

    [Fact]
    public async Task Faellige_Laeufe_starten_einmal_je_Tag_in_der_Reihenfolge_Kopien_schliessen()
    {
        _clock.SetSwiss(new DateTime(2026, 11, 20, 1, 5, 0));
        var worker = Worker(RentalSettings.Default);

        var first = await worker.RunOnceAsync(CancellationToken.None);
        var second = await worker.RunOnceAsync(CancellationToken.None);

        first[RentalPermissions.RefreshJob].Should().Be(RentalJobTick.Completed);
        first[RentalPermissions.AutoCloseJob].Should().Be(RentalJobTick.Completed);
        first[RentalPermissions.HistoryJob].Should().Be(RentalJobTick.NotDue);
        second.Values.Should().OnlyContain(tick => tick == RentalJobTick.NotDue);
        _started.Should().Equal(RentalPermissions.RefreshJob, RentalPermissions.AutoCloseJob);
        _commands.Should().HaveCount(2);
        _commands[0].Should().BeOfType<RefreshRentLineReferences>();
        _commands[1].Should().Be(new RunRentAutoClose(new DateOnly(2026, 11, 20)));
    }

    [Fact]
    public async Task Ein_gescheiterter_Lauf_wird_nach_der_Wartezeit_im_Fenster_wiederholt()
    {
        var settings = RentalSettings.Default with
        {
            AutoClose = new RentJobSettings { Enabled = false, Time = new TimeOnly(1, 0) },
            Refresh = new RentJobSettings { Enabled = false, Time = new TimeOnly(0, 30) },
        };
        _runner.RunForEachTenantAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<Func<IServiceProvider, CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(
                _ => throw new BackgroundJobFailedException(RentalPermissions.HistoryJob, 2, [new BackgroundTenantFailure(new TenantId(Guid.NewGuid()), "System.InvalidOperationException", new InvalidOperationException())]),
                _ => Task.CompletedTask);
        var worker = Worker(settings);
        _clock.SetSwiss(new DateTime(2026, 11, 20, 5, 0, 0));

        var failed = await worker.RunOnceAsync(CancellationToken.None);
        _clock.SetSwiss(new DateTime(2026, 11, 20, 5, 10, 0));
        var waiting = await worker.RunOnceAsync(CancellationToken.None);
        _clock.SetSwiss(new DateTime(2026, 11, 20, 5, 15, 0));
        var retried = await worker.RunOnceAsync(CancellationToken.None);

        failed[RentalPermissions.HistoryJob].Should().Be(RentalJobTick.CompletedWithFailures);
        waiting[RentalPermissions.HistoryJob].Should().Be(RentalJobTick.Waiting);
        retried[RentalPermissions.HistoryJob].Should().Be(RentalJobTick.Completed);
    }

    [Fact]
    public async Task Ein_gescheiterter_Befehl_wird_zum_Fehler_des_Mandanten()
    {
        _sender.Send(Arg.Any<IRequest<Result<RentJobResultDto>>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<RentJobResultDto>(new Helios.Shared.Application.Errors.UnauthorizedError()));
        _clock.SetSwiss(new DateTime(2026, 11, 20, 1, 5, 0));
        var settings = RentalSettings.Default with { Refresh = new RentJobSettings { Enabled = false, Time = new TimeOnly(0, 30) } };

        var act = () => Worker(settings).RunOnceAsync(CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private RentalJobsWorker Worker(RentalSettings settings) =>
        new(_runner, settings, _clock, NullLogger<RentalJobsWorker>.Instance);
}
#endif
