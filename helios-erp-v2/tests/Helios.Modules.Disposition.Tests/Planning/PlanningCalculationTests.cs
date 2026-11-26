using FluentAssertions;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Application.Planning;
using Helios.Modules.Disposition.Domain.Rules;
using static Helios.Modules.Disposition.Tests.Planning.PlanningSample;

namespace Helios.Modules.Disposition.Tests.Planning;

/// <summary>
/// Rechnungen der Maske «Planung» über den Datensätzen der Ports (Entwurf Disposition 4.4, 5.8):
/// Auswahl, verfügbare Menge, Abzüge, Restmenge je Tag, Ressourcen-Übersicht.
/// </summary>
public sealed class PlanningCalculationTests
{
    private static PlanningTask Planned(DispoTask task, params DemandLine[] demand) =>
        new(task, null, PlanningCalculation.WindowOf(task), demand);

    private static DemandLine Person(Guid function, decimal quantity) => new(function, DemandKinds.Person, 0, quantity);

    private static DemandLine Vehicles(Guid function, decimal quantity) => new(function, DemandKinds.Vehicle, 0, quantity);

    private static IReadOnlyList<DispoFunction> Rows => PlanningCalculation.FunctionRows(Functions);

    // ---- Auswahl (R-34) ---------------------------------------------------------------------------

    [Theory]
    [InlineData(14, false)]
    [InlineData(15, true)]
    [InlineData(25, true)]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public void Ohne_Wahl_gilt_der_Kopfstatus_15_bis_50(int orderStatus, bool expected)
    {
        var task = Task(orderStatus: orderStatus);

        PlanningCalculation.MatchesStatus(task, null).Should().Be(expected);
        PlanningCalculation.MatchesStatus(task, 0).Should().Be(expected);
    }

    [Fact]
    public void Mit_Wahl_gilt_genau_der_gewaehlte_Kopfstatus()
    {
        PlanningCalculation.MatchesStatus(Task(orderStatus: 25), 25).Should().BeTrue();
        PlanningCalculation.MatchesStatus(Task(orderStatus: 20), 25).Should().BeFalse();
        PlanningCalculation.MatchesStatus(Task(orderStatus: 60), 60).Should().BeTrue();
    }

    [Fact]
    public void Der_Balken_ist_die_Depot_Zeit_sonst_die_Kundenzeit_und_ohne_Zeit_gibt_es_keinen()
    {
        PlanningCalculation.WindowOf(Task(depotFrom: T(7), depotTo: T(17), customerFrom: T(8), customerTo: T(16)))
            .Should().Be(new PlanningWindow(T(7), T(17)));
        PlanningCalculation.WindowOf(Task(customerFrom: T(8), customerTo: T(16))).Should().Be(new PlanningWindow(T(8), T(16)));
        PlanningCalculation.WindowOf(Task()).Should().BeNull();
    }

    [Fact]
    public void Ein_Ende_das_nicht_nach_dem_Beginn_liegt_gilt_als_offen()
    {
        PlanningCalculation.WindowOf(Task(depotFrom: T(22), depotTo: T(6))).Should().Be(new PlanningWindow(T(22), null));
        PlanningCalculation.WindowOf(Task(depotFrom: T(8))).Should().Be(new PlanningWindow(T(8), null));
    }

    // ---- Zeilen und verfügbare Menge ----------------------------------------------------------------

    [Fact]
    public void Zeilen_sind_die_aktiven_Funktionen_der_Art_1_und_die_Fahrzeugtypen_Personen_zuerst_in_der_Reihenfolge_der_Maske()
    {
        Rows.Select(function => function.Id).Should().Equal(Leader, Packer, Truck);
    }

