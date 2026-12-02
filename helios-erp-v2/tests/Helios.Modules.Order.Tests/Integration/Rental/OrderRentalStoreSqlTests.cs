using FluentAssertions;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence.Rental;
using Helios.Modules.Order.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Tests.Integration.Rental;

/// <summary>
/// Datenzugriff der Angebote an das Mietkonto ohne Datenbank (eine Verbindung wird nie geöffnet):
/// beide Abfragen beginnen bei den Ids über den Primärschlüssel, liefern gelöschte Zeilen und
/// schränken den Mandanten selbst ein. Bei 422'000 Etappen und 1,25 Mio. Positionen darf keine
/// Abfrage eine ganze Tabelle lesen.
/// </summary>
public sealed class OrderRentalStoreSqlTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-0000000000aa");

    private static OrderRentalStore Store(OrderDbContext context) => new(context);

    [Fact]
    public void Etappen_mit_Auftrag_auch_geloeschte_ueber_die_Ids_und_den_Mandanten()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).TaskReferencesQuery([Guid.NewGuid(), Guid.NewGuid()]).ToQueryString();
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

        sql.Should().Contain("order_tasks");
        sql.Should().Contain("INNER JOIN");
        where.Should().Contain(".id = ANY (@", "die Etappen werden über den Primärschlüssel gesucht");
        where.Should().Contain("tenant_id = @");
        where.Should().NotContain("is_deleted", "gelöschte Etappen und Aufträge werden geliefert");
    }

    [Fact]
    public void Positionen_auch_geloeschte_ueber_die_Ids_und_den_Mandanten()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).PositionsQuery([Guid.NewGuid()]).ToQueryString();
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

        sql.Should().Contain("order_positions");
        where.Should().Contain(".id = ANY (@");
        where.Should().Contain("tenant_id = @");
        where.Should().NotContain("is_deleted");
    }

    [Fact]
    public async Task Ohne_Ids_wird_die_Datenbank_nicht_gefragt()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var store = Store(context);

        (await store.ListTaskReferencesAsync([])).Should().BeEmpty();
        (await store.ListPositionsAsync([])).Should().BeEmpty();
    }
}
