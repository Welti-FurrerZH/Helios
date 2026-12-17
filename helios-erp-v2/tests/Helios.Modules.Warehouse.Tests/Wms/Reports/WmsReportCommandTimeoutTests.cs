#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Wms.Reports;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Reports;

/// <summary>
/// Frist der SQL-Befehle des Excel-Exports über den Kontext der Anfrage (Abgleich N K8): verlängert bis zur Freigabe,
/// danach die bisherige; eine längere oder unbegrenzte Frist bleibt. Ohne Datenbank (die Frist öffnet keine Verbindung).
/// </summary>
public sealed class WmsReportCommandTimeoutTests
{
    [Fact]
    public void Verlaengert_die_Frist_bis_zur_Freigabe_und_setzt_die_bisherige_zurueck()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var before = context.Database.GetCommandTimeout();

        var scope = new WmsReportCommandTimeout(context).Extend(TimeSpan.FromMinutes(10));
        var during = context.Database.GetCommandTimeout();
        scope.Dispose();
        scope.Dispose();

        before.Should().BeNull("der Host setzt keine Frist; es gilt die der Verbindung (30 s)");
        during.Should().Be(600);
        context.Database.GetCommandTimeout().Should().Be(before);
    }

    [Fact]
    public void Eine_schon_laengere_Frist_bleibt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        context.Database.SetCommandTimeout(1_800);

        using (new WmsReportCommandTimeout(context).Extend(TimeSpan.FromMinutes(10)))
        {
            context.Database.GetCommandTimeout().Should().Be(1_800);
        }

        context.Database.GetCommandTimeout().Should().Be(1_800);
    }

    [Theory]
    [InlineData("Command Timeout=0", null)]
    [InlineData("Command Timeout=900", null)]
    [InlineData("Command Timeout=120", 600)]
    public void Die_Frist_der_Verbindung_zaehlt_wenn_der_Kontext_keine_setzt(string setting, int? expectedDuring)
    {
        using var context = Context("Host=localhost;Database=helios_model_only;" + setting);

        using (new WmsReportCommandTimeout(context).Extend(TimeSpan.FromMinutes(10)))
        {
            context.Database.GetCommandTimeout().Should().Be(expectedDuring);
        }

        context.Database.GetCommandTimeout().Should().BeNull();
    }

    [Fact]
    public void Eine_Frist_ohne_Dauer_ist_ein_Programmfehler()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var extend = () => new WmsReportCommandTimeout(context).Extend(TimeSpan.Zero);

        extend.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static WarehouseDbContext Context(string connectionString)
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.HasTenant.Returns(false);
        var options = new DbContextOptionsBuilder<WarehouseDbContext>().UseNpgsql(connectionString).Options;
        return new WarehouseDbContext(options, tenant);
    }
}
#endif
