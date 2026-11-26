using FluentAssertions;
using Helios.Modules.Disposition.Domain.Rules;

namespace Helios.Modules.Disposition.Tests.Rules;

/// <summary>Zustand, Farbe, Bedarf und Vollständigkeit einer Etappe (Entwurf Disposition 3.4, R-06 bis R-08).</summary>
public sealed class BoardStateAndDemandTests
{
    private static readonly Guid Packer = Guid.Parse("d1000000-0000-4000-8000-000000000001");
    private static readonly Guid Driver = Guid.Parse("d1000000-0000-4000-8000-000000000002");
    private static readonly Guid Truck = Guid.Parse("d1000000-0000-4000-8000-000000000004");
    private static readonly Guid ItemCrew = Guid.Parse("d1000000-0000-4000-8000-0000000000a1");
    private static readonly Guid ItemTruck = Guid.Parse("d1000000-0000-4000-8000-0000000000a2");
    private static readonly Guid ItemUnknown = Guid.Parse("d1000000-0000-4000-8000-0000000000af");

    [Theory]
    [InlineData(15, false, false, BoardTaskState.Open)]
    [InlineData(24, false, false, BoardTaskState.Open)]
    [InlineData(15, false, true, BoardTaskState.Temporary)]
    [InlineData(25, true, false, BoardTaskState.Scheduled)]
    [InlineData(29, true, true, BoardTaskState.Scheduled)]
    [InlineData(15, true, false, BoardTaskState.Scheduled)]
    [InlineData(25, false, false, BoardTaskState.Open)]
    [InlineData(30, true, false, BoardTaskState.Beyond)]
    [InlineData(45, false, true, BoardTaskState.Beyond)]
    public void Der_Zustand_folgt_Status_Sperre_und_Tmp(int status, bool isLocked, bool isTemporary, BoardTaskState expected)
    {
        BoardTaskStates.From(status, isLocked, isTemporary).Should().Be(expected);
    }

    [Fact]
    public void Ab_Status_30_aendert_die_Tafel_nichts_und_nur_gesperrte_oder_vorlaeufige_behalten_Zuteilungen()
    {
        BoardTaskStates.CanEdit(BoardTaskState.Beyond).Should().BeFalse();
        BoardTaskStates.CanEdit(BoardTaskState.Scheduled).Should().BeTrue();
        BoardTaskStates.CanEdit(BoardTaskState.Open).Should().BeTrue();

        BoardTaskStates.KeepsAssignments(BoardTaskState.Open).Should().BeFalse();
        BoardTaskStates.KeepsAssignments(BoardTaskState.Temporary).Should().BeTrue();
        BoardTaskStates.KeepsAssignments(BoardTaskState.Scheduled).Should().BeTrue();
        BoardTaskStates.KeepsAssignments(BoardTaskState.Beyond).Should().BeFalse();

        BoardTaskStates.AcceptsDrop(BoardTaskState.Open).Should().BeTrue();
        BoardTaskStates.AcceptsDrop(BoardTaskState.Temporary).Should().BeTrue();
        BoardTaskStates.AcceptsDrop(BoardTaskState.Scheduled).Should().BeFalse();
        BoardTaskStates.AcceptsDrop(BoardTaskState.Beyond).Should().BeFalse();
    }

    [Theory]
    [InlineData(BoardTaskState.Scheduled, BoardCompleteness.Incomplete, 25)]
    [InlineData(BoardTaskState.Beyond, BoardCompleteness.NotRated, 25)]
    [InlineData(BoardTaskState.Open, BoardCompleteness.Incomplete, 5)]
    [InlineData(BoardTaskState.Open, BoardCompleteness.NotRated, 5)]
    [InlineData(BoardTaskState.Temporary, BoardCompleteness.Incomplete, 5)]
    [InlineData(BoardTaskState.Temporary, BoardCompleteness.Complete, 24)]
    [InlineData(BoardTaskState.Open, BoardCompleteness.Complete, 1)]
    public void Die_Farbe_der_Etappe_folgt_R_06(BoardTaskState state, BoardCompleteness completeness, int expected)
    {
        BoardColors.ForTask(state, completeness).Should().Be(expected);
    }

    [Theory]
    [InlineData(1, 1, 101)]
    [InlineData(1, null, 101)]
    [InlineData(1, 2, 103)]
    [InlineData(1, 3, 104)]
    [InlineData(2, null, 102)]
    [InlineData(3, null, 105)]
    [InlineData(4, 2, 106)]
    public void Die_Gruppe_der_Ressource_folgt_Art_und_Mitarbeiterart(int resourceKind, int? employeeType, int expected)
    {
        BoardColors.ForResource(resourceKind, employeeType).Should().Be(expected);
    }

    [Fact]
    public void Ausfaelle_tragen_die_Farbe_ihrer_Art_oder_Ausfall_ohne_Art()
    {
        BoardColors.ForAbsence(1, 7).Should().Be(1007);
        BoardColors.ForAbsence(2, 3).Should().Be(2003);
        BoardColors.ForAbsence(1, null).Should().Be(200);
        BoardColors.ForAbsence(1, 0).Should().Be(200);
        BoardColors.ForAbsence(1, 99).Should().Be(200);
        BoardColors.ForOutsideJob(1).Should().Be(1099);
        BoardColors.ForOutsideJob(3).Should().Be(1099);
        BoardColors.ForOutsideJob(4).Should().Be(2099);
    }

