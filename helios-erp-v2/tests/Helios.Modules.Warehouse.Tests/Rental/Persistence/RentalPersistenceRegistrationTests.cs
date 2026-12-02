#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Persistence;

/// <summary><c>AddRentalPersistence</c> (Gesamtplan 1.2, 3.3): Repositories, Zähler, Ersatz-Ports und Vorgaben.</summary>
public sealed class RentalPersistenceRegistrationTests
{
    [Fact]
    public void Registriert_Repositories_und_Zaehler_je_Anfrage()
    {
        var services = new ServiceCollection().AddRentalPersistence();

        foreach (var (service, implementation) in new[]
        {
            (typeof(IRentAccountRepository), typeof(RentAccountRepository)),
            (typeof(IRentAccountLineRepository), typeof(RentAccountLineRepository)),
            (typeof(IRentHistoryRepository), typeof(RentHistoryRepository)),
            (typeof(IRentTransferRepository), typeof(RentTransferRepository)),
            (typeof(IRentExportKeyCounter), typeof(RentExportKeyCounter)),
            (typeof(WarehouseCounterStore), typeof(WarehouseCounterStore)),
        })
        {
            services.Should().ContainSingle(descriptor => descriptor.ServiceType == service)
                .Which.Should().Match<ServiceDescriptor>(descriptor => descriptor.ImplementationType == implementation && descriptor.Lifetime == ServiceLifetime.Scoped);
        }
    }

    [Fact]
    public void Ohne_Adapter_gelten_die_Ersatz_Ports_und_die_Vorgaben()
    {
        using var provider = new ServiceCollection().AddRentalPersistence().BuildServiceProvider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        services.GetRequiredService<IRentOrderDirectory>().IsAvailable.Should().BeFalse();
        services.GetRequiredService<IRentItemPricing>().IsAvailable.Should().BeFalse();
        services.GetRequiredService<IRentDossierDirectory>().IsAvailable.Should().BeFalse();
        services.GetRequiredService<IRentInvoicedPeriods>().IsAvailable.Should().BeFalse();
        services.GetRequiredService<IRentSerialNumbers>().IsAvailable.Should().BeFalse();
        services.GetRequiredService<RentalSettings>().Should().BeEquivalentTo(RentalSettings.Default);
        services.GetRequiredService<RentalSettings>().Should().BeSameAs(provider.GetRequiredService<RentalSettings>(), "eine Fassung je Anwendung");
    }

    [Fact]
    public void Die_Vorgaben_teilen_ihre_Sammlungen_nicht()
    {
        var first = RentalSettings.Default;
        var second = RentalSettings.Default;

        first.ProjectBooking.ServiceTypes[4] = 1;
        first.ProjectBooking.ServiceTypes[99] = 2;

        second.Should().NotBeSameAs(first);
        second.ProjectBooking.ServiceTypeFor(4).Should().Be(3403);
        second.ProjectBooking.ServiceTypeFor(99).Should().BeNull();
        RentalSettings.Default.ProjectBooking.ServiceTypes.Should().BeEquivalentTo(RentProjectBookingSettings.DefaultServiceTypes);
        RentProjectBookingSettings.DefaultServiceTypes.Should().HaveCount(9).And.Contain(53, 3413);

        Action mutate = () => ((IDictionary<int, int>)RentProjectBookingSettings.DefaultServiceTypes)[4] = 1;
        mutate.Should().Throw<NotSupportedException>("die Vorgabe ist unveränderlich");
    }

    [Fact]
    public void Adapter_und_Einstellungen_des_Hosts_bleiben_bestehen()
    {
        var orders = Substitute.For<IRentOrderDirectory>();
        var settings = new RentalSettings();
        var services = new ServiceCollection()
            .AddScoped(_ => orders)
            .AddSingleton(settings)
            .AddRentalPersistence();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IRentOrderDirectory>().Should().BeSameAs(orders);
        provider.GetRequiredService<RentalSettings>().Should().BeSameAs(settings);
        services.Count(descriptor => descriptor.ServiceType == typeof(IRentSerialNumbers)).Should().Be(1);
    }
}
#endif
