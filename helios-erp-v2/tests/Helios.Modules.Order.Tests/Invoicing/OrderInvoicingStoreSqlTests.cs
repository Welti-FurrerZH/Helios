using FluentAssertions;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence.Invoicing;
using Helios.Modules.Order.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Tests.Invoicing;

/// <summary>
/// Datenzugriff der Angebote an die Rechnung ohne Datenbank (eine Verbindung wird nie geöffnet): Jede
/// Abfrage ist auf ein Dossier, eine Rechnung oder Ids begrenzt, filtert in der Datenbank und passt
/// zu einem vorhandenen Index. Bei 1,25 Mio. Positionen und 426'000 Ist-Zeilen darf keine von ihnen
/// eine ganze Tabelle lesen.
/// </summary>
public sealed class OrderInvoicingStoreSqlTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-0000000000aa");
    private static readonly Guid Dossier = Guid.Parse("0193a5c0-0000-7000-8000-0000000000a1");
    private static readonly Guid Invoice = Guid.Parse("0193a5c0-0000-7000-8000-0000000007a1");

    private static OrderInvoicingStore Store(OrderDbContext context) => new(context);

    private static bool HasIndex<T>(OrderDbContext context, params string[] properties) =>
        context.Model.FindEntityType(typeof(T))!.GetIndexes().Any(index => index.Properties.Select(property => property.Name).SequenceEqual(properties));

    [Fact]
    public void Etappen_des_Dossiers_filtern_R_11_in_der_Datenbank_und_beginnen_beim_Dossier()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).BillableTaskRows(Dossier, null, Invoice, new BillingThresholds(21, 20)).ToQueryString();

        sql.Should().Contain("dossier_id = @", "die Abfrage beginnt beim Index des Dossiers");
        sql.Should().Contain("status <= 34", "feste Grenze, damit ein Teilindex nutzbar bleibt");
        sql.Should().Contain("group_type_number = 1");
        sql.Should().Contain("group_type_number = 3");
        sql.Should().Contain("is_warehouse_rent");
        sql.Should().Contain("ELSE 15");
        sql.Should().Contain("invoice_id = @");
        sql.Should().Contain("status >= 35");
        sql.Should().Contain("status <= 45");
        sql.Should().Contain("DISTINCT");
        sql.Should().Contain("is_deleted");
        sql.Should().Contain("tenant_id = @");
        sql.Should().NotContain("parent_order_id", "ohne Auftrag zählt das ganze Dossier");
    }

    [Fact]
    public void Mit_Auftrag_nur_dieser_und_seine_direkten_Unterauftraege_ohne_Rechnung_kein_Bezug()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).BillableTaskRows(Dossier, Guid.NewGuid(), null, BillingThresholds.Original).ToQueryString();

        sql.Should().Contain("parent_order_id = @");
        sql.Should().NotContain("invoice_id");
    }

    [Fact]
    public void Positionen_der_Etappen_ueber_den_Index_der_Etappe_sortiert()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).BillablePositions([Guid.NewGuid(), Guid.NewGuid()], Invoice, BillingThresholds.Original).ToQueryString();

        sql.Should().MatchRegex(@"task_id = ANY \(@|task_id IN \(");
        sql.Should().Contain("status <= 34");
        sql.Should().MatchRegex(@"ORDER BY \w+\.number, \w+\.number, \w+\.sequence");
        HasIndex<OrderPosition>(context, "TaskId").Should().BeTrue();
    }

    [Fact]
    public void Bezuege_auf_Entwuerfe_mit_fester_Bedingung_fuer_einen_Teilindex()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).DraftInvoiceIds().ToQueryString();

        sql.Should().Contain("status = 35", "die Bedingung des empfohlenen Teilindex steht als feste Zahl in der Abfrage");
        sql.Should().Contain("invoice_id IS NOT NULL");
        sql.Should().Contain("DISTINCT");
        HasIndex<OrderPosition>(context, "InvoiceId").Should().BeTrue();
    }

    [Fact]
    public void Hoechster_Status_je_Auftrag_ueber_den_Index_des_Auftrags()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Store(context).MaxInvoiceStatus([OrderEntryId.New()], Invoice, [OrderPositionId.New()]).ToQueryString();

        sql.Should().MatchRegex(@"order_id = ANY \(@|order_id IN \(");
        sql.Should().Contain("status >= 35");
        sql.Should().Contain("status <= 45");
        sql.Should().Contain("GROUP BY");
        sql.Should().Contain("max(");
        HasIndex<OrderPosition>(context, "OrderId").Should().BeTrue();
    }

    [Fact]
    public void Stunden_werden_in_der_Datenbank_summiert_ueber_den_Index_der_Etappe()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var open = Store(context).ReportedHours([Guid.NewGuid()], null).ToQueryString();
        var forInvoice = Store(context).ReportedHours([Guid.NewGuid()], Invoice).ToQueryString();

        open.Should().MatchRegex(@"task_id = ANY \(@|task_id IN \(");
        open.Should().Contain("invoice_id IS NULL");
        open.Should().Contain("GROUP BY");
        open.Should().Contain("sum(");
        open.Should().Contain("count(");
        open.Should().NotContain("invoice_id = @");
        forInvoice.Should().Contain("invoice_id = @");
        HasIndex<OrderTaskReportResource>(context, "TaskId").Should().BeTrue();
        HasIndex<OrderTaskReportResource>(context, "InvoiceId").Should().BeTrue();
    }

    [Fact]
    public void Verfolgte_Zeilen_fuer_die_Befehle_je_in_einer_Abfrage()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var store = Store(context);

        var open = store.OpenPositionsOfTasks([Guid.NewGuid()]).ToQueryString();
        var reports = store.ReportsOfInvoice(Invoice).ToQueryString();
        var deleted = store.OrdersIncludingDeleted([Guid.NewGuid()]).ToQueryString();

        open.Should().Contain("status <= 34");
        reports.Should().Contain("invoice_id = @");
        reports.Should().Contain("order_task_report_resources");
        deleted.Should().Contain("tenant_id = @", "ohne die Filter des Modells bleibt der Mandant ausdrücklich eingeschränkt");
        deleted[deleted.IndexOf("WHERE", StringComparison.Ordinal)..].Should().NotContain("is_deleted", "gelöschte Aufträge werden geliefert (K-4)");
        HasIndex<OrderTaskReport>(context, "TenantId", "TaskId").Should().BeTrue();
        HasIndex<OrderEntry>(context, "DossierId").Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_Ids_wird_die_Datenbank_nicht_gefragt()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var store = Store(context);

        // Eine Verbindung gibt es nicht: Jede dieser Abfragen würde beim Zugriff scheitern.
        (await store.ListBillablePositionsAsync([], null, BillingThresholds.Original)).Should().BeEmpty();
        (await store.ListBillableTaskRowsAsync(Guid.Empty, null, null, BillingThresholds.Original)).Should().BeEmpty();
        (await store.ListOrdersIncludingDeletedAsync([])).Should().BeEmpty();
        (await store.ListReportedHoursAsync([], null)).Should().BeEmpty();
        (await store.LoadPositionsAsync([])).Should().BeEmpty();
        (await store.LoadPositionsByInvoiceAsync(Guid.Empty)).Should().BeEmpty();
        (await store.LoadOpenPositionsByTasksAsync([])).Should().BeEmpty();
        (await store.LoadOrdersAsync([])).Should().BeEmpty();
        (await store.LoadReportsByTasksAsync([])).Should().BeEmpty();
        (await store.LoadReportsByInvoiceAsync(Guid.Empty)).Should().BeEmpty();
        (await store.MaxInvoiceStatusByOrderAsync([], null, [])).Should().BeEmpty();
    }
}
