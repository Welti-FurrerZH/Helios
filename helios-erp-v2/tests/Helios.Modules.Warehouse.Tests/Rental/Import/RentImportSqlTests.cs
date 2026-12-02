#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>
/// Die beiden Anweisungen der Übernahme (Paket MU) nehmen Tabelle und Spalten aus dem Modell; geprüft ohne
/// Datenbank (eine Verbindung wird nie geöffnet), damit eine Umbenennung im Modell nicht erst im Lauf auffällt.
/// </summary>
public sealed class RentImportSqlTests
{
    private static readonly Guid _tenant = Guid.Parse("00000000-0000-7000-8000-0000000000aa");

    [Fact]
    public void Der_Zaehler_wird_in_warehouse_counters_gehoben()
    {
        using var context = new WarehouseDbContext(
            new DbContextOptionsBuilder<WarehouseDbContext>().UseNpgsql("Host=localhost;Database=helios_model_only").Options,
            Tenant());

        var sql = RentHistoryCounterImport.UpsertSqlFor(context);

        sql.Should().Contain("INSERT INTO warehouse.warehouse_counters (tenant_id, key, value)");
        sql.Should().Contain("ON CONFLICT (tenant_id, key) DO UPDATE");
        sql.Should().Contain("GREATEST(warehouse.warehouse_counters.value, EXCLUDED.value)");
    }

    [Fact]
    public void Die_Rechnungsperioden_erhalten_den_Verweis_auf_die_Position()
    {
        using var context = new InvoiceDbContext(
            new DbContextOptionsBuilder<InvoiceDbContext>().UseNpgsql("Host=localhost;Database=helios_model_only").Options,
            Tenant());

        var sql = RentLinkImport.UpdateSqlFor(context);

        sql.Should().StartWith("UPDATE invoice.");
        sql.Should().Contain("SET rent_account_line_id = m.line_id");
        sql.Should().Contain("p.tenant_id = {2}");
        sql.Should().Contain("p.rent_account_line_id IS NULL");
    }

    private static ITenantContext Tenant()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(_tenant));
        return tenantContext;
    }
}
#endif
