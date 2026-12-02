#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Rental.Transfers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Transfers;

/// <summary>
/// Datenzugriff der Maske «Transfer Mietartikel» ohne Datenbank (eine Verbindung wird nie geöffnet; Paket MT):
/// die Abfragen lassen sich übersetzen, tragen die Bedingung des Teilindex wörtlich, schränken Mandant und Art
/// ein und sind begrenzt.
/// </summary>
public sealed class RentTransferReadStoreSqlTests
{
    private static readonly Guid _tenant = Guid.Parse("00000000-0000-7000-8000-0000000000aa");

    [Fact]
    public void Kunden_ueber_den_Teilindex_der_offenen_Mietpositionen_gruppiert_und_begrenzt()
    {
        using var context = CreateContext();

        var sql = RentTransferReadStore.CustomersQuery(context, 10_000).ToQueryString();
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

        sql.Should().Contain("rent_account_lines").And.Contain("INNER JOIN").And.Contain("rent_accounts");
        where.Should().Contain("is_closed").And.Contain("position_id IS NOT NULL").And.Contain("item_group_type_number = 3");
        where.Should().Contain("is_warehouse_rent").And.Contain("quantity > ").And.Contain("returned_quantity");
        where.Should().Contain("dossier_id IS NOT NULL");
        where.Should().Contain("kind = 1", "nur Konten der Art «Miete»");
        where.Should().Contain("tenant_id = @");
        sql.Should().Contain("GROUP BY").And.Contain("customer_id").And.Contain("count(*)");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Quellen_eines_Kunden_ueber_sein_Konto_nach_Dossier_gruppiert()
    {
        using var context = CreateContext();

        var sql = RentTransferReadStore.SourcesQuery(context, Guid.NewGuid(), 2_000).ToQueryString();
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

        where.Should().Contain("customer_id = @").And.Contain("kind = 1");
        where.Should().Contain("item_group_type_number = 3").And.Contain("quantity > ");
        sql.Should().Contain("GROUP BY").And.Contain("dossier_id");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Offene_Transfers_einer_Quelle_ueber_den_Index_der_Quelle()
    {
        using var context = CreateContext();

        var sql = RentTransferReadStore.UnfinishedQuery(context, Guid.NewGuid()).ToQueryString();

        sql.Should().Contain("rent_transfers");
        sql.Should().Contain("source_dossier_id = @");
        sql.Should().Contain("state <> 1", "abgeschlossene nicht");
        sql.Should().Contain("tenant_id = @");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public async Task Ohne_Kunde_oder_Quelle_fragt_der_Lesespeicher_die_Datenbank_nicht()
    {
        using var context = CreateContext();
        var store = new RentTransferReadStore(context);

        (await store.ListSourceDossiersAsync(Guid.Empty, CancellationToken.None)).Should().BeEmpty();
        (await store.ListUnfinishedTransferIdsAsync(Guid.Empty, CancellationToken.None)).Should().BeEmpty();
    }

    private static WarehouseDbContext CreateContext()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(_tenant));
        var options = new DbContextOptionsBuilder<WarehouseDbContext>()
            .UseNpgsql("Host=localhost;Database=helios_model_only")
            .Options;
        return new WarehouseDbContext(options, tenantContext);
    }
}
#endif
