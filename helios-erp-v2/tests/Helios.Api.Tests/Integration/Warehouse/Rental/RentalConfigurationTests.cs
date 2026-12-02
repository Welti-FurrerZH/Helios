using FluentAssertions;
using Helios.Api.Integration.Warehouse.Rental;
using Helios.Modules.Warehouse.Application.Rental.Common;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Rental;

/// <summary>Einstellungen des Mietkontos (<c>RentalConfiguration.cs</c>; Entwurf Mietkonto 8.7).</summary>
public sealed class RentalConfigurationTests
{
    [Fact]
    public void Ohne_Abschnitt_gelten_die_Vorgaben()
    {
        var settings = RentalConfiguration.Read(IntegrationTestServices.Configuration());

        settings.Should().BeEquivalentTo(RentalSettings.Default);
        settings.SaleFallbackPriceListLegacyId.Should().Be(83);
        settings.AutoClose.Time.Should().Be(new TimeOnly(1, 0));
        settings.ProjectBooking.ServiceTypeFor(53).Should().Be(3413);
    }

    [Fact]
    public void Werte_des_Abschnitts_ersetzen_die_Vorgaben()
    {
        var settings = RentalConfiguration.Read(IntegrationTestServices.Configuration(
            ("Helios:Warehouse:Rental:AutoClose:Enabled", "false"),
            ("Helios:Warehouse:Rental:History:Time", "04:30"),
            ("Helios:Warehouse:Rental:SaleFallbackPriceListLegacyId", "12"),
            ("Helios:Warehouse:Rental:MaxSelection", "250"),
            ("Helios:Warehouse:Rental:ProjectBooking:DaysPerMonth", "31"),
            ("Helios:Warehouse:Rental:ProjectBooking:ServiceTypes:7", "3499"),
            ("Helios:Warehouse:Rental:ProjectBooking:FirstDate", "2025-01-01")));

        settings.AutoClose.Enabled.Should().BeFalse();
        settings.AutoClose.Time.Should().Be(new TimeOnly(1, 0));
        settings.History.Time.Should().Be(new TimeOnly(4, 30));
        settings.SaleFallbackPriceListLegacyId.Should().Be(12);
        settings.MaxSelection.Should().Be(250);
        settings.ProjectBooking.DaysPerMonth.Should().Be(31);
        settings.ProjectBooking.ServiceTypeFor(7).Should().Be(3499);
        settings.ProjectBooking.ServiceTypeFor(4).Should().Be(3403);
        settings.ProjectBooking.FirstDate.Should().Be(new DateOnly(2025, 1, 1));
    }

    [Theory]
    [InlineData("SaleFallbackPriceListLegacyId", "0")]
    [InlineData("MaxSelection", "0")]
    [InlineData("MaxSelection", "10001")]
    [InlineData("ProjectBooking:DaysPerMonth", "0")]
    [InlineData("ProjectBooking:PriceListLegacyId", "-1")]
    [InlineData("ProjectBooking:CompanyNumber", "0")]
    [InlineData("ProjectBooking:ServiceTypes:5", "0")]
    public void Ungueltige_Werte_brechen_den_Start_ab(string key, string value)
    {
        var act = () => RentalConfiguration.Read(IntegrationTestServices.Configuration(("Helios:Warehouse:Rental:" + key, value)));

        act.Should().Throw<InvalidOperationException>().WithMessage("Helios:Warehouse:Rental:*");
    }

    [Fact]
    public void Die_Registrierung_ersetzt_die_Vorgaben_des_Moduls()
    {
        var services = IntegrationTestServices.WithSender(Substitute.For<ISender>());
        services.AddSingleton(RentalSettings.Default);

        services.AddWarehouseRentalIntegration(IntegrationTestServices.Configuration(("Helios:Warehouse:Rental:MaxSelection", "42")));

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<RentalSettings>().MaxSelection.Should().Be(42);
        services.Count(descriptor => descriptor.ServiceType == typeof(RentalSettings)).Should().Be(1);
    }
}
