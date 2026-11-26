using FluentAssertions;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Tests.Persistence;

/// <summary>
/// Die Nummernvergabe ohne Datenbank: Vorbedingungen und Aufbau der einen Anweisung (Entwurf Auftrag
/// 3.10; Vertrag 5, V-06). Das Verhalten unter gleichzeitigen Aufrufen prüft erst ein Lauf gegen
/// PostgreSQL bei der Zusammenführung.
/// </summary>
public sealed class OrderNumberAllocatorTests
{
    [Fact]
    public async Task Ohne_Mandant_wird_keine_Nummer_vergeben()
    {
        await using var context = OrderModelTests.CreateContext();
        var allocator = new OrderNumberAllocator(context);

        var act = () => allocator.NextAsync(3);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(21_474)]
    public async Task Eine_Bereichsnummer_ohne_Block_wird_vor_der_Datenbank_abgelehnt(int departmentNumber)
    {
        await using var context = OrderModelTests.CreateContext(Guid.NewGuid());
        var allocator = new OrderNumberAllocator(context);

        var act = () => allocator.NextAsync(departmentNumber);

        (await act.Should().ThrowAsync<BusinessRuleViolationException>()).Which.Rule.Should().Be("order.number.department_out_of_range");
    }

    [Fact]
    public void Die_Anweisung_sperrt_den_Zaehler_je_Bereichsnummer_und_nimmt_nie_MAX_plus_1_allein()
    {
        var sql = OrderNumberAllocator.Sql;

        sql.Should().StartWith("INSERT INTO orders.order_number_counters AS c (tenant_id, department_number, last_number)");
        sql.Should().Contain("ON CONFLICT (tenant_id, department_number) DO UPDATE");
        sql.Should().Contain("GREATEST(c.last_number + 1, EXCLUDED.last_number)", "der Zähler + 1 geht vor, wenn er höher ist");
        sql.Should().Contain("FROM orders.orders o WHERE o.tenant_id = {0} AND o.number BETWEEN {2} AND {3}", "die höchste Nummer im Block, auch gelöschter Aufträge");
        sql.Should().Contain("GREATEST({2} - 1,", "mindestens die erste Nummer des Blocks");
        sql.Should().Contain("WHERE n.next_number <= {3}", "ein voller Block schreibt nichts (F-11)");
        sql.Should().Contain("WHERE GREATEST(c.last_number + 1, EXCLUDED.last_number) <= {3}");
        sql.Should().EndWith("RETURNING c.last_number AS \"Value\"");
    }
}
