using FluentAssertions;
using Helios.Modules.Order.Application.PaperLists;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.PaperLists;

/// <summary>
/// Speichern der Maske «Materialschein bearbeiten» (Entwurf Materialschein L-04, L-05, R-02): Der
/// Status steigt nur, der Standort gilt ohne Statusprüfung, der Server prüft jede Zeile.
/// </summary>
public sealed class MaterialSlipSaveTests : PaperListTestBase
{
    private SaveMaterialSlipTasksHandler Handler(OrderTestUser user) => new(Store, Tasks, Orders, user);

    private static List<string> Errors(SaveMaterialSlipTasks command) =>
        new SaveMaterialSlipTasksValidator().Validate(command).Errors.Select(error => error.ErrorMessage).ToList();

    private static SaveMaterialSlipTasks Ready(params OrderTask[] tasks) =>
        new(MaterialSlipMode.Ready, tasks.Select(task => new MaterialSlipTaskChange(task.Id.Value, true, null)).ToList());

    private static SaveMaterialSlipTasks Locations(params (OrderTask Task, Guid? LocationId)[] changes) =>
        new(MaterialSlipMode.Location, changes.Select(change => new MaterialSlipTaskChange(change.Task.Id.Value, false, change.LocationId)).ToList());

    // ---- L-04: Bereitstellen ------------------------------------------------------------------

