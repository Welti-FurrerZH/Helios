using FluentAssertions;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Pricing;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Tests.Tasks;

/// <summary>
/// Validatoren, Vorgaben des Schalters «Depot» und Registrierung des Pakets (Entwurf Auftrag 4.7;
/// offene Punkte aus Paket 2).
/// </summary>
public sealed class OrderTaskValidationTests
{
    private static readonly OrderTaskDataValidator Validator = new();

    private static OrderTaskData Times(TimeOnly? depotFrom, TimeOnly? depotTo, TimeOnly? customerFrom = null, TimeOnly? customerTo = null) => new()
    {
        DateFrom = new DateOnly(2026, 12, 1),
        DepotTimeFrom = depotFrom,
        DepotTimeTo = depotTo,
        CustomerTimeFrom = customerFrom,
        CustomerTimeTo = customerTo,
    };

    private static IEnumerable<string> Messages(OrderTaskData data) => Validator.Validate(data).Errors.Select(error => error.ErrorMessage);

    [Fact]
    public void Eine_einzelne_Depot_Zeit_wird_abgelehnt_statt_still_geleert()
    {
        Messages(Times(new TimeOnly(6, 30), null)).Should().Contain(OrderTaskRules.DepotTimesIncompleteMessage);
        Messages(Times(null, new TimeOnly(18, 0))).Should().Contain(OrderTaskRules.DepotTimesIncompleteMessage);
    }

    [Fact]
    public void Kundenzeiten_ohne_Depot_Zeiten_werden_abgelehnt()
    {
        Messages(Times(null, null, new TimeOnly(8, 0))).Should().Contain(OrderTaskRules.CustomerTimesWithoutDepotMessage);
    }

    [Fact]
    public void Keine_Zeit_beide_Depot_Zeiten_oder_eine_Kundenzeit_dazu_sind_zulaessig()
    {
        Validator.Validate(Times(null, null)).IsValid.Should().BeTrue();
        Validator.Validate(Times(new TimeOnly(6, 30), new TimeOnly(18, 0))).IsValid.Should().BeTrue();
        Validator.Validate(Times(new TimeOnly(6, 30), new TimeOnly(18, 0), new TimeOnly(8, 0))).IsValid.Should().BeTrue();
    }

    [Fact]
    public void R30_Zeiten_nur_in_Viertelstunden()
    {
        Messages(Times(new TimeOnly(6, 20), new TimeOnly(18, 0))).Should().Contain(OrderTaskRules.RasterMessage);
        Messages(Times(new TimeOnly(6, 30), new TimeOnly(18, 0, 30))).Should().Contain(OrderTaskRules.RasterMessage);
    }

    [Fact]
    public void Datum_Pflicht_und_Datum_bis_nicht_vor_Datum_von()
    {
        Messages(new OrderTaskData()).Should().Contain(OrderTaskRules.DateRequiredMessage);
        Messages(new OrderTaskData { DateFrom = new DateOnly(2026, 12, 2), DateTo = new DateOnly(2026, 12, 1) })
            .Should().Contain(OrderTaskRules.DateToBeforeFromMessage);
    }

