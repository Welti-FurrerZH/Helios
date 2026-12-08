using FluentAssertions;
using Helios.Modules.Order.Application.PaperLists;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.PaperLists;

/// <summary>
/// Liste der Maske «Materialschein bearbeiten» (Entwurf Materialschein L-01 bis L-03, L-06, L-11,
/// R-01, R-02): Zeitraum, die beiden Ansichten, Material nach MS-01, Sortierung und Blättern, Rechte.
/// </summary>
public sealed class MaterialSlipListTests : PaperListTestBase
{
    private ListMaterialSlipTasksHandler Handler(OrderTestUser user) => new(Reader, user);

    private static List<string> Errors(ListMaterialSlipTasks query) =>
        new ListMaterialSlipTasksValidator().Validate(query).Errors.Select(error => error.ErrorMessage).ToList();

    private static ListMaterialSlipTasks Ready(DateOnly? from = null, DateOnly? to = null, Guid? departmentId = null, int page = 1, int pageSize = 100) =>
        new(MaterialSlipMode.Ready, departmentId, from ?? Day, to, page, pageSize);

    private static ListMaterialSlipTasks ByLocation(Guid? departmentId, DateOnly? from = null, DateOnly? to = null) =>
        new(MaterialSlipMode.Location, departmentId, from ?? Day, to);

    // ---- L-01: Zeitraum ----------------------------------------------------------------------

    /// <summary>Berichtigt F-Ms-10: Im Original laden beide Felder leer alle Etappen von 2000 bis 2050.</summary>
    [Fact]
    public void L01_Datum_von_ist_Pflicht()
    {
        Errors(new ListMaterialSlipTasks(MaterialSlipMode.Ready, null, default, null))
            .Should().Equal("Bitte das Datum (Von) eingeben.");
        Errors(new ListMaterialSlipTasks(MaterialSlipMode.Ready, null, default, Day))
            .Should().Contain("Bitte das Datum (Von) eingeben.", "nur «bis» lädt im Original alles ab 2000");
    }

