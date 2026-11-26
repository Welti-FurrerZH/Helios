using FluentAssertions;
using Helios.Modules.Disposition.Domain.Rules;

namespace Helios.Modules.Disposition.Tests.Rules;

/// <summary>Konflikte einer geplanten Zuteilung (R-21 bis R-25), Zeit der Zuteilungen (R-15, R-16), Reihenfolge (R-05).</summary>
public sealed class BoardConflictsTests
{
    private static readonly Guid OwnTask = Guid.Parse("d1000000-0000-4000-8000-0000000000e1");
    private static readonly Guid OtherTask = Guid.Parse("d1000000-0000-4000-8000-0000000000e2");
    private static readonly Guid ThirdTask = Guid.Parse("d1000000-0000-4000-8000-0000000000e3");
    private static readonly Guid Anna = Guid.Parse("d1000000-0000-4000-8000-000000000011");
    private static readonly Guid Beat = Guid.Parse("d1000000-0000-4000-8000-000000000012");
    private static readonly Guid AgencyMan = Guid.Parse("d1000000-0000-4000-8000-000000000031");
    private static readonly DateOnly Monday = new(2026, 11, 30);

    private static TimeOnly T(int hour, int minute = 0) => new(hour, minute);

    private static ConflictCandidate Candidate(Guid resource, int kind = 1, int days = 1, TimeOnly? from = null, TimeOnly? to = null) =>
        new(kind, resource, Monday, Monday.AddDays(days - 1), from, to);

    private static IReadOnlyList<BoardConflict> Check(
        ConflictCandidate candidate,
        ConflictAbsence[]? absences = null,
        ConflictBusy[]? busy = null,
        ConflictAgencyPeriod[]? periods = null,
        ConflictResource[]? inactive = null) =>
        BoardConflicts.Check(OwnTask, [candidate], absences ?? [], busy ?? [], periods ?? [], inactive ?? []);

    [Fact]
    public void Ohne_Absenz_und_ohne_andere_Zuteilung_gibt_es_keinen_Konflikt()
    {
        Check(Candidate(Anna, from: T(8), to: T(12))).Should().BeEmpty();
    }

    [Fact]
    public void Eine_ganztaegige_Absenz_am_Tag_ist_ein_Konflikt_auch_mit_Zeitfenster()
    {
        var conflicts = Check(
            Candidate(Anna, from: T(8), to: T(12)),
            absences: [new ConflictAbsence(1, Anna, Monday, null, null), new ConflictAbsence(1, Beat, Monday, null, null), new ConflictAbsence(1, Anna, Monday.AddDays(1), null, null)]);

        conflicts.Should().Equal(new BoardConflict(1, Anna, BoardConflictKind.AbsenceFullDay, Monday, null, null, null));
    }

    [Fact]
    public void Eine_Absenz_mit_Zeit_stoert_nur_wenn_sie_das_Fenster_schneidet()
    {
        var absences = new[]
        {
            new ConflictAbsence(1, Anna, Monday, T(6), T(8)),     // berührt nur
            new ConflictAbsence(1, Anna, Monday, T(11), T(14)),   // schneidet
            new ConflictAbsence(1, Anna, Monday, T(12), T(13)),   // berührt nur
        };

        Check(Candidate(Anna, from: T(8), to: T(12)), absences)
            .Should().Equal(new BoardConflict(1, Anna, BoardConflictKind.Absence, Monday, T(11), T(14), null));

        // Ohne Zeitfenster belegt die Zuteilung den ganzen Tag: jede Absenz des Tages stört.
        Check(Candidate(Anna), absences).Should().HaveCount(3).And.OnlyContain(conflict => conflict.Kind == BoardConflictKind.Absence);
    }

    [Fact]
    public void Eine_mehrtaegige_Zuteilung_prueft_jeden_ihrer_Tage()
    {
        var conflicts = Check(
            Candidate(Anna, days: 3),
            absences:
            [
                new ConflictAbsence(1, Anna, Monday.AddDays(2), null, null),
                new ConflictAbsence(1, Anna, Monday.AddDays(1), T(9), T(10)),
                new ConflictAbsence(1, Anna, Monday.AddDays(3), null, null),
            ]);

        conflicts.Select(conflict => (conflict.Kind, conflict.Date)).Should().Equal(
            (BoardConflictKind.Absence, Monday.AddDays(1)),
            (BoardConflictKind.AbsenceFullDay, Monday.AddDays(2)));
    }

