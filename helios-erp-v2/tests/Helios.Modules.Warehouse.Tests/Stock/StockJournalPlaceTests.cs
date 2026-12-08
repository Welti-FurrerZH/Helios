#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Helios.Modules.Warehouse.Tests.Stock;

/// <summary>
/// Bereichsfilter des Lagerjournals im Leser (Nachzug zu Lager-Welle W3, LD P1 Variante A): Die Bedingung
/// des Orts gilt für die Orte ODER für die Namen der Lagerhäuser im gespeicherten Pfad. Geprüft wird die
/// Bedingung selbst (im Speicher ausgewertet) und ihr SQL-Text, ohne Datenbank.
/// </summary>
public sealed class StockJournalPlaceTests
{
    private static readonly DateOnly Day = new(2026, 12, 1);

    private static StockMovementFilter Filter(
        IReadOnlyCollection<StorageLocationId>? locationIds = null,
        IReadOnlyCollection<string>? names = null,
        Guid? itemId = null) =>
        new(Day, Day.AddDays(30), null, itemId, null, null, null, locationIds, names);

    private static Func<StockMovement, bool> Compiled(StockMovementFilter filter) =>
        StockJournalReader.PlaceCondition(filter)!.Compile();

    [Fact]
    public void Eine_Bewegung_ohne_Ort_gehoert_ueber_den_Pfad_zum_Lagerhaus()
    {
        var matches = Compiled(Filter(names: ["Lager 1"]));

        matches(Imported(string.Empty, "Lager 1/EG/R1")).Should().BeTrue("Ziel im Lagerhaus");
        matches(Imported("Lager 1/EG/R1", string.Empty)).Should().BeTrue("Quelle im Lagerhaus");
        matches(Imported("Lager 1", string.Empty)).Should().BeTrue("der Pfad ist nur das Lagerhaus");
        matches(Imported(string.Empty, "Lager 1")).Should().BeTrue();
        matches(Imported("Lager 2/EG", "Lager 1/EG")).Should().BeTrue("eine Seite genügt");
        matches(Imported(string.Empty, string.Empty)).Should().BeFalse("ohne Pfad gehört sie zu keinem Lagerhaus");
        matches(Imported("Lager 2/EG", "Lager 3/EG")).Should().BeFalse();
    }

    [Fact]
    public void Ein_Lagerhaus_mit_gleichem_Namensanfang_gehoert_nicht_dazu()
    {
        // «Lager 1» gegen «Lager 10»: Der Name allein oder «Name/», nie nur der Anfang.
        var matches = Compiled(Filter(names: ["Lager 1"]));

        matches(Imported(string.Empty, "Lager 10/EG/R1")).Should().BeFalse();
        matches(Imported("Lager 10", string.Empty)).Should().BeFalse();
        matches(Imported("Lager 1 Nord/EG", string.Empty)).Should().BeFalse();
        matches(Imported("EG/Lager 1/R1", string.Empty)).Should().BeFalse("der Name steht am Anfang des Pfads");
        matches(Imported("lager 1/EG", string.Empty)).Should().BeFalse("genau nach Zeichen");

        var ten = Compiled(Filter(names: ["Lager 10"]));
        ten(Imported(string.Empty, "Lager 10/EG/R1")).Should().BeTrue();
        ten(Imported(string.Empty, "Lager 1/EG/R1")).Should().BeFalse();
        StockMovementFilter.IsUnder("Lager 10/EG", "Lager 1").Should().BeFalse();
        StockMovementFilter.IsUnder("Lager 1/EG", "Lager 1").Should().BeTrue();
        StockMovementFilter.IsUnder("Lager 1", "Lager 1").Should().BeTrue();
        StockMovementFilter.IsUnder(null, "Lager 1").Should().BeFalse();
        StockMovementFilter.IsUnder("Lager 1", string.Empty).Should().BeFalse();
    }

    [Fact]
    public void Orte_und_Namen_gelten_mit_ODER_und_mehrere_Namen_je_fuer_sich()
    {
        var bin = StorageLocationId.New();
        var other = StorageLocationId.New();
        var matches = Compiled(Filter([bin], ["Lager 1", "Halle Zürich"]));

        matches(Booked(bin, "Lager 7/EG/F1")).Should().BeTrue("der Ort gehört zum Bereich, der Pfad nennt ein früheres Lagerhaus");
        matches(Booked(other, "Lager 7/EG/F1")).Should().BeFalse();
        matches(Booked(other, "Halle Zürich/EG/F1")).Should().BeTrue("ein gelöschter oder fremder Ort mit Pfad im Lagerhaus");
        matches(Imported(string.Empty, "Lager 1/EG")).Should().BeTrue();
        matches(Imported(string.Empty, "Halle Zürich 2/EG")).Should().BeFalse();

        var onlyLocations = Compiled(Filter([bin]));
        onlyLocations(Booked(bin, "Lager 7/EG/F1")).Should().BeTrue();
        onlyLocations(Imported(string.Empty, "Lager 1/EG")).Should().BeFalse("ohne Namen bleibt es bei den Orten");
    }

