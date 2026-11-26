using FluentAssertions;
using Helios.Shared.Application.Behaviors;
using Helios.Shared.Application.Extensions;
using MapsterMapper;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Shared.Tests.Application.Extensions;

public sealed class DependencyInjectionTests
{
    [Fact]
    public void AddSharedApplication_RegistersMediator()
    {
        var provider = new ServiceCollection()
            .AddLogging()
            .AddSharedApplication(typeof(DependencyInjection).Assembly)
            .BuildServiceProvider();

        provider.GetService<IMediator>().Should().NotBeNull();
        provider.GetService<ISender>().Should().NotBeNull();
    }

    [Fact]
    public void AddSharedApplication_RegistersBehaviorsInDefinedOrder()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSharedApplication(typeof(DependencyInjection).Assembly);

        var behaviors = services
            .Where(descriptor => descriptor.ServiceType == typeof(IPipelineBehavior<,>))
            .Select(descriptor => descriptor.ImplementationType)
            .ToList();

        behaviors.Should().Equal(
            typeof(LoggingBehavior<,>),
            typeof(ValidationBehavior<,>),
            typeof(PerformanceBehavior<,>),
            typeof(CachingBehavior<,>),
            typeof(UnitOfWorkBehavior<,>));
    }

    [Fact]
    public void AddSharedApplication_RegistersMapster()
    {
        var provider = new ServiceCollection()
            .AddLogging()
            .AddSharedApplication(typeof(DependencyInjection).Assembly)
            .BuildServiceProvider();

        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetService<IMapper>().Should().NotBeNull();
    }

    [Fact]
    public void AddSharedApplication_WithoutAssemblies_UsesOwnAssembly()
    {
        var provider = new ServiceCollection()
            .AddLogging()
            .AddSharedApplication()
            .BuildServiceProvider();

        provider.GetService<IMediator>().Should().NotBeNull();
    }

    [Fact]
    public void AddSharedMapping_CanBeUsedStandalone()
    {
        var provider = new ServiceCollection()
            .AddSharedMapping(typeof(DependencyInjection).Assembly)
            .BuildServiceProvider();

        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetService<IMapper>().Should().NotBeNull();
    }
}
