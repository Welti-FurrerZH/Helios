#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Rental.Integration;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Integration;

/// <summary>
/// Übersetzung der Abfragen der Lesesicht (ohne Datenbank): Jede Abfrage ist begrenzt, gilt für den Mandanten,
/// übergeht gelöschte Zeilen und trägt die Bedingungen der Indizes aus Entwurf «Mietkonto» 3.6.
/// </summary>
public sealed class RentIntegrationReadStoreTests
{
    private static readonly Guid Tenant = Guid.Parse("7e7e7e7e-0000-0000-0000-000000000001");

    [Fact]
    public void Offene_Mietmengen_je_Auftrag_ueber_den_Auftrag_und_nur_Konten_der_Art_Miete()
    {
        var sql = Sql(store => store.OpenRentQuantitiesQuery(Guid.NewGuid()));

        sql.Should().Contain("order_id = @").And.Contain("quantity <> ").And.Contain("INNER JOIN").And.Contain("FROM warehouse.rent_accounts").And.Contain("LIMIT");
        sql.Should().Contain("kind = 1");
    }

    [Fact]
    public void Wiederholte_Bewegung_ueber_den_gefilterten_Index_der_Bewegung()
    {
        var sql = Sql(store => store.MovementLinesQuery([Guid.NewGuid(), Guid.NewGuid()]));

        sql.Should().Contain("warehouse.rent_journal_entries").And.Contain("movement_id IS NOT NULL").And.Contain("ANY").And.Contain("LIMIT");
    }

    [Fact]
    public void Ziel_einer_Lieferung_ueber_Etappe_und_Artikel()
    {
        var sql = Sql(store => store.OpenDeliveryLineQuery(RentAccountId.New(), Guid.NewGuid(), Guid.NewGuid()));

        sql.Should().Contain("task_id = @").And.Contain("item_id = @").And.Contain("account_id = @").And.Contain("is_closed").And.Contain("DESC");
    }

    [Fact]
    public void Periodenquelle_ueber_Auftraege_und_Journal_der_Positionen()
    {
        var lines = Sql(store => store.PeriodLinesQuery([Guid.NewGuid()]));
        var movements = Sql(store => store.PeriodMovementsQuery([RentAccountLineId.New()]));

        lines.Should().Contain("order_id = ANY").And.Contain("is_closed").And.Contain("LIMIT").And.Contain("fixed_price_per_period");
        movements.Should().Contain("line_id = ANY").And.Contain("ORDER BY").And.Contain("LIMIT");
    }

    [Fact]
    public void Dossier_Auftrag_und_Artikel_ueber_ihre_Indizes()
    {
        Sql(store => store.OpenRentItemsQuery([Guid.NewGuid()])).Should().Contain("order_id = ANY").And.Contain("quantity <> ").And.Contain("is_warehouse_rent");
        Sql(store => store.OpenGoodsQuery(Guid.NewGuid())).Should().Contain("order_id = @").And.Contain("quantity <> ");
        Sql(store => store.BalancesByItemQuery([Guid.NewGuid()])).Should().Contain("item_id = ANY").And.Contain("GROUP BY").And.Contain("sum(");
    }

    [Fact]
    public void Nachtlaeufe_tragen_die_Bedingungen_der_gefilterten_Indizes()
    {
        var autoClose = Sql(store => store.AutoCloseCandidatesQuery(500));
        var history = Sql(store => store.HistoryBalanceQuery(500));
        var sales = Sql(store => store.HistorySalesQuery(500));

        autoClose.Should().Contain("position_id IS NOT NULL").And.Contain("item_group_type_number = 3").And.Contain("has_serial_numbers")
            .And.Contain("quantity <> ").And.Contain("LIMIT");
        history.Should().Contain("position_id IS NOT NULL").And.Contain("item_group_type_number = 3").And.Contain("is_closed")
            .And.Contain("INNER JOIN").And.Contain("FROM warehouse.rent_accounts").And.Contain("LIMIT");
        sales.Should().Contain("is_recorded_in_history").And.Contain("kind").And.Contain("INNER JOIN").And.Contain("FROM warehouse.rent_account_lines").And.Contain("LIMIT");
    }

    [Fact]
    public void Jede_Abfrage_gilt_nur_fuer_den_Mandanten_und_nicht_geloeschte_Zeilen()
    {
        var all = new[]
        {
            Sql(store => store.OpenRentQuantitiesQuery(Guid.NewGuid())),
            Sql(store => store.MovementLinesQuery([Guid.NewGuid()])),
            Sql(store => store.PeriodLinesQuery([Guid.NewGuid()])),
            Sql(store => store.AutoCloseCandidatesQuery(1)),
            Sql(store => store.HistorySalesQuery(1)),
        };

        all.Should().OnlyContain(sql => sql.Contains("tenant_id = @", StringComparison.Ordinal) && sql.Contains("is_deleted", StringComparison.Ordinal));
    }

    private static string Sql<T>(Func<RentIntegrationReadStore, IQueryable<T>> query)
    {
        using var context = CreateContext();
        return query(new RentIntegrationReadStore(context)).ToQueryString();
    }

    private static WarehouseDbContext CreateContext()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(Tenant));
        var options = new DbContextOptionsBuilder<WarehouseDbContext>()
            .UseNpgsql("Host=localhost;Database=helios_model_only")
            .Options;
        return new WarehouseDbContext(options, tenantContext);
    }
}
#endif
