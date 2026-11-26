using FluentAssertions;
using Helios.Modules.Employee.Domain.AgencyResources;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Tests.AgencyVehicles;

public sealed class AgencyVehicleTests
{
    private static readonly Guid Agency = Guid.Parse("44444444-4444-7444-8444-444444444444");
    private static readonly Guid Function = Guid.Parse("55555555-5555-7555-8555-555555555555");

    private static AgencyVehicle Sample() =>
        AgencyVehicle.Create(AgencyVehicleId.New(), 8_000_001, AgencyVehicleSamples.Details(agencyId: Agency, functionId: Function));

    [Fact]
    public void Create_normalisiert_Eingaben()
    {
        var vehicle = AgencyVehicle.Create(
            AgencyVehicleId.New(),
            8_000_123,
            new AgencyVehicleDetails(
                "  Lieferwagen \r\n  3.5 t ",
                Agency,
                "  Miet   AG ",
                Function,
                AgencyVehicleSamples.LicenseC,
                true,
                true,
                AgencyVehicleSamples.Zurich),
            legacyId: 123);

        vehicle.Number.Should().Be(8_000_123);
        vehicle.Name.Should().Be("Lieferwagen 3.5 t", "Zeilenumbrüche und mehrfacher Leerraum werden zu einem Leerzeichen");
        vehicle.AgencyId!.Value.Value.Should().Be(Agency);
        vehicle.AgencyName.Should().Be("Miet AG");
        vehicle.FunctionId!.Value.Value.Should().Be(Function);
        vehicle.LicenseType.Should().Be(AgencyVehicleSamples.LicenseC);
        vehicle.IsActive.Should().BeTrue();
        vehicle.IsInternal.Should().BeTrue();
        vehicle.DepartmentId.Should().Be(AgencyVehicleSamples.Zurich);
        vehicle.LegacyId.Should().Be(123);
        vehicle.IsDeleted.Should().BeFalse();
        vehicle.DisplayName.Should().Be("8000123 Lieferwagen 3.5 t");
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var act = () => AgencyVehicle.Create(AgencyVehicleId.Empty, 8_000_001, AgencyVehicleSamples.Details());

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Create_verlangt_eine_Nummer_ueber_null(int number)
    {
        var act = () => AgencyVehicle.Create(AgencyVehicleId.New(), number, AgencyVehicleSamples.Details());

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.agency_vehicle.number_invalid");
    }

    [Fact]
    public void Leere_Verweise_und_Fuehrerschein_null_gelten_als_nicht_gesetzt()
    {
        var vehicle = AgencyVehicle.Create(
            AgencyVehicleId.New(),
            8_000_001,
            new AgencyVehicleDetails("Anhänger", Guid.Empty, null, Guid.Empty, 0, false, false, Guid.Empty));

        vehicle.AgencyId.Should().BeNull();
        vehicle.AgencyName.Should().BeEmpty();
        vehicle.FunctionId.Should().BeNull();
        vehicle.LicenseType.Should().BeNull("0 heisst im Altsystem «kein Führerschein»");
        vehicle.DepartmentId.Should().BeNull();
        vehicle.IsActive.Should().BeFalse();
    }

    [Fact]
    public void Change_lehnt_zu_langen_Namen_ab_und_laesst_das_Fahrzeug_unveraendert()
    {
        var vehicle = Sample();
        var tooLong = new string('x', AgencyVehicle.NameMaxLength + 1);

        var act = () => vehicle.Change(AgencyVehicleSamples.Details(name: tooLong, isActive: false));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.agency_vehicle.name_too_long");
        vehicle.Name.Should().Be("Lieferwagen 3.5 t");
        vehicle.IsActive.Should().BeTrue();
    }

    [Fact]
    public void Change_lehnt_zu_langen_Agenturnamen_ab()
    {
        var vehicle = Sample();
        var details = AgencyVehicleSamples.Details() with { AgencyName = new string('x', AgencyVehicle.AgencyNameMaxLength + 1) };

        var act = () => vehicle.Change(details);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.agency_vehicle.agency_name_too_long");
    }

    [Fact]
    public void Change_lehnt_negativen_Fuehrerschein_ab()
    {
        var vehicle = Sample();
        var details = AgencyVehicleSamples.Details() with { LicenseType = -1 };

        var act = () => vehicle.Change(details);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.agency_vehicle.license_type_invalid");
    }

    [Fact]
    public void Change_behaelt_Nummer_und_alten_Schluessel()
    {
        var vehicle = AgencyVehicle.Create(AgencyVehicleId.New(), 8_000_007, AgencyVehicleSamples.Details(), legacyId: 7);

        vehicle.Change(AgencyVehicleSamples.Details(name: "Sattelzug", departmentId: AgencyVehicleSamples.Basel, isInternal: true));

        vehicle.Number.Should().Be(8_000_007);
        vehicle.LegacyId.Should().Be(7);
        vehicle.Name.Should().Be("Sattelzug");
        vehicle.DepartmentId.Should().Be(AgencyVehicleSamples.Basel);
        vehicle.IsInternal.Should().BeTrue();
    }

    [Fact]
    public void ToDetails_gibt_die_Angaben_zurueck_mit_denen_Change_dasselbe_ergibt()
    {
        var vehicle = Sample();

        var copy = AgencyVehicle.Create(AgencyVehicleId.New(), 8_000_002, vehicle.ToDetails());

        copy.ToDetails().Should().Be(vehicle.ToDetails());
    }

    [Theory]
    [InlineData(0, 8_000_001)]
    [InlineData(17, 8_000_001)]
    [InlineData(8_000_000, 8_000_001)]
    [InlineData(8_003_680, 8_003_681)]
    public void Die_gemeinsame_Nummernfolge_folgt_auf_die_hoechste_und_beginnt_ueber_acht_Millionen(int highest, int expected)
    {
        AgencyResourceNumbers.Next(highest).Should().Be(expected);
        AgencyVehicle.NumberBase.Should().Be(AgencyResourceNumbers.Base);
    }

    // ---- Gemeinsame Regeln der Zeiträume (Agenturmitarbeiter und Agenturfahrzeug) ----

    private static AgencyResourcePeriodRange Range(int from, int to) =>
        new(AgencyVehicleSamples.Day(from), AgencyVehicleSamples.Day(to));

    [Fact]
    public void Ein_neuer_Zeitraum_wird_von_jedem_gesperrt_der_einen_Tag_mit_ihm_teilt()
    {
        var others = new[] { Range(1, 5), Range(10, 15) };

        AgencyResourcePeriodRange.FindBlocking(others, Range(6, 9), null).Should().BeNull();
        AgencyResourcePeriodRange.FindBlocking(others, Range(5, 6), null).Should().Be(Range(1, 5));
        AgencyResourcePeriodRange.FindBlocking(others, Range(9, 10), null).Should().Be(Range(10, 15));
    }

    [Fact]
    public void Eine_uebernommene_Ueberschneidung_sperrt_die_Aenderung_nicht_eine_neue_schon()
    {
        // Aus der Übernahme: 1–10 und 5–15 überschneiden sich; 20–25 liegt frei.
        var others = new[] { Range(5, 15), Range(20, 25) };
        var previous = Range(1, 10);

        // Weiterhin mit 5–15 gemeinsam: erlaubt, auch länger oder ganz ohne Überschneidung.
        AgencyResourcePeriodRange.FindBlocking(others, Range(1, 12), previous).Should().BeNull();
        AgencyResourcePeriodRange.FindBlocking(others, Range(1, 4), previous).Should().BeNull();

        // Neu mit 20–25 gemeinsam: gesperrt.
        AgencyResourcePeriodRange.FindBlocking(others, Range(1, 20), previous).Should().Be(Range(20, 25));
    }

    // ---- Zeitraum ----------------------------------------------------------

    [Fact]
    public void Zeitraum_schliesst_beide_Tage_ein()
    {
        var period = AgencyVehiclePeriod.Create(
            AgencyVehiclePeriodId.New(), AgencyVehicleId.New(), AgencyVehicleSamples.Day(10), AgencyVehicleSamples.Day(12), legacyId: 99);

        period.LegacyId.Should().Be(99);
        period.Covers(AgencyVehicleSamples.Day(9)).Should().BeFalse();
        period.Covers(AgencyVehicleSamples.Day(10)).Should().BeTrue();
        period.Covers(AgencyVehicleSamples.Day(12)).Should().BeTrue();
        period.Covers(AgencyVehicleSamples.Day(13)).Should().BeFalse();
    }

    [Fact]
    public void Zeitraum_darf_ein_einzelner_Tag_sein()
    {
        var period = AgencyVehiclePeriod.Create(
            AgencyVehiclePeriodId.New(), AgencyVehicleId.New(), AgencyVehicleSamples.Day(10), AgencyVehicleSamples.Day(10));

        period.Covers(AgencyVehicleSamples.Day(10)).Should().BeTrue();
    }

    [Fact]
    public void Zeitraum_lehnt_Ende_vor_Beginn_ab_und_bleibt_unveraendert()
    {
        var period = AgencyVehiclePeriod.Create(
            AgencyVehiclePeriodId.New(), AgencyVehicleId.New(), AgencyVehicleSamples.Day(10), AgencyVehicleSamples.Day(12));

        var act = () => period.Change(AgencyVehicleSamples.Day(12), AgencyVehicleSamples.Day(11));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.agency_vehicle_period.date_order");
        period.DateFrom.Should().Be(AgencyVehicleSamples.Day(10));
        period.DateTo.Should().Be(AgencyVehicleSamples.Day(12));
    }

    [Fact]
    public void Zeitraum_verlangt_beide_Tage()
    {
        var act = () => AgencyVehiclePeriod.Create(
            AgencyVehiclePeriodId.New(), AgencyVehicleId.New(), default, AgencyVehicleSamples.Day(12));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.agency_vehicle_period.date_missing");
    }

    [Fact]
    public void Zeitraum_verlangt_Id_und_Fahrzeug()
    {
        var withoutId = () => AgencyVehiclePeriod.Create(
            AgencyVehiclePeriodId.Empty, AgencyVehicleId.New(), AgencyVehicleSamples.Day(1), AgencyVehicleSamples.Day(2));
        var withoutVehicle = () => AgencyVehiclePeriod.Create(
            AgencyVehiclePeriodId.New(), AgencyVehicleId.Empty, AgencyVehicleSamples.Day(1), AgencyVehicleSamples.Day(2));

        withoutId.Should().Throw<ArgumentException>();
        withoutVehicle.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(1, 9, false)]
    [InlineData(1, 10, true)]
    [InlineData(11, 11, true)]
    [InlineData(12, 20, true)]
    [InlineData(13, 20, false)]
    public void Overlaps_erkennt_gemeinsame_Tage(int from, int to, bool expected)
    {
        var period = AgencyVehiclePeriod.Create(
            AgencyVehiclePeriodId.New(), AgencyVehicleId.New(), AgencyVehicleSamples.Day(10), AgencyVehicleSamples.Day(12));

        period.Overlaps(AgencyVehicleSamples.Day(from), AgencyVehicleSamples.Day(to)).Should().Be(expected);
    }
}
