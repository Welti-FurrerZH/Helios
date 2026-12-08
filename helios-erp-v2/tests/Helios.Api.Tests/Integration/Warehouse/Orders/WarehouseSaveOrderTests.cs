using System.Runtime.CompilerServices;
using FluentAssertions;
using Helios.Api.Tests.Integration.Business;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Api.Tests.Integration.Warehouse.Orders;

/// <summary>
/// Annahme der Lagerbuchung (Paket LB, Ablauf 3.3 Schritt c): Die Nachmeldung an den Auftrag ist ein Befehl über
/// <c>ISender</c>, dessen Klammer alle Kontexte in der Folge ihrer Registrierung speichert. Das Lager muss vor dem
/// Auftrag gespeichert werden: Scheitert das Lager an einem Konflikt, bleibt der Auftrag ungespeichert, und die
/// Buchung scheitert ganz. Andersherum wäre die Position geliefert, die Bewegungen verworfen, und eine Wiederholung
/// mit derselben BookingId lieferte doppelt (<c>StockBookingService.ReportAsync</c>).
/// </summary>
public sealed class WarehouseSaveOrderTests
{
    [Fact]
    public void Program_registriert_das_Lager_vor_dem_Auftrag()
    {
        var program = File.ReadAllText(ProgramFile());

        var warehouse = program.IndexOf("AddWarehouseInfrastructure(", StringComparison.Ordinal);
        var order = program.IndexOf("AddOrderInfrastructure(", StringComparison.Ordinal);

        warehouse.Should().BePositive("Program.cs ruft AddWarehouseInfrastructure auf");
        order.Should().BePositive("Program.cs ruft AddOrderInfrastructure auf");
        warehouse.Should().BeLessThan(order, "die Befehlsklammer speichert den Lagerkontext vor dem Auftragskontext");
    }

    [Fact]
    public void Die_Befehlsklammer_speichert_das_Lager_vor_dem_Auftrag()
    {
        using var provider = HostServices.Build(HostServices.Create());
        using var scope = provider.CreateScope();

        var units = scope.ServiceProvider.GetServices<IUnitOfWork>().ToList();
        var warehouse = units.FindIndex(unit => unit is WarehouseDbContext);
        var order = units.FindIndex(unit => unit is OrderDbContext);

        warehouse.Should().BeGreaterThanOrEqualTo(0);
        order.Should().BeGreaterThanOrEqualTo(0);
        warehouse.Should().BeLessThan(order);
    }

    private static string ProgramFile([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "..", "..", "..", "src", "Helios.Api", "Program.cs"));
}
