using FluentAssertions;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyResources;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Tests.AgencyEmployees;

public sealed class AgencyEmployeeTests
{
    private static AgencyEmployee NewEmployee(AgencyEmployeeDetails? details = null, int number = 8000001) =>
        AgencyEmployee.Create(AgencyEmployeeId.New(), number, details ?? AgencyEmployeeSamples.Details());

    private static AgencyEmployeePeriod Period(int from, int to, int? legacyId = null) =>
        AgencyEmployeePeriod.Create(
            AgencyEmployeePeriodId.New(), AgencyEmployeeId.New(), AgencyEmployeeSamples.Day(from), AgencyEmployeeSamples.Day(to), legacyId);

    [Fact]
    public void Create_uebernimmt_die_Angaben_in_gespeicherter_Form()
    {
        var agencyId = Guid.NewGuid();
        var functionId = Guid.NewGuid();

        var employee = NewEmployee(AgencyEmployeeSamples.Details("  Muster \n Max ", agencyId, functionId) with { Remarks = "Zeile 1  \r\nZeile 2\r\n\r\n" });

        employee.EmployeeNumber.Should().Be(8000001);
        employee.Name.Should().Be("Muster Max");
        employee.AgencyId!.Value.Value.Should().Be(agencyId);
        employee.AgencyName.Should().Be("Temporär AG");
        employee.FunctionId!.Value.Value.Should().Be(functionId);
        employee.Street.Should().Be("Bahnhofstrasse 1");
        employee.PostalCode.Should().Be("8000");
        employee.City.Should().Be("Zürich");
        employee.CountryId.Should().Be(AgencyEmployeeSamples.Switzerland);
        employee.PhonePrivate.Should().Be("044 111 11 11");
        employee.PhoneBusiness.Should().Be("044 111 11 12");
        employee.Remarks.Should().Be("Zeile 1\nZeile 2");
        employee.LicenseType.Should().Be(3);
        employee.IsActive.Should().BeTrue();
        employee.IsInternal.Should().BeFalse();
        employee.DepartmentId.Should().Be(AgencyEmployeeSamples.Zurich);
        employee.LegacyId.Should().BeNull();
    }

    [Fact]
    public void Die_Nummern_beginnen_wie_bei_den_Agenturfahrzeugen_ueber_acht_Millionen()
    {
        AgencyEmployee.NumberBase.Should().Be(AgencyResourceNumbers.Base);
        AgencyResourceNumbers.Next(0).Should().Be(8000001);
        AgencyResourceNumbers.Next(8000041).Should().Be(8000042);
    }