    [Fact]
    public void Ohne_Orte_und_ohne_Namen_gibt_es_keine_Bedingung_und_die_Grenzen_gelten()
    {
        StockJournalReader.PlaceCondition(Filter()).Should().BeNull();
        StockJournalReader.PlaceCondition(Filter([], [])).Should().BeNull();
        StockJournalReader.PlaceCondition(Filter(names: [string.Empty])).Should().BeNull("leere Namen zählen nicht");

        var names = Enumerable.Range(1, StockMovementFilter.MaxWarehouseNames).Select(index => $"Lager {index}").ToList();
        StockJournalReader.PlaceCondition(Filter(names: [.. names, "Lager 1", string.Empty])).Should().NotBeNull("doppelte und leere zählen nicht mit");
        var tooManyNames = () => StockJournalReader.PlaceCondition(Filter(names: [.. names, "eines zu viel"]));
        tooManyNames.Should().Throw<ArgumentException>().WithMessage("*50 Namen*");

        var tooManyLocations = () => StockJournalReader.PlaceCondition(Filter(Enumerable.Range(0, 501).Select(_ => StorageLocationId.New()).ToList()));
        tooManyLocations.Should().Throw<ArgumentException>().WithMessage("*500 Orte*");
    }

    [Fact]
    public void Namen_allein_grenzen_die_Suche_nicht_ein()
    {
        // Für den Pfad gibt es keinen Index: Valuta, Artikel oder Auftrag müssen die Suche eingrenzen.
        var unbounded = new StockMovementFilter(null, null, null, null, null, null, null, null, ["Lager 1"]);

        var ensure = () => StockJournalReader.EnsureBounded(unbounded, WarehouseSettings.Default.MaxListRangeDays);

        ensure.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.ListRangeInvalid);
    }

    [Fact]
    public void Die_Abfrage_setzt_Namen_als_Parameter_und_bleibt_im_Zeitraum_des_Mandanten()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var filter = Filter([StorageLocationId.New()], ["Lager 1", "O'Brien 100%_Halle"]);

        var query = StockJournalReader.ApplyFilter(context.Set<StockMovement>().AsNoTracking(), filter);
        var sql = query.ToQueryString();
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

        where.Should().Contain("tenant_id = @");
        where.Should().Contain("value_date >= @");
        where.Should().Contain("value_date <= @");
        where.Should().Contain("from_location_id");
        where.Should().Contain("to_location_id");
        where.Should().Contain("from_path = @");
        where.Should().Contain("to_path = @");
        where.Should().Contain("from_path LIKE @");
        where.Should().Contain("to_path LIKE @");
        where.Should().Contain(" OR ");
        where.Should().NotContain("Lager 1", "Namen sind Parameter (F-L21)");
        where.Should().NotContain("Brien");
        // Der Anfang des Pfads steht mit maskierten Platzhaltern im Parameter.
        sql.Should().Contain("Lager 1/%");
        sql.Should().Contain(@"100\%\_Halle/%");
        StockJournalReader.Page(query, 0, 50).ToQueryString().Should().Contain("LIMIT @");
    }

    [Fact]
    public void Namen_ohne_Orte_ergeben_nur_die_Bedingung_des_Pfads()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = StockJournalReader.ApplyFilter(context.Set<StockMovement>().AsNoTracking(), Filter([], ["Lager 1"], Guid.NewGuid())).ToQueryString();
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

        where.Should().Contain("item_id = @");
        where.Should().Contain("from_path LIKE @");
        where.Should().NotContain("from_location_id");
        where.Should().NotContain("to_location_id");
    }

    [Fact]
    public void Das_Modell_fuehrt_Versuchszaehler_Zeitpunkt_und_den_Index_der_Warteschlange()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var movements = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(StockMovement))!;
        var table = StoreObjectIdentifier.Table(movements.GetTableName()!, movements.GetSchema());

        var attempts = movements.FindProperty(nameof(StockMovement.SyncAttempts))!;
        attempts.GetColumnName(table).Should().Be("sync_attempts");
        attempts.IsNullable.Should().BeFalse();
        attempts.GetDefaultValue().Should().Be(0);
        var last = movements.FindProperty(nameof(StockMovement.LastSyncAttemptAt))!;
        last.GetColumnName(table).Should().Be("last_sync_attempt_at");
        last.IsNullable.Should().BeTrue();

        var queue = movements.GetIndexes().Single(index =>
            index.Properties.Select(property => property.Name).SequenceEqual(["OrderSync", "SyncAttempts", "BookedAt"]));
        queue.GetFilter().Should().Be("order_sync = 1");
        queue.GetDatabaseName().Should().Be("ix_stock_movements_order_sync_sync_attempts_booked_at");
        movements.GetIndexes().Should().Contain(index =>
            index.Properties.Select(property => property.Name).SequenceEqual(new[] { "OrderSync", "BookedAt" }), "der Index der ältesten offenen bleibt");
    }

    private static StockMovement Imported(string fromPath, string toPath) =>
        Record(StockMovementKind.Transfer, null, fromPath, null, toPath, StockMovementOrigin.Migration);

    private static StockMovement Booked(StorageLocationId target, string toPath) =>
        Record(StockMovementKind.Inbound, null, string.Empty, target, toPath, StockMovementOrigin.Mask);

    private static StockMovement Record(
        StockMovementKind kind,
        StorageLocationId? from,
        string fromPath,
        StorageLocationId? to,
        string toPath,
        StockMovementOrigin origin) =>
        StockMovement.Record(
            StockMovementId.New(),
            new StockMovementDraft(
                Guid.NewGuid(),
                1,
                kind,
                Guid.NewGuid(),
                1m,
                from,
                fromPath,
                to,
                toPath,
                Day,
                null,
                null,
                null,
                null,
                null,
                false,
                origin,
                null,
                "Test",
                false),
            new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero),
            origin == StockMovementOrigin.Migration ? 4711 : null);
}
#endif
