using FluentAssertions;
using Helios.Modules.Order.Application.PaperLists;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.PaperLists;

/// <summary>
/// Liste der Maske «Materialschein drucken» (Entwurf Materialschein L-07, L-08, L-11, L-13, R-01).
/// </summary>
public sealed class DeliveryNoteListTests : PaperListTestBase
{
    private static readonly string[] Rights = [PaperListPermissions.DeliveryNotesView];

    private ListDeliveryNoteTasksHandler Handler(OrderTestUser? user = null) => new(Reader, Dossiers, user ?? User(Rights));

    private static ListDeliveryNoteTasks Query(bool copy = false, Guid? departmentId = null, DateOnly? date = null) =>
        new(date ?? Day, departmentId, copy);

    /// <summary>Berichtigt F-Ms-10: Ohne Datum lädt das Original alle Etappen seit 2009.</summary>
    [Fact]
    public void L07_Der_Tag_ist_Pflicht()
    {
        new ListDeliveryNoteTasksValidator().Validate(new ListDeliveryNoteTasks(default, null, false)).Errors
            .Select(error => error.ErrorMessage).Should().Equal("Bitte das Datum (Von) eingeben.");
        new ListDeliveryNoteTasksValidator().Validate(Query()).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task L07_Zeigt_die_Etappen_des_Tages_mit_Material_ab_Status_15()
    {
        var order = await AddOrderAsync(30_500_001);
        var captured = await AddMaterialTaskAsync(order, 1, positionStatus: 15);
        var printed = await AddMaterialTaskAsync(order, 2, positionStatus: 22);
        await AddMaterialTaskAsync(order, 3, positionStatus: 10);
        await AddTaskAsync(order, 4);
        var service = await AddTaskAsync(order, 5);
        await AddPositionAsync(order, service, groupType: 2);
        var warehouseRent = await AddTaskAsync(order, 6);
        await AddPositionAsync(order, warehouseRent, groupType: 3, isWarehouseRent: true);
        await AddMaterialTaskAsync(order, 7, date: Day.AddDays(1));

        var result = await Handler().Handle(Query(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Rows.Select(row => row.TaskId).Should().Equal(captured.Id.Value, printed.Id.Value);
        result.Value.IsTruncated.Should().BeFalse();
        Reader.LastDeliveryNoteCriteria!.PrintedOnly.Should().BeFalse();
        Reader.LastTake.Should().Be(501, "501 Zeilen zeigen das Abschneiden (L-13)");
    }

    [Fact]
    public async Task L07_Kopie_zeigt_nur_Etappen_mit_einer_Materialposition_ab_22()
    {
        var order = await AddOrderAsync(30_500_001);
        await AddMaterialTaskAsync(order, 1, positionStatus: 15);
        await AddMaterialTaskAsync(order, 2, positionStatus: 21);
        var printed = await AddMaterialTaskAsync(order, 3, positionStatus: 22);
        var invoiced = await AddMaterialTaskAsync(order, 4, positionStatus: 45);

        var result = await Handler().Handle(Query(copy: true), CancellationToken.None);

        result.Value.Rows.Select(row => row.TaskId).Should().Equal(printed.Id.Value, invoiced.Id.Value);
        result.Value.Rows.Should().OnlyContain(row => row.IsPrinted);
    }

    /// <summary>L-07: kein Filter auf Status der Etappe, Dossier oder «In Disposition anzeigen».</summary>
    [Fact]
    public async Task L07_Status_der_Etappe_Dossier_und_Disposition_filtern_nicht()
    {
        var inactive = Dossiers.Add(null, Zurich, isActive: false, number: 305_26_12_001);
        var withDossier = await AddOrderAsync(30_500_001, dossierId: inactive.Id);
        var withoutDossier = await AddOrderAsync(30_500_002);
        await AddMaterialTaskAsync(withDossier, 1, status: 99);
        await AddMaterialTaskAsync(withoutDossier, 1, status: 15, showInScheduling: false);

        var result = await Handler().Handle(Query(), CancellationToken.None);

        result.Value.Rows.Select(row => (row.OrderNumber, row.Status, row.DossierNumber)).Should().Equal(
            (30_500_001, 99, (long?)305_26_12_001),
            (30_500_002, 15, null));
        result.Value.Warnings.Should().BeEmpty();
        Dossiers.ManyCalls.Should().Be(1, "alle Dossiernummern in einem Aufruf (K-2)");
    }

    [Fact]
    public async Task L08_Gedruckt_heisst_mindestens_eine_Materialposition_ab_22_und_die_Liste_ist_sortiert()
    {
        var second = await AddOrderAsync(30_500_002, customerAddressId: Guid.Parse("0b0b0000-0000-4000-8000-000000000001"));
        var first = await AddOrderAsync(30_500_001);
        var mixed = await AddTaskAsync(second, 2, depotTime: new TimeOnly(7, 30));
        await AddPositionAsync(second, mixed, status: 15);
        await AddPositionAsync(second, mixed, status: 22, sequence: 2);
        var onlyWarehouseRentPrinted = await AddTaskAsync(second, 1);
        await AddPositionAsync(second, onlyWarehouseRentPrinted, status: 15);
        await AddPositionAsync(second, onlyWarehouseRentPrinted, groupType: 3, isWarehouseRent: true, status: 22, sequence: 2);
        await AddMaterialTaskAsync(first, 1, positionStatus: 20);

        var result = await Handler().Handle(Query(), CancellationToken.None);

        result.Value.Rows.Select(row => (row.OrderNumber, row.TaskNumber, row.IsPrinted)).Should().Equal(
            (30_500_001, 1, false),
            (30_500_002, 1, false),
            (30_500_002, 2, true));
        var row = result.Value.Rows[2];
        row.DepotTimeFrom.Should().Be(new TimeOnly(7, 30));
        row.CustomerId.Should().Be(second.CustomerId);
        row.CustomerAddressId.Should().Be(second.CustomerAddressId);
        row.DateFrom.Should().Be(Day);
    }

    [Fact]
    public async Task L11_Der_Bereich_vergleicht_den_Dispositionsbereich_und_ohne_Bereich_erscheinen_alle()
    {
        var order = await AddOrderAsync(30_500_001);
        var zurich = await AddMaterialTaskAsync(order, 1, departmentId: Zurich);
        await AddMaterialTaskAsync(order, 2, departmentId: Bern);
        await AddMaterialTaskAsync(order, 3);

        var filtered = await Handler().Handle(Query(departmentId: Zurich), CancellationToken.None);
        var all = await Handler().Handle(Query(), CancellationToken.None);
        var emptyId = await Handler().Handle(Query(departmentId: Guid.Empty), CancellationToken.None);

        filtered.Value.Rows.Select(row => row.TaskId).Should().Equal(zurich.Id.Value);
        all.Value.Rows.Should().HaveCount(3, "Etappen ohne Dispositionsbereich zeigt das Original nie, der Nachbau ohne Filter schon");
        emptyId.Value.Rows.Should().HaveCount(3, "die leere Id ist kein Bereich");
    }

    [Fact]
    public async Task L13_Mehr_als_500_Treffer_werden_abgeschnitten_und_gemeldet()
    {
        var order = await AddOrderAsync(30_500_001);
        for (var number = 1; number <= 501; number++)
        {
            await AddMaterialTaskAsync(order, number);
        }

        var result = await Handler().Handle(Query(), CancellationToken.None);

        result.Value.Rows.Should().HaveCount(500);
        result.Value.Rows[^1].TaskNumber.Should().Be(500);
        result.Value.IsTruncated.Should().BeTrue();
        result.Value.Warnings.Should().Equal("Mehr als 500 Treffer; bitte einen Bereich wählen");
    }

    [Fact]
    public async Task L13_Genau_500_Treffer_sind_vollstaendig()
    {
        var order = await AddOrderAsync(30_500_001);
        for (var number = 1; number <= 500; number++)
        {
            await AddMaterialTaskAsync(order, number);
        }

        var result = await Handler().Handle(Query(), CancellationToken.None);

        result.Value.Rows.Should().HaveCount(500);
        result.Value.IsTruncated.Should().BeFalse();
        result.Value.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_angeschlossenes_Dossier_fehlt_nur_die_Nummer()
    {
        Dossiers.IsAvailable = false;
        var order = await AddOrderAsync(30_500_001, dossierId: Guid.NewGuid());
        await AddMaterialTaskAsync(order, 1);

        var result = await Handler().Handle(Query(), CancellationToken.None);

        result.Value.Rows.Should().ContainSingle().Which.DossierNumber.Should().BeNull();
        result.Value.Warnings.Should().Equal("Das Dossier ist nicht angeschlossen; die Dossier-Nr. fehlt.");
        Dossiers.ManyCalls.Should().Be(0);
    }

    [Fact]
    public async Task R01_Die_Liste_verlangt_das_Leserecht_der_Maske()
    {
        var result = await Handler(User(PaperListPermissions.OrderSlipsView, PaperListPermissions.DeliveryNotesEdit, "order.orders.view"))
            .Handle(Query(), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be("order.deliverynotes.view");
        Reader.LastDeliveryNoteCriteria.Should().BeNull();
    }
}

/// <summary>
/// Liste der Maske «Auftragsscheine drucken» (Entwurf Materialschein L-09 bis L-13, R-01, R-04).
/// </summary>
public sealed class OrderSlipListTests : PaperListTestBase
{
    private static readonly string[] Rights = [PaperListPermissions.OrderSlipsView];

    private ListOrderSlipTasksHandler Handler(OrderTestUser? user = null) => new(Reader, Dossiers, Users, user ?? User(Rights));

    private static ListOrderSlipTasks Query(bool copy = false, bool notScheduled = false, Guid? departmentId = null, DateOnly? date = null) =>
        new(date ?? Day, departmentId, copy, notScheduled);

    private Guid ActiveDossier(long number = 305_26_12_001) => Dossiers.Add(null, Zurich, number: number).Id;

    [Fact]
    public void L09_Der_Tag_ist_Pflicht()
    {
        new ListOrderSlipTasksValidator().Validate(new ListOrderSlipTasks(default, null, false, false)).Errors
            .Select(error => error.ErrorMessage).Should().Equal("Bitte das Datum (Von) eingeben.");
        new ListOrderSlipTasksValidator().Validate(Query()).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task L09_Zeigt_disponierte_Etappen_des_Tages_mit_Anzeige_in_der_Disposition_und_aktivem_Dossier()
    {
        var order = await AddOrderAsync(30_500_001, dossierId: ActiveDossier());
        var shown = await AddTaskAsync(order, 1, status: 25);
        await AddAssignmentAsync(shown);
        var hidden = await AddTaskAsync(order, 2, status: 25, showInScheduling: false);
        await AddAssignmentAsync(hidden);
        var otherDay = await AddTaskAsync(order, 3, status: 25, date: Day.AddDays(1));
        await AddAssignmentAsync(otherDay);

        var result = await Handler().Handle(Query(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var row = result.Value.Rows.Should().ContainSingle().Subject;
        row.TaskId.Should().Be(shown.Id.Value);
        row.DossierNumber.Should().Be(305_26_12_001);
        row.Status.Should().Be(25);
        row.IsPrinted.Should().BeFalse();
        result.Value.Warnings.Should().BeEmpty();
        Reader.LastTake.Should().Be(501);
    }

    /// <summary>L-09: Der Auftragsschein braucht kein Material (anders als die Materialschein-Masken).</summary>
    [Fact]
    public async Task L09_Etappen_ohne_Material_erscheinen()
    {
        var order = await AddOrderAsync(30_500_001, dossierId: ActiveDossier());
        var task = await AddTaskAsync(order, 1, status: 25);
        await AddAssignmentAsync(task);

        var result = await Handler().Handle(Query(), CancellationToken.None);

        result.Value.Rows.Should().ContainSingle();
    }

    [Fact]
    public async Task L09_Nur_Auftraege_mit_aktivem_Dossier_erscheinen()
    {
        var active = await AddOrderAsync(30_500_001, dossierId: ActiveDossier());
        var inactive = await AddOrderAsync(30_500_002, dossierId: Dossiers.Add(null, Zurich, isActive: false).Id);
        var deleted = await AddOrderAsync(30_500_003, dossierId: Dossiers.Add(null, Zurich, isDeleted: true).Id);
        var unknown = await AddOrderAsync(30_500_004, dossierId: Guid.NewGuid());
        var without = await AddOrderAsync(30_500_005);
        var closed = await AddOrderAsync(30_500_006, dossierId: Dossiers.Add(null, Zurich, isOpen: false).Id);
        foreach (var order in new[] { active, inactive, deleted, unknown, without, closed })
        {
            await AddAssignmentAsync(await AddTaskAsync(order, 1, status: 25));
        }

        var result = await Handler().Handle(Query(), CancellationToken.None);

        result.Value.Rows.Select(row => row.OrderNumber).Should().Equal(
            [30_500_001, 30_500_006],
            "«aktiv» ist das Kennzeichen des Dossiers; ein abgeschlossenes Dossier bleibt aktiv (Original: bitActive)");
        Dossiers.ManyCalls.Should().Be(1);
    }

    [Fact]
    public async Task L09_Sortiert_nach_Depot_Zeit_Auftragsnummer_Etappennummer_ohne_Zeit_zuletzt()
    {
        var dossier = ActiveDossier();
        var second = await AddOrderAsync(30_500_002, dossierId: dossier);
        var first = await AddOrderAsync(30_500_001, dossierId: dossier);
        await AddAssignmentAsync(await AddTaskAsync(second, 1, status: 25));
        await AddAssignmentAsync(await AddTaskAsync(second, 2, status: 25, depotTime: new TimeOnly(8, 0)));
        await AddAssignmentAsync(await AddTaskAsync(first, 2, status: 25, depotTime: new TimeOnly(8, 0)));
        await AddAssignmentAsync(await AddTaskAsync(first, 1, status: 25, depotTime: new TimeOnly(8, 0)));
        await AddAssignmentAsync(await AddTaskAsync(first, 3, status: 25, depotTime: new TimeOnly(6, 30)));

        var result = await Handler().Handle(Query(), CancellationToken.None);

        result.Value.Rows.Select(row => (row.DepotTimeFrom, row.OrderNumber, row.TaskNumber)).Should().Equal(
            ((TimeOnly?)new TimeOnly(6, 30), 30_500_001, 3),
            (new TimeOnly(8, 0), 30_500_001, 1),
            (new TimeOnly(8, 0), 30_500_001, 2),
            (new TimeOnly(8, 0), 30_500_002, 2),
            (null, 30_500_002, 1));
    }

    // ---- L-10: Entscheidungstabelle -----------------------------------------------------------

    [Theory]
    [InlineData(false, false, 25, 25, true)]
    [InlineData(false, true, 0, 24, false)]
    [InlineData(true, false, 26, 99, true)]
    [InlineData(true, true, 26, 99, false)]
    public void L10_Statusfenster_und_Zuteilung(bool copy, bool notScheduled, int from, int to, bool requiresAssignment)
    {
        OrderSlipSelection.StatusRange(copy, notScheduled).Should().Be((from, to, requiresAssignment));
    }

    /// <summary>Etappen 1 bis 8: Status 15, 24, 25, 26, 99 je mit Zuteilung, dazu 25, 26 und 15 ohne.</summary>
    [Theory]
    [InlineData(false, false, new[] { 3 })]
    [InlineData(false, true, new[] { 1, 2, 8 })]
    [InlineData(true, false, new[] { 4, 5 })]
    [InlineData(true, true, new[] { 4, 5, 7 })]
    public async Task L10_Die_Kaestchen_waehlen_Status_und_Zuteilung(bool copy, bool notScheduled, int[] expected)
    {
        var order = await AddOrderAsync(30_500_001, dossierId: ActiveDossier());
        var number = 0;
        foreach (var status in new[] { 15, 24, 25, 26, 99 })
        {
            await AddAssignmentAsync(await AddTaskAsync(order, ++number, status: status));
        }

        await AddTaskAsync(order, ++number, status: 25);
        await AddTaskAsync(order, ++number, status: 26);
        await AddTaskAsync(order, ++number, status: 15);

        var result = await Handler().Handle(Query(copy, notScheduled), CancellationToken.None);

        result.Value.Rows.Select(row => row.TaskNumber).Should().BeEquivalentTo(expected);
        result.Value.Rows.Should().OnlyContain(row => row.IsPrinted == row.Status >= 26, "«gedruckt» = Status der Etappe ab 26");
    }

    [Fact]
    public async Task L10_Eine_geloeschte_Zuteilung_zaehlt_nicht()
    {
        var order = await AddOrderAsync(30_500_001, dossierId: ActiveDossier());
        var task = await AddTaskAsync(order, 1, status: 25);
        await AddAssignmentAsync(task);
        Assignments.Remove(Assignments.All.Single());

        var result = await Handler().Handle(Query(), CancellationToken.None);

        result.Value.Rows.Should().BeEmpty();
    }

    // ---- L-11, L-12: Bereich ------------------------------------------------------------------

    private async Task SeedTwoDepartmentsAsync()
    {
        var order = await AddOrderAsync(30_500_001, dossierId: ActiveDossier());
        await AddAssignmentAsync(await AddTaskAsync(order, 1, status: 25, departmentId: Zurich));
        await AddAssignmentAsync(await AddTaskAsync(order, 2, status: 25, departmentId: Bern));
        await AddAssignmentAsync(await AddTaskAsync(order, 3, status: 25));
    }

    [Fact]
    public async Task L11_Der_Bereich_vergleicht_den_Dispositionsbereich_der_Etappe()
    {
        await SeedTwoDepartmentsAsync();

        var filtered = await Handler().Handle(Query(departmentId: Bern), CancellationToken.None);
        var all = await Handler().Handle(Query(), CancellationToken.None);

        filtered.Value.Rows.Select(row => row.TaskNumber).Should().Equal(2);
        all.Value.Rows.Select(row => row.TaskNumber).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task L12_Fuer_Nicht_Administratoren_gilt_immer_der_eigene_Bereich()
    {
        await SeedTwoDepartmentsAsync();
        Users.Departments[Anna] = Zurich;

        var other = await Handler().Handle(Query(departmentId: Bern), CancellationToken.None);
        var none = await Handler().Handle(Query(), CancellationToken.None);

        other.Value.Rows.Select(row => row.TaskNumber).Should().Equal([1], "der Server erzwingt den eigenen Bereich, auch gegen die Abfrage");
        none.Value.Rows.Select(row => row.TaskNumber).Should().Equal(1);
        Reader.LastOrderSlipCriteria!.SchedulingDepartmentId.Should().Be(Zurich);
    }

    [Fact]
    public async Task L12_Administratoren_waehlen_den_Bereich_frei()
    {
        await SeedTwoDepartmentsAsync();
        Users.Departments[Anna] = Zurich;
        var administrator = Administrator(Rights);

        var other = await Handler(administrator).Handle(Query(departmentId: Bern), CancellationToken.None);
        var all = await Handler(administrator).Handle(Query(), CancellationToken.None);

        other.Value.Rows.Select(row => row.TaskNumber).Should().Equal(2);
        all.Value.Rows.Should().HaveCount(3);
        Users.Calls.Should().Be(0, "für Administratoren braucht es den eigenen Bereich nicht");
    }

    [Fact]
    public async Task L12_Ohne_eigenen_Bereich_oder_ohne_Systemverwaltung_entscheidet_das_Recht()
    {
        await SeedTwoDepartmentsAsync();

        var withoutDepartment = await Handler().Handle(Query(departmentId: Bern), CancellationToken.None);
        Users.Departments[Anna] = Zurich;
        Users.IsAvailable = false;
        var withoutAdministration = await Handler().Handle(Query(), CancellationToken.None);

        withoutDepartment.Value.Rows.Select(row => row.TaskNumber).Should().Equal(2);
        withoutAdministration.Value.Rows.Should().HaveCount(3);
    }

    // ---- L-13: Grenze und fehlendes Dossier ---------------------------------------------------

    [Fact]
    public async Task L13_Ohne_angeschlossenes_Dossier_entfaellt_der_Filter_mit_Hinweis()
    {
        Dossiers.IsAvailable = false;
        var with = await AddOrderAsync(30_500_001, dossierId: Guid.NewGuid());
        var without = await AddOrderAsync(30_500_002);
        await AddAssignmentAsync(await AddTaskAsync(with, 1, status: 25));
        await AddAssignmentAsync(await AddTaskAsync(without, 1, status: 25));

        var result = await Handler().Handle(Query(), CancellationToken.None);

        result.Value.Rows.Should().HaveCount(2);
        result.Value.Rows.Should().OnlyContain(row => row.DossierNumber == null);
        result.Value.Warnings.Should().Equal("Das Dossier ist nicht angeschlossen; der Filter «Dossier aktiv» entfällt und die Dossier-Nr. fehlt.");
    }

    /// <summary>L-13: Der Leser liefert bis zu 501 Zeilen; der Filter «Dossier aktiv» wirkt danach.</summary>
    [Fact]
    public async Task L13_Mehr_als_500_Treffer_werden_vor_dem_Dossierfilter_abgeschnitten_und_gemeldet()
    {
        var active = await AddOrderAsync(30_500_001, dossierId: ActiveDossier());
        var without = await AddOrderAsync(30_500_002);
        for (var number = 1; number <= 300; number++)
        {
            await AddTaskAsync(active, number, status: 15);
            await AddTaskAsync(without, number, status: 15);
        }

        var result = await Handler().Handle(Query(notScheduled: true), CancellationToken.None);

        result.Value.IsTruncated.Should().BeTrue();
        result.Value.Warnings.Should().Equal("Mehr als 500 Treffer; bitte einen Bereich wählen");
        result.Value.Rows.Should().HaveCount(300, "von den ersten 500 Zeilen bleiben die mit aktivem Dossier");
        result.Value.Rows.Should().OnlyContain(row => row.OrderNumber == 30_500_001);
    }

    [Fact]
    public async Task R01_Die_Liste_verlangt_das_Leserecht_der_Maske()
    {
        var result = await Handler(User(PaperListPermissions.DeliveryNotesView, PaperListPermissions.OrderSlipsEdit, "order.orders.view"))
            .Handle(Query(), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be("order.orderslips.view");
        Reader.LastOrderSlipCriteria.Should().BeNull();
    }
}
