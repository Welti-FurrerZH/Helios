using FluentAssertions;
using Helios.Api.Integration;
using Helios.Api.Integration.Example;
using Helios.Shared.Domain.Pricing;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration;

/// <summary>Registrierung im Host (Geschäftskern-Vertrag, M-5 und M-6; Vorarbeit V-03).</summary>
public sealed class IntegrationRegistrationTests
{
    private const string OptionStagesKey = "Helios:Pricing:OptionStagesCountInTotal";
    private const string HeaderDiscountKey = "Helios:Pricing:HeaderDiscountAppliesToFees";

    // So steht es in der DependencyInjection.cs eines Moduls (M-5).
    private static void AddModulePorts(IServiceCollection services) =>
        services.TryAddScoped<IUserNameLookup, UnavailableUserNameLookup>();

    private static IUserNameLookup Resolve(IServiceCollection services)
    {
        using var provider = IntegrationTestServices.Build(services);
        using var scope = provider.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IUserNameLookup>();
    }

    [Fact]
    public void Ohne_Adapter_gilt_die_Ersatz_Umsetzung_des_Moduls()
    {
        var services = IntegrationTestServices.WithSender(Substitute.For<ISender>());
        AddModulePorts(services);

        var port = Resolve(services);

        port.Should().BeOfType<UnavailableUserNameLookup>();
        port.IsAvailable.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Der_Adapter_ersetzt_die_Ersatz_Umsetzung_in_jeder_Reihenfolge(bool moduleFirst)
    {
        var services = IntegrationTestServices.WithSender(Substitute.For<ISender>());
        var configuration = IntegrationTestServices.Configuration();

        if (moduleFirst)
        {
            AddModulePorts(services);
            services.AddHeliosIntegration(configuration);
        }
        else
        {
            services.AddHeliosIntegration(configuration);
            AddModulePorts(services);
        }

        services.Where(descriptor => descriptor.ServiceType == typeof(IUserNameLookup))
            .Should().ContainSingle()
            .Which.Lifetime.Should().Be(ServiceLifetime.Scoped);
        var port = Resolve(services);
        port.IsAvailable.Should().BeTrue();
        port.GetType().Name.Should().Be("UserNameLookupAdapter");
    }

    [Fact]
    public void Jeder_eingetragene_Adapter_ist_Scoped_laesst_sich_aufloesen_und_meldet_IsAvailable()
    {
        var services = IntegrationTestServices.WithSender(Substitute.For<ISender>());
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());

        // Ports erkennt man an «bool IsAvailable» (M-5).
        var ports = services
            .Where(descriptor => descriptor.ServiceType.IsInterface
                && descriptor.ServiceType.GetProperty("IsAvailable")?.PropertyType == typeof(bool))
            .ToList();

        ports.Should().NotBeEmpty();
        ports.Should().OnlyContain(descriptor => descriptor.Lifetime == ServiceLifetime.Scoped);
        ports.Select(descriptor => descriptor.ServiceType).Should().OnlyHaveUniqueItems();

        using var provider = IntegrationTestServices.Build(services);
        using var scope = provider.CreateScope();
        foreach (var port in ports)
        {
            var adapter = scope.ServiceProvider.GetRequiredService(port.ServiceType);
            port.ServiceType.GetProperty("IsAvailable")!.GetValue(adapter)
                .Should().Be(true, "{0} wird im Host durch einen Adapter erfüllt", port.ServiceType.Name);
        }
    }

    [Fact]
    public void Ohne_Abschnitt_Helios_Pricing_gelten_die_Vorgaben_des_Originals_als_Singleton()
    {
        var services = IntegrationTestServices.WithSender(Substitute.For<ISender>());
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());

        services.Where(descriptor => descriptor.ServiceType == typeof(PricingOptions))
            .Should().ContainSingle()
            .Which.Lifetime.Should().Be(ServiceLifetime.Singleton);
        using var provider = IntegrationTestServices.Build(services);
        var options = provider.GetRequiredService<PricingOptions>();
        options.Should().Be(new PricingOptions(OptionStagesCountInTotal: true, HeaderDiscountAppliesToFees: true));
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<PricingOptions>().Should().BeSameAs(options);
    }

    [Theory]
    [InlineData("false", "false", false, false)]
    [InlineData("false", null, false, true)]
    [InlineData(null, "False", true, false)]
    [InlineData("true", "true", true, true)]
    public void Die_Schalter_werden_aus_Helios_Pricing_gelesen(
        string? optionStages, string? headerDiscount, bool expectedOptionStages, bool expectedHeaderDiscount)
    {
        var services = IntegrationTestServices.WithSender(Substitute.For<ISender>());
        services.AddHeliosIntegration(IntegrationTestServices.Configuration(
            (OptionStagesKey, optionStages),
            (HeaderDiscountKey, headerDiscount)));

        using var provider = IntegrationTestServices.Build(services);
        provider.GetRequiredService<PricingOptions>()
            .Should().Be(new PricingOptions(expectedOptionStages, expectedHeaderDiscount));
    }

    [Fact]
    public void Ein_Schalter_ohne_Wahrheitswert_bricht_den_Start_ab()
    {
        var services = IntegrationTestServices.WithSender(Substitute.For<ISender>());
        var configuration = IntegrationTestServices.Configuration((OptionStagesKey, "vielleicht"));

        var act = () => services.AddHeliosIntegration(configuration);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Der_Host_ersetzt_Schalter_die_ein_Modul_selbst_eingetragen_hat()
    {
        var services = IntegrationTestServices.WithSender(Substitute.For<ISender>());
        services.AddSingleton(new PricingOptions(OptionStagesCountInTotal: false, HeaderDiscountAppliesToFees: false));

        services.AddHeliosIntegration(IntegrationTestServices.Configuration());

        using var provider = IntegrationTestServices.Build(services);
        services.Count(descriptor => descriptor.ServiceType == typeof(PricingOptions)).Should().Be(1);
        provider.GetRequiredService<PricingOptions>().Should().Be(new PricingOptions());
    }

    [Fact]
    public void Die_Vorgaben_in_appsettings_json_entsprechen_dem_Original()
    {
        // Nur appsettings.json: die Datei der Entwicklungsumgebung trägt lokale Zugangsdaten.
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .Build();

        var section = configuration.GetSection(IntegrationRegistration.PricingSectionName);
        section.Exists().Should().BeTrue();
        section.GetValue<bool?>("OptionStagesCountInTotal").Should().BeTrue();
        section.GetValue<bool?>("HeaderDiscountAppliesToFees").Should().BeTrue();

        var services = IntegrationTestServices.WithSender(Substitute.For<ISender>());
        services.AddHeliosIntegration(configuration);
        using var provider = IntegrationTestServices.Build(services);
        provider.GetRequiredService<PricingOptions>().Should().Be(new PricingOptions());
    }
}