    [Fact]
    public void Die_Pause_hat_hoechstens_fuenf_Nachkommastellen_und_ist_nicht_negativ()
    {
        Messages(new OrderTaskData { DateFrom = new DateOnly(2026, 12, 1), BreakHours = 0.123456m }).Should().Contain(OrderTaskRules.BreakMessage);
        Messages(new OrderTaskData { DateFrom = new DateOnly(2026, 12, 1), BreakHours = -1m }).Should().Contain(OrderTaskRules.BreakMessage);
        Validator.Validate(new OrderTaskData { DateFrom = new DateOnly(2026, 12, 1), BreakHours = 0.75m }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Ein_Bedarf_braucht_Faehigkeit_oder_Bewilligung_und_eine_Adresse_eine_bekannte_Art()
    {
        new OrderTaskRequirementDataValidator().Validate(new OrderTaskRequirementData()).Errors
            .Should().Contain(error => error.ErrorMessage == OrderTaskRules.RequirementMessage);
        new OrderTaskRequirementDataValidator().Validate(new OrderTaskRequirementData { LicenseTypeNumber = 2 }).IsValid.Should().BeTrue();
        new OrderTaskAddressDataValidator().Validate(new OrderTaskAddressData { Kind = 3 }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Neue_Positionen_hoechstens_200_und_Angaben_zum_richtigen_Artikel()
    {
        var validator = new AddOrderPositionsValidator();
        var itemId = Guid.NewGuid();
        var otherItem = new Helios.Modules.Order.Application.Common.Ports.ItemSnapshot(Guid.NewGuid(), "X", "X", 1, false, true, false, true);

        validator.Validate(new AddOrderPositions(Guid.NewGuid(), Guid.NewGuid(), [])).IsValid.Should().BeFalse();
        validator.Validate(new AddOrderPositions(Guid.NewGuid(), Guid.NewGuid(), Enumerable.Range(0, 201).Select(_ => new NewPosition(Guid.NewGuid())).ToList()))
            .Errors.Should().Contain(error => error.ErrorMessage == OrderTaskRules.TooManyItemsMessage);
        validator.Validate(new AddOrderPositions(Guid.NewGuid(), Guid.NewGuid(), [new NewPosition(itemId, Item: otherItem)]))
            .Errors.Should().Contain(error => error.ErrorMessage == OrderTaskRules.ItemMismatchMessage);
        validator.Validate(new AddOrderPositions(Guid.NewGuid(), Guid.NewGuid(), [new NewPosition(itemId, 1.005m)])).IsValid.Should().BeFalse();
    }

    // ---- Vorgaben «Depot» (R-31) ---------------------------------------------------------------

    [Fact]
    public void R31_Ohne_Einstellung_gelten_06_30_bis_18_00()
    {
        var defaults = OrderTaskTimeDefaults.Create(null, null);

        defaults.Should().Be(OrderTaskTimeDefaults.Original);
        defaults.DepotStart.Should().Be(new TimeOnly(6, 30));
        defaults.DepotStop.Should().Be(new TimeOnly(18, 0));
        (TimeOnly? DepotFrom, TimeOnly? DepotTo, TimeOnly? CustomerFrom, TimeOnly? CustomerTo) expected =
            (new TimeOnly(6, 30), new TimeOnly(18, 0), new TimeOnly(6, 30), new TimeOnly(18, 0));
        defaults.SwitchedOn().Should().Be(expected);
    }

    [Fact]
    public void R31_Eingestellte_Vorgaben_liegen_in_Viertelstunden_und_von_vor_bis()
    {
        OrderTaskTimeDefaults.Create(new TimeOnly(7, 15), null).DepotStop.Should().Be(new TimeOnly(18, 0));

        var offRaster = () => OrderTaskTimeDefaults.Create(new TimeOnly(7, 10), null);
        var reversed = () => OrderTaskTimeDefaults.Create(new TimeOnly(18, 0), new TimeOnly(6, 30));

        offRaster.Should().Throw<ArgumentException>();
        reversed.Should().Throw<ArgumentException>();
    }

    // ---- Registrierung -------------------------------------------------------------------------

    [Fact]
    public void AddOrderTasks_traegt_eine_Neuberechnung_je_Anfrage_unter_beiden_Namen_ein()
    {
        var world = new TaskWorld();
        var services = new ServiceCollection();
        services.AddSingleton<Helios.Modules.Order.Domain.Orders.IOrderEntryRepository>(world.Orders);
        services.AddSingleton<IOrderTaskRepository>(world.Tasks);
        services.AddSingleton<IOrderPositionRepository>(world.Positions);
        services.AddSingleton<IOrderTotalsRepository>(world.Totals);
        services.AddSingleton(world.Rates);
        services.AddSingleton<Helios.Shared.Domain.Abstractions.IDateTimeProvider>(world.Clock);
        services.AddSingleton(new PricingOptions());
        services.AddScoped<Helios.Modules.Order.Application.Common.Ports.IItemCatalog, Helios.Modules.Order.Application.Common.Ports.UnavailableItemCatalog>();
        services.AddOrderTasks();
        services.AddOrderTasks();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IOrderRecalculator>().Should().BeSameAs(scope.ServiceProvider.GetRequiredService<OrderRecalculator>());
        scope.ServiceProvider.GetRequiredService<IOrderPriceSource>().Should().BeOfType<CatalogOrderPriceSource>().Which.IsAvailable.Should().BeFalse();
        scope.ServiceProvider.GetRequiredService<IOrderVatRates>().IsAvailable.Should().BeFalse();
        scope.ServiceProvider.GetRequiredService<OrderTaskTimeDefaults>().Should().Be(OrderTaskTimeDefaults.Original);
        services.Count(descriptor => descriptor.ServiceType == typeof(IOrderRecalculator)).Should().Be(1);
    }

    [Fact]
    public void Eine_vom_Host_eingetragene_Umsetzung_bleibt()
    {
        var services = new ServiceCollection();
        var configured = OrderTaskTimeDefaults.Create(new TimeOnly(7, 0), new TimeOnly(17, 0));
        services.AddSingleton(configured);

        services.AddOrderTasks();

        services.Where(descriptor => descriptor.ServiceType == typeof(OrderTaskTimeDefaults))
            .Should().ContainSingle().Which.ImplementationInstance.Should().BeSameAs(configured);
    }
}
