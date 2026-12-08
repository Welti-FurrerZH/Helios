using FluentAssertions;
using Helios.Modules.Order.Application.PaperLists;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.PaperLists;
using Helios.Modules.Order.Infrastructure.Persistence.PaperLists;
using Helios.Modules.Order.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Tests.PaperLists;

/// <summary>
/// Datenzugriff der Masken rund um den Materialschein ohne Datenbank: die Übersetzung der Abfragen
/// in SQL (Filter, Grenzen, Sortierung, Indizes), die Registrierung, der Standort der Etappe und das
/// Zusammenfassen der Hinweise. Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class PaperListPersistenceTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-00000000aaaa");
    private static readonly Guid Department = Guid.Parse("0d0d0000-0000-4000-8000-000000000003");
    private static readonly Guid User = Guid.Parse("0a0a0000-0000-4000-8000-00000000a001");
    private static readonly DateOnly Day = new(2026, 12, 1);

    private static void Balanced(string sql) =>
        sql.Count(character => character == '(').Should().Be(sql.Count(character => character == ')'), "die Klammern der Anweisung gehen auf");

    // ---- Registrierung ---------------------------------------------------------------------------

    [Fact]
    public void Lesesicht_und_Sammelzugriff_sind_eingetragen()
    {
        var services = new ServiceCollection().AddOrderPaperListReader();

        services.Should().HaveCount(2);
        services.Single(descriptor => descriptor.ServiceType == typeof(IOrderPaperListReader)).ImplementationType.Should().Be<OrderPaperListReader>();
        services.Single(descriptor => descriptor.ServiceType == typeof(IOrderPaperTaskStore)).ImplementationType.Should().Be<OrderPaperTaskStore>();
        services.Should().OnlyContain(descriptor => descriptor.Lifetime == ServiceLifetime.Scoped);
    }

    // ---- «Materialschein bearbeiten» -------------------------------------------------------------

    [Fact]
    public void Bereitstellen_filtert_Zeitraum_Status_Sachbearbeiter_und_Material()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var reader = new OrderPaperListReader(context);
        var criteria = new MaterialSlipTaskCriteria(false, null, User, Day, Day.AddDays(30));

        var matches = reader.MaterialSlipMatches(criteria);
        var sql = OrderPaperListQueries.MaterialSlipPage(matches, 100, 100).ToQueryString();

        sql.Should().Contain("date_from >= @").And.Contain("date_from <= @", "L-01: jede Abfrage ist über das Datum begrenzt");
        sql.Should().Contain("status = 15", "L-02: genau «erfasst»");
        sql.Should().Contain("responsible_user_id = @", "L-02: die Aufträge des Sachbearbeiters");
        sql.Should().NotContain("responsible_user_id IS NULL", "nie «ohne Sachbearbeiter»");
        sql.Should().Contain("EXISTS").And.Contain("order_positions").And.Contain("group_type_number").And.Contain("is_warehouse_rent");
        sql.Should().NotContain("scheduling_department_id =", "ohne Bereich kein Filter (L-11)");
        sql.Should().Contain("ORDER BY").And.Contain("LIMIT").And.Contain("OFFSET");
        sql.Should().Contain("tenant_id = @").And.Contain("is_deleted");
        Balanced(sql);
    }

    /// <summary>
    /// MS-01, berichtigt F-Ms-13: Material ist Art 1 oder 3 ohne Lagermiete; gelöschte Positionen
    /// zählen nicht (Filter des Modells auf <c>order_positions</c>).
    /// </summary>
    [Fact]
    public void Material_ist_Art_1_oder_3_ohne_Lagermiete_und_nicht_geloescht()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var reader = new OrderPaperListReader(context);

        var sql = reader.MaterialSlipMatches(new MaterialSlipTaskCriteria(true, Department, null, Day, Day)).ToQueryString();

        var exists = sql[sql.IndexOf("EXISTS", StringComparison.Ordinal)..];
        exists.Should().Contain("group_type_number IN (1, 3)").And.Contain("NOT (").And.Contain("is_warehouse_rent");
        exists.Should().Contain("is_deleted", "gelöschte Positionen sind kein Material");
        exists.Should().Contain("task_id =", "über den Index order_positions (task_id)");
    }

    [Fact]
    public void Standort_filtert_den_Dispositionsbereich_und_keinen_Status()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var reader = new OrderPaperListReader(context);

        var sql = reader.MaterialSlipMatches(new MaterialSlipTaskCriteria(true, Department, User, Day, Day)).ToQueryString();

        sql.Should().Contain("scheduling_department_id = @", "L-03, L-11");
        sql.Should().NotContain("status = 15", "L-03: jeder Status").And.NotContain("responsible_user_id =");
        Balanced(sql);
    }

    /// <summary>Berichtigt F-Ms-07 und F-Ms-10: ohne Rahmen liest die Lesesicht nichts, statt alles zu lesen.</summary>
    [Fact]
    public async Task Ohne_Rahmen_liest_die_Lesesicht_nichts()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var reader = new OrderPaperListReader(context);

        // Die Datenbank ist nicht erreichbar: Jeder Zugriff würde scheitern.
        var withoutDepartment = await reader.ListMaterialSlipTasksAsync(new MaterialSlipTaskCriteria(true, null, User, Day, Day), 0, 100);
        var withoutUser = await reader.ListMaterialSlipTasksAsync(new MaterialSlipTaskCriteria(false, Department, null, Day, Day), 0, 100);
        var emptyRange = await reader.ListMaterialSlipTasksAsync(new MaterialSlipTaskCriteria(false, null, User, Day, Day.AddDays(-1)), 0, 100);
        var noRows = await reader.ListDeliveryNoteTasksAsync(new DeliveryNoteTaskCriteria(Day, null, false), 0);
        var emptyWindow = await reader.ListOrderSlipTasksAsync(new OrderSlipTaskCriteria(Day, null, 26, 25, false), 501);

        withoutDepartment.Should().BeEquivalentTo(new PaperTaskPage([], 0));
        withoutUser.TotalCount.Should().Be(0);
        emptyRange.Items.Should().BeEmpty();
        noRows.Should().BeEmpty();
        emptyWindow.Should().BeEmpty();
    }

    // ---- «Materialschein drucken» ----------------------------------------------------------------

    [Theory]
    [InlineData(false, 15)]
    [InlineData(true, 22)]
    public void Lieferscheine_filtern_den_Tag_und_den_Status_der_Materialposition(bool printedOnly, int minimum)
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var reader = new OrderPaperListReader(context);

        var sql = reader.DeliveryNoteRows(new DeliveryNoteTaskCriteria(Day, Department, printedOnly), 501).ToQueryString();

        sql.Should().Contain("date_from = @", "L-07: ein Tag");
        sql.Should().Contain("scheduling_department_id = @");
        sql.Should().Contain("group_type_number IN (1, 3)");
        sql.Should().Contain("status >= 22", "L-08: «gedruckt» = eine Materialposition ab 22");
        if (!printedOnly)
        {
            sql.Should().Contain("status >= @", "L-07: Materialposition ab " + minimum);
        }

        sql.Should().NotContain("show_in_scheduling", "L-07: kein Filter auf «In Disposition anzeigen»").And.NotContain("dossier_id =");
        sql.Should().Contain("ORDER BY").And.Contain("LIMIT");
        Balanced(sql);
    }

    // ---- «Auftragsscheine drucken» ---------------------------------------------------------------

    [Fact]
    public void Auftragsscheine_filtern_Tag_Anzeige_Statusfenster_und_Zuteilung()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var reader = new OrderPaperListReader(context);

        var withAssignment = reader.OrderSlipRows(new OrderSlipTaskCriteria(Day, Department, 25, 25, true), 501).ToQueryString();
        var without = reader.OrderSlipRows(new OrderSlipTaskCriteria(Day, null, 0, 24, false), 501).ToQueryString();

        withAssignment.Should().Contain("date_from = @").And.Contain("show_in_scheduling");
        withAssignment.Should().Contain("status >= @").And.Contain("status <= @");
        withAssignment.Should().Contain("EXISTS").And.Contain("order_task_assignments", "L-10: mindestens eine nicht gelöschte Zuteilung");
        withAssignment.Should().Contain("scheduling_department_id = @");
        withAssignment.Should().Contain("ORDER BY").And.Contain("DESC").And.Contain("depot_time_from IS NULL").And.Contain("LIMIT");
        withAssignment.Should().NotContain("order_positions", "der Auftragsschein braucht kein Material");
        without.Should().NotContain("order_task_assignments").And.NotContain("scheduling_department_id =");
        Balanced(withAssignment);
        Balanced(without);
    }

    // ---- Sammelzugriff ---------------------------------------------------------------------------

    [Fact]
    public void Der_Sammelzugriff_liest_ueber_den_Primaerschluessel_mit_den_Filtern_des_Modells()
    {
        using var context = OrderModelTests.CreateContext(Tenant);
        var store = new OrderPaperTaskStore(context);

        var sql = store.ForUpdate([OrderTaskId.New(), OrderTaskId.New()]).ToQueryString();

        sql.Should().Contain("order_tasks").And.Contain("tenant_id = @").And.Contain("is_deleted");
        sql.Should().MatchRegex(@"id = ANY \(@|id IN \(", "alle Etappen in einer Abfrage");
    }

    [Fact]
    public async Task Der_Sammelzugriff_liest_ohne_Ids_nichts()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        (await new OrderPaperTaskStore(context).ListForUpdateAsync([])).Should().BeEmpty();
    }

    // ---- Standort der Etappe (L-05) --------------------------------------------------------------

    [Theory]
    [InlineData(15)]
    [InlineData(25)]
    [InlineData(45)]
    [InlineData(99)]
    public void SetLocation_gilt_in_jedem_Status_und_die_leere_Id_ist_kein_Standort(int status)
    {
        var location = Guid.NewGuid();
        var task = OrderTask.Create(
            OrderTaskId.New(),
            OrderEntryId.New(),
            1,
            new OrderTaskData { Name = "Etappe 1", DateFrom = Day, InsuranceNumber = 2 },
            new OrderTaskState(status, IsLocked: status >= 25));

        task.SetLocation(location);
        task.LocationId.Should().Be(location);
        task.Status.Should().Be(status);

        task.SetLocation(Guid.Empty);
        task.LocationId.Should().BeNull();

        task.SetLocation(location);
        task.SetLocation(null);
        task.LocationId.Should().BeNull();
    }

    // ---- Hinweise --------------------------------------------------------------------------------

    [Fact]
    public void Hinweise_gleichen_Textes_werden_zusammengefasst()
    {
        var warnings = new PaperWarningList();
        warnings.AddGeneral("Eine Bestellung gibt es nicht mehr.");
        warnings.AddGeneral("Eine Bestellung gibt es nicht mehr.");
        foreach (var label in new[] { "305-00012-M1", "305-00012-M2", "305-00012-M3", "305-00012-M4", "305-00012-M5" })
        {
            warnings.Add(label, "Kein Briefkopf.");
            if (label != "305-00012-M5")
            {
                warnings.Add(label, "Kunde unbekannt.");
            }
        }

        warnings.Add("305-00012-M2", "Nicht disponiert.");
        warnings.Add("305-00012-M2", "Nicht disponiert.");
        warnings.Add("305-00012-M4", "Nicht disponiert.");
        warnings.Add("305-00012-M4", " ");

        warnings.ToList(5).Should().Equal(
            "Eine Bestellung gibt es nicht mehr.",
            "Kein Briefkopf.",
            "305-00012-M1, 305-00012-M2, 305-00012-M3 und 1 weitere: Kunde unbekannt.",
            "305-00012-M2, 305-00012-M4: Nicht disponiert.");
        warnings.ToList(1).Should().Equal(
            ["Eine Bestellung gibt es nicht mehr.", "Kein Briefkopf.", "Kunde unbekannt.", "Nicht disponiert."],
            "bei einem Papier entfällt die Kennung");
    }

    /// <summary>Die Hinweise reisen in einer Kopfzeile: Die Liste bleibt kurz.</summary>
    [Fact]
    public void Die_Liste_der_Hinweise_endet_nach_30_Eintraegen()
    {
        var warnings = new PaperWarningList();
        for (var number = 1; number <= 45; number++)
        {
            warnings.Add("305-00012-M" + number, "Hinweis " + number);
        }

        var list = warnings.ToList(45);

        list.Should().HaveCount(PaperWarningList.MaxEntries);
        list[0].Should().Be("305-00012-M1: Hinweis 1");
        list[^1].Should().Be("Dazu 16 weitere Hinweise.");
    }
}
