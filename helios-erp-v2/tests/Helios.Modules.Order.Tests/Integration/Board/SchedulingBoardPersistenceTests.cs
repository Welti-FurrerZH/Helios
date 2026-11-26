using FluentAssertions;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Modules.Order.Tests.Persistence;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Integration.Board;

/// <summary>
/// Datenzugriff für die Tafel der Disposition ohne Datenbank (eine Verbindung wird nie geöffnet):
/// Die Liste ohne Zeit filtert, sortiert und begrenzt in der Datenbank und passt zum Index
/// (Dispositionsbereich, «Datum von»); <c>Touch</c> schreibt die Etappe, damit ihre Versionsmarke
/// wechselt (Entwurf Disposition 6.2, G-3 und G-6).
/// </summary>
public sealed class SchedulingBoardPersistenceTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-0000000000aa");

    private static OrderTaskRepository Repository(Helios.Modules.Order.Infrastructure.Persistence.OrderDbContext context) =>
        new(context, Substitute.For<ICurrentUser>(), new TaskTestClock());

    private static OrderTask NewTask() =>
        OrderTask.Create(OrderTaskId.New(), OrderEntryId.New(), 1, new OrderTaskData { Name = "Umzug", DateFrom = TaskWorld.TaskDate });

    [Fact]
    public void Liste_ohne_Zeit_filtert_sortiert_und_begrenzt_in_der_Datenbank()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Repository(context).UntimedQuery(new DateOnly(2026, 11, 26), TaskWorld.SchedulingDepartment, 501).ToQueryString();

        sql.Should().Contain("show_in_scheduling");
        sql.Should().Contain("date_from <= @");
        sql.Should().Contain("status < 25", "die feste Grenze hält einen Teilindex nutzbar");
        sql.Should().Contain("depot_time_from IS NULL");
        sql.Should().Contain("customer_time_from IS NULL");
        sql.Should().Contain("scheduling_department_id = @");
        sql.Should().Contain("is_deleted");
        sql.Should().Contain("tenant_id = @");
        sql.Should().MatchRegex(@"ORDER BY \w+\.date_from, \w+\.order_id, \w+\.number");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Liste_ohne_Zeit_ohne_Bereich_filtert_nicht_nach_Bereich()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = Repository(context).UntimedQuery(new DateOnly(2026, 11, 26), null, 501).ToQueryString();

        sql.Should().NotContain("scheduling_department_id = @");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Der_Index_nach_Dispositionsbereich_und_Datum_besteht()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var tasks = context.Model.FindEntityType(typeof(OrderTask))!;

        tasks.GetIndexes().Should().Contain(index => index.Properties.Select(property => property.Name).SequenceEqual(new[] { "SchedulingDepartmentId", "DateFrom" }));
        tasks.GetIndexes().Should().Contain(index => index.Properties.Select(property => property.Name).SequenceEqual(new[] { "TenantId", "DateFrom" }));
    }

    [Fact]
    public void Touch_schreibt_eine_verfolgte_unveraenderte_Etappe_Update_allein_nicht()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var repository = Repository(context);
        var task = NewTask();
        context.Attach(task);

        repository.Update(task);
        var afterUpdate = context.Entry(task).State;
        repository.Touch(task);

        afterUpdate.Should().Be(EntityState.Unchanged, "Update schreibt eine verfolgte Zeile ohne Änderung nicht");
        context.Entry(task).State.Should().Be(EntityState.Modified, "die Versionsmarke (xmin) wechselt nur, wenn die Zeile geschrieben wird");
    }

    [Fact]
    public void Touch_laesst_neue_und_geaenderte_Etappen_wie_sie_sind()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var repository = Repository(context);
        var added = NewTask();
        var changed = NewTask();
        var detached = NewTask();
        context.Add(added);
        context.Attach(changed);
        changed.SetOpportunitySlip(true);

        repository.Touch(added);
        repository.Touch(changed);
        repository.Touch(detached);

        context.Entry(added).State.Should().Be(EntityState.Added);
        context.Entry(changed).State.Should().Be(EntityState.Modified);
        context.Entry(detached).State.Should().Be(EntityState.Modified, "eine nicht verfolgte Etappe wird wie bei Update angehängt");
    }
}
