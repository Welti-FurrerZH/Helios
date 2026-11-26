using FluentAssertions;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Tests.Employees;

public sealed class StaffMemberTests
{
    private static readonly Guid Driver = Guid.NewGuid();
    private static readonly Guid Packer = Guid.NewGuid();

    private static StaffMemberData Person() => new()
    {
        PersonnelNumber = 1204,
        LastName = "Muster",
        FirstName = "Anna",
        IsActive = true,
        LicenseTypes = [3, 1],
        AllowanceTypes = [2],
        Qualifications = [new StaffQualificationData(Driver, 8)],
    };

    private static string? RuleOf(Action action) =>
        action.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    [Fact]
    public void Create_normalisiert_Eingaben()
    {
        var department = Guid.NewGuid();

        var member = StaffMember.Create(
            StaffMemberId.New(),
            new StaffMemberData
            {
                DepartmentId = department,
                EmployeeType = 0,
                IsActive = true,
                PersonnelNumber = 1204,
                SalutationId = Guid.Empty,
                LastName = "  Muster\r\n ",
                FirstName = " Anna  Maria ",
                Language = " DE ",
                Street1 = " Bahnhofstrasse  1 ",
                ZipCode = " 8000 ",
                City = " Zürich ",
                CountryId = Guid.Empty,
                Mobile = " 079 000 00 00 ",
                Email = " anna@example.org ",
                DateOfBirth = new DateOnly(1990, 5, 17),
                Remarks = "  Zeile 1  \r\nZeile 2\r\n\r\n",
                LicenseTypes = [3, 1, 3],
                AllowanceTypes = [2, 2],
                Qualifications = [new StaffQualificationData(Driver, 8), new StaffQualificationData(Packer, 0)],
            },
            legacyId: 7,
            legacyAddressId: 9);

        member.DepartmentId.Should().Be(department);
        member.EmployeeType.Should().BeNull("0 heisst im Altsystem «kein Typ»");
        member.SalutationId.Should().BeNull("eine leere Id ist kein Verweis");
        member.CountryId.Should().BeNull();
        member.LastName.Should().Be("Muster");
        member.FirstName.Should().Be("Anna Maria", "mehrfacher Leerraum wird zu einem Leerzeichen");
        member.Language.Should().Be("de");
        member.Street1.Should().Be("Bahnhofstrasse 1");
        member.ZipCode.Should().Be("8000");
        member.City.Should().Be("Zürich");
        member.Mobile.Should().Be("079 000 00 00");
        member.Email.Should().Be("anna@example.org");
        member.DateOfBirth.Should().Be(new DateOnly(1990, 5, 17));
        member.Remarks.Should().Be("Zeile 1\nZeile 2");
        member.LicenseTypes.Should().Equal(1, 3);
        member.AllowanceTypes.Should().Equal(2);
        member.Qualifications.Should().HaveCount(2);
        member.DisplayName.Should().Be("Muster Anna Maria");
        member.LegacyId.Should().Be(7);
        member.LegacyAddressId.Should().Be(9);
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var action = () => StaffMember.Create(StaffMemberId.Empty, Person());

        action.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Ein_leerer_Name_ist_fuer_Altdaten_erlaubt()
    {
        var member = StaffMember.Create(StaffMemberId.New(), new StaffMemberData(), legacyId: 3);

        member.LastName.Should().BeEmpty();
        member.DisplayName.Should().BeEmpty();
        member.Language.Should().BeEmpty();
    }

    [Theory]
    [InlineData(-1, "employee.staff_member.personnel_number_negative")]
    public void Change_lehnt_eine_negative_Personalnummer_ab(int number, string rule)
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());