    [Fact]
    public void Verfuegbar_zaehlt_jeden_aktiven_Mitarbeiter_des_Bereichs_bei_seiner_Hauptfunktion_und_jedes_Fahrzeug_bei_seinem_Typ()
    {
        DispoStaff[] staff =
        [
            Staff(Packer),
            Staff(Packer, type: 2),                       // Mitarbeiter (tmp)
            Staff(Packer, type: 3),                       // Partner
            Staff(Leader),
            Staff(Packer, type: 4),                       // zählt nicht (Art ab 4)
            Staff(Packer, active: false),                 // nicht aktiv
            Staff(Packer, department: OtherDepartment),   // anderer Bereich
            Staff(null),                                  // ohne Funktion
        ];
        DispoVehicle[] vehicles = [Vehicle(Truck), Vehicle(Truck), Vehicle(Truck, active: false), Vehicle(null), Vehicle(Truck, department: OtherDepartment)];

        var available = PlanningCalculation.Available(staff, vehicles, Department);

        available.Should().BeEquivalentTo(new Dictionary<Guid, decimal> { [Packer] = 3m, [Leader] = 1m, [Truck] = 2m });
    }

    // ---- Abzüge («Ausfälle/Temporär») ---------------------------------------------------------------

    [Fact]
    public void Absenzen_der_verfuegbaren_Mitarbeiter_und_Fahrzeuge_sind_Abzuege_bei_ihrer_Funktion()
    {
        var anna = Staff(Packer);
        var bruno = Staff(Packer);
        var fremd = Staff(Packer, department: OtherDepartment);
        var truck = Vehicle(Truck);
        DispoAbsence[] absences =
        [
            new(DispoResourceKinds.Employee, anna.Id, Monday, null, null, 1),
            new(DispoResourceKinds.Employee, bruno.Id, Monday, null, null, null),
            new(DispoResourceKinds.Employee, bruno.Id, Monday.AddDays(1), T(13), T(17), null),
            new(DispoResourceKinds.Employee, fremd.Id, Monday, null, null, null),
            new(DispoResourceKinds.Vehicle, truck.Id, Monday, T(8), null, 2001),
            new(DispoResourceKinds.Employee, anna.Id, Monday.AddDays(5), null, null, 1),   // ausserhalb des Zeitraums
        ];

        var deductions = PlanningCalculation.Deductions(Monday, Monday.AddDays(1), Department, Rows, [anna, bruno, fremd], [truck], absences, [], []);

        deductions.Should().Equal(
            new PlanningDeductionDto(Packer, Monday, null, null, 2m),
            new PlanningDeductionDto(Truck, Monday, T(8), null, 1m),
            new PlanningDeductionDto(Packer, Monday.AddDays(1), T(13), T(17), 1m));
    }

    [Fact]
    public void Zuteilungen_gesperrter_Etappen_sind_Abzuege_an_jedem_ihrer_Tage_im_Zeitraum_Wuensche_nicht()
    {
        var locked = Task(
            status: 25,
            locked: true,
            assignments:
            [
                Assignment(DispoResourceKinds.Employee, Guid.NewGuid(), Packer, Monday, T(7), T(12)),
                Assignment(DispoResourceKinds.AgencyEmployee, Guid.NewGuid(), Packer, Monday, T(7), T(12)),
                Assignment(DispoResourceKinds.Vehicle, Guid.NewGuid(), Truck, Monday.AddDays(-1), T(6), T(18), dateTo: Monday.AddDays(3)),
                Assignment(DispoResourceKinds.Employee, Guid.NewGuid(), Leader, Monday, wish: true),
                Assignment(DispoResourceKinds.Employee, Guid.NewGuid(), null, Monday),
                Assignment(DispoResourceKinds.Employee, Guid.NewGuid(), Skill, Monday),   // Funktion ohne Zeile
            ]);

        var deductions = PlanningCalculation.Deductions(Monday, Monday.AddDays(1), Department, Rows, [], [], [], [], [locked]);

        deductions.Should().Equal(
            new PlanningDeductionDto(Packer, Monday, T(7), T(12), 2m),
            new PlanningDeductionDto(Truck, Monday, T(6), T(18), 1m),
            new PlanningDeductionDto(Truck, Monday.AddDays(1), T(6), T(18), 1m));
    }