    [Fact]
    public void Der_Bedarf_entsteht_aus_Dienstleistungs_Positionen_und_Bedarfszeilen()
    {
        var demand = DemandCalculator.Build(
            requirements:
            [
                new DemandRequirement(Packer, 0, 1m),
                new DemandRequirement(Truck, 0, 1m),
                new DemandRequirement(null, 12, 1m),
                new DemandRequirement(null, 0, 3m),
                new DemandRequirement(Driver, 0, 0m),
            ],
            servicePositions:
            [
                new DemandServicePosition(ItemCrew, 2m),
                new DemandServicePosition(ItemTruck, 1m),
                new DemandServicePosition(ItemCrew, 1m),
                new DemandServicePosition(ItemUnknown, 9m),
            ],
            itemFunctions:
            [
                new DemandItemFunctions(ItemCrew, Packer, null),
                new DemandItemFunctions(ItemTruck, Driver, Truck),
            ],
            vehicleFunctionIds: new HashSet<Guid> { Truck });

        demand.Should().Equal(
            new DemandLine(Packer, DemandKinds.Person, 0, 4m),
            new DemandLine(Driver, DemandKinds.Person, 0, 1m),
            new DemandLine(Truck, DemandKinds.Vehicle, 0, 2m),
            new DemandLine(null, DemandKinds.Person, 12, 1m));
    }

    [Fact]
    public void Ohne_Angabe_der_Fahrzeugtypen_gelten_Bedarfszeilen_als_Personen()
    {
        var demand = DemandCalculator.Build([new DemandRequirement(Truck, 0, 1m)], [], []);

        demand.Should().Equal(new DemandLine(Truck, DemandKinds.Person, 0, 1m));
    }

    [Fact]
    public void Die_Deckung_zaehlt_Zuteilungen_je_Funktion_und_nennt_die_Fehlmenge()
    {
        DemandLine[] demand =
        [
            new(Packer, DemandKinds.Person, 0, 3m),
            new(Truck, DemandKinds.Vehicle, 0, 1m),
            new(null, DemandKinds.Person, 12, 1m),
        ];
        DemandAssignment[] assignments =
        [
            new(1, Packer),
            new(3, Packer),
            new(1, Driver),
            new(2, Truck),
            new(4, Truck),
        ];

        var coverage = DemandCalculator.Coverage(demand, assignments);

        coverage.Should().Equal(
            new DemandCoverage(Packer, DemandKinds.Person, 0, 3m, 2, 1m),
            new DemandCoverage(Truck, DemandKinds.Vehicle, 0, 1m, 1, 0m),
            new DemandCoverage(null, DemandKinds.Person, 12, 1m, 3, 0m));
        DemandCalculator.Completeness(demand, assignments).Should().Be(BoardCompleteness.Incomplete);
    }

    [Fact]
    public void Zeilen_derselben_Funktion_werden_der_Reihe_nach_gefuellt()
    {
        DemandLine[] demand =
        [
            new(Packer, DemandKinds.Person, 12, 1m),
            new(Packer, DemandKinds.Person, 0, 2m),
        ];
        DemandAssignment[] assignments = [new(1, Packer), new(1, Packer)];

        var coverage = DemandCalculator.Coverage(demand, assignments);

        coverage.Select(line => (line.Assigned, line.Missing)).Should().Equal((1, 0m), (1, 1m));
    }

    [Fact]
    public void Vollstaendig_ist_wer_jede_Zeile_deckt_und_ohne_Bedarf_wird_nicht_bewertet()
    {
        DemandLine[] demand = [new(Packer, DemandKinds.Person, 0, 2m), new(Truck, DemandKinds.Vehicle, 0, 1m)];

        DemandCalculator.Completeness(demand, [new(1, Packer), new(1, Packer), new(2, Truck)]).Should().Be(BoardCompleteness.Complete);
        DemandCalculator.Completeness(demand, [new(1, Packer), new(1, Packer), new(1, Packer)]).Should().Be(BoardCompleteness.Incomplete);
        DemandCalculator.Completeness(demand, [new(1, null), new(1, null), new(2, null)]).Should().Be(BoardCompleteness.Incomplete);
        DemandCalculator.Completeness(Array.Empty<DemandLine>(), [new(1, Packer)]).Should().Be(BoardCompleteness.NotRated);
    }

    [Fact]
    public void Bruchteile_einer_Menge_verlangen_die_naechste_ganze_Zuteilung()
    {
        DemandLine[] demand = [new(Packer, DemandKinds.Person, 0, 1.5m)];

        DemandCalculator.Coverage(demand, [new(1, Packer)]).Should().Equal(new DemandCoverage(Packer, DemandKinds.Person, 0, 1.5m, 1, 0.5m));
        DemandCalculator.Completeness(demand, [new(1, Packer), new(1, Packer)]).Should().Be(BoardCompleteness.Complete);
    }

    [Theory]
    [InlineData(BoardTaskState.Open, BoardCompleteness.Incomplete)]
    [InlineData(BoardTaskState.Temporary, BoardCompleteness.Complete)]
    [InlineData(BoardTaskState.Scheduled, BoardCompleteness.Complete)]
    [InlineData(BoardTaskState.Beyond, BoardCompleteness.Complete)]
    public void Disponierte_Etappen_gelten_als_vollstaendig_auch_mit_Fehlmenge(BoardTaskState state, BoardCompleteness expected)
    {
        // Original usp_ORDE_Scheduling.sql:6398: Status > 24 oder «Tmp» gilt als vollständig.
        DemandLine[] demand = [new(Packer, DemandKinds.Person, 0, 3m)];
        var coverage = DemandCalculator.Coverage(demand, [new(1, Packer)]);

        DemandCalculator.Completeness(coverage, state).Should().Be(expected);
    }
}
