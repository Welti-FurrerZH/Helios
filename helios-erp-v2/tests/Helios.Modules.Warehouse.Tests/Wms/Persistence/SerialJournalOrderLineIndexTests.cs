#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Helios.Modules.Warehouse.Tests.Wms.Persistence;

/// <summary>
/// Index der Journalzeilen der Seriennummern je Kundenartikel-Zeile für die Liste L12 «Artikel – Serien-Nr Auslagerung»
/// (Abgleich T2, Nachzug W6): Modell ohne Datenbank, eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class SerialJournalOrderLineIndexTests
{
    [Fact]
    public void Journal_je_Mandant_und_Kundenartikel_Zeile_nur_mit_Zeile()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var journal = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(SerialJournalEntry))!;

        var index = journal.GetIndexes().Single(candidate => candidate.Properties.Select(property => property.Name).SequenceEqual(["TenantId", "OrderLineId"]));

        index.GetDatabaseName().Should().Be(SerialJournalEntryConfiguration.OrderLineIndexName);
        index.GetDatabaseName()!.Length.Should().BeLessThanOrEqualTo(63);
        index.GetFilter().Should().Be("order_line_id IS NOT NULL");
        index.IsUnique.Should().BeFalse("eine Zeile hat viele Seriennummern und Bewegungen");
        index.Properties.Select(property => property.GetColumnName()).Should().Equal("tenant_id", "order_line_id");
    }

    [Fact]
    public void Abfrage_der_Liste_nach_Kundenartikel_Zeilen_trifft_die_Spalten_des_Index()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        Guid? lineId = Guid.NewGuid();
        var lineIds = new[] { lineId };

        var sql = context.Set<SerialJournalEntry>()
            .AsNoTracking()
            .Where(entry => lineIds.Contains(entry.OrderLineId))
            .ToQueryString();

        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];
        where.Should().Contain("tenant_id = @");
        where.Should().Contain("order_line_id");
    }
}
#endif
