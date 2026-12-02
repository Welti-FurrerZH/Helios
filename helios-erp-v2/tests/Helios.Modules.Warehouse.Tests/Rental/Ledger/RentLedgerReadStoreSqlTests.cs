#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Rental.Ledger;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Rental.Ledger;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Ledger;

/// <summary>
/// Datenzugriff der Projektbuchungen ohne Datenbank (eine Verbindung wird nie geöffnet; Paket MU): die
/// Abfragen lassen sich übersetzen, lesen nur abgeschlossene, nicht gescheiterte Läufe über den
/// Primärschlüssel, schränken Mandant, Stichtag und Bereich ein, suchen ab dem Schlüssel und zählen nicht.
/// </summary>
public sealed class RentLedgerReadStoreSqlTests
{
    private static readonly Guid _tenant = Guid.Parse("00000000-0000-7000-8000-0000000000aa");
    private static readonly Guid _department = Guid.Parse("00000000-0000-7000-8000-000000000053");
    private static readonly DateOnly _firstDate = new(2024, 7, 1);

    [Fact]
    public void Nur_offene_Saetze_abgeschlossener_Laeufe_des_Mandanten_aus_Bereichen_mit_Leistungsart()
    {
        using var context = CreateContext();

        var sql = RentLedgerReadStore.BookingsQuery(context, Filter(onlyPending: true)).ToQueryString();
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

        sql.Should().Contain("rent_history_entries");
        sql.Should().Contain("INNER JOIN");
        sql.Should().Contain("FROM warehouse.rent_history_runs");
        sql.Should().Contain("run_id = r1.id", "die Läufe über ihren Primärschlüssel");
        where.Should().Contain("exported_at IS NULL");
        where.Should().Contain("completed_at IS NOT NULL");
        where.Should().Contain("failed");
        where.Should().Contain("task_date_from >= @");
        where.Should().Contain("created_at >= @");
        where.Should().Contain("tenant_id = @");
        where.Should().Contain("export_key > @", "Suche ab dem Schlüssel über den Index (tenant_id, export_key)");
        where.Should().Contain("department_id = ANY (@", "nur Bereiche mit Leistungsart (R-55)");
    }

    [Fact]
    public void Ohne_nur_offene_entfaellt_die_Bedingung_der_Bestaetigung()
    {
        using var context = CreateContext();

        var sql = RentLedgerReadStore.BookingsQuery(context, Filter(onlyPending: false)).ToQueryString();

        sql.Should().NotContain("exported_at IS NULL");
        sql.Should().Contain("completed_at IS NOT NULL");
    }

    [Fact]
    public void Eine_Seite_ist_nach_dem_Schluessel_sortiert_und_begrenzt_ohne_Zaehlen()
    {
        using var context = CreateContext();

        var sql = RentLedgerReadStore.PageQuery(RentLedgerReadStore.BookingsQuery(context, Filter(onlyPending: true)), skip: 400, take: 201).ToQueryString();

        sql.Should().Contain("ORDER BY");
        sql[sql.IndexOf("ORDER BY", StringComparison.Ordinal)..].Should().Contain("export_key");
        sql.Should().Contain("LIMIT @");
        sql.Should().Contain("OFFSET @");
        sql.Should().Contain("run_date");
        sql.Should().NotContain("COUNT(", "keine Gesamtzahl");
    }

    [Fact]
    public void Die_Zaehlung_der_Bereiche_ohne_Leistungsart_ist_auf_den_Schluesselbereich_begrenzt()
    {
        using var context = CreateContext();

        var sql = RentLedgerReadStore.SkippedQuery(context, Filter(onlyPending: true), afterKey: 100, throughKey: 300).ToQueryString();
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

        sql.Should().Contain("GROUP BY");
        sql.Should().Contain("count(*)");
        where.Should().Contain("export_key > @");
        where.Should().Contain("export_key <= @");
        where.Should().Contain("NOT (").And.Contain("department_id = ANY (@", "nur die Bereiche ohne Leistungsart");
        where.Should().Contain("exported_at IS NULL");
        where.Should().Contain("completed_at IS NOT NULL");
    }

    [Fact]
    public void Ohne_obere_Grenze_zaehlt_die_Abfrage_bis_zum_Ende()
    {
        using var context = CreateContext();

        var sql = RentLedgerReadStore.SkippedQuery(context, Filter(onlyPending: true), afterKey: 0, throughKey: null).ToQueryString();

        sql.Should().NotContain("export_key <= @");
    }

    [Fact]
    public async Task Ohne_Bereich_mit_Leistungsart_fragt_der_Lesespeicher_die_Datenbank_nicht()
    {
        using var context = CreateContext();
        var store = new RentLedgerReadStore(context);

        var page = await store.ListProjectBookingsAsync(Filter(onlyPending: true, departments: []), 1, 200, CancellationToken.None);

        page.Rows.Should().BeEmpty();
        page.HasMore.Should().BeFalse();
    }

    private static RentProjectBookingFilter Filter(bool onlyPending, Guid[]? departments = null) =>
        new(onlyPending, _firstDate, 0, departments ?? [_department]);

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