    [Fact]
    public void Andere_Zuteilungen_derselben_Ressource_stoeren_auch_als_Wunsch_die_eigene_Etappe_zaehlt_nicht()
    {
        var conflicts = Check(
            Candidate(Anna, from: T(8), to: T(12)),
            busy:
            [
                new ConflictBusy(OwnTask, 1, Anna, Monday, Monday, T(8), T(12), false),          // eigene Etappe
                new ConflictBusy(OtherTask, 1, Anna, Monday, Monday, T(11), T(15), true),     // Wunsch, schneidet
                new ConflictBusy(ThirdTask, 1, Anna, Monday, Monday, T(12), T(15), false),    // berührt nur
                new ConflictBusy(ThirdTask, 1, Beat, Monday, Monday, T(8), T(12), false),     // andere Ressource
                new ConflictBusy(ThirdTask, 2, Anna, Monday, Monday, T(8), T(12), false),     // andere Art
                new ConflictBusy(ThirdTask, 1, Anna, Monday.AddDays(1), Monday.AddDays(1), T(8), T(12), false), // anderer Tag
            ]);

        conflicts.Should().Equal(new BoardConflict(1, Anna, BoardConflictKind.Assignment, Monday, T(11), T(15), OtherTask, IsWish: true));
    }

    [Fact]
    public void Eine_andere_Zuteilung_ohne_Zeit_belegt_den_ganzen_Tag()
    {
        var conflicts = Check(
            Candidate(Anna, days: 2, from: T(8), to: T(12)),
            busy: [new ConflictBusy(OtherTask, 1, Anna, Monday.AddDays(1), Monday.AddDays(4), null, null, false)]);

        conflicts.Should().Equal(new BoardConflict(1, Anna, BoardConflictKind.Assignment, Monday.AddDays(1), null, null, OtherTask));
    }

    [Fact]
    public void Eine_Agentur_Ressource_ausserhalb_ihres_Zeitraums_ist_ein_Konflikt()
    {
        var periods = new[]
        {
            new ConflictAgencyPeriod(3, AgencyMan, Monday.AddDays(-5), Monday),
            new ConflictAgencyPeriod(3, AgencyMan, Monday.AddDays(1), Monday.AddDays(1)),
        };

        Check(Candidate(AgencyMan, kind: 3), periods: periods).Should().BeEmpty();
        Check(Candidate(AgencyMan, kind: 3, days: 2), periods: periods).Should().BeEmpty();
        Check(Candidate(AgencyMan, kind: 3, days: 3), periods: periods)
            .Should().Equal(new BoardConflict(3, AgencyMan, BoardConflictKind.AgencyPeriod, Monday.AddDays(2), null, null, null));
        Check(Candidate(AgencyMan, kind: 3))
            .Should().Equal(new BoardConflict(3, AgencyMan, BoardConflictKind.AgencyPeriod, Monday, null, null, null));

        // Eigene Mitarbeiter haben keinen Gültigkeitszeitraum.
        Check(Candidate(Anna)).Should().BeEmpty();
    }

    [Fact]
    public void Eine_nicht_aktive_Ressource_wird_immer_abgelehnt_die_uebrigen_Konflikte_nur_bei_Block()
    {
        var conflicts = Check(Candidate(Anna), inactive: [new ConflictResource(1, Anna), new ConflictResource(2, Anna)]);

        conflicts.Should().Equal(new BoardConflict(1, Anna, BoardConflictKind.Inactive, Monday, null, null, null));
        BoardConflicts.IsBlocking(BoardConflictKind.Inactive, blockAll: false).Should().BeTrue();
        BoardConflicts.IsBlocking(BoardConflictKind.Assignment, blockAll: false).Should().BeFalse();
        BoardConflicts.IsBlocking(BoardConflictKind.AbsenceFullDay, blockAll: true).Should().BeTrue();
    }

    [Fact]
    public void Die_Kennungen_der_Konflikte_sind_die_der_API()
    {
        Enum.GetValues<BoardConflictKind>().Select(BoardConflicts.Code).Should().Equal(
            "absence_full_day", "absence", "assignment", "agency_period", "inactive");
    }

    [Fact]
    public void Fenster_die_sich_nur_beruehren_schneiden_sich_nicht_und_ein_fehlendes_ist_der_ganze_Tag()
    {
        TimeWindow.Of(T(8), T(8)).Should().BeNull();
        TimeWindow.Of(T(9), T(8)).Should().BeNull();
        TimeWindow.Of(T(8), null).Should().BeNull();
        TimeWindow.Of(null, null, T(9), T(10)).Should().Be(new TimeWindow(T(9), T(10)));
        TimeWindow.Of(T(7), T(8), T(9), T(10)).Should().Be(new TimeWindow(T(7), T(8)));

        TimeWindow.Intersect(new TimeWindow(T(8), T(12)), new TimeWindow(T(12), T(14))).Should().BeFalse();
        TimeWindow.Intersect(new TimeWindow(T(8), T(12)), new TimeWindow(T(11, 45), T(14))).Should().BeTrue();
        TimeWindow.Intersect(null, new TimeWindow(T(12), T(14))).Should().BeTrue();
        TimeWindow.Intersect(null, null).Should().BeTrue();
    }

