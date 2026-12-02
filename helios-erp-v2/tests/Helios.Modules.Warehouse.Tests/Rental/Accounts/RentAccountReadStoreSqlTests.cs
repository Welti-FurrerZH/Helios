#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Rental.Accounts;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Rental.Accounts;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Accounts;

/// <summary>
/// Übersetzung der Abfragen der Maske «Mietkonto» ohne Datenbank (eine Verbindung wird nie geöffnet): Mandant,
/// Kontoart «Miete», nicht gelöschte Aufträge, Artikel der Art 3 oder 9, Saldo-Status je Position, Gruppen je
/// Konto, Auftrag und Artikel, Sortierung und Begrenzung.
/// </summary>
public sealed class RentAccountReadStoreSqlTests
{
    private static readonly Guid Tenant = Guid.Parse("7e7e7e7e-0000-0000-0000-00000000004d");

    [Fact]
    public void Suche_nur_Mietkonten_nicht_geloeschter_Auftraege_mit_Artikeln_der_Art_3_oder_9_R20()
    {
        var sql = Sql(store => store.SearchPageQuery(Filter(RentBalanceFilter.All), 1, 50));
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

        sql.Should().Contain("FROM warehouse.rent_account_lines").And.Contain("INNER JOIN").And.Contain("warehouse.rent_accounts");
        where.Should().Contain("kind = 1").And.Contain("is_order_deleted").And.Contain("item_group_type_number IN (3, 9)");
        where.Should().Contain("tenant_id = @");
        where.Should().NotContain("returned_quantity", "Saldo-Status 3 «alle» schränkt nicht ein");
    }

    [Fact]
    public void Vorgabe_offene_Konti_filtert_je_Position_ueber_den_gefilterten_Index_F01_R23()
    {
        var open = Sql(store => store.SearchPageQuery(Filter(RentBalanceFilter.Open), 1, 50));
        var settled = Sql(store => store.SearchPageQuery(Filter(RentBalanceFilter.Settled), 1, 50));

        open.Should().MatchRegex(@"quantity <> \w+\.returned_quantity");
        settled.Should().MatchRegex(@"quantity = \w+\.returned_quantity");
    }

    [Fact]
    public void Treffer_je_Konto_Auftrag_und_Artikel_nach_Auftragsdatum_absteigend_geblaettert_R24()
    {
        var sql = Sql(store => store.SearchPageQuery(Filter(RentBalanceFilter.Open), 3, 50));

        sql.Should().Contain("GROUP BY").And.Contain("account_id").And.Contain("order_id").And.Contain("item_id");
        sql.Should().Contain("sum(").And.Contain("max(");
        sql.Should().MatchRegex("ORDER BY [^\\n]*order_date[^\\n]*DESC");
        sql.Should().Contain("LIMIT @").And.Contain("OFFSET @");
    }

    [Fact]
    public void Bereich_trifft_Auftrag_oder_Dispositionsbereich_Kunde_ueber_das_Konto_R21_R22()
    {
        var filter = new RentSearchFilter(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 20_260_001, 30_000_001, Guid.NewGuid(), RentBalanceFilter.Open);

        var sql = Sql(store => store.SearchPageQuery(filter, 1, 50));

        sql.Should().Contain("department_id = @").And.Contain("scheduling_department_id = @").And.Contain(" OR ");
        sql.Should().Contain("branch_id = @").And.Contain("customer_id = @").And.Contain("dossier_number = @").And.Contain("order_number = @").And.Contain("item_id = @");
    }

    [Fact]
    public void Gesamtsaldo_und_Anzahl_ueber_dieselben_Bedingungen()
    {
        var balance = Sql(store => store.SearchBalanceQuery(Filter(RentBalanceFilter.Open)));
        var groups = Sql(store => store.SearchGroupsQuery(Filter(RentBalanceFilter.Open)));

        balance.Should().MatchRegex(@"quantity <> \w+\.returned_quantity").And.Contain("kind = 1");
        groups.Should().Contain("GROUP BY").And.NotContain("LIMIT");
    }

    [Fact]
    public void Laden_ueber_die_Auftraege_begrenzt_und_sortiert_R25()
    {
        var sql = Sql(store => store.LinesQuery([Guid.NewGuid(), Guid.NewGuid()]));

        sql.Should().Contain("order_id = ANY (@").And.Contain("kind = 1").And.Contain("is_order_deleted").And.Contain("LIMIT");
        sql.Should().MatchRegex("ORDER BY [^\\n]*order_number[^\\n]*task_number");
    }

    [Fact]
    public void Journal_ueber_die_Positionen_nach_Valuta_absteigend_begrenzt_R25()
    {
        var sql = Sql(store => store.JournalQuery([RentAccountLineId.New()]));

        sql.Should().Contain("FROM warehouse.rent_journal_entries").And.Contain("line_id = ANY (@").And.Contain("LIMIT");
        sql.Should().MatchRegex("value_date DESC");
        sql.Should().NotContain("JOIN", "das Journal zeigt alle Buchungen, ohne Bedingung auf den Artikeltext (F-02)");
    }

    [Fact]
    public void Eine_Position_ueber_den_Primaerschluessel()
    {
        var sql = Sql(store => store.LineQuery(RentAccountLineId.New()));

        sql.Should().Contain(".id = @").And.Contain("kind = 1");
    }

    private static RentSearchFilter Filter(RentBalanceFilter balance) => new(null, null, null, null, null, null, balance);

    private static string Sql<T>(Func<RentAccountReadStore, IQueryable<T>> query)
    {
        using var context = CreateContext();
        return query(new RentAccountReadStore(context)).ToQueryString();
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