    [Fact]
    public async Task L01_Bis_leer_heisst_derselbe_Tag()
    {
        Errors(Ready()).Should().BeEmpty();

        var result = await Handler(Clerk()).Handle(Ready(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        Reader.LastMaterialSlipCriteria!.DateFrom.Should().Be(Day);
        Reader.LastMaterialSlipCriteria.DateTo.Should().Be(Day);
    }

    [Fact]
    public void L01_Bis_darf_nicht_vor_von_liegen()
    {
        Errors(Ready(Day, Day.AddDays(-1))).Should().Equal("Das Datum «bis» darf nicht vor dem Datum (Von) liegen.");
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    [InlineData(400, false)]
    public void L01_Der_Zeitraum_umfasst_hoechstens_31_Tage(int daysAfter, bool allowed)
    {
        var errors = Errors(Ready(Day, Day.AddDays(daysAfter)));

        if (allowed)
        {
            errors.Should().BeEmpty();
        }
        else
        {
            errors.Should().Equal("Der Zeitraum umfasst höchstens 31 Tage.");
        }
    }

    [Fact]
    public async Task L01_Nur_Etappen_im_Zeitraum_erscheinen()
    {
        var order = await AddOrderAsync(30_500_001);
        await AddMaterialTaskAsync(order, 1, date: Day.AddDays(-1));
        var first = await AddMaterialTaskAsync(order, 2, date: Day);
        var last = await AddMaterialTaskAsync(order, 3, date: Day.AddDays(2));
        await AddMaterialTaskAsync(order, 4, date: Day.AddDays(3));

        var result = await Handler(Clerk()).Handle(Ready(Day, Day.AddDays(2)), CancellationToken.None);

        result.Value.Items.Select(row => row.TaskId).Should().Equal(first.Id.Value, last.Id.Value);
    }

    // ---- L-02: Ansicht Bereitstellen ----------------------------------------------------------

    [Fact]
    public async Task L02_Bereitstellen_zeigt_die_erfassten_Etappen_der_eigenen_Auftraege()
    {
        var own = await AddOrderAsync(30_500_001, Anna);
        var foreign = await AddOrderAsync(30_500_002, Beat);
        var captured = await AddMaterialTaskAsync(own, 1, status: 15);
        await AddMaterialTaskAsync(own, 2, status: 20);
        await AddMaterialTaskAsync(own, 3, status: 25);
        await AddMaterialTaskAsync(foreign, 1, status: 15);

        var result = await Handler(Clerk()).Handle(Ready(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var row = result.Value.Items.Should().ContainSingle().Subject;
        row.TaskId.Should().Be(captured.Id.Value);
        row.OrderId.Should().Be(own.Id.Value);
        row.OrderNumber.Should().Be(30_500_001);
        row.TaskNumber.Should().Be(1);
        row.TaskName.Should().Be("Etappe 1");
        row.Status.Should().Be(15);
        row.IsReady.Should().BeFalse();
        row.CustomerId.Should().Be(own.CustomerId);
        Reader.LastMaterialSlipCriteria!.ResponsibleUserId.Should().Be(Anna, "der Server setzt den angemeldeten Benutzer");
        Reader.LastMaterialSlipCriteria.ByLocation.Should().BeFalse();
    }

    /// <summary>
    /// MS-01, berichtigt F-Ms-13: Das Original zählt Lagermiete und gelöschte Positionen als Material
    /// (<c>P/usp_ORDE_GetOrderTaskStatusLocation.sql:89-98</c>), der Schein selbst nicht.
    /// </summary>
    [Fact]
    public async Task L02_Material_ist_Verkauf_oder_Miete_ohne_Lagermiete_und_nicht_geloescht()
    {
        var order = await AddOrderAsync(30_500_001);
        var sale = await AddTaskAsync(order, 1);
        await AddPositionAsync(order, sale, groupType: 1);
        var rent = await AddTaskAsync(order, 2);
        await AddPositionAsync(order, rent, groupType: 3);
        await AddTaskAsync(order, 3);
        var service = await AddTaskAsync(order, 4);
        await AddPositionAsync(order, service, groupType: 2);
        var warehouseRent = await AddTaskAsync(order, 5);
        await AddPositionAsync(order, warehouseRent, groupType: 3, isWarehouseRent: true);
        var deleted = await AddTaskAsync(order, 6);
        Positions.Remove(await AddPositionAsync(order, deleted, groupType: 1));

        var result = await Handler(Clerk()).Handle(Ready(), CancellationToken.None);

        result.Value.Items.Select(row => row.TaskNumber).Should().Equal(1, 2);
    }

    [Fact]
    public async Task L02_Geloeschte_Etappen_und_Etappen_geloeschter_Auftraege_fehlen()
    {
        var order = await AddOrderAsync(30_500_001);
        var kept = await AddMaterialTaskAsync(order, 1);
        Tasks.Remove(await AddMaterialTaskAsync(order, 2));
        var gone = await AddOrderAsync(30_500_002);
        await AddMaterialTaskAsync(gone, 1);
        Orders.Remove(gone);

        var result = await Handler(Clerk()).Handle(Ready(), CancellationToken.None);

        result.Value.Items.Select(row => row.TaskId).Should().Equal(kept.Id.Value);
    }

    // ---- L-11: Bereich = Dispositionsbereich der Etappe ---------------------------------------

    [Fact]
    public async Task L11_Der_Bereich_vergleicht_den_Dispositionsbereich_der_Etappe()
    {
        var order = await AddOrderAsync(30_500_001);
        var zurich = await AddMaterialTaskAsync(order, 1, departmentId: Zurich);
        await AddMaterialTaskAsync(order, 2, departmentId: Bern);
        var none = await AddMaterialTaskAsync(order, 3);

        var filtered = await Handler(Clerk()).Handle(Ready(departmentId: Zurich), CancellationToken.None);
        var all = await Handler(Clerk()).Handle(Ready(), CancellationToken.None);

        filtered.Value.Items.Select(row => row.TaskId).Should().Equal(zurich.Id.Value);
        all.Value.Items.Should().HaveCount(3, "ohne Bereich erscheinen auch Etappen ohne Dispositionsbereich (Original: nie)");
        all.Value.Items.Select(row => row.TaskId).Should().Contain(none.Id.Value);
    }

    // ---- L-03: Ansicht Standort ---------------------------------------------------------------

    /// <summary>Berichtigt F-Ms-07: Im Original zeigt die Ansicht Standort ohne Bereich nichts (Vergleich mit NULL).</summary>
    [Fact]
    public void L03_Standort_verlangt_einen_Bereich()
    {
        Errors(ByLocation(null)).Should().Equal("Bitte einen Dispositionsbereich wählen.");
        Errors(ByLocation(Guid.Empty)).Should().Equal("Bitte einen Dispositionsbereich wählen.");
        Errors(ByLocation(Zurich)).Should().BeEmpty();
        Errors(Ready()).Should().BeEmpty("die Ansicht Bereitstellen kommt ohne Bereich aus");
    }

    [Fact]
    public async Task L03_Standort_zeigt_alle_Etappen_des_Bereichs_in_jedem_Status()
    {
        var own = await AddOrderAsync(30_500_001, Anna);
        var foreign = await AddOrderAsync(30_500_002, Beat);
        await AddMaterialTaskAsync(own, 1, status: 15, departmentId: Zurich);
        var ready = await AddTaskAsync(foreign, 1, status: 20, departmentId: Zurich, locationId: Location1);
        await AddPositionAsync(foreign, ready);
        await AddMaterialTaskAsync(foreign, 2, status: 40, departmentId: Zurich);
        await AddMaterialTaskAsync(foreign, 3, status: 25, departmentId: Bern);
        await AddTaskAsync(foreign, 4, status: 25, departmentId: Zurich);

        var result = await Handler(Dispatcher()).Handle(ByLocation(Zurich), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Items.Select(row => (row.OrderNumber, row.TaskNumber, row.Status, row.IsReady)).Should().Equal(
            (30_500_001, 1, 15, false),
            (30_500_002, 1, 20, true),
            (30_500_002, 2, 40, true));
        result.Value.Items[1].LocationId.Should().Be(Location1);
        Reader.LastMaterialSlipCriteria!.ByLocation.Should().BeTrue();
        Reader.LastMaterialSlipCriteria.ResponsibleUserId.Should().BeNull("die Ansicht Standort gilt für alle Sachbearbeiter");
    }

    // ---- L-06: Sortierung und Blättern --------------------------------------------------------

    [Fact]
    public async Task L06_Sortiert_nach_Datum_Auftragsnummer_Etappennummer()
    {
        var second = await AddOrderAsync(30_500_002);
        var first = await AddOrderAsync(30_500_001);
        await AddMaterialTaskAsync(second, 2, date: Day);
        await AddMaterialTaskAsync(second, 1, date: Day);
        await AddMaterialTaskAsync(first, 1, date: Day.AddDays(1));
        await AddMaterialTaskAsync(first, 2, date: Day);

        var result = await Handler(Clerk()).Handle(Ready(Day, Day.AddDays(1)), CancellationToken.None);

        result.Value.Items.Select(row => (row.DateFrom, row.OrderNumber, row.TaskNumber)).Should().Equal(
            (Day, 30_500_001, 2),
            (Day, 30_500_002, 1),
            (Day, 30_500_002, 2),
            (Day.AddDays(1), 30_500_001, 1));
    }

    [Fact]
    public async Task L06_Blaettert_auf_dem_Server()
    {
        var order = await AddOrderAsync(30_500_001);
        for (var number = 1; number <= 5; number++)
        {
            await AddMaterialTaskAsync(order, number);
        }

        var result = await Handler(Clerk()).Handle(Ready(page: 2, pageSize: 2), CancellationToken.None);

        result.Value.Items.Select(row => row.TaskNumber).Should().Equal(3, 4);
        result.Value.TotalCount.Should().Be(5);
        result.Value.Page.Should().Be(2);
        result.Value.PageSize.Should().Be(2);
        Reader.LastSkip.Should().Be(2);
        Reader.LastTake.Should().Be(2);
    }

    [Fact]
    public void L06_Eine_Seite_hat_hoechstens_100_Zeilen()
    {
        Errors(Ready(pageSize: 100)).Should().BeEmpty();
        Errors(Ready(pageSize: 101)).Should().Equal("Eine Seite hat 1 bis 100 Zeilen.");
        Errors(Ready(pageSize: 0)).Should().Equal("Eine Seite hat 1 bis 100 Zeilen.");
        Errors(Ready(page: 0)).Should().Equal("Die Seite beginnt bei 1.");
        Errors(new ListMaterialSlipTasks((MaterialSlipMode)7, null, Day, null)).Should().Equal("Diese Ansicht gibt es nicht.");
        new ListMaterialSlipTasks(MaterialSlipMode.Ready, null, Day, null).PageSize.Should().Be(PaperListLimits.PageSize);
    }

    // ---- R-01, R-02: Rechte -------------------------------------------------------------------

    [Fact]
    public async Task R01_Die_Liste_verlangt_das_Leserecht_der_Maske()
    {
        var result = await Handler(User(PaperListPermissions.MaterialSlipsEdit, "order.orders.view")).Handle(Ready(), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be("order.materialslips.view");
        Reader.LastMaterialSlipCriteria.Should().BeNull("ohne Recht wird nichts gelesen");
    }

    [Fact]
    public async Task R01_Bereitstellen_lesen_genuegt_das_Leserecht()
    {
        var order = await AddOrderAsync(30_500_001);
        await AddMaterialTaskAsync(order);

        var result = await Handler(User(PaperListPermissions.MaterialSlipsView)).Handle(Ready(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Items.Should().ContainSingle();
    }

    /// <summary>Berichtigt F-Ms-09: Im Original entscheidet fest die Rolle 12; die Rolle 35 erhält die falsche Ansicht.</summary>
    [Fact]
    public async Task R02_Standort_verlangt_das_Aenderungsrecht_der_Maske_und_der_Tafel()
    {
        var withoutBoard = await Handler(Clerk()).Handle(ByLocation(Zurich), CancellationToken.None);
        var withoutEdit = await Handler(User(PaperListPermissions.MaterialSlipsView, PaperListPermissions.SetLocation))
            .Handle(ByLocation(Zurich), CancellationToken.None);
        var both = await Handler(Dispatcher()).Handle(ByLocation(Zurich), CancellationToken.None);

        withoutBoard.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be("disposition.board.edit");
        withoutEdit.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be("order.materialslips.edit");
        both.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task L02_Ohne_angemeldeten_Benutzer_gibt_es_keine_eigenen_Auftraege()
    {
        var anonymous = new OrderTestUser(PaperListPermissions.MaterialSlipsView) { Id = null };

        var result = await Handler(anonymous).Handle(Ready(), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }
}
