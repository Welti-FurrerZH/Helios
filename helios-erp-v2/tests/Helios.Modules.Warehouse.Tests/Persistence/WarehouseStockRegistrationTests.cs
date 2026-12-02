#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Counters;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Persistence;

/// <summary>Registrierung des Lagerkerns, Zähler (Gesamtplan 3.3) und Grenzen der Repositories ohne Datenbank.</summary>
public sealed class WarehouseStockRegistrationTests
{
    private static ServiceProvider Provider(bool twice = false)
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(WarehouseStockModelTests.Tenant));

        var services = new ServiceCollection();
        services.AddSingleton(tenantContext);
        services.AddDbContext<WarehouseDbContext>(options => options.UseNpgsql("Host=localhost;Database=helios_model_only"));
        services.AddWarehouseStockPersistence();
        if (twice)
        {
            services.AddWarehouseStockPersistence();
        }

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    [Fact]
    public void Repositories_Leser_und_Zaehler_lassen_sich_aufloesen_die_Ports_sind_ersetzt_durch_Ersatz()
    {
        using var provider = Provider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;

        services.GetRequiredService<IStorageLocationRepository>().Should().NotBeNull();
        services.GetRequiredService<IWarehouseTreeReader>().Should().NotBeNull();
        services.GetRequiredService<IStockRepository>().Should().NotBeNull();
        services.GetRequiredService<IStockJournalReader>().Should().NotBeNull();
        services.GetRequiredService<IInventoryRunRepository>().Should().NotBeNull();
        services.GetRequiredService<ILocationOccupancyRepository>().Should().NotBeNull();
        services.GetRequiredService<IWarehouseCounter>().Should().NotBeNull();
        services.GetRequiredService<WarehouseSettings>().Should().BeSameAs(WarehouseSettings.Default);

        services.GetRequiredService<IWarehouseNames>().Should().BeOfType<UnavailableWarehouseNames>();
        services.GetRequiredService<IWarehouseItemCatalog>().Should().BeOfType<UnavailableWarehouseItemCatalog>();
        services.GetRequiredService<IWarehousePrintLayoutSource>().Should().BeOfType<UnavailableWarehousePrintLayoutSource>();
        services.GetRequiredService<IWarehouseOrderGateway>().Should().BeOfType<UnavailableWarehouseOrderGateway>();
        services.GetRequiredService<IWarehouseDemandSource>().Should().BeOfType<UnavailableWarehouseDemandSource>();
    }

    [Fact]
    public void Zweiter_Aufruf_aendert_nichts_und_ein_Adapter_davor_bleibt()
    {
        var services = new ServiceCollection();
        services.AddScoped<IWarehouseNames, FixedNames>();
        services.AddWarehouseStockPersistence();
        services.AddWarehouseStockPersistence();

        services.Count(descriptor => descriptor.ServiceType == typeof(IStockRepository)).Should().Be(1);
        services.Count(descriptor => descriptor.ServiceType == typeof(WarehouseSettings)).Should().Be(1);
        services.Single(descriptor => descriptor.ServiceType == typeof(IWarehouseNames)).ImplementationType.Should().Be(typeof(FixedNames));
        using var provider = Provider(twice: true);
        provider.GetRequiredService<WarehouseSettings>().Should().NotBeNull();
    }

    [Fact]
    public void Zaehler_vergibt_mit_einer_Anweisung_ohne_Sperre()
    {
        var sql = WarehouseCounterStore.Sql;

        sql.Should().StartWith("INSERT INTO warehouse.warehouse_counters AS c (tenant_id, \"key\", \"value\")");
        sql.Should().Contain("VALUES ({0}, {1}, GREATEST({2}, 0) + {3})");
        sql.Should().Contain("ON CONFLICT (tenant_id, \"key\") DO UPDATE SET \"value\" = GREATEST(c.\"value\", {2}) + {3}");
        sql.Should().EndWith("RETURNING c.\"value\" - {3} + 1 AS \"Value\"");
        sql.Should().NotContain("{4}", "Tabellen- und Spaltennamen stehen fest, Werte sind Parameter");
    }

    [Theory]
    [InlineData("", 0L, 1)]
    [InlineData("inventory-number", -1L, 1)]
    [InlineData("inventory-number", 0L, 0)]
    [InlineData("inventory-number", 0L, 10_001)]
    public async Task Zaehler_prueft_Schluessel_Untergrenze_und_Anzahl(string key, long floor, int count)
    {
        await using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var store = new WarehouseCounterStore(context);

        var reserve = () => store.ReserveAsync(key, floor, count, CancellationToken.None);

        await reserve.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Zaehler_ohne_Mandant_und_mit_zu_langem_Schluessel_vergibt_nichts()
    {
        await using var withoutTenant = WarehouseStockModelTests.CreateContext();
        var store = new WarehouseCounterStore(withoutTenant);

        var reserve = () => store.ReserveAsync(WarehouseCounterKeys.InventoryNumber, 0, 1, CancellationToken.None);
        await reserve.Should().ThrowAsync<InvalidOperationException>();

        var inventory = () => new WarehouseInventoryCounter(withoutTenant, store).NextInventoryNumberAsync();
        await inventory.Should().ThrowAsync<InvalidOperationException>();

        await using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var tooLong = () => new WarehouseCounterStore(context).ReserveAsync(new string('k', WarehouseCounterKeys.MaxLength + 1), 0, 1, CancellationToken.None);
        await tooLong.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Repositories_pruefen_ihre_Grenzen_bevor_sie_lesen()
    {
        await using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var containers = () => new StorageLocationRepository(context).ListContainersAsync(StorageLocationKind.Bin, null, 0, 10);
        await containers.Should().ThrowAsync<ArgumentOutOfRangeException>("nur Container und Liftvans");
        var bigPage = () => new StorageLocationRepository(context).ListContainersAsync(StorageLocationKind.Container, null, 0, 501);
        await bigPage.Should().ThrowAsync<ArgumentOutOfRangeException>();

        var pending = () => new StockRepository(context).ListPendingSyncAsync(501);
        await pending.Should().ThrowAsync<ArgumentOutOfRangeException>();
        var journal = () => new StockJournalReader(context, WarehouseSettings.Default).SearchAsync(new StockMovementFilter(null, null, null, null, null, null, null, null), 0, 5001);
        await journal.Should().ThrowAsync<ArgumentOutOfRangeException>();
        var runs = () => new InventoryRunRepository(context).SearchAsync(new InventorySearch(null, null, null, null), 0, 0);
        await runs.Should().ThrowAsync<ArgumentOutOfRangeException>();

        var location = StorageLocationId.New();
        var foreign = LocationOccupancy.Create(Guid.NewGuid(), StorageLocationId.New(), null, null, null, null, 1m, LocationOccupancy.SourceCustomerStorage);
        var replace = () => new LocationOccupancyRepository(context).ReplaceAsync(location, [foreign]);
        await replace.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Mehr_Belegungen_eines_Orts_als_erlaubt_scheitern_statt_gekuerzt_zu_werden()
    {
        await using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var location = StorageLocationId.New();
        var entries = Enumerable.Range(0, LocationOccupancyRepository.MaxPerLocation + 1)
            .Select(_ => Occupancy(location))
            .ToList();

        var replace = () => new LocationOccupancyRepository(context).ReplaceAsync(location, entries);

        await replace.Should().ThrowAsync<InvalidOperationException>();
        context.ChangeTracker.Entries<LocationOccupancy>().Should().BeEmpty("nichts wird halb ersetzt");
        LocationOccupancyRepository.EnsureWithinLimit(LocationOccupancyRepository.MaxPerLocation, location);
        var over = () => LocationOccupancyRepository.EnsureWithinLimit(LocationOccupancyRepository.MaxPerLocation + 1, location);
        over.Should().Throw<InvalidOperationException>("auch mehr gespeicherte Zeilen als die Grenze bleiben nicht still stehen");
    }

    [Fact]
    public void Zweimal_ersetzen_vor_dem_Speichern_ersetzt_auch_die_Eintraege_des_ersten_Aufrufs()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var repository = new LocationOccupancyRepository(context);
        var location = StorageLocationId.New();
        var stored = Occupancy(location, legacyGoodsId: 7);
        context.Attach(stored);
        var elsewhere = Occupancy(StorageLocationId.New());
        context.Add(elsewhere);

        repository.Apply(location, [stored], [Occupancy(location, legacyGoodsId: 8), Occupancy(location)]);
        var second = Occupancy(location, legacyGoodsId: 8);
        repository.Apply(location, [stored], [second]);

        context.Entry(stored).State.Should().Be(EntityState.Deleted);
        var added = context.ChangeTracker.Entries<LocationOccupancy>()
            .Where(entry => entry.State == EntityState.Added)
            .Select(entry => entry.Entity)
            .ToList();
        added.Should().HaveCount(2, "die Einträge des ersten Aufrufs würden sonst doppelt gespeichert");
        added.Should().Contain(second).And.Contain(elsewhere, "ein anderer Ort bleibt");
    }

    [Fact]
    public void Nur_ein_leerer_Bestand_wird_entfernt_R_L23()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var balance = StockBalance.Open(StockBalanceId.New(), StorageLocationId.New(), Guid.NewGuid(), 2m, DateTimeOffset.UtcNow);

        var remove = () => new StockRepository(context).Remove(balance);

        remove.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.StockQuantityInvalid);
    }

    private static LocationOccupancy Occupancy(StorageLocationId location, int? legacyGoodsId = null) =>
        LocationOccupancy.Create(Guid.NewGuid(), location, Guid.NewGuid(), null, null, null, 1m, LocationOccupancy.SourceCustomerStorage, legacyGoodsId);

    private sealed class FixedNames : IWarehouseNames
    {
        private readonly UnavailableWarehouseNames _inner = new();

        public bool IsAvailable => true;

        public Task<IReadOnlyList<WarehouseCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken) =>
            _inner.GetCustomersAsync(customerIds, cancellationToken);

        public Task<IReadOnlyList<WarehouseAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken) =>
            _inner.GetAddressesAsync(addressIds, cancellationToken);

        public Task<IReadOnlyList<WarehouseDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken) =>
            _inner.GetDossiersAsync(dossierIds, cancellationToken);

        public Task<Guid?> GetUserDepartmentIdAsync(Guid userId, CancellationToken cancellationToken) =>
            _inner.GetUserDepartmentIdAsync(userId, cancellationToken);

        public Task<IReadOnlyList<WarehouseUserName>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            _inner.GetUsersAsync(userIds, cancellationToken);

        public Task<IReadOnlyList<WarehouseDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken) =>
            _inner.GetDepartmentsAsync(cancellationToken);
    }
}
#endif
