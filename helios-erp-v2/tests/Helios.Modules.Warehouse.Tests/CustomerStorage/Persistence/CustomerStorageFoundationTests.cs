#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Shared.Application.Business;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.CustomerStorage.Domain.StorageSamples;
using RentSamples = Helios.Modules.Warehouse.Tests.Rental.Domain.RentSamples;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Persistence;

/// <summary>
/// <c>AddCustomerStorageFoundation</c>, Ersatz-Ports P-W1 und P-W4, Belegung (R-KL-19), Nummernvergabe und das
/// Verhalten der Repositories mit der Arbeitseinheit – ohne Datenbank.
/// </summary>
public sealed class CustomerStorageFoundationTests
{
    private static ServiceProvider Provider()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(WarehouseStockModelTests.Tenant));

        var services = new ServiceCollection();
        services.AddSingleton(tenantContext);
        services.AddSingleton(Substitute.For<ICurrentUser>());
        services.AddSingleton(Substitute.For<IDateTimeProvider>());
        services.AddDbContext<WarehouseDbContext>(options => options.UseNpgsql("Host=localhost;Database=helios_model_only"));
        services.AddWarehouseStockPersistence();
        services.AddRentalPersistence();
        services.AddCustomerStorageFoundation();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static (CustomerGoodRepository Repository, WarehouseDbContext Context) Repository()
    {
        var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var user = Substitute.For<ICurrentUser>();
        user.UserName.Returns("tester");
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(Now.ToUniversalTime());
        return (new CustomerGoodRepository(context, user, clock), context);
    }

    [Fact]
    public void Registriert_Repositories_Nummern_Orte_Belegung_und_die_Ersatz_Ports()
    {
        using var provider = Provider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        services.GetRequiredService<ICustomerGoodRepository>().Should().BeOfType<CustomerGoodRepository>();
        services.GetRequiredService<IGoodsJournalRepository>().Should().BeOfType<GoodsJournalRepository>();
        services.GetRequiredService<ICustomerStoragePositionRepository>().Should().BeOfType<CustomerStoragePositionRepository>();
        services.GetRequiredService<IGoodsNumberAllocator>().Should().BeOfType<GoodsNumberAllocator>();
        services.GetRequiredService<IOccupancyWriter>().Should().BeOfType<OccupancyWriter>();
        services.GetRequiredService<IStorageLocations>().Should().BeSameAs(services.GetRequiredService<IStorageLocations>(), "ein Baum je Anfrage");
        services.GetRequiredService<ICustomerStorageOrderDirectory>().IsAvailable.Should().BeFalse();
        services.GetRequiredService<ICustomerStorageInvoiceLookup>().IsAvailable.Should().BeFalse();
    }

    [Fact]
    public void Zweiter_Aufruf_aendert_nichts_und_Adapter_des_Hosts_bleiben()
    {
        var orders = Substitute.For<ICustomerStorageOrderDirectory>();
        var services = new ServiceCollection()
            .AddScoped(_ => orders)
            .AddCustomerStorageFoundation()
            .AddCustomerStorageFoundation()
            .AddWarehouseStockPersistence();

        services.Count(descriptor => descriptor.ServiceType == typeof(ICustomerGoodRepository)).Should().Be(1);
        services.Count(descriptor => descriptor.ServiceType == typeof(WarehouseCounterStore)).Should().Be(1);
        services.Count(descriptor => descriptor.ServiceType == typeof(ICustomerStorageOrderDirectory)).Should().Be(1);
    }

    [Fact]
    public async Task Ersatz_Ports_melden_nicht_verfuegbar_und_lesen_leer()
    {
        var orders = new UnavailableCustomerStorageOrderDirectory();
        var invoices = new UnavailableCustomerStorageInvoiceLookup();
        var criteria = new StorageRentOrderCriteria(null, null, null, null, null, null, null, null, null, null, null, null);

        var search = await orders.SearchRentOrdersAsync(criteria, 1, 25, CancellationToken.None);
        var lookup = await invoices.FindDossierIdsByInvoiceNumberAsync(1, 2, 10, CancellationToken.None);

        search.IsFailed.Should().BeTrue();
        search.Errors.Single().Message.Should().Be(IntegrationErrors.Unavailable("customer_storage_order_directory").Message);
        lookup.IsFailed.Should().BeTrue();
        lookup.Errors.Single().Message.Should().Be(IntegrationErrors.Unavailable("customer_storage_invoice_lookup").Message);
        (await orders.GetRentOrdersAsync([Guid.NewGuid()], CancellationToken.None)).Should().BeEmpty();
        (await orders.ListRentPositionsAsync([Guid.NewGuid()], CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public void Belegung_je_Gut_am_Ort_mit_Auftrag_und_Artikel_der_Zeile_R_KL_19()
    {
        var itemId = Guid.NewGuid();
        var first = StoredGood(quantity: 10m);
        first.Remove(4m);
        var second = NewGood(quantity: 3m, uniqueNumber: 1002, label: 5);
        second.Place(LocationA, OtherLine, Day);
        var elsewhere = StoredGood(quantity: 1m, location: LocationB);
        var legacy = CustomerGood.Import(new CustomerGoodImportData
        {
            CustomerId = OtherCustomerId,
            UniqueNumber = 77,
            LabelNumber = 30,
            LegacyId = 4242,
            Quantity = 1m,
            ReturnedQuantity = 3m,
            LocationId = LocationA,
        });
        var facts = new Dictionary<RentAccountLineId, StorageLineFacts>
        {
            [Line] = new(Line, OrderId, 4711, itemId),
        };

        var entries = OccupancyWriter.Build(LocationA, [first, second, elsewhere, legacy], facts);

        entries.Should().HaveCount(3);
        entries.Should().OnlyContain(entry => entry.LocationId == LocationA && entry.Source == LocationOccupancy.SourceCustomerStorage);
        entries.Select(entry => entry.Quantity).Should().Equal(3m, 6m, 0m);
        var stored = entries[1];
        stored.CustomerId.Should().Be(CustomerId);
        stored.OrderId.Should().Be(OrderId);
        stored.OrderNumber.Should().Be(4711);
        stored.ItemId.Should().Be(itemId);
        entries[0].OrderId.Should().BeNull("die Zeile ist unbekannt");
        entries[2].LegacyGoodsId.Should().Be(4242);
        entries[2].CustomerId.Should().Be(OtherCustomerId);
    }

    [Fact]
    public async Task Repository_findet_neue_Gueter_der_Arbeitseinheit_und_loescht_weich()
    {
        var (repository, context) = Repository();
        using (context)
        {
            var good = NewGood();
            await repository.AddAsync(good);

            (await repository.GetByIdAsync(good.Id)).Should().BeSameAs(good);
            (await repository.ExistsAsync(good.Id)).Should().BeTrue();
            (await repository.LabelInUseAsync(CustomerId, 12, null)).Should().BeTrue("das neue Gut trägt die Nummer schon");

            repository.Remove(good);

            good.IsDeleted.Should().BeTrue();
            good.DeletedBy.Should().Be("tester");
            good.DeletedAt.Should().Be(Now.ToUniversalTime());
        }
    }

    [Fact]
    public void Das_Gueterjournal_wird_nie_geloescht()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var repository = new GoodsJournalRepository(context);
        var good = StoredGood();
        var entry = GoodsJournalEntry.Record(good, null, good.Remove(1m), "Auslagerung: Sofa", Day, Now, null);

        var remove = () => repository.Remove(entry);

        remove.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task Nummernvergabe_prueft_Anzahl_Kunde_und_Mandant_vor_dem_Zaehler()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        using var withoutTenant = WarehouseStockModelTests.CreateContext();
        var allocator = new GoodsNumberAllocator(context, new WarehouseCounterStore(context));
        var noTenant = new GoodsNumberAllocator(withoutTenant, new WarehouseCounterStore(withoutTenant));

        var none = () => allocator.NextUniqueNumbersAsync(0);
        var tooMany = () => allocator.NextLabelNumbersAsync(CustomerId, false, CustomerStorageValues.MaxNewGoods + 1);
        var withoutCustomer = () => allocator.NextLabelNumbersAsync(Guid.Empty, true, 1);
        var tenantMissing = () => noTenant.NextUniqueNumbersAsync(1);

        (await none.Should().ThrowAsync<BusinessRuleViolationException>()).Which.Rule.Should().Be(CustomerStorageRuleNames.CountInvalid);
        (await tooMany.Should().ThrowAsync<BusinessRuleViolationException>()).Which.Rule.Should().Be(CustomerStorageRuleNames.CountInvalid);
        (await withoutCustomer.Should().ThrowAsync<BusinessRuleViolationException>()).Which.Rule.Should().Be(CustomerStorageRuleNames.CustomerRequired);
        await tenantMissing.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Belegung_ohne_Orte_liest_und_schreibt_nichts()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var goods = Substitute.For<ICustomerGoodRepository>();
        var occupancies = Substitute.For<ILocationOccupancyRepository>();
        var writer = new OccupancyWriter(context, goods, occupancies);

        await writer.ReplaceAsync([StorageLocationId.Empty]);

        await goods.DidNotReceiveWithAnyArgs().ListStoredAtAsync(default!, default);
        await occupancies.DidNotReceiveWithAnyArgs().ReplaceAsync(default, default!, default);
    }

    [Fact]
    public async Task Belegung_ersetzt_jeden_Ort_einmal_auch_den_leeren_alten_Ort()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var line = RentAccountLine.Create(RentAccountId.New(), RentSamples.Reference(), RentSamples.WarehouseRentItem(), Now);
        context.Set<RentAccountLine>().Attach(line);
        var moved = NewGood(quantity: 2m);
        moved.Place(LocationA, line.Id, Day);
        moved.Place(LocationB, line.Id, Day);
        var goods = Substitute.For<ICustomerGoodRepository>();
        goods.ListStoredAtAsync(Arg.Any<IReadOnlyCollection<StorageLocationId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<CustomerGood>>([moved]));
        var occupancies = Substitute.For<ILocationOccupancyRepository>();
        var writer = new OccupancyWriter(context, goods, occupancies);

        await writer.ReplaceAsync([LocationA, LocationB, LocationA]);

        await occupancies.Received(1).ReplaceAsync(LocationA, Arg.Is<IReadOnlyList<LocationOccupancy>>(list => list.Count == 0), Arg.Any<CancellationToken>());
        await occupancies.Received(1).ReplaceAsync(
            LocationB,
            Arg.Is<IReadOnlyList<LocationOccupancy>>(list => list.Count == 1 && list[0].OrderNumber == 4711 && list[0].Quantity == 2m),
            Arg.Any<CancellationToken>());
    }
}
#endif
