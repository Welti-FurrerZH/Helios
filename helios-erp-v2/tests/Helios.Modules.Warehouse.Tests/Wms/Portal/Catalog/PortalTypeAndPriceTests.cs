using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Catalog;

/// <summary>Typen (WR-P29) und Preisberechnung (WR-P36, WF-P20) im Portal (Paket WP3).</summary>
public sealed class PortalTypeAndPriceTests
{
    private static readonly WmsPriceAddress Address = new("8001", "Zürich", "Bahnhofstrasse 1");

    [Fact]
    public async Task Types_of_an_unlisted_group_are_not_found()
    {
        // WR-P29: das Original liefert ohne Gruppe alle Typen jeder Gruppe (usp_WEBAPI_COMM_GetTypeMaster).
        var kit = new PortalCatalogTestKit(PortalFunctions.TypesRead);
        kit.Types.IsAvailable.Returns(true);

        var result = await new ListPortalTypesHandler(kit.Guard, kit.Types, kit.Settings).Handle(new ListPortalTypes(1001), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        await kit.Types.DidNotReceiveWithAnyArgs().ListAsync(default, default!, default);
    }

    [Fact]
    public async Task Order_status_shows_only_the_listed_values_in_the_language_of_the_account()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.TypesRead);
        kit.Types.IsAvailable.Returns(true);
        kit.Types.ListAsync(PortalTypeGroups.OrderStatus, "fr", Arg.Any<CancellationToken>()).Returns(
        [
            new PortalTypeValue(99, "Terminé", "T"),
            new PortalTypeValue(15, "Saisi", "S"),
            new PortalTypeValue(30, "Interne", "I"),
            new PortalTypeValue(14, "Réservation", "R"),
        ]);

        var result = await new ListPortalTypesHandler(kit.Guard, kit.Types, kit.Settings)
            .Handle(new ListPortalTypes(PortalTypeGroups.OrderStatus), default);

        result.Value.Select(value => value.Number).Should().Equal(14, 15, 99);
    }

    [Fact]
    public async Task Types_follow_the_setting_and_need_the_function()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.TypesRead);
        kit.Settings.TypeGroups = new Dictionary<int, int[]?> { [PortalTypeGroups.Units] = null };
        kit.Types.IsAvailable.Returns(true);
        kit.Types.ListAsync(PortalTypeGroups.Units, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns([new PortalTypeValue(2, "Kiste", "K"), new PortalTypeValue(1, "Stück", "St")]);
        var withoutFunction = new PortalCatalogTestKit(PortalFunctions.ItemsRead);

        var units = await new ListPortalTypesHandler(kit.Guard, kit.Types, kit.Settings).Handle(new ListPortalTypes(PortalTypeGroups.Units), default);
        var status = await new ListPortalTypesHandler(kit.Guard, kit.Types, kit.Settings).Handle(new ListPortalTypes(PortalTypeGroups.OrderStatus), default);
        var denied = await new ListPortalTypesHandler(withoutFunction.Guard, withoutFunction.Types, withoutFunction.Settings)
            .Handle(new ListPortalTypes(PortalTypeGroups.Units), default);

        units.Value.Select(value => value.Number).Should().Equal(1, 2);
        status.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Types_without_master_data_module_are_empty()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.TypesRead);

        var result = await new ListPortalTypesHandler(kit.Guard, kit.Types, kit.Settings).Handle(new ListPortalTypes(PortalTypeGroups.Units), default);

        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Prices_are_calculated_in_the_client_of_the_account()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.PricesCalculate);
        var itemId = Guid.Parse("0190b000-0000-7000-8000-0000000000f1");
        var request = new WmsPriceRequest(Address, Address, [new WmsPricePosition(1, itemId, 2m, 1)]);
        kit.Prices.CalculateAsync(kit.ClientId, request, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<WmsPriceLine>>([new WmsPriceLine(1, itemId, 10m, 20m)]));

        var result = await new CalculatePortalPricesHandler(kit.Guard, kit.Prices).Handle(new CalculatePortalPrices(request), default);

        result.Value.Should().ContainSingle().Which.Amount.Should().Be(20m);
    }

    [Fact]
    public async Task Prices_reject_duplicate_positions()
    {
        // WF-P20: das Original verbindet Anfrage und Ergebnis nur über die Positions-Nr.; doppelte vermischen Artikel.
        var kit = new PortalCatalogTestKit(PortalFunctions.PricesCalculate);
        var request = new WmsPriceRequest(Address, Address,
        [
            new WmsPricePosition(1, Guid.Parse("0190b000-0000-7000-8000-0000000000f1"), 1m, 1),
            new WmsPricePosition(1, Guid.Parse("0190b000-0000-7000-8000-0000000000f2"), 1m, 1),
        ]);

        var handled = await new CalculatePortalPricesHandler(kit.Guard, kit.Prices).Handle(new CalculatePortalPrices(request), default);
        var validated = new CalculatePortalPricesValidator().Validate(new CalculatePortalPrices(request));

        handled.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
        validated.IsValid.Should().BeFalse();
        await kit.Prices.DidNotReceiveWithAnyArgs().CalculateAsync(default, default!, default);
    }

    [Fact]
    public async Task Prices_need_the_function()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsRead);
        var request = new WmsPriceRequest(Address, Address, [new WmsPricePosition(1, Guid.Parse("0190b000-0000-7000-8000-0000000000f1"), 1m, 1)]);

        var result = await new CalculatePortalPricesHandler(kit.Guard, kit.Prices).Handle(new CalculatePortalPrices(request), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public void Price_validator_checks_positions_quantities_and_limits()
    {
        var validator = new CalculatePortalPricesValidator();
        var itemId = Guid.Parse("0190b000-0000-7000-8000-0000000000f1");

        validator.Validate(new CalculatePortalPrices(new WmsPriceRequest(Address, Address, [new WmsPricePosition(1, itemId, 1m, 1)])))
            .IsValid.Should().BeTrue();
        validator.Validate(new CalculatePortalPrices(new WmsPriceRequest(Address, Address, [new WmsPricePosition(1, itemId, 0m, 1)])))
            .IsValid.Should().BeFalse();
        validator.Validate(new CalculatePortalPrices(new WmsPriceRequest(Address, Address, [new WmsPricePosition(1, Guid.Empty, 1m, 1)])))
            .IsValid.Should().BeFalse();
        validator.Validate(new CalculatePortalPrices(new WmsPriceRequest(Address, Address,
                [.. Enumerable.Range(1, PortalCatalogLimits.MaxPricePositions + 1).Select(number => new WmsPricePosition(number, itemId, 1m, 1))])))
            .IsValid.Should().BeFalse();
        validator.Validate(new CalculatePortalPrices(new WmsPriceRequest(new WmsPriceAddress(new string('1', 201), "Zürich", string.Empty), Address,
                [new WmsPricePosition(1, itemId, 1m, 1)])))
            .IsValid.Should().BeFalse();
    }

    [Fact]
    public void Type_validator_needs_a_group()
    {
        new ListPortalTypesValidator().Validate(new ListPortalTypes(0)).IsValid.Should().BeFalse();
        new ListPortalTypesValidator().Validate(new ListPortalTypes(PortalTypeGroups.Units)).IsValid.Should().BeTrue();
    }
}
