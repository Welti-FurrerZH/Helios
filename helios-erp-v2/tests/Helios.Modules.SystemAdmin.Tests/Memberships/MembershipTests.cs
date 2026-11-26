using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Memberships;

public sealed class MembershipTests
{
    private static readonly string LongestPrinter = new('x', Membership.PrinterMaxLength);
    private static readonly string TooLongPrinter = new('x', Membership.PrinterMaxLength + 1);

    private static Membership NewMembership(RoleId? roleId = null) =>
        Membership.Create(
            MembershipId.New(),
            UserId.New(),
            roleId ?? RoleId.New(),
            isAdministrator: false,
            legacyId: null,
            "Rot",
            "Blau",
            "Rechnung");

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public void Create_uebernimmt_alle_Angaben_und_entfernt_Leerraum_an_den_Druckern()
    {
        var id = MembershipId.New();
        var userId = UserId.New();
        var roleId = RoleId.New();

        var membership = Membership.Create(id, userId, roleId, isAdministrator: true, legacyId: 17, "  HP Lager 1 ", "Kyocera", "   ");

        membership.Id.Should().Be(id);
        membership.UserId.Should().Be(userId);
        membership.RoleId.Should().Be(roleId);
        membership.IsAdministrator.Should().BeTrue();
        membership.LegacyId.Should().Be(17);
        membership.Printer1.Should().Be("HP Lager 1");
        membership.Printer2.Should().Be("Kyocera");
        membership.Printer3.Should().BeEmpty("nur Leerraum bedeutet «Drucker der Firma»");
    }

    [Fact]
    public void Create_ohne_Drucker_laesst_alle_drei_leer()
    {
        // So rufen Datenübernahme und Entwicklungs-Startdaten auf.
        var membership = Membership.Create(MembershipId.New(), UserId.New(), RoleId.New(), false, 5);

        membership.Printer1.Should().BeEmpty();
        membership.Printer2.Should().BeEmpty();
        membership.Printer3.Should().BeEmpty();
        membership.LegacyId.Should().Be(5);
    }