    [Fact]
    public void Agentur_Ressourcen_zaehlen_an_jedem_Tag_ihrer_Gueltigkeit_negativ_und_heben_eine_ganztaegige_Absenz_auf()
    {
        var anna = Staff(Packer);
        DispoAgencyResource[] agency =
        [
            AgencyEmployee(Packer, Monday.AddDays(-3), Monday),          // nur am Montag im Zeitraum
            AgencyEmployee(Leader, Monday, Monday.AddDays(1)),
            AgencyEmployee(Leader, Monday, Monday.AddDays(1), active: false),
            AgencyEmployee(null, Monday, Monday.AddDays(1)),
        ];
        DispoAbsence[] absences = [new(DispoResourceKinds.Employee, anna.Id, Monday, null, null, null)];

        var deductions = PlanningCalculation.Deductions(Monday, Monday.AddDays(1), Department, Rows, [anna], [], absences, agency, []);

        // Packer am Montag: +1 Absenz, −1 Agentur = 0, die Zeile entfällt.
        deductions.Should().Equal(
            new PlanningDeductionDto(Leader, Monday, null, null, -1m),
            new PlanningDeductionDto(Leader, Monday.AddDays(1), null, null, -1m));
    }

    // ---- Restmenge (R-30, R-32, Reg. C-056) --------------------------------------------------------

    [Fact]
    public void Der_Bedarf_einer_offenen_Etappe_senkt_den_Rest_in_ihrem_Zeitfenster()
    {
        var task = Planned(Task(depotFrom: T(8), depotTo: T(12)), Person(Packer, 3m));

        var rows = PlanningCalculation.Rows(Monday, Monday, Rows, new Dictionary<Guid, decimal> { [Packer] = 4m }, [task], []);

        var packer = rows.Single(row => row.FunctionId == Packer);
        packer.Available.Should().Be(4m);
        packer.Name.Should().Be("Packer");
        packer.Days.Should().ContainSingle().Which.Runs.Should().Equal(
            new PlanningRunDto(T(0), T(8), 4m, 3),
            new PlanningRunDto(T(8), T(12), 1m, 3),
            new PlanningRunDto(T(12), TimeOnly.MaxValue, 4m, 3));
        rows.Single(row => row.FunctionId == Leader).Days.Single().Runs.Should().Equal(new PlanningRunDto(T(0), TimeOnly.MaxValue, 0m, 4));
    }

    [Fact]
    public void Der_Bedarf_einer_gesperrten_Etappe_wird_nur_einmal_abgezogen_ueber_ihre_Zuteilungen()
    {
        // Reg. C-056: Die Etappe verlangt zwei Packer und hat zwei zugeteilt. Abgezogen werden zwei, nicht vier.
        var dto = Task(
            status: 25,
            locked: true,
            depotFrom: T(8),
            depotTo: T(12),
            assignments:
            [
                Assignment(DispoResourceKinds.Employee, Guid.NewGuid(), Packer, Monday, T(8), T(12)),
                Assignment(DispoResourceKinds.Employee, Guid.NewGuid(), Packer, Monday, T(8), T(12)),
            ]);
        var task = Planned(dto, Person(Packer, 2m));
        var deductions = PlanningCalculation.Deductions(Monday, Monday, Department, Rows, [], [], [], [], [dto]);

        var rows = PlanningCalculation.Rows(Monday, Monday, Rows, new Dictionary<Guid, decimal> { [Packer] = 5m }, [task], deductions);

        rows.Single(row => row.FunctionId == Packer).Days.Single().Runs.Should().Equal(
            new PlanningRunDto(T(0), T(8), 5m, 3),
            new PlanningRunDto(T(8), T(12), 3m, 3),
            new PlanningRunDto(T(12), TimeOnly.MaxValue, 5m, 3));
    }

