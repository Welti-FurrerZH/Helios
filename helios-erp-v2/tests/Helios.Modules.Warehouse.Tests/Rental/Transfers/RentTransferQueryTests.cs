using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Transfers;
using Helios.Modules.Warehouse.Tests.Rental.Integration;
using Helios.Shared.Application.Errors;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Rental.Transfers.RentTransferKit;

namespace Helios.Modules.Warehouse.Tests.Rental.Transfers;

/// <summary>Listen der Maske (R-60 bis R-62; Paket MT): Kunden, Quell- und Ziel-Dossiers.</summary>
public sealed class RentTransferQueryTests
{
    [Fact]
    public async Task Kunden_nach_Name_sortiert_gesucht_nach_Name_oder_Nummer_und_geblaettert()
    {
        var kit = new RentTransferKit();
        var zeta = Guid.NewGuid();
        var aeby = Guid.NewGuid();
        var deleted = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        kit.Customers[zeta] = new WarehouseCustomer(zeta, 300, "Zeta GmbH", null, true, false);
        kit.Customers[aeby] = new WarehouseCustomer(aeby, 120, "Äby AG", null, false, false);
        kit.Customers[deleted] = new WarehouseCustomer(deleted, 999, "Gelöscht AG", null, true, true);
        kit.Store.ListCustomersAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RentTransferCustomerCount>>(
        [
            new(CustomerId, 4), new(zeta, 1), new(aeby, 2), new(deleted, 1), new(unknown, 7),
        ]));
        var handler = new ListRentTransferCustomersHandler(kit.Store, kit.Names, kit.User);

        var all = await handler.Handle(new ListRentTransferCustomers(null, 1, 50), CancellationToken.None);
        var byName = await handler.Handle(new ListRentTransferCustomers("muster", 1, 50), CancellationToken.None);
        var byNumber = await handler.Handle(new ListRentTransferCustomers("12", 1, 50), CancellationToken.None);
        var second = await handler.Handle(new ListRentTransferCustomers(null, 2, 2), CancellationToken.None);

