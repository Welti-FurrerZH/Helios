using FluentAssertions;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Scheduling;

namespace Helios.Modules.Order.Tests.Assignments;

/// <summary>Belegung einer Ressource (Entwurf 5.5; <c>usp_EMPL_GetEmployeeAvailable</c>, berichtigt).</summary>
public sealed class AssignmentOccupancyTests
{
    private static readonly DateOnly Monday = new(2026, 12, 7);
    private static readonly DateOnly Tuesday = new(2026, 12, 8);
    private static readonly DateOnly Wednesday = new(2026, 12, 9);

    private static (TimeOnly From, TimeOnly To) Window(int fromHour, int toHour) => (new TimeOnly(fromHour, 0), new TimeOnly(toHour, 0));

    [Fact]
    public void Getrennte_Tage_schneiden_sich_nicht()
    {
        AssignmentOccupancy.Overlaps(Monday, Monday, null, Tuesday, Wednesday, null).Should().BeFalse();
    }

    [Fact]
    public void Ohne_Zeitfenster_belegt_der_ganze_Tag()
    {
        AssignmentOccupancy.Overlaps(Monday, Tuesday, null, Tuesday, Tuesday, Window(18, 20)).Should().BeTrue();
        AssignmentOccupancy.Overlaps(Tuesday, Tuesday, Window(6, 8), Monday, Wednesday, null).Should().BeTrue();
    }

    [Fact]
    public void Zeitfenster_die_sich_nur_beruehren_schneiden_sich_nicht()
    {
        AssignmentOccupancy.Overlaps(Monday, Monday, Window(7, 12), Monday, Monday, Window(12, 17)).Should().BeFalse();
    }

    [Fact]
    public void Ueberlappende_Zeitfenster_am_selben_Tag_schneiden_sich()
    {
        AssignmentOccupancy.Overlaps(Monday, Monday, Window(7, 12), Monday, Monday, Window(11, 17)).Should().BeTrue();
    }

    [Fact]
    public void Mehrtaegige_Zuteilung_belegt_das_Fenster_an_jedem_Tag()
    {
        AssignmentOccupancy.Overlaps(Monday, Wednesday, Window(7, 9), Tuesday, Tuesday, Window(8, 10)).Should().BeTrue();
        AssignmentOccupancy.Overlaps(Monday, Wednesday, Window(7, 9), Tuesday, Tuesday, Window(9, 10)).Should().BeFalse();
    }

    [Fact]
    public void Fenster_braucht_beide_Zeiten_und_bis_nach_von()
    {
        AssignmentOccupancy.Window(new TimeOnly(7, 0), null).Should().BeNull();
        AssignmentOccupancy.Window(new TimeOnly(7, 0), new TimeOnly(7, 0)).Should().BeNull();
        AssignmentOccupancy.Window(new TimeOnly(7, 0), new TimeOnly(9, 0)).Should().Be((new TimeOnly(7, 0), new TimeOnly(9, 0)));
    }
}

/// <summary>
/// Kopfstatus nach der Disposition: Berichtigung von <c>usp_ORDE_SaveScheduling.sql:541-556</c>, das den
/// Kopf ohne <c>max</c> auf 25 bzw. 15 setzte und rückgemeldete (30) oder verrechnete (35, 45) Aufträge
/// zurückstufte.
/// </summary>
public sealed class SchedulingHeaderStatusTests
{
    [Fact]
    public void Alle_Etappen_gesperrt_hebt_erfassten_Kopf_auf_25()
    {
        SchedulingHeaderStatus.After(15, [(25, true), (26, true)]).Should().Be(25);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(35)]
    [InlineData(45)]
    public void Berichtigt_Sperren_senkt_rueckgemeldeten_oder_verrechneten_Kopf_nicht(int header)
    {
        // Original: SET intOrderStatus = 25 ohne max.
        SchedulingHeaderStatus.After(header, [(25, true)]).Should().Be(header);
    }

    [Fact]
    public void Offene_Etappe_setzt_disponierten_Kopf_auf_15_zurueck()
    {
        SchedulingHeaderStatus.After(25, [(25, true), (15, false)]).Should().Be(15);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(35)]
    [InlineData(45)]
    public void Berichtigt_offene_Etappe_senkt_rueckgemeldeten_oder_verrechneten_Kopf_nicht(int header)
    {
        // Original: SET intOrderStatus = 15 für jeden Auftrag mit einer Etappe unter 24, die nicht gesperrt ist.
        SchedulingHeaderStatus.After(header, [(15, false)]).Should().Be(header);
    }

    [Fact]
    public void Etappe_ab_Status_24_zaehlt_als_disponiert_wie_im_Original()
    {
        SchedulingHeaderStatus.After(15, [(24, false), (25, true)]).Should().Be(25);
        SchedulingHeaderStatus.After(25, [(23, false)]).Should().Be(15);
    }

    [Fact]
    public void Ohne_Etappe_bleibt_der_Kopf()
    {
        SchedulingHeaderStatus.After(25, []).Should().Be(25);
    }
}
