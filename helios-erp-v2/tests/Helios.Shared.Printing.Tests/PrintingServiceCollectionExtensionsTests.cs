using FluentAssertions;
using Helios.Shared.Application.Printing;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Shared.Printing.Tests;

public sealed class PrintingServiceCollectionExtensionsTests
{
    [Fact]
    public void AddHeliosPrinting_registriert_den_Renderer_einmal_als_Singleton()
    {
        var services = new Services();

        services.AddHeliosPrinting().Should().BeSameAs(services);
        services.AddHeliosPrinting(fontDirectory: Path.GetTempPath());

        var descriptor = services.Should().ContainSingle().Which;
        descriptor.ServiceType.Should().Be<IPdfRenderer>();
        descriptor.Lifetime.Should().Be(ServiceLifetime.Singleton);
        descriptor.ImplementationFactory!(null!).Should().BeOfType<MigraDocPdfRenderer>();
    }

    /// <summary>Verzeichnis der Dienste ohne Abhängigkeit zum Container.</summary>
    private sealed class Services : List<ServiceDescriptor>, IServiceCollection;
}
