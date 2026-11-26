using FluentAssertions;
using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Infrastructure;
using Helios.Modules.Tablet.Infrastructure.Inbound;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace Helios.Modules.Tablet.Tests.Inbound;

/// <summary>Registrierung des Eingangs (eine Zeile in <c>AddTabletInfrastructure</c>); ohne Datenbank.</summary>
public sealed class TabletInboundRegistrationTests
{
    [Fact]
    public void Eingang_loest_Dienste_Warteschlange_und_Ersatz_Umsetzung_auf_und_traegt_den_Dienst_ein()
    {
        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<ITenantContext>());
        services.AddSingleton(Substitute.For<ICurrentUser>());
        services.AddSingleton(Substitute.For<IDateTimeProvider>());
        services.AddSingleton<AuditingInterceptor>();
        services.AddTabletInfrastructure("Host=model-only.invalid;Database=helios_model_only");
        services.AddTabletInbound();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<TabletReturnBooker>().MissingPort.Should().Be("tablet_order_source", "ohne Adapter tut der Dienst nichts");
        scope.ServiceProvider.GetRequiredService<ITabletInboundQueue>().Should().BeOfType<TabletInboundQueue>();
        scope.ServiceProvider.GetRequiredService<ITabletReportRowSource>().Should().BeOfType<UnavailableTabletReportRowSource>();
        scope.ServiceProvider.GetRequiredService<TabletInboundFiles>().Should().NotBeNull();
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType == typeof(TabletInboundWorker));
    }

    [Fact]
    public void Zielnamen_im_Archiv_nach_Monat_Schweizer_Zeit_ohne_Pfadteile()
    {
        var files = new TabletInboundFiles(new Fakes.InMemoryTabletFolder(), new FakeClock());

        files.TargetName(new DateTime(2026, 11, 30, 23, 30, 0, DateTimeKind.Utc), "export_300-00017-A2.xml", "0123456789abcdef")
            .Should().Be("XOR2Dispo/2026/12/export_300-00017-A2_0123456789ab.xml", "30.11. 23:30 UTC ist in Zürich schon Dezember");
        files.TargetName(new DateTime(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc), @"..\..\export_x.xml", "ab")
            .Should().Be("XOR2Dispo/2026/11/export_x_ab.xml");
        TabletInboundFiles.IsReturnFileName("EXPORT_300-00017-A2.XML").Should().BeTrue();
        TabletInboundFiles.IsReturnFileName("export_.xml").Should().BeFalse();
        TabletInboundFiles.IsReturnFileName("Import_1_200001.xml").Should().BeFalse();
        TabletRunKinds.Inbound.Should().Be(4);
    }
}