    [Fact]
    public void Zuteilungen_mit_der_Zeit_der_Etappe_folgen_abweichende_bleiben()
    {
        var old = new TimeRange(T(7), T(12));
        var changed = new TimeRange(T(8, 30), T(14));

        var result = TaskTimeShift.Apply(old, changed, [old, new TimeRange(T(7), T(10)), new TimeRange(T(9), T(12)), TimeRange.None]);

        result.Should().Equal(changed, new TimeRange(T(7), T(10)), new TimeRange(T(9), T(12)), TimeRange.None);
    }

    [Fact]
    public void Erhaelt_eine_Etappe_ohne_Zeit_ihre_Zeit_folgen_die_Zuteilungen_ohne_Zeit()
    {
        var changed = new TimeRange(T(8), T(12));

        TaskTimeShift.Apply(TimeRange.None, changed, TimeRange.None).Should().Be(changed);
        TaskTimeShift.Apply(TimeRange.None, changed, new TimeRange(T(6), T(7))).Should().Be(new TimeRange(T(6), T(7)));
    }

    [Fact]
    public void Die_Zeit_einer_Zuteilung_liegt_im_Viertelstunden_Raster_und_Start_vor_Ende()
    {
        TaskTimeShift.IsValidAssignmentTime(TimeRange.None).Should().BeTrue();
        TaskTimeShift.IsValidAssignmentTime(new TimeRange(T(7, 15), T(12, 45))).Should().BeTrue();
        TaskTimeShift.IsValidAssignmentTime(new TimeRange(T(7, 10), T(12))).Should().BeFalse();
        TaskTimeShift.IsValidAssignmentTime(new TimeRange(T(12), T(12))).Should().BeFalse();
        TaskTimeShift.IsValidAssignmentTime(new TimeRange(T(13), T(12))).Should().BeFalse();
        TaskTimeShift.IsValidAssignmentTime(new TimeRange(T(7), null)).Should().BeFalse();
    }

    [Fact]
    public void Mitarbeiter_stehen_nach_Funktion_Punkten_und_Name_ohne_Funktion_am_Ende()
    {
        var driverTop = new ResourceSortKey(101, false, null, 1, 9, 0, "Zeller Urs");
        var driverLow = new ResourceSortKey(101, false, null, 1, 4, 0, "Ammann Eva");
        var driverLowLater = new ResourceSortKey(101, false, null, 1, 4, 0, "Bär Ida");
        var packer = new ResourceSortKey(101, false, null, 2, 10, 0, "Keller Max");
        var noFunction = new ResourceSortKey(101, false, null, null, 0, 0, "Aebi Tom");
        var partner = new ResourceSortKey(101, true, null, 1, 10, 0, "Abt Lea");
        var temporary = new ResourceSortKey(103, false, null, 1, 10, 0, "Aal Jan");

        var ordered = new[] { temporary, partner, noFunction, packer, driverLowLater, driverLow, driverTop }
            .OrderBy(key => key, ResourceOrdering.Comparer);

        ordered.Should().Equal(driverTop, driverLow, driverLowLater, packer, noFunction, partner, temporary);
    }

    [Fact]
    public void Fahrzeuge_stehen_nach_Spezifikation_Funktion_und_Nummer()
    {
        var tractor12 = new ResourceSortKey(102, false, 3, 1, 0, 12, "12 Zugfahrzeug");
        var tractor7 = new ResourceSortKey(102, false, 3, 1, 0, 7, "7 Zugfahrzeug");
        var tractorOther = new ResourceSortKey(102, false, 3, 2, 0, 3, "3 Lieferwagen");
        var trailer = new ResourceSortKey(102, false, 4, 1, 0, 1, "1 Anhänger");
        var plain = new ResourceSortKey(102, false, null, 1, 0, 2, "2 Ohne Spezifikation");

        var ordered = new[] { plain, trailer, tractorOther, tractor12, tractor7 }.OrderBy(key => key, ResourceOrdering.Comparer);

        ordered.Should().Equal(tractor7, tractor12, tractorOther, trailer, plain);
        ResourceOrdering.Compare(tractor7, tractor7).Should().Be(0);
    }
}
