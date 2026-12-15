#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Persistence;

/// <summary>
/// Modell der Tabellen des WMS-Kerns ohne Datenbank (Entwurf «WMS-Kern» 3.3 bis 3.13): Schema, Namen, Indizes mit
/// Filtern, jsonb-Spalten, Altschlüssel und die neuen Spalten der Lagerorte. Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class WmsCoreModelTests
{
    private const int PostgresNameMaxLength = 63;

    private static readonly (Type Type, string Table)[] Tables =
    [
        (typeof(WmsClient), "wms_clients"),
        (typeof(WmsClientBranch), "wms_client_branches"),
        (typeof(WmsItem), "wms_items"),
        (typeof(WmsItemGroup), "wms_item_groups"),
        (typeof(WmsItemCategory), "wms_item_categories"),
        (typeof(WmsManufacturer), "wms_manufacturers"),
        (typeof(WmsItemPicture), "wms_item_pictures"),
        (typeof(WmsFile), "wms_files"),
        (typeof(SerialNumber), "serial_numbers"),
        (typeof(SerialJournalEntry), "serial_number_journal"),
        (typeof(WmsBooking), "wms_bookings"),
        (typeof(WmsRelocation), "wms_relocations"),
        (typeof(WmsOrder), "wms_orders"),
        (typeof(WmsTask), "wms_tasks"),
        (typeof(WmsOrderLine), "wms_order_lines"),
        (typeof(WmsLineType), "wms_line_types"),
        (typeof(WmsTaskDocument), "wms_task_documents"),
        (typeof(WmsPriceModel), "wms_price_models"),
        (typeof(WmsPriceStep), "wms_price_steps"),
        (typeof(WmsPriceStepGroup), "wms_price_step_groups"),
        (typeof(WmsPrice), "wms_prices"),
        (typeof(WmsPriceDistance), "wms_price_distances"),
        (typeof(WmsStockHistoryRun), "wms_stock_history_runs"),
        (typeof(WmsStockHistoryLine), "wms_stock_history_lines"),
        (typeof(WmsUserSetting), "wms_user_settings"),
        (typeof(WmsLegacyKey), "wms_legacy_keys"),
    ];

    private static IModel DesignModel(WarehouseDbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static IEntityType Entity<T>(IModel model) =>
        model.FindEntityType(typeof(T)) ?? throw new InvalidOperationException(typeof(T).Name + " fehlt im Modell.");

    private static IIndex Index(IEntityType entity, params string[] properties) =>
        entity.GetIndexes().Single(index => index.GetDatabaseName() != SerialNumberConfiguration.LookupIndexName
            && index.Properties.Select(p => p.Name).SequenceEqual(properties));

    [Fact]
    public void Tabellen_des_WMS_Kerns_liegen_im_Schema_warehouse()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        foreach (var (type, table) in Tables)
        {
            var entity = model.FindEntityType(type);
            entity.Should().NotBeNull(type.Name + " fehlt im Modell");
            (entity!.GetSchema(), entity.GetTableName()).Should().Be(("warehouse", table));
        }
    }

    [Fact]
    public void Namen_von_Tabellen_Spalten_und_Indizes_passen_in_PostgreSQL()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        foreach (var entity in Tables.Select(entry => model.FindEntityType(entry.Type)!))
        {
            var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
            entity.GetProperties().Select(property => property.GetColumnName(table)!).Should().OnlyContain(name => name.Length <= PostgresNameMaxLength);
            entity.GetIndexes().Select(index => index.GetDatabaseName()!).Should().OnlyContain(name => name.Length <= PostgresNameMaxLength);
            entity.GetForeignKeys().Select(key => key.GetConstraintName()!).Should().OnlyContain(name => name.Length <= PostgresNameMaxLength);
        }
    }

    [Fact]
    public void Lagerkunde_Nummer_eindeutig_Texte_als_jsonb()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var clients = Entity<WmsClient>(model);

        var number = Index(clients, "TenantId", "Number");
        number.IsUnique.Should().BeTrue();
        number.GetFilter().Should().Be("is_deleted = false");
        Index(clients, "TenantId", "CustomerId").IsUnique.Should().BeFalse();
        clients.FindProperty(nameof(WmsClient.Texts))!.GetColumnType().Should().Be("jsonb");
        clients.FindProperty(nameof(WmsClient.Version))!.IsConcurrencyToken.Should().BeTrue();
        Index(Entity<WmsClientBranch>(model), "ClientId", "Number").IsUnique.Should().BeTrue();
    }

    [Fact]
    public void Artikel_Indizes_je_Lagerkunde_und_Uebersetzungen_als_jsonb()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var items = Entity<WmsItem>(model);

        Index(items, "TenantId", "ClientId", "Number").IsUnique.Should().BeFalse("Artikelnummern können im Original doppelt sein; der Handler prüft neue");
        Index(items, "TenantId", "ClientId", "GroupId").Should().NotBeNull();
        Index(items, "TenantId", "ClientId", "CategoryId").Should().NotBeNull();
        var translations = items.FindProperty(nameof(WmsItem.TranslationsJson))!;
        translations.GetColumnName().Should().Be("translations");
        translations.GetColumnType().Should().Be("jsonb");
        items.FindProperty(nameof(WmsItem.Weight))!.GetPrecision().Should().Be(18);
        items.FindProperty(nameof(WmsItem.Weight))!.GetScale().Should().Be(4);
        Index(Entity<WmsItemPicture>(model), "TenantId", "ItemId").Should().NotBeNull();
        Entity<WmsFile>(model).FindProperty(nameof(WmsFile.Sha256))!.GetMaxLength().Should().Be(64);
    }

    [Fact]
    public void Seriennummer_eindeutig_je_Herkunft_nur_fuer_echte_Nummern_Suche_ueber_beide_Arten()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var serials = Entity<SerialNumber>(DesignModel(context));

        var unique = Index(serials, "TenantId", "Origin", "Number");
        unique.IsUnique.Should().BeTrue();
        unique.GetFilter().Should().Be("kind = 1 AND is_deleted = false");
        var lookup = serials.GetIndexes().Single(index => index.GetDatabaseName() == SerialNumberConfiguration.LookupIndexName);
        lookup.Properties.Select(p => p.Name).Should().Equal("TenantId", "Origin", "Number");
        lookup.IsUnique.Should().BeFalse();
        lookup.GetFilter().Should().Be("is_deleted = false");
        Index(serials, "TenantId", "ItemId").IsUnique.Should().BeFalse();
        Index(serials, "LocationId").GetFilter().Should().Be("location_id IS NOT NULL");
        Index(serials, "TenantId", "ClientId", "State").Should().NotBeNull();
        Index(serials, "TenantId", "Origin", "LegacyId").GetFilter().Should().Be("legacy_id IS NOT NULL");
    }

    [Fact]
    public void Journal_nach_Nummer_Zeit_Mietkonto_und_Vorgang()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var journal = Entity<SerialJournalEntry>(DesignModel(context));

        Index(journal, "SerialNumberId", "CreatedAt").Should().NotBeNull();
        Index(journal, "RentAccountLineId").GetFilter().Should().Be("rent_account_line_id IS NOT NULL");
        Index(journal, "BookingId").GetFilter().Should().Be("booking_id IS NOT NULL");
        Index(journal, "TenantId", "Origin", "LegacyId").IsUnique.Should().BeTrue();
        journal.FindProperty("IsDeleted").Should().BeNull("Journalzeilen werden nur angefügt");
    }

    [Fact]
    public void Vorgang_eindeutig_Umlagerung_offen_je_Artikel()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var bookings = Entity<WmsBooking>(model);
        var relocations = Entity<WmsRelocation>(model);

        Index(bookings, "TenantId", "BookingId").IsUnique.Should().BeTrue("eine zweite Übermittlung bucht nicht doppelt");
        bookings.FindProperty(nameof(WmsBooking.ResultJson))!.GetColumnType().Should().Be("jsonb");
        Index(relocations, "TenantId", "State", "ItemId").Should().NotBeNull();
        Index(relocations, "SerialNumberId").GetFilter().Should().Be("state = 1");
    }

    [Fact]
    public void Lagerauftrag_Etappen_und_Zeilen()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var orders = Entity<WmsOrder>(model);
        var tasks = Entity<WmsTask>(model);
        var lines = Entity<WmsOrderLine>(model);

        Index(orders, "TenantId", "OrderId").IsUnique.Should().BeTrue();
        Index(orders, "TenantId", "RequestId").GetFilter().Should().Be("request_id IS NOT NULL");
        Index(tasks, "TenantId", "TaskId").IsUnique.Should().BeTrue();
        Index(tasks, "LockedByUserId").GetFilter().Should().Be("locked_by_user_id IS NOT NULL");
        Index(tasks, "TaskStatusSync").GetFilter().Should().Be("task_status_sync = 1");
        Index(lines, "TaskId", "Sequence").Should().NotBeNull();
        Index(lines, "TenantId", "ItemId", "ProcessingState").Should().NotBeNull();
        lines.FindProperty("Direction").Should().BeNull("die Richtung folgt aus der Zeilenart");
        Index(Entity<WmsLineType>(model), "TenantId", "Number").IsUnique.Should().BeTrue();
        Index(Entity<WmsTaskDocument>(model), "TenantId", "OrderId").Should().NotBeNull();
    }

    [Fact]
    public void Preise_eindeutig_je_Kategorie_Distanz_und_Stufe()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        var prices = Index(Entity<WmsPrice>(model), "ModelId", "CategoryId", "DistanceId", "StepId");
        prices.IsUnique.Should().BeTrue();
        prices.GetFilter().Should().Be("is_deleted = false");
        Index(Entity<WmsPriceModel>(model), "TenantId", "ClientId").Should().NotBeNull();
        Index(Entity<WmsPriceDistance>(model), "TenantId", "ClientId").Should().NotBeNull();
    }

    [Fact]
    public void Historie_ein_Lauf_je_Kunde_und_Tag_Altschluessel_mit_zusammengesetztem_Schluessel()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        Index(Entity<WmsStockHistoryRun>(model), "TenantId", "ClientId", "RunDate").IsUnique.Should().BeTrue();
        Index(Entity<WmsUserSetting>(model), "TenantId", "UserId").IsUnique.Should().BeTrue();
        Entity<WmsLegacyKey>(model).FindPrimaryKey()!.Properties.Select(p => p.Name).Should().Equal("TenantId", "Entity", "LegacyId");
    }

    [Fact]
    public void Altschluessel_eindeutig_je_Mandant_auf_den_uebernommenen_Tabellen()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        foreach (var type in new[]
        {
            typeof(WmsClient), typeof(WmsClientBranch), typeof(WmsItem), typeof(WmsItemGroup), typeof(WmsItemCategory),
            typeof(WmsManufacturer), typeof(WmsItemPicture), typeof(WmsOrder), typeof(WmsTask), typeof(WmsOrderLine),
            typeof(WmsPriceModel), typeof(WmsPriceStep), typeof(WmsPriceStepGroup), typeof(WmsPrice), typeof(WmsPriceDistance),
            typeof(WmsStockHistoryRun),
        })
        {
            var legacy = Index(model.FindEntityType(type)!, "TenantId", "LegacyId");
            legacy.IsUnique.Should().BeTrue(type.Name);
            legacy.GetFilter().Should().Be("legacy_id IS NOT NULL", type.Name);
        }
    }

    [Fact]
    public void Lagerorte_tragen_Kuerzel_Masse_Paletten_und_Kennzeichen()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var locations = Entity<StorageLocation>(DesignModel(context));

        var abbreviation = locations.FindProperty(nameof(StorageLocation.Abbreviation))!;
        abbreviation.GetColumnName().Should().Be("abbreviation");
        abbreviation.GetMaxLength().Should().Be(WmsValues.AbbreviationMaxLength);
        abbreviation.IsNullable.Should().BeFalse();
        foreach (var name in new[] { nameof(StorageLocation.BinLengthCm), nameof(StorageLocation.BinWidthCm), nameof(StorageLocation.BinHeightCm) })
        {
            var dimension = locations.FindProperty(name)!;
            dimension.IsNullable.Should().BeTrue();
            dimension.GetPrecision().Should().Be(10);
            dimension.GetScale().Should().Be(2);
        }

        locations.FindProperty(nameof(StorageLocation.PalletCapacity))!.IsNullable.Should().BeTrue();
        locations.FindProperty(nameof(StorageLocation.IsWmsWarehouse))!.IsNullable.Should().BeFalse();
        var byCode = Index(locations, "TenantId", "ParentId", "Abbreviation");
        byCode.IsUnique.Should().BeFalse("übernommene Kürzel können doppelt sein; die Auflösung meldet «mehrdeutig»");
        byCode.GetFilter().Should().Be("abbreviation <> '' AND is_deleted = false");
    }

    [Fact]
    public void Texte_des_Lagerkunden_ueberstehen_die_Speicherung()
    {
        var texts = new WmsClientTexts(new Dictionary<string, WmsClientTextSet>
        {
            ["de"] = new("Kunde «AG»", "Kopf", "AGB", "Fuss"),
            ["fr"] = new("Client", string.Empty, string.Empty, string.Empty),
        }).Normalize();

        var json = WmsClientTextsConversion.Serialize(texts);
        var back = WmsClientTextsConversion.Deserialize(json);

        back.SameAs(texts).Should().BeTrue();
        WmsClientTextsConversion.Deserialize(null).For("de").Should().Be(WmsClientTextSet.Empty);
        WmsClientTextsConversion.Comparer.Equals(texts, back).Should().BeTrue();
    }

    [Fact]
    public void Grenzen_der_Abfragen()
    {
        WmsModelBuilding.Take(0).Should().Be(1);
        WmsModelBuilding.Take(1_000_000).Should().Be(WmsModelBuilding.MaxTake);
        WmsModelBuilding.InChunks(Enumerable.Range(0, 1001).Append(5)).Select(chunk => chunk.Length).Should().Equal(500, 500, 1);
    }

    [Fact]
    public void Aenderung_eines_nicht_geladenen_Aggregats_wird_abgelehnt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var order = WmsOrder.Create(WmsOrderId.New(), Guid.NewGuid(), WmsClientId.New(), null, WmsOrderSource.Mask, null);

        var act = () => WmsModelBuilding.EnsureTracked(context, order);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Registrierung_loest_Repositories_Leser_Zaehler_und_Ersatz_Ports_auf()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(WarehouseStockModelTests.Tenant));
        var services = new ServiceCollection();
        services.AddSingleton(tenantContext);
        services.AddDbContext<WarehouseDbContext>(options => options.UseNpgsql("Host=localhost;Database=helios_model_only"));
        services.AddWmsFoundation();
        services.AddWmsFoundation();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();
        var resolved = scope.ServiceProvider;

        resolved.GetRequiredService<IWmsClientRepository>().Should().NotBeNull();
        resolved.GetRequiredService<IWmsItemRepository>().Should().NotBeNull();
        resolved.GetRequiredService<ISerialNumberRepository>().Should().NotBeNull();
        resolved.GetRequiredService<IWmsBookingRepository>().Should().NotBeNull();
        resolved.GetRequiredService<IWmsRelocationRepository>().Should().NotBeNull();
        resolved.GetRequiredService<IWmsOrderRepository>().Should().NotBeNull();
        resolved.GetRequiredService<IWmsPriceModelRepository>().Should().NotBeNull();
        resolved.GetRequiredService<IWmsHistoryRepository>().Should().NotBeNull();
        resolved.GetRequiredService<IWmsUserSettingRepository>().Should().NotBeNull();
        resolved.GetRequiredService<IWmsLegacyKeyStore>().Should().NotBeNull();
        resolved.GetRequiredService<IWmsItemReader>().Should().NotBeNull();
        resolved.GetRequiredService<IWmsLocationReader>().Should().NotBeNull();
        resolved.GetRequiredService<IWmsCounter>().Should().NotBeNull();
        resolved.GetRequiredService<IWmsFileStore>().Should().NotBeNull();
        resolved.GetRequiredService<WmsSettings>().Should().BeSameAs(WmsSettings.Default);
        resolved.GetRequiredService<IWmsTaskReleaseHook>().Should().BeOfType<NoWmsTaskReleaseHook>();
        resolved.GetRequiredService<IWmsOrderGateway>().IsAvailable.Should().BeFalse();
        resolved.GetRequiredService<IWmsDossierGateway>().IsAvailable.Should().BeFalse();
        resolved.GetRequiredService<IWmsDocumentArchive>().IsAvailable.Should().BeFalse();
        services.Count(descriptor => descriptor.ServiceType == typeof(IWmsClientRepository)).Should().Be(1);
    }

    [Fact]
    public async Task Etiketten_Zaehler_lehnt_Anzahl_ausserhalb_der_Grenzen_ab()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var counter = new WmsSerialLabelCounter(new WarehouseCounterStore(context));

        foreach (var (client, count, rule) in new[]
        {
            (4711, 0, WmsRuleNames.SerialLabelCount),
            (4711, 1001, WmsRuleNames.SerialLabelCount),
            (0, 1, WmsRuleNames.SerialLabelOverflow),
            (100_000_000, 1, WmsRuleNames.SerialLabelOverflow),
        })
        {
            var act = () => counter.ReserveSerialLabelsAsync(client, count, CancellationToken.None);
            (await act.Should().ThrowAsync<BusinessRuleViolationException>()).Which.Rule.Should().Be(rule);
        }
    }
}
#endif