    [Fact]
    public void Create_lehnt_leere_Id_leeren_Benutzer_und_leere_Rolle_ab()
    {
        var withoutId = () => Membership.Create(MembershipId.Empty, UserId.New(), RoleId.New(), false);
        var withoutUser = () => Membership.Create(MembershipId.New(), UserId.Empty, RoleId.New(), false);
        var withoutRole = () => Membership.Create(MembershipId.New(), UserId.New(), RoleId.Empty, false);

        withoutId.Should().Throw<ArgumentException>();
        withoutUser.Should().Throw<ArgumentException>();
        withoutRole.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_erlaubt_Druckernamen_mit_genau_der_Hoechstlaenge()
    {
        var membership = Membership.Create(
            MembershipId.New(), UserId.New(), RoleId.New(), false, null, LongestPrinter, LongestPrinter, LongestPrinter);

        membership.Printer1.Should().HaveLength(Membership.PrinterMaxLength);
        membership.Printer2.Should().HaveLength(Membership.PrinterMaxLength);
        membership.Printer3.Should().HaveLength(Membership.PrinterMaxLength);
    }

    [Theory]
    [InlineData(1, "systemadmin.membership.printer1_too_long")]
    [InlineData(2, "systemadmin.membership.printer2_too_long")]
    [InlineData(3, "systemadmin.membership.printer3_too_long")]
    public void Create_lehnt_zu_langen_Druckernamen_ab(int printer, string rule)
    {
        var act = () => Membership.Create(
            MembershipId.New(),
            UserId.New(),
            RoleId.New(),
            false,
            null,
            printer == 1 ? TooLongPrinter : "A",
            printer == 2 ? TooLongPrinter : "B",
            printer == 3 ? TooLongPrinter : "C");

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(rule);
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public void Change_mit_Rolle_und_Kennzeichen_laesst_die_Drucker_unveraendert()
    {
        var membership = NewMembership();
        var newRole = RoleId.New();

        membership.Change(newRole, isAdministrator: true);

        membership.RoleId.Should().Be(newRole);
        membership.IsAdministrator.Should().BeTrue();
        membership.Printer1.Should().Be("Rot");
        membership.Printer2.Should().Be("Blau");
        membership.Printer3.Should().Be("Rechnung");
    }

    [Fact]
    public void Change_mit_Druckern_aendert_alle_Angaben()
    {
        var membership = NewMembership();
        var newRole = RoleId.New();

        membership.Change(newRole, isAdministrator: true, " Neu 1 ", null, string.Empty);

        membership.RoleId.Should().Be(newRole);
        membership.IsAdministrator.Should().BeTrue();
        membership.Printer1.Should().Be("Neu 1");
        membership.Printer2.Should().BeEmpty();
        membership.Printer3.Should().BeEmpty();
    }

    [Fact]
    public void Change_mit_zu_langem_Druckernamen_laesst_die_Zuordnung_unveraendert()
    {
        var oldRole = RoleId.New();
        var membership = NewMembership(oldRole);

        var act = () => membership.Change(RoleId.New(), isAdministrator: true, "Neu 1", "Neu 2", TooLongPrinter);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.membership.printer3_too_long");
        membership.RoleId.Should().Be(oldRole);
        membership.IsAdministrator.Should().BeFalse();
        membership.Printer1.Should().Be("Rot");
        membership.Printer2.Should().Be("Blau");
        membership.Printer3.Should().Be("Rechnung");
    }

    [Fact]
    public void Change_lehnt_leere_Rolle_ab_und_laesst_die_Zuordnung_unveraendert()
    {
        var oldRole = RoleId.New();
        var membership = NewMembership(oldRole);

        var act = () => membership.Change(RoleId.Empty, isAdministrator: true, "Neu 1", "Neu 2", "Neu 3");

        act.Should().Throw<ArgumentException>();
        membership.RoleId.Should().Be(oldRole);
        membership.IsAdministrator.Should().BeFalse();
        membership.Printer1.Should().Be("Rot");
    }

    // ---- Drucker ---------------------------------------------------------

    [Fact]
    public void ChangePrinters_setzt_und_leert_die_Drucker_ohne_Rolle_und_Kennzeichen_zu_beruehren()
    {
        var role = RoleId.New();
        var membership = NewMembership(role);

        membership.ChangePrinters(" Etage 2 ", null, "  ");

        membership.Printer1.Should().Be("Etage 2");
        membership.Printer2.Should().BeEmpty();
        membership.Printer3.Should().BeEmpty();
        membership.RoleId.Should().Be(role);
        membership.IsAdministrator.Should().BeFalse();
    }

    [Fact]
    public void ChangePrinters_mit_einem_zu_langen_Namen_aendert_keinen_der_drei()
    {
        var membership = NewMembership();

        var act = () => membership.ChangePrinters("Neu 1", TooLongPrinter, "Neu 3");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.membership.printer2_too_long");
        membership.Printer1.Should().Be("Rot");
        membership.Printer2.Should().Be("Blau");
        membership.Printer3.Should().Be("Rechnung");
    }

    // ---- Bereich ---------------------------------------------------------

    [Fact]
    public void Create_ohne_Bereich_laesst_ihn_leer()
    {
        // So rufen Entwicklungs-Startdaten und alle bisherigen Aufrufer auf.
        NewMembership().DepartmentId.Should().BeNull();
    }

    [Fact]
    public void Create_uebernimmt_den_Bereich()
    {
        var department = DepartmentId.New();

        var membership = Membership.Create(
            MembershipId.New(), UserId.New(), RoleId.New(), false, legacyId: 9, null, null, null, department);

        membership.DepartmentId.Should().Be(department);
    }

    [Fact]
    public void Create_und_ChangeDepartment_lehnen_eine_leere_Id_ab()
    {
        var membership = NewMembership();
        var department = DepartmentId.New();
        membership.ChangeDepartment(department);

        var create = () => Membership.Create(
            MembershipId.New(), UserId.New(), RoleId.New(), false, null, null, null, null, DepartmentId.Empty);
        var change = () => membership.ChangeDepartment(DepartmentId.Empty);

        create.Should().Throw<ArgumentException>();
        change.Should().Throw<ArgumentException>();
        membership.DepartmentId.Should().Be(department, "ohne Bereich ist die Angabe null, nicht eine leere Id");
    }

    [Fact]
    public void ChangeDepartment_setzt_und_entfernt_den_Bereich_ohne_anderes_zu_beruehren()
    {
        var role = RoleId.New();
        var membership = NewMembership(role);
        var department = DepartmentId.New();

        membership.ChangeDepartment(department);

        membership.DepartmentId.Should().Be(department);
        membership.RoleId.Should().Be(role);
        membership.IsAdministrator.Should().BeFalse();
        membership.Printer1.Should().Be("Rot");

        membership.ChangeDepartment(null);

        membership.DepartmentId.Should().BeNull();
    }

    [Fact]
    public void Change_und_ChangePrinters_lassen_den_Bereich_wie_er_ist()
    {
        var membership = NewMembership();
        var department = DepartmentId.New();
        membership.ChangeDepartment(department);

        membership.Change(RoleId.New(), true);
        membership.Change(RoleId.New(), false, "A", "B", "C");
        membership.ChangePrinters(null, null, null);

        membership.DepartmentId.Should().Be(department);
    }
}
