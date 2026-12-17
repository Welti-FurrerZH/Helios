using FluentAssertions;
using Helios.Modules.Order.Infrastructure.Persistence.Wms;
using Helios.Modules.Order.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Tests.Integration.Wms;

/// <summary>
/// Nachzug K4 (WAZ P2): Die Etappen-Ids für Stapel und Tracking enthalten nur Etappen nicht gelöschter Aufträge. Ohne
/// Datenbank: geprüft wird die erzeugte Anweisung (der Auftrag über seinen Primärschlüssel und den Filter des Modells).
/// </summary>
public sealed class OrderWmsTaskIdsDeletedOrderTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-0000000000ab");

    [Fact]
    public void Etappen_nur_nicht_geloeschter_Auftraege_ueber_den_Primaerschluessel_des_Auftrags()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = new OrderWmsStore(context).TaskIdsQuery([Guid.NewGuid()], new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), false).ToQueryString();

        sql.Should().Contain("EXISTS (", "der Auftrag wird je Etappe geprüft");
        var exists = sql[sql.IndexOf("EXISTS (", StringComparison.Ordinal)..];
        exists.Should().Contain("orders.orders", "die Prüfung liest den Auftragskopf");
        exists.Should().MatchRegex(@"\w+\.id = \w+\.order_id", "über den Primärschlüssel des Auftrags");
        exists.Should().Contain("is_deleted", "gelöschte Aufträge fallen weg");
        exists.Should().Contain("tenant_id = @", "nur der eigene Mandant");
    }

    [Fact]
    public void Etappen_selbst_bleiben_auf_nicht_geloeschte_im_Zeitraum_begrenzt()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = new OrderWmsStore(context).TaskIdsQuery([Guid.NewGuid()], new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), true).ToQueryString();

        sql.Should().Contain("order_id = ANY (@").And.Contain("date_from >= @").And.Contain("date_from <= @").And.Contain("show_in_scheduling");
        sql.Should().MatchRegex(@"ORDER BY \w+\.order_id, \w+\.number");
    }
}