    [Fact]
    public void Create_mit_leerer_Id_ist_ein_Programmfehler()
    {
        var act = () => AgencyEmployee.Create(AgencyEmployeeId.Empty, 1, AgencyEmployeeSamples.Details());

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_lehnt_eine_negative_Nummer_ab()
    {
        var act = () => NewEmployee(number: -1);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.agency_employee.number_invalid");
    }

    [Fact]
    public void Leere_Verweise_und_Fuehrerschein_0_gelten_als_nicht_gesetzt()
    {
        var employee = NewEmployee(AgencyEmployeeSamples.Details() with
        {
            AgencyId = Guid.Empty,
            FunctionId = Guid.Empty,
            CountryId = Guid.Empty,
            DepartmentId = Guid.Empty,
            LicenseType = 0,
        });

        employee.AgencyId.Should().BeNull();
        employee.FunctionId.Should().BeNull();
        employee.CountryId.Should().BeNull();
        employee.DepartmentId.Should().BeNull();
        employee.LicenseType.Should().BeNull();
    }

    [Fact]
    public void Change_lehnt_zu_langen_Namen_ab_und_laesst_alles_unveraendert()
    {
        var employee = NewEmployee();

        var act = () => employee.Change(AgencyEmployeeSamples.Details(new string('x', AgencyEmployee.NameMaxLength + 1)) with { City = "Basel" });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.agency_employee.name_too_long");
        employee.Name.Should().Be("Muster Max");
        employee.City.Should().Be("Zürich");
    }

    [Fact]
    public void Change_lehnt_negativen_Fuehrerschein_ab()
    {
        var employee = NewEmployee();

        var act = () => employee.Change(AgencyEmployeeSamples.Details() with { LicenseType = -1 });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.agency_employee.license_type_invalid");
    }

    [Fact]
    public void Change_aendert_die_Nummer_nicht()
    {
        var employee = NewEmployee(number: 8000042);

        employee.Change(AgencyEmployeeSamples.Details("Anders Anna"));

        employee.EmployeeNumber.Should().Be(8000042);
        employee.Name.Should().Be("Anders Anna");
    }

    [Fact]
    public void ToDetails_gibt_zurueck_was_Change_entgegennimmt()
    {
        var details = AgencyEmployeeSamples.Details(agencyId: Guid.NewGuid(), functionId: Guid.NewGuid());
        var employee = NewEmployee(details);

        employee.ToDetails().Should().Be(details);
    }

    // ---- Zeitraum (eigene Zeile, wie beim Agenturfahrzeug) -----------------

    [Fact]
    public void Zeitraum_schliesst_beide_Tage_ein_und_traegt_den_Schluessel_des_Altsystems()
    {
        var period = Period(5, 7, legacyId: 77);

        period.LegacyId.Should().Be(77);
        period.Covers(AgencyEmployeeSamples.Day(4)).Should().BeFalse();
        period.Covers(AgencyEmployeeSamples.Day(5)).Should().BeTrue();
        period.Covers(AgencyEmployeeSamples.Day(7)).Should().BeTrue();
        period.Covers(AgencyEmployeeSamples.Day(8)).Should().BeFalse();
        period.Range.Should().Be(new AgencyResourcePeriodRange(AgencyEmployeeSamples.Day(5), AgencyEmployeeSamples.Day(7)));
    }

    [Fact]
    public void Zeitraum_darf_ein_einzelner_Tag_sein()
    {
        Period(10, 10).Covers(AgencyEmployeeSamples.Day(10)).Should().BeTrue();
    }

    [Fact]
    public void Zeitraum_lehnt_Ende_vor_Beginn_ab_und_bleibt_unveraendert()
    {
        var period = Period(10, 12);

        var act = () => period.Change(AgencyEmployeeSamples.Day(12), AgencyEmployeeSamples.Day(11));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.agency_employee_period.date_order");
        period.DateFrom.Should().Be(AgencyEmployeeSamples.Day(10));
        period.DateTo.Should().Be(AgencyEmployeeSamples.Day(12));
    }

    [Fact]
    public void Zeitraum_verlangt_beide_Tage()
    {
        var act = () => AgencyEmployeePeriod.Create(
            AgencyEmployeePeriodId.New(), AgencyEmployeeId.New(), default, AgencyEmployeeSamples.Day(12));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.agency_employee_period.date_missing");
    }

    [Fact]
    public void Zeitraum_verlangt_Id_und_Mitarbeiter()
    {
        var withoutId = () => AgencyEmployeePeriod.Create(
            AgencyEmployeePeriodId.Empty, AgencyEmployeeId.New(), AgencyEmployeeSamples.Day(1), AgencyEmployeeSamples.Day(2));
        var withoutEmployee = () => AgencyEmployeePeriod.Create(
            AgencyEmployeePeriodId.New(), AgencyEmployeeId.Empty, AgencyEmployeeSamples.Day(1), AgencyEmployeeSamples.Day(2));

        withoutId.Should().Throw<ArgumentException>();
        withoutEmployee.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(1, 9, false)]
    [InlineData(1, 10, true)]
    [InlineData(11, 11, true)]
    [InlineData(12, 20, true)]
    [InlineData(13, 20, false)]
    public void Overlaps_erkennt_gemeinsame_Tage(int from, int to, bool expected)
    {
        var period = Period(10, 12);

        period.Overlaps(AgencyEmployeeSamples.Day(from), AgencyEmployeeSamples.Day(to)).Should().Be(expected);
    }
}