        all.Value.Items.Select(row => row.Name).Should().Equal(ListRentTransferCustomersHandler.UnknownCustomerName, "Äby AG", "Muster AG", "Zeta GmbH");
        all.Value.TotalCount.Should().Be(4, "gelöschte Kunden fehlen");
        all.Value.Items.Single(row => row.CustomerId == CustomerId).Should().Be(new RentTransferCustomerDto(CustomerId, 4711, "Muster AG", 4));
        byName.Value.Items.Should().ContainSingle().Which.CustomerId.Should().Be(CustomerId);
        byNumber.Value.Items.Select(row => row.CustomerId).Should().Equal(aeby);
        second.Value.Items.Select(row => row.Name).Should().Equal("Muster AG", "Zeta GmbH");
        second.Value.TotalPages.Should().Be(2);
    }

    [Fact]
    public async Task Kunden_zeigen_wie_im_Original_die_Kundenadresse_und_sind_danach_suchbar()
    {
        var kit = new RentTransferKit();
        var twin = Guid.NewGuid();
        var withAddress = Guid.NewGuid();
        var twinAddress = Guid.NewGuid();
        kit.Customers[withAddress] = new WarehouseCustomer(withAddress, 501, "Meier Hans", twinAddress, true, false);
        kit.Customers[twin] = new WarehouseCustomer(twin, 502, "Meier Hans", Guid.NewGuid(), true, false);
        kit.Addresses[twinAddress] = new WarehouseAddress(twinAddress, "Meier Hans Bahnhofstrasse 1 8001 Zürich", "de");
        kit.Store.ListCustomersAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RentTransferCustomerCount>>(
        [
            new(withAddress, 1), new(twin, 2),
        ]));
        var handler = new ListRentTransferCustomersHandler(kit.Store, kit.Names, kit.User);

        var all = await handler.Handle(new ListRentTransferCustomers(null, 1, 50), CancellationToken.None);
        var byStreet = await handler.Handle(new ListRentTransferCustomers("bahnhof", 1, 50), CancellationToken.None);

        all.Value.Items.Select(row => row.Name).Should().Equal("Meier Hans", "Meier Hans Bahnhofstrasse 1 8001 Zürich");
        byStreet.Value.Items.Should().ContainSingle().Which.CustomerId.Should().Be(withAddress);
        await kit.Names.Received(2).GetAddressesAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Quell_Dossiers_nach_Nummer_absteigend_mit_Sachbearbeiter_und_Kunde()
    {
        var kit = new RentTransferKit();
        var older = Guid.NewGuid();
        var deleted = Guid.NewGuid();
        kit.Dossiers[older] = Dossier(older, 2_025_120_001, "Alt", isOpen: false, isLocked: true);
        kit.Dossiers[deleted] = Dossier(deleted, 2_026_990_001, "Weg", isDeleted: true);
        kit.Store.ListSourceDossiersAsync(CustomerId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RentTransferDossierCount>>(
        [
            new(older, 1), new(SourceId, 3), new(deleted, 2), new(Guid.NewGuid(), 5),
        ]));
        var handler = new ListRentTransferSourcesHandler(kit.Store, kit.Names, kit.User);

        var result = await handler.Handle(new ListRentTransferSources(CustomerId), CancellationToken.None);

        result.Value.Select(row => row.DossierId).Should().Equal(SourceId, older);
        result.Value[0].Should().Be(new RentTransferDossierDto(SourceId, SourceNumber, "Umzug Altbau", "Hans Meier", CustomerId, "Muster AG", false, 3));
        result.Value[1].IsLocked.Should().BeTrue("gekennzeichnet; als Quelle trotzdem erlaubt");
    }

    [Fact]
    public async Task Ziel_Dossiers_ohne_die_Quelle_im_Bereich_der_Quelle_gesperrte_gekennzeichnet()
    {
        var kit = new RentTransferKit();
        var locked = Dossier(Guid.NewGuid(), 2_026_010_003, "Inaktiv", isActive: false);
        kit.DossierDirectory.SearchOpenAsync("neu", Department, 1, 50, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RentDossierPage([kit.Dossiers[TargetId], kit.Dossiers[SourceId], locked], 3)));
        var handler = new ListRentTransferTargetsHandler(kit.Names, kit.DossierDirectory, kit.User);

        var result = await handler.Handle(new ListRentTransferTargets(SourceId, " neu ", 1, 50), CancellationToken.None);

        result.Value.Items.Select(row => row.DossierId).Should().Equal(TargetId, locked.Id);
        result.Value.TotalCount.Should().Be(2, "die Quelle fällt weg (Original: auch die Quelle selbst, F-13)");
        result.Value.Items[0].IsLocked.Should().BeFalse();
        result.Value.Items[1].IsLocked.Should().BeTrue();
    }

    [Fact]
    public async Task Ziel_Dossiers_einer_unbekannten_Quelle_sind_nicht_gefunden()
    {
        var kit = new RentTransferKit();
        var handler = new ListRentTransferTargetsHandler(kit.Names, kit.DossierDirectory, kit.User);

        var result = await handler.Handle(new ListRentTransferTargets(Guid.NewGuid(), null, 1, 50), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Die_Listen_verlangen_das_Recht_zum_Oeffnen()
    {
        var kit = new RentTransferKit { User = RentTestUsers.SignedIn(RentalPermissions.OrderEdit) };

        var customers = await new ListRentTransferCustomersHandler(kit.Store, kit.Names, kit.User).Handle(new ListRentTransferCustomers(null, 1, 50), CancellationToken.None);
        var transfer = await new GetRentTransferHandler(kit.Transfers, kit.User).Handle(new GetRentTransfer(Guid.NewGuid()), CancellationToken.None);

        customers.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        transfer.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Ohne_Namen_melden_die_Listen_den_fehlenden_Port()
    {
        var kit = new RentTransferKit();
        kit.Names.IsAvailable.Returns(false);

        var result = await new ListRentTransferSourcesHandler(kit.Store, kit.Names, kit.User).Handle(new ListRentTransferSources(CustomerId), CancellationToken.None);

        RuleOf(result).Should().Be("integration.warehouse_names.unavailable");
    }

    [Fact]
    public void Die_Validierung_begrenzt_Seite_und_Suche()
    {
        new ListRentTransferCustomersValidator().Validate(new ListRentTransferCustomers(new string('x', 101), 0, 500)).Errors.Should().HaveCount(3);
        new ListRentTransferTargetsValidator().Validate(new ListRentTransferTargets(Guid.Empty, null, 1, 101)).Errors.Should().HaveCount(2);
        new TransferRentItemsValidator().Validate(new TransferRentItems(Guid.Empty, Guid.Empty)).Errors.Should().HaveCount(2);
    }
}