    [Fact]
    public void Etappen_ohne_Zeit_zaehlen_nicht_und_mehrtaegige_an_jedem_ihrer_Tage()
    {
        var untimed = Planned(Task(), Person(Packer, 9m));
        var threeDays = Planned(Task(dateTo: Monday.AddDays(2), depotFrom: T(6), depotTo: T(18)), Person(Packer, 14m));

        var rows = PlanningCalculation.Rows(Monday, Monday.AddDays(3), Rows, new Dictionary<Guid, decimal> { [Packer] = 2m }, [untimed, threeDays], []);

        var days = rows.Single(row => row.FunctionId == Packer).Days;
        days.Select(day => day.Date).Should().Equal(Monday, Monday.AddDays(1), Monday.AddDays(2), Monday.AddDays(3));
        days[0].Runs.Should().Equal(
            new PlanningRunDto(T(0), T(6), 2m, 3),
            new PlanningRunDto(T(6), T(18), -12m, 7),
            new PlanningRunDto(T(18), TimeOnly.MaxValue, 2m, 3));
        days[2].Runs.Should().Equal(days[0].Runs);
        days[3].Runs.Should().Equal(new PlanningRunDto(T(0), TimeOnly.MaxValue, 2m, 3));
    }

    [Fact]
    public void Abzuege_und_Agentur_Ressourcen_wirken_auf_den_Rest_ihrer_Funktion()
    {
        PlanningDeductionDto[] deductions =
        [
            new(Packer, Monday, null, null, 1m),          // Absenz, ganzer Tag
            new(Packer, Monday, T(13), T(17), 2m),        // disponierte Einsätze
            new(Leader, Monday, null, null, -2m),         // zwei Agenturmitarbeiter
        ];

        var rows = PlanningCalculation.Rows(Monday, Monday, Rows, new Dictionary<Guid, decimal> { [Packer] = 3m, [Leader] = 4m }, [], deductions);

        rows.Single(row => row.FunctionId == Packer).Days.Single().Runs.Should().Equal(
            new PlanningRunDto(T(0), T(13), 2m, 3),
            new PlanningRunDto(T(13), T(17), 0m, 4),
            new PlanningRunDto(T(17), TimeOnly.MaxValue, 2m, 3));
        rows.Single(row => row.FunctionId == Leader).Days.Single().Runs.Should().Equal(new PlanningRunDto(T(0), TimeOnly.MaxValue, 6m, 2));
    }

    // ---- Ressourcen-Übersicht (R-33) ------------------------------------------------------------------

    [Fact]
    public void Die_Uebersicht_summiert_den_Bedarf_je_Tagesabschnitt_auch_gesperrter_Etappen_ohne_Etappen_ohne_Zeit()
    {
        PlanningTask[] tasks =
        [
            Planned(Task(depotFrom: T(7), depotTo: T(13)), Person(Packer, 2m), Vehicles(Truck, 1m)),
            Planned(Task(status: 25, locked: true, depotFrom: T(13), depotTo: T(17)), Person(Leader, 1m), Person(Skill, 4m)),
            Planned(Task(), Person(Packer, 50m)),
        ];

        var days = PlanningCalculation.DayParts(Monday, Monday.AddDays(1), Rows, tasks);

        days.Select(day => day.Date).Should().Equal(Monday, Monday.AddDays(1));
        // Spalten: Personen, Fahrzeuge, dann die Funktionen in der Reihenfolge der Zeilen; die Fähigkeit hat keine Zeile.
        days[0].Columns.Should().Equal(
            new PlanningColumnDto(DayPartTotals.PersonsKey, 0m, 2m, 7m, 0m),
            new PlanningColumnDto(DayPartTotals.VehiclesKey, 0m, 1m, 1m, 0m),
            new PlanningColumnDto(DayPartTotals.FunctionKey(Leader), 0m, 0m, 1m, 0m),
            new PlanningColumnDto(DayPartTotals.FunctionKey(Packer), 0m, 2m, 2m, 0m),
            new PlanningColumnDto(DayPartTotals.FunctionKey(Truck), 0m, 1m, 1m, 0m));
        days[1].Columns.Select(column => column.Key).Should().Equal(days[0].Columns.Select(column => column.Key));
        days[1].Columns.Should().OnlyContain(column => column.Night == 0m && column.Morning == 0m && column.Afternoon == 0m && column.Evening == 0m);
    }
}