        RuleOf(() => member.Change(Person() with { PersonnelNumber = number })).Should().Be(rule);
        member.PersonnelNumber.Should().Be(1204);
    }

    [Fact]
    public void Change_lehnt_eine_unbekannte_Sprache_ab()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());

        RuleOf(() => member.Change(Person() with { Language = "es" })).Should().Be("employee.staff_member.language_invalid");
    }

    [Fact]
    public void Change_lehnt_zu_lange_Texte_ab_und_laesst_den_Mitarbeiter_unveraendert()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());

        RuleOf(() => member.Change(Person() with { LastName = "Neu", City = new string('x', StaffMember.TextMaxLength + 1) }))
            .Should().Be("employee.staff_member.city_too_long");
        member.LastName.Should().Be("Muster", "bei einem Fehler wird nichts zugewiesen");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-4)]
    public void Change_lehnt_ungueltige_Fuehrerscheine_und_Bewilligungen_ab(int number)
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());

        RuleOf(() => member.Change(Person() with { LicenseTypes = [number] })).Should().Be("employee.staff_member.license_type_invalid");
        RuleOf(() => member.Change(Person() with { AllowanceTypes = [number] })).Should().Be("employee.staff_member.allowance_type_invalid");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(11)]
    public void Change_lehnt_Punkte_ausserhalb_von_0_bis_10_ab(int points)
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());

        RuleOf(() => member.Change(Person() with { Qualifications = [new StaffQualificationData(Driver, points)] }))
            .Should().Be("employee.staff_member.qualification_points_out_of_range");
    }

    [Fact]
    public void Change_lehnt_dieselbe_Funktion_zweimal_und_eine_leere_Funktion_ab()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());

        RuleOf(() => member.Change(Person() with
            {
                Qualifications = [new StaffQualificationData(Driver, 1), new StaffQualificationData(Driver, 2)],
            }))
            .Should().Be("employee.staff_member.qualification_duplicate");
        RuleOf(() => member.Change(Person() with { Qualifications = [new StaffQualificationData(Guid.Empty, 1)] }))
            .Should().Be("employee.staff_member.qualification_function_missing");
    }

    [Fact]
    public void Change_behaelt_bestehende_Zeilen_der_Unterlisten()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());
        var license = member.Licenses.Single(entry => entry.Kind == StaffLicenseKinds.DriverLicense && entry.LicenseType == 3);
        var qualification = member.Qualifications.Single();

        member.Change(Person() with
        {
            LicenseTypes = [3, 4],
            AllowanceTypes = [],
            Qualifications = [new StaffQualificationData(Driver, 9), new StaffQualificationData(Packer, 5)],
        });

        member.LicenseTypes.Should().Equal(3, 4);
        member.AllowanceTypes.Should().BeEmpty();
        member.Licenses.Should().Contain(license, "ein Führerschein, der bleibt, wird nicht neu angelegt");
        member.Qualifications.Should().HaveCount(2);
        member.Qualifications.Should().Contain(qualification);
        qualification.Points.Should().Be(9);
    }

    [Fact]
    public void Fuehrerschein_und_Bewilligung_mit_derselben_Nummer_sind_zwei_Eintraege()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person() with { LicenseTypes = [2], AllowanceTypes = [2] });

        member.Licenses.Should().HaveCount(2);
        member.LicenseTypes.Should().Equal(2);
        member.AllowanceTypes.Should().Equal(2);
    }

    [Fact]
    public void AddLicense_und_AddQualification_melden_Doppel_und_halten_den_alten_Schluessel_fest()
    {
        var member = StaffMember.Create(StaffMemberId.New(), new StaffMemberData { LastName = "Muster" });
        var function = ResourceFunctionId.New();

        member.AddLicense(StaffLicenseKinds.DriverLicense, 3, legacyId: 41).Should().BeTrue();
        member.AddLicense(StaffLicenseKinds.DriverLicense, 3, legacyId: 42).Should().BeFalse();
        member.AddQualification(function, 7, legacyId: 51).Should().BeTrue();
        member.AddQualification(function, 2, legacyId: 52).Should().BeFalse();

        member.Licenses.Should().ContainSingle().Which.LegacyId.Should().Be(41);
        var qualification = member.Qualifications.Should().ContainSingle().Subject;
        qualification.LegacyId.Should().Be(51);
        qualification.Points.Should().Be(7);
        RuleOf(() => member.AddLicense(3, 1)).Should().Be("employee.staff_member.license_kind_invalid");
    }

    // ---- Zähler der Änderungen (Versionsmarke) -----------------------------

    [Fact]
    public void Create_beginnt_mit_Revision_0()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());

        member.Revision.Should().Be(0);
    }

    [Fact]
    public void Change_nur_einer_Unterliste_erhoeht_die_Revision()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());

        member.Change(Person() with { LicenseTypes = [3, 1, 4] });
        member.Revision.Should().Be(1, "ein ergänzter Führerschein ändert den Mitarbeiter");

        member.Change(Person() with { LicenseTypes = [3, 1, 4], AllowanceTypes = [] });
        member.Revision.Should().Be(2, "eine entfernte Bewilligung ändert den Mitarbeiter");

        member.Change(Person() with { LicenseTypes = [3, 1, 4], AllowanceTypes = [], Qualifications = [new StaffQualificationData(Driver, 9)] });
        member.Revision.Should().Be(3, "geänderte Punkte einer Qualifikation ändern den Mitarbeiter");

        member.Change(Person() with
        {
            LicenseTypes = [3, 1, 4],
            AllowanceTypes = [],
            Qualifications = [new StaffQualificationData(Driver, 9), new StaffQualificationData(Packer, 2)],
        });
        member.Revision.Should().Be(4, "eine ergänzte Qualifikation ändert den Mitarbeiter");
    }

    [Fact]
    public void Change_ohne_Aenderung_erhoeht_die_Revision_nicht()
    {
        var member = StaffMember.Create(
            StaffMemberId.New(),
            Person() with { Language = "de", Qualifications = [new StaffQualificationData(Driver, 8), new StaffQualificationData(Packer, 2)] });

        // Dieselben Angaben in anderer Schreibweise und Reihenfolge.
        member.Change(Person() with
        {
            LastName = "  Muster ",
            Language = " DE ",
            CountryId = Guid.Empty,
            LicenseTypes = [1, 3, 3],
            AllowanceTypes = [2, 2],
            Qualifications = [new StaffQualificationData(Packer, 2), new StaffQualificationData(Driver, 8)],
        });
        member.Change(member.ToData());

        member.Revision.Should().Be(0);
    }

    [Fact]
    public void Change_einer_Angabe_und_der_Unterlisten_erhoeht_die_Revision_um_eins()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());

        member.Change(Person() with { LastName = "Keller", LicenseTypes = [5], Qualifications = [] });

        member.Revision.Should().Be(1);
    }

    [Fact]
    public void Change_mit_Fehler_erhoeht_die_Revision_nicht()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());

        var act = () => member.Change(Person() with { LicenseTypes = [5], PersonnelNumber = -1 });

        act.Should().Throw<BusinessRuleViolationException>();
        member.Revision.Should().Be(0);
    }

    [Fact]
    public void AddLicense_und_AddQualification_erhoehen_die_Revision_nur_wenn_sie_etwas_ergaenzen()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());

        member.AddLicense(StaffLicenseKinds.DriverLicense, 3).Should().BeFalse();
        member.AddQualification(ResourceFunctionId.From(Driver), 5).Should().BeFalse();
        member.Revision.Should().Be(0);

        member.AddLicense(StaffLicenseKinds.Allowance, 7).Should().BeTrue();
        member.AddQualification(ResourceFunctionId.From(Packer), 5).Should().BeTrue();
        member.Revision.Should().Be(2);
    }

    [Fact]
    public void ToData_gibt_die_gespeicherten_Angaben_zurueck()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person() with { Email = "anna@example.org" });

        var data = member.ToData();

        data.LastName.Should().Be("Muster");
        data.Email.Should().Be("anna@example.org");
        data.LicenseTypes.Should().Equal(1, 3);
        data.AllowanceTypes.Should().Equal(2);
        data.Qualifications.Should().ContainSingle().Which.Should().Be(new StaffQualificationData(Driver, 8));

        // Dieselben Angaben noch einmal zu speichern ändert nichts.
        member.Change(data);
        member.ToData().Should().BeEquivalentTo(data);
    }

    // ---- Heikle Angaben, «Aktiv», Personalnummer und Personalien aus Abacus ----

    private static readonly StaffSensitiveData Sensitive = new()
    {
        HasGoodConductCertificate = true,
        SalaryType = StaffSalaryTypes.Monthly,
        HolidayBalance = 7.5m,
    };

    /// <summary>Mitarbeiter des Typs 3: Seine Personalien werden in der Maske gepflegt.</summary>
    private static StaffMemberData LocalPerson() => Person() with { EmployeeType = StaffPersonRules.LocallyManagedEmployeeType };

    [Fact]
    public void Create_ohne_heikle_Angaben_beginnt_ohne_und_ToData_gibt_sie_zurueck()
    {
        var without = StaffMember.Create(StaffMemberId.New(), Person());
        var given = StaffMember.Create(StaffMemberId.New(), Person() with { Sensitive = Sensitive with { SalaryType = 0, HolidayBalance = 1.23456m } });

        without.ToData().Sensitive.Should().Be(new StaffSensitiveData());
        given.HasGoodConductCertificate.Should().BeTrue();
        given.SalaryType.Should().BeNull("0 heisst «keine Lohnart»");
        given.HolidayBalance.Should().Be(1.2346m, "der Feriensaldo führt vier Nachkommastellen");
    }

    [Fact]
    public void Heikle_Angaben_werden_geprueft()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person());

        RuleOf(() => member.Change(Person() with { Sensitive = new StaffSensitiveData { SalaryType = -1 } }))
            .Should().Be("employee.staff_member.salary_type_invalid");
        RuleOf(() => member.Change(Person() with { Sensitive = new StaffSensitiveData { HolidayBalance = StaffMember.HolidayBalanceMax + 1 } }))
            .Should().Be("employee.staff_member.holiday_balance_out_of_range");
    }

    [Fact]
    public void Change_ohne_heikle_Angaben_laesst_sie_stehen_und_aendert_sie_mit()
    {
        var member = StaffMember.Create(StaffMemberId.New(), Person() with { Sensitive = Sensitive });

        member.Change(Person());
        member.ToData().Sensitive.Should().Be(Sensitive);
        member.Revision.Should().Be(0, "nichts hat sich geändert");

        member.Change(Person() with { Sensitive = new StaffSensitiveData() });
        member.HasGoodConductCertificate.Should().BeFalse();
        member.HolidayBalance.Should().BeNull();
        member.Revision.Should().Be(1);
    }

    [Fact]
    public void ChangeByUser_uebernimmt_heikle_Angaben_nur_von_einem_Administrator()
    {
        var member = StaffMember.Create(StaffMemberId.New(), LocalPerson() with { Sensitive = Sensitive });
        var other = new StaffSensitiveData { SalaryType = StaffSalaryTypes.Hourly };

        member.ChangeByUser(LocalPerson() with { LastName = "Keller", Sensitive = other }, isAdministrator: false);
        member.LastName.Should().Be("Keller");
        member.ToData().Sensitive.Should().Be(Sensitive, "von einem Nicht-Administrator werden heikle Angaben nicht übernommen");

        member.ChangeByUser(LocalPerson() with { LastName = "Keller" }, isAdministrator: true);
        member.ToData().Sensitive.Should().Be(Sensitive, "ohne Angabe bleiben sie unverändert");

        member.ChangeByUser(LocalPerson() with { LastName = "Keller", Sensitive = other }, isAdministrator: true);
        member.ToData().Sensitive.Should().Be(other);
    }

    [Fact]
    public void ChangeByUser_aendert_Aktiv_und_Personalnummer_nur_fuer_einen_Administrator()
    {
        var member = StaffMember.Create(StaffMemberId.New(), LocalPerson());

        RuleOf(() => member.ChangeByUser(LocalPerson() with { IsActive = false }, isAdministrator: false))
            .Should().Be(StaffMember.ActiveAdministratorOnlyRule);
        RuleOf(() => member.ChangeByUser(LocalPerson() with { PersonnelNumber = 1300 }, isAdministrator: false))
            .Should().Be(StaffMember.PersonnelNumberAdministratorOnlyRule);
        member.IsActive.Should().BeTrue();
        member.PersonnelNumber.Should().Be(1204);
        member.Revision.Should().Be(0);

        member.ChangeByUser(LocalPerson() with { IsActive = false, PersonnelNumber = 1300 }, isAdministrator: true);
        member.IsActive.Should().BeFalse();
        member.PersonnelNumber.Should().Be(1300);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ChangeByUser_sperrt_die_Personalien_ausser_beim_Typ_3(int? employeeType)
    {
        var data = Person() with { EmployeeType = employeeType, Street1 = "Bahnhofstrasse 1", Language = "de" };
        var member = StaffMember.Create(StaffMemberId.New(), data);

        foreach (var isAdministrator in new[] { false, true })
        {
            RuleOf(() => member.ChangeByUser(data with { LastName = "Keller" }, isAdministrator)).Should().Be(StaffMember.PersonManagedInAbacusRule);
            RuleOf(() => member.ChangeByUser(data with { Street1 = "Hauptstrasse 2" }, isAdministrator)).Should().Be(StaffMember.PersonManagedInAbacusRule);
            RuleOf(() => member.ChangeByUser(data with { Language = "fr" }, isAdministrator)).Should().Be(StaffMember.PersonManagedInAbacusRule);
            RuleOf(() => member.ChangeByUser(data with { Email = "anna@example.org" }, isAdministrator)).Should().Be(StaffMember.PersonManagedInAbacusRule);
            RuleOf(() => member.ChangeByUser(data with { DateOfJoining = new DateOnly(2020, 1, 1) }, isAdministrator))
                .Should().Be(StaffMember.PersonManagedInAbacusRule);
            RuleOf(() => member.ChangeByUser(data with { SalutationId = Guid.NewGuid() }, isAdministrator)).Should().Be(StaffMember.PersonManagedInAbacusRule);
        }

        member.LastName.Should().Be("Muster");
        member.Revision.Should().Be(0);

        // Dieselben Personalien in anderer Schreibweise sind keine Änderung; die übrigen Felder bleiben frei.
        member.ChangeByUser(
            data with { LastName = " Muster ", Language = "DE", Mobile = "079 000 00 00", Designation = "Chauffeur", Remarks = "Notiz", LicenseTypes = [5] },
            isAdministrator: false);

        member.Mobile.Should().Be("079 000 00 00");
        member.Designation.Should().Be("Chauffeur");
        member.Remarks.Should().Be("Notiz");
        member.LicenseTypes.Should().Equal(5);
    }

    [Fact]
    public void ChangeByUser_gibt_die_Personalien_beim_Typ_3_frei_wie_das_Altsystem_nach_dem_gewaehlten_Typ()
    {
        var member = StaffMember.Create(StaffMemberId.New(), LocalPerson());

        member.ChangeByUser(LocalPerson() with { LastName = "Keller", City = "Bern" }, isAdministrator: false);
        member.LastName.Should().Be("Keller");

        // Wechselt der Typ weg von 3, sind die Personalien in derselben Änderung gesperrt.
        RuleOf(() => member.ChangeByUser(LocalPerson() with { EmployeeType = 1, LastName = "Neu" }, isAdministrator: false))
            .Should().Be(StaffMember.PersonManagedInAbacusRule);

        // Der Typ allein lässt sich wechseln.
        member.ChangeByUser(LocalPerson() with { EmployeeType = 1, LastName = "Keller", City = "Bern" }, isAdministrator: false);
        member.EmployeeType.Should().Be(1);
    }

    [Fact]
    public void AdoptLegacySensitive_traegt_nur_nach_wo_noch_nichts_gefuehrt_wird()
    {
        var empty = StaffMember.Create(StaffMemberId.New(), Person(), legacyId: 7);
        var filled = StaffMember.Create(StaffMemberId.New(), Person() with { Sensitive = new StaffSensitiveData { HolidayBalance = 3m } }, legacyId: 8);

        empty.AdoptLegacySensitive(new StaffSensitiveData()).Should().BeFalse("das Altsystem führt nichts");
        empty.AdoptLegacySensitive(Sensitive).Should().BeTrue();
        empty.AdoptLegacySensitive(Sensitive).Should().BeFalse("ein zweiter Lauf ändert nichts");
        filled.AdoptLegacySensitive(Sensitive).Should().BeFalse("im neuen System gesetzte Angaben bleiben");

        empty.ToData().Sensitive.Should().Be(Sensitive);
        filled.HolidayBalance.Should().Be(3m);
        filled.HasGoodConductCertificate.Should().BeFalse();
    }

    // ---- Absenz ----------------------------------------------------------

    [Fact]
    public void Absenz_fuehrt_einen_Grund_und_0_heisst_kein_Grund()
    {
        var day = new DateOnly(2026, 11, 16);
        var leave = StaffLeave.Create(StaffLeaveId.New(), StaffMemberId.New(), day, null, null, legacyId: 5, leaveReason: 3);
        var without = StaffLeave.Create(StaffLeaveId.New(), StaffMemberId.New(), day, null, null, leaveReason: 0);

        leave.LeaveReason.Should().Be(3);
        without.LeaveReason.Should().BeNull();

        leave.ChangeReason(4);
        leave.LeaveReason.Should().Be(4);
        leave.ChangeReason(0);
        leave.LeaveReason.Should().BeNull();

        RuleOf(() => leave.ChangeReason(-1)).Should().Be("employee.staff_leave.reason_invalid");
        RuleOf(() => StaffLeave.Create(StaffLeaveId.New(), StaffMemberId.New(), day, null, null, leaveReason: -2))
            .Should().Be("employee.staff_leave.reason_invalid");
    }

    [Fact]
    public void Absenz_ohne_Zeiten_gilt_den_ganzen_Tag()
    {
        var leave = StaffLeave.Create(StaffLeaveId.New(), StaffMemberId.New(), new DateOnly(2026, 11, 16), null, null, legacyId: 5);

        leave.IsWholeDay.Should().BeTrue();
        leave.LegacyId.Should().Be(5);
    }

    [Fact]
    public void Absenz_prueft_Tag_und_Zeiten()
    {
        var member = StaffMemberId.New();
        var day = new DateOnly(2026, 11, 16);

        RuleOf(() => StaffLeave.Create(StaffLeaveId.New(), member, default, null, null))
            .Should().Be("employee.staff_leave.date_missing");
        RuleOf(() => StaffLeave.Create(StaffLeaveId.New(), member, day, new TimeOnly(8, 0), null))
            .Should().Be("employee.staff_leave.time_incomplete");
        RuleOf(() => StaffLeave.Create(StaffLeaveId.New(), member, day, new TimeOnly(12, 0), new TimeOnly(8, 0)))
            .Should().Be("employee.staff_leave.time_order");

        var action = () => StaffLeave.Create(StaffLeaveId.New(), StaffMemberId.Empty, day, null, null);
        action.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Absenz_laesst_sich_verschieben()
    {
        var leave = StaffLeave.Create(StaffLeaveId.New(), StaffMemberId.New(), new DateOnly(2026, 11, 16), null, null);

        leave.Change(new DateOnly(2026, 11, 17), new TimeOnly(8, 0), new TimeOnly(12, 0));

        leave.Date.Should().Be(new DateOnly(2026, 11, 17));
        leave.TimeFrom.Should().Be(new TimeOnly(8, 0));
        leave.IsWholeDay.Should().BeFalse();
    }
}
