using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Portal.Catalog.PortalCatalogTestKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Catalog;

/// <summary>Adressbuch im Portal (WR-P23, WR-P25 bis WR-P27, WF-P15; Paket WP3).</summary>
public sealed class PortalAddressHandlerTests
{
    [Fact]
    public async Task Search_needs_the_read_function()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsRead);

        var result = await new SearchPortalAddressesHandler(kit.Guard, kit.AddressStore, kit.Countries)
            .Handle(new SearchPortalAddresses("Muster", null, null, null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        await kit.AddressStore.DidNotReceiveWithAnyArgs().SearchAsync(default, default!, default, default, default);
    }

    [Fact]
    public async Task Search_without_session_is_unauthorized()
    {
        var kit = PortalCatalogTestKit.Anonymous();

        var result = await new SearchPortalAddressesHandler(kit.Guard, kit.AddressStore, kit.Countries)
            .Handle(new SearchPortalAddresses(null, null, null, null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Search_stays_in_the_client_of_the_account_and_limits_the_page()
    {
        // WR-P23, WR-P27: der Lagerkunde kommt aus dem Konto, nie aus der Anfrage; Seiten höchstens 200.
        var kit = new PortalCatalogTestKit(PortalFunctions.AddressesRead);
        var address = kit.Address();
        kit.AddressStore.SearchAsync(kit.ClientId, Arg.Any<PortalAddressFilter>(), 200, 200, Arg.Any<CancellationToken>())
            .Returns(new PortalAddressPage([address], 201));

        var result = await new SearchPortalAddressesHandler(kit.Guard, kit.AddressStore, kit.Countries)
            .Handle(new SearchPortalAddresses("  Muster ", null, "", "Zürich", Page: 2, PageSize: 5000), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.PageSize.Should().Be(PortalCatalogLimits.MaxPageSize);
        result.Value.TotalCount.Should().Be(201);
        result.Value.Items.Should().ContainSingle().Which.CountryName.Should().Be("Schweiz");
        await kit.AddressStore.Received(1).SearchAsync(
            kit.ClientId,
            new PortalAddressFilter("Muster", null, null, "Zürich"),
            200,
            200,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_of_a_foreign_or_unknown_address_is_not_found()
    {
        // WR-P23: fremd und unbekannt sind nicht zu unterscheiden.
        var kit = new PortalCatalogTestKit(PortalFunctions.AddressesRead);
        var id = Guid.Parse("0190b000-0000-7000-8000-0000000000f9");

        var result = await new GetPortalAddressHandler(kit.Guard, kit.AddressStore, kit.Countries).Handle(new GetPortalAddress(id), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        await kit.AddressStore.Received(1).FindAsync(kit.ClientId, id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_makes_an_active_address_with_the_next_number_and_switzerland_as_default()
    {
        // WF-P15: im Original inaktiv angelegt; WR-P25: ohne Land die Schweiz (Original Land 756).
        var kit = new PortalCatalogTestKit(PortalFunctions.AddressesEdit);
        kit.Addresses.NextNumberAsync(kit.ClientId, Arg.Any<CancellationToken>()).Returns(17);
        PortalAddress? added = null;
        kit.Addresses.When(repository => repository.Add(Arg.Any<PortalAddress>())).Do(call => added = call.Arg<PortalAddress>());

        var result = await new CreatePortalAddressHandler(kit.Guard, kit.Addresses, kit.Countries)
            .Handle(new CreatePortalAddress(AddressData()), default);

        result.IsSuccess.Should().BeTrue();
        added.Should().NotBeNull();
        added!.Id.Value.Should().Be(result.Value);
        added.WmsClientId.Should().Be(kit.ClientId);
        added.Number.Should().Be(17);
        added.IsActive.Should().BeTrue();
        added.CountryId.Should().Be(SwitzerlandId);
    }

    [Fact]
    public async Task Create_rejects_an_unknown_country()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.AddressesEdit);

        var result = await new CreatePortalAddressHandler(kit.Guard, kit.Addresses, kit.Countries)
            .Handle(new CreatePortalAddress(AddressData(countryId: Guid.Parse("0190b000-0000-7000-8000-0000000000dd"))), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
        kit.Addresses.DidNotReceive().Add(Arg.Any<PortalAddress>());
    }

    [Fact]
    public async Task Create_needs_the_edit_function()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.AddressesRead);

        var result = await new CreatePortalAddressHandler(kit.Guard, kit.Addresses, kit.Countries)
            .Handle(new CreatePortalAddress(AddressData()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        kit.Addresses.DidNotReceive().Add(Arg.Any<PortalAddress>());
    }

    [Fact]
    public async Task Update_of_a_foreign_address_is_not_found()
    {
        // WR-P23 (S9): das Original ändert jede Adresse, deren Id es bekommt (usp_WEBAPI_ADDR_SaveAddress.sql:158).
        var kit = new PortalCatalogTestKit(PortalFunctions.AddressesEdit);
        var foreign = kit.Address(OtherClientId, "Fremd AG");

        var result = await new UpdatePortalAddressHandler(kit.Guard, kit.Addresses, kit.Countries)
            .Handle(new UpdatePortalAddress(foreign.Id.Value, foreign.Version, AddressData("Neu AG")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        foreign.Name.Should().Be("Fremd AG");
        await kit.Addresses.Received(1).GetAsync(kit.ClientId, foreign.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_of_an_inactive_address_is_not_found_and_changes_nothing()
    {
        // Inaktiv sind die im Altsystem gelöschten Adressen (Übernahme WP6); das Original zeigt nur dbStatus <> 'D'
        // (usp_WEBAPI_ADDR_GetAddress.sql:71), also auch kein Ändern.
        var kit = new PortalCatalogTestKit(PortalFunctions.AddressesEdit);
        var address = kit.Address();
        address.Deactivate();
        kit.Addresses.GetAsync(kit.ClientId, address.Id, Arg.Any<CancellationToken>()).Returns(address);

        var result = await new UpdatePortalAddressHandler(kit.Guard, kit.Addresses, kit.Countries)
            .Handle(new UpdatePortalAddress(address.Id.Value, address.Version, AddressData("Neu AG")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>()
            .Which.Metadata[Helios.Shared.Application.Errors.Error.CodeMetadataKey].Should().Be("warehouse.wms.portal.not_found");
        address.Name.Should().Be("Muster AG");
        address.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Update_with_an_old_version_is_a_conflict()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.AddressesEdit);
        var address = kit.Address();
        kit.Addresses.GetAsync(kit.ClientId, address.Id, Arg.Any<CancellationToken>()).Returns(address);

        var result = await new UpdatePortalAddressHandler(kit.Guard, kit.Addresses, kit.Countries)
            .Handle(new UpdatePortalAddress(address.Id.Value, address.Version + 1, AddressData("Neu AG")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        address.Name.Should().Be("Muster AG");
    }

    [Fact]
    public async Task Update_changes_the_fields_of_the_own_address()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.AddressesEdit);
        var address = kit.Address();
        kit.Addresses.GetAsync(kit.ClientId, address.Id, Arg.Any<CancellationToken>()).Returns(address);

        var result = await new UpdatePortalAddressHandler(kit.Guard, kit.Addresses, kit.Countries)
            .Handle(new UpdatePortalAddress(address.Id.Value, address.Version, AddressData("Neu AG", GermanyId)), default);

        result.IsSuccess.Should().BeTrue();
        address.Name.Should().Be("Neu AG");
        address.CountryId.Should().Be(GermanyId);
    }

    [Fact]
    public async Task Countries_need_only_the_session_and_come_sorted_by_name()
    {
        var kit = new PortalCatalogTestKit();

        var result = await new ListPortalCountriesHandler(kit.Guard, kit.Countries).Handle(new ListPortalCountries(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(country => country.IsoAlpha2).Should().Equal("DE", "CH");
        await kit.Countries.Received(1).ListAsync("fr", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Countries_without_session_are_unauthorized()
    {
        var kit = PortalCatalogTestKit.Anonymous();

        var result = await new ListPortalCountriesHandler(kit.Guard, kit.Countries).Handle(new ListPortalCountries(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public void Address_data_validator_checks_name_email_and_lengths()
    {
        var validator = new PortalAddressDataValidator();

        validator.Validate(AddressData()).IsValid.Should().BeTrue();
        validator.Validate(AddressData(name: " ")).Errors.Should().Contain(error => error.PropertyName == "Name");
        validator.Validate(AddressData(email: "kein-mail")).Errors.Should().Contain(error => error.PropertyName == "Email");
        validator.Validate(AddressData() with { Zip = new string('1', PortalLimits.ZipMaxLength + 1) })
            .Errors.Should().Contain(error => error.PropertyName == "Zip");
        validator.Validate(AddressData() with { BuildingNumber = -1 }).Errors.Should().Contain(error => error.PropertyName == "BuildingNumber");
    }

    [Fact]
    public void Search_validator_limits_page_size_and_search_texts()
    {
        var validator = new SearchPortalAddressesValidator();

        validator.Validate(new SearchPortalAddresses("Muster", null, null, null)).IsValid.Should().BeTrue();
        validator.Validate(new SearchPortalAddresses(null, null, null, null, PageSize: 201)).IsValid.Should().BeFalse();
        validator.Validate(new SearchPortalAddresses(new string('x', PortalCatalogLimits.MaxSearchLength + 1), null, null, null))
            .Errors.Should().ContainSingle().Which.PropertyName.Should().Be("search");
    }
}
