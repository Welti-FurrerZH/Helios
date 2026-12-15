using FluentAssertions;
using Helios.Shared.Application.Printing;
using Helios.Shared.Application.Spreadsheets;
using Helios.Shared.Printing.Spreadsheets;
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

        services.Should().HaveCount(3);
        var descriptor = services.Should().ContainSingle(item => item.ServiceType == typeof(IPdfRenderer)).Which;
        descriptor.Lifetime.Should().Be(ServiceLifetime.Singleton);
        descriptor.ImplementationFactory!(null!).Should().BeOfType<MigraDocPdfRenderer>();
        var merger = services.Should().ContainSingle(item => item.ServiceType == typeof(IPdfMerger)).Which;
        merger.Lifetime.Should().Be(ServiceLifetime.Singleton);
        merger.ImplementationType.Should().Be<PdfMerger>();
        var spreadsheets = services.Should().ContainSingle(item => item.ServiceType == typeof(ISpreadsheetWriter)).Which;
        spreadsheets.Lifetime.Should().Be(ServiceLifetime.Singleton);
        spreadsheets.ImplementationType.Should().Be<XlsxWriter>();
    }

    /// <summary>Verzeichnis der Dienste ohne Abhängigkeit zum Container.</summary>
    private sealed class Services : List<ServiceDescriptor>, IServiceCollection;
}
