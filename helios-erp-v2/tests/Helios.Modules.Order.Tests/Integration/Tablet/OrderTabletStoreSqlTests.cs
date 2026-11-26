using FluentAssertions;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence.Tablet;
using Helios.Modules.Order.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Tests.Integration.Tablet;

/// <summary>
/// Datenzugriff der Schnittstelle zum Tablet ohne Datenbank (eine Verbindung wird nie geöffnet): Die
/// Auswahl filtert, sortiert und begrenzt in der Datenbank, mit festen Zahlen, damit der Teilindex
/// «Übertragungsstatus = 1» (<c>ix_order_tasks_tablet_marked</c>) nutzbar bleibt. Bei 422'000 Etappen
/// darf sie keine ganze Tabelle lesen.
/// </summary>
public sealed class OrderTabletStoreSqlTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-0000000000aa");

    private static OrderTabletStore Store(OrderDbContext context) => new(context);

    [Fact]
    public void Markierte_Etappen_filtern_XR_01_in_der_Datenbank_mit_festen_Zahlen()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).MarkedQuery(null, 5000).ToQueryString();

        sql.Should().Contain("transfer_status = 1", "feste Zahl wie der Teilindex");
        sql.Should().Contain("show_in_scheduling");
        sql.Should().Contain("status >= 25");
        sql.Should().Contain("status <= 99");
        sql.Should().Contain("EXISTS", "Auftrag und Zuteilung werden in der Datenbank geprüft");
        sql.Should().Contain("order_task_assignments");
        sql.Should().Contain("is_deleted");
        sql.Should().Contain("tenant_id = @");
        sql.Should().MatchRegex(@"ORDER BY \w+\.date_from, \w+\.id");
        sql.Should().Contain("LIMIT @");
        sql.Should().NotContain("date_from <= @", "der Abendlauf kennt keine Datumsgrenze");
    }

    [Fact]
    public void Automatisch_zu_schliessende_Etappen_haben_den_Stichtag_in_der_Datenbank()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).MarkedQuery(new DateOnly(2026, 9, 26), 5000).ToQueryString();

        sql.Should().Contain("transfer_status = 1");
        sql.Should().Contain("date_from <= @");
    }

    [Fact]
    public void Index_und_Bedingung_fuer_die_Zusammenfuehrung_sind_benannt()
    {
        OrderTabletRegistration.MarkedIndexName.Should().Be("ix_order_tasks_tablet_marked");
        OrderTabletRegistration.MarkedIndexFilter.Should().Be("transfer_status = 1 AND is_deleted = false");
    }
}