    [Fact]
    public async Task L04_Angehakte_Etappen_steigen_auf_20()
    {
        var order = await AddOrderAsync(30_500_012);
        var first = await AddMaterialTaskAsync(order, 1);
        var second = await AddMaterialTaskAsync(order, 2);

        var result = await Handler(Clerk()).Handle(Ready(first, second), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo(new MaterialSlipSaveResult(2, 0, []));
        first.Status.Should().Be(20);
        second.Status.Should().Be(20);
        Tasks.Updates.Should().Be(2);
        Store.Calls.Should().Be(1, "alle Etappen in einem Zugriff");
    }

    /// <summary>
    /// Berichtigt F-Ms-06: Das Original setzt 20 ohne Vergleich
    /// (<c>P/usp_ORDE_SaveOrderTaskStatusLocation.sql:98-101</c>); eine veraltete Zeile senkt eine
    /// disponierte (25) oder rückgemeldete (30) Etappe auf 20.
    /// </summary>
    [Theory]
    [InlineData(20)]
    [InlineData(22)]
    [InlineData(25)]
    [InlineData(30)]
    [InlineData(99)]
    public async Task L04_Speichern_senkt_nie(int status)
    {
        var order = await AddOrderAsync(30_500_012);
        var task = await AddMaterialTaskAsync(order, 1, status: status);

        var result = await Handler(Clerk()).Handle(Ready(task), CancellationToken.None);

        result.Value.Changed.Should().Be(0);
        result.Value.Unchanged.Should().Be(1);
        task.Status.Should().Be(status);
        Tasks.Updates.Should().Be(0);
    }

    [Fact]
    public async Task L04_Ein_Abhaken_senkt_nichts()
    {
        var order = await AddOrderAsync(30_500_012);
        var ready = await AddMaterialTaskAsync(order, 1, status: 20);
        var captured = await AddMaterialTaskAsync(order, 2, status: 15);
        var command = new SaveMaterialSlipTasks(
            MaterialSlipMode.Ready,
            [new MaterialSlipTaskChange(ready.Id.Value, false, null), new MaterialSlipTaskChange(captured.Id.Value, false, null)]);

        var result = await Handler(Clerk()).Handle(command, CancellationToken.None);

        result.Value.Changed.Should().Be(0);
        result.Value.Unchanged.Should().Be(2);
        ready.Status.Should().Be(20);
        captured.Status.Should().Be(15);
        result.Value.Warnings.Should().Equal("305-00012-M1: Der Status 20 bleibt; das Abhaken senkt ihn nicht.");
        Tasks.Updates.Should().Be(0);
    }

    /// <summary>Das Original prüft nichts: Jede gesendete Etappen-Id wird geändert.</summary>
    [Fact]
    public async Task L04_Etappen_fremder_Auftraege_bleiben_mit_Hinweis()
    {
        var own = await AddOrderAsync(30_500_012, Anna);
        var foreign = await AddOrderAsync(30_500_013, Beat);
        var mine = await AddMaterialTaskAsync(own, 1);
        var theirs = await AddMaterialTaskAsync(foreign, 2);

        var result = await Handler(Clerk()).Handle(Ready(mine, theirs), CancellationToken.None);

        result.Value.Changed.Should().Be(1);
        result.Value.Unchanged.Should().Be(1);
        mine.Status.Should().Be(20);
        theirs.Status.Should().Be(15);
        result.Value.Warnings.Should().Equal("305-00013-M2: Die Bestellung gehört nicht zu einem Ihrer Aufträge; sie wurde nicht geändert.");
    }

    [Fact]
    public async Task L04_Geloeschte_und_unbekannte_Etappen_bleiben_mit_Hinweis()
    {
        var order = await AddOrderAsync(30_500_012);
        var kept = await AddMaterialTaskAsync(order, 1);
        var deleted = await AddMaterialTaskAsync(order, 2);
        Tasks.Remove(deleted);
        var command = new SaveMaterialSlipTasks(
            MaterialSlipMode.Ready,
            [
                new MaterialSlipTaskChange(kept.Id.Value, true, null),
                new MaterialSlipTaskChange(deleted.Id.Value, true, null),
                new MaterialSlipTaskChange(Guid.NewGuid(), true, null),
            ]);

        var result = await Handler(Clerk()).Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Changed.Should().Be(1);
        result.Value.Unchanged.Should().Be(2);
        deleted.Status.Should().Be(15);
        result.Value.Warnings.Should().Equal("2 Bestellungen gibt es nicht mehr (gelöscht oder unbekannt); sie wurden übergangen.");
    }

    [Fact]
    public async Task L04_Bereitstellen_aendert_den_Standort_nicht()
    {
        var order = await AddOrderAsync(30_500_012);
        var task = await AddTaskAsync(order, 1, locationId: Location1);
        var command = new SaveMaterialSlipTasks(MaterialSlipMode.Ready, [new MaterialSlipTaskChange(task.Id.Value, true, null)]);

        await Handler(Clerk()).Handle(command, CancellationToken.None);

        task.Status.Should().Be(20);
        task.LocationId.Should().Be(Location1, "in der Ansicht Bereitstellen gilt nur das Kästchen");
    }

    // ---- L-05: Standort -----------------------------------------------------------------------

    [Theory]
    [InlineData(15)]
    [InlineData(25)]
    [InlineData(40)]
    [InlineData(99)]
    public async Task L05_Der_Standort_gilt_ohne_Statuspruefung(int status)
    {
        var foreign = await AddOrderAsync(30_500_012, Beat);
        var task = await AddMaterialTaskAsync(foreign, 1, status: status);

        var result = await Handler(Dispatcher()).Handle(Locations((task, Location1)), CancellationToken.None);

        result.Value.Should().BeEquivalentTo(new MaterialSlipSaveResult(1, 0, []));
        task.LocationId.Should().Be(Location1);
        task.Status.Should().Be(status, "die Ansicht Standort ändert nur den Standort");
        Tasks.Updates.Should().Be(1);
    }

    [Fact]
    public async Task L05_Leer_heisst_kein_Standort_und_gleiche_Werte_zaehlen_als_unveraendert()
    {
        var order = await AddOrderAsync(30_500_012);
        var cleared = await AddTaskAsync(order, 1, locationId: Location1);
        var emptied = await AddTaskAsync(order, 2, locationId: Location1);
        var same = await AddTaskAsync(order, 3, locationId: Location1);

        var result = await Handler(Dispatcher()).Handle(
            Locations((cleared, null), (emptied, Guid.Empty), (same, Location1)),
            CancellationToken.None);

        result.Value.Changed.Should().Be(2);
        result.Value.Unchanged.Should().Be(1);
        cleared.LocationId.Should().BeNull();
        emptied.LocationId.Should().BeNull("die leere Id ist kein Standort");
        same.LocationId.Should().Be(Location1);
        Tasks.Updates.Should().Be(2);
    }

    [Fact]
    public async Task L05_Standort_aendert_den_Status_nicht_auch_wenn_die_Zeile_angehakt_ist()
    {
        var order = await AddOrderAsync(30_500_012);
        var task = await AddTaskAsync(order, 1, status: 15);
        var command = new SaveMaterialSlipTasks(MaterialSlipMode.Location, [new MaterialSlipTaskChange(task.Id.Value, true, Location1)]);

        await Handler(Dispatcher()).Handle(command, CancellationToken.None);

        task.Status.Should().Be(15);
        task.LocationId.Should().Be(Location1);
    }

    [Fact]
    public async Task L05_Geloeschte_Etappen_bleiben_mit_Hinweis()
    {
        var order = await AddOrderAsync(30_500_012);
        var deleted = await AddTaskAsync(order, 1);
        Tasks.Remove(deleted);

        var result = await Handler(Dispatcher()).Handle(Locations((deleted, Location1)), CancellationToken.None);

        result.Value.Changed.Should().Be(0);
        result.Value.Unchanged.Should().Be(1);
        deleted.LocationId.Should().BeNull();
        result.Value.Warnings.Should().Equal("Eine Bestellung gibt es nicht mehr (gelöscht oder unbekannt); sie wurde übergangen.");
    }

    [Fact]
    public void L05_Hoechstens_500_Zeilen_je_Speichern()
    {
        static SaveMaterialSlipTasks Rows(int count) => new(
            MaterialSlipMode.Location,
            Enumerable.Range(0, count).Select(_ => new MaterialSlipTaskChange(Guid.NewGuid(), false, Location1)).ToList());

        Errors(Rows(500)).Should().BeEmpty();
        Errors(Rows(501)).Should().Equal("Höchstens 500 Zeilen je Speichern; bitte in mehreren Schritten speichern.");
    }

    [Fact]
    public void L05_Jede_Zeile_nennt_eine_Etappe_und_keine_kommt_zweimal_vor()
    {
        var taskId = Guid.NewGuid();

        Errors(new SaveMaterialSlipTasks(MaterialSlipMode.Ready, [new MaterialSlipTaskChange(Guid.Empty, true, null)]))
            .Should().Contain("Die Zeile nennt keine Bestellung.");
        Errors(new SaveMaterialSlipTasks(MaterialSlipMode.Ready, [new MaterialSlipTaskChange(taskId, true, null), new MaterialSlipTaskChange(taskId, false, null)]))
            .Should().Equal("Eine Bestellung kommt mehrfach vor.");
        Errors(new SaveMaterialSlipTasks((MaterialSlipMode)0, [])).Should().Equal("Diese Ansicht gibt es nicht.");
        Errors(new SaveMaterialSlipTasks(MaterialSlipMode.Ready, null!)).Should().Equal("Die Liste der Zeilen fehlt.");
    }

    [Fact]
    public async Task Ohne_Zeilen_gibt_es_nichts_zu_tun()
    {
        var result = await Handler(Clerk()).Handle(new SaveMaterialSlipTasks(MaterialSlipMode.Ready, []), CancellationToken.None);

        result.Value.Should().BeEquivalentTo(new MaterialSlipSaveResult(0, 0, []));
        Store.Calls.Should().Be(0);
    }

    // ---- R-02, R-03: Rechte -------------------------------------------------------------------

    [Fact]
    public async Task R02_Bereitstellen_verlangt_das_Aenderungsrecht_der_Maske()
    {
        var order = await AddOrderAsync(30_500_012);
        var task = await AddMaterialTaskAsync(order, 1);

        var result = await Handler(User(PaperListPermissions.MaterialSlipsView, PaperListPermissions.SetLocation, "order.orders.edit"))
            .Handle(Ready(task), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be("order.materialslips.edit");
        task.Status.Should().Be(15);
        Store.Calls.Should().Be(0);
    }

    /// <summary>Berichtigt F-Ms-09: Recht statt der festen Rolle 12 «Disposition».</summary>
    [Fact]
    public async Task R02_Standort_verlangt_zusaetzlich_das_Aenderungsrecht_der_Tafel()
    {
        var order = await AddOrderAsync(30_500_012);
        var task = await AddTaskAsync(order, 1);

        var clerk = await Handler(Clerk()).Handle(Locations((task, Location1)), CancellationToken.None);
        var boardOnly = await Handler(User(PaperListPermissions.MaterialSlipsView, PaperListPermissions.SetLocation))
            .Handle(Locations((task, Location1)), CancellationToken.None);

        clerk.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be("disposition.board.edit");
        boardOnly.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be("order.materialslips.edit");
        task.LocationId.Should().BeNull();
        Tasks.Updates.Should().Be(0);
    }

    /// <summary>R-03: Wer beide Rechte hat, wählt die Ansicht; jede wirkt für sich.</summary>
    [Fact]
    public async Task R03_Mit_beiden_Rechten_gelten_beide_Ansichten()
    {
        var order = await AddOrderAsync(30_500_012);
        var task = await AddMaterialTaskAsync(order, 1);

        var ready = await Handler(Dispatcher()).Handle(Ready(task), CancellationToken.None);
        var location = await Handler(Dispatcher()).Handle(Locations((task, Location1)), CancellationToken.None);

        ready.Value.Changed.Should().Be(1);
        location.Value.Changed.Should().Be(1);
        task.Status.Should().Be(20);
        task.LocationId.Should().Be(Location1);
    }
}
