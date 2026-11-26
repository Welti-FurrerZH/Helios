using FluentAssertions;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Customer.Tests.Groups;

public sealed class CustomerGroupTests
{
    private static readonly Guid Department = Guid.NewGuid();

    [Fact]
    public void Create_normalisiert_Eingaben()
    {
        var group = CustomerGroup.Create(CustomerGroupId.New(), "  Gross-\r\n  kunden ", 2, " A1 ", Department, legacyId: 7);

        group.Name.Should().Be("Gross- kunden", "Zeilenumbrüche und mehrfacher Leerraum werden zu einem Leerzeichen");
        group.NameKey.Should().Be("GROSS- KUNDEN");
        group.TypeNumber.Should().Be(2);
        group.Grade.Should().Be("A1");
        group.DepartmentId.Should().Be(Department);
        group.LegacyId.Should().Be(7);
        group.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_ohne_Altschluessel_Prioritaet_und_Bereich()
    {
        var group = CustomerGroup.Create(CustomerGroupId.New(), "Privatkunden", CustomerGroup.NoType, null, null);

        group.Grade.Should().BeEmpty();
        group.DepartmentId.Should().BeNull();
        group.TypeNumber.Should().Be(0);
        group.LegacyId.Should().BeNull();
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var act = () => CustomerGroup.Create(CustomerGroupId.Empty, "Privatkunden", 0, null, null);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_erlaubt_leeren_Namen_fuer_migrierte_Altdaten()
    {
        var group = CustomerGroup.Create(CustomerGroupId.New(), null, 0, "1", null, legacyId: 9);

        group.Name.Should().BeEmpty();
        group.NameKey.Should().BeEmpty();
    }

    [Fact]
    public void Change_aendert_alle_Angaben()
    {
        var group = CustomerGroup.Create(CustomerGroupId.New(), "Privatkunden", 0, "2", null);

        group.Change("Firmenkunden", 3, "1", Department);

        group.Name.Should().Be("Firmenkunden");
        group.NameKey.Should().Be("FIRMENKUNDEN");
        group.TypeNumber.Should().Be(3);
        group.Grade.Should().Be("1");
        group.DepartmentId.Should().Be(Department);
    }

    [Fact]
    public void Change_kann_den_Bereich_entfernen()
    {
        var group = CustomerGroup.Create(CustomerGroupId.New(), "Privatkunden", 0, "2", Department);

        group.Change("Privatkunden", 0, "2", null);

        group.DepartmentId.Should().BeNull();
    }

    [Theory]
    [InlineData("customer.group.name_too_long")]
    [InlineData("customer.group.grade_too_long")]
    [InlineData("customer.group.type_negative")]
    [InlineData("customer.group.department_empty")]
    public void Change_lehnt_ungueltige_Angaben_ab_und_laesst_die_Gruppe_unveraendert(string rule)
    {
        var group = CustomerGroup.Create(CustomerGroupId.New(), "Privatkunden", 1, "2", Department);

        var act = () => group.Change(
            rule == "customer.group.name_too_long" ? new string('x', CustomerGroup.NameMaxLength + 1) : "Firmenkunden",
            rule == "customer.group.type_negative" ? -1 : 5,
            rule == "customer.group.grade_too_long" ? new string('1', CustomerGroup.GradeMaxLength + 1) : "9",
            rule == "customer.group.department_empty" ? Guid.Empty : null);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(rule);
        group.Name.Should().Be("Privatkunden");
        group.TypeNumber.Should().Be(1);
        group.Grade.Should().Be("2");
        group.DepartmentId.Should().Be(Department);
    }

    [Fact]
    public void Name_und_Prioritaet_duerfen_die_Hoechstlaenge_ausschoepfen()
    {
        var group = CustomerGroup.Create(
            CustomerGroupId.New(),
            new string('x', CustomerGroup.NameMaxLength),
            0,
            new string('1', CustomerGroup.GradeMaxLength),
            null);

        group.Name.Should().HaveLength(CustomerGroup.NameMaxLength);
        group.Grade.Should().HaveLength(CustomerGroup.GradeMaxLength);
    }

    [Theory]
    [InlineData("Privatkunden", "PRIVATKUNDEN")]
    [InlineData("  privatkunden  ", "PRIVATKUNDEN")]
    [InlineData("Kunden\tgross", "KUNDEN GROSS")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeNameKey_ignoriert_Schreibweise_und_Leerraum(string? name, string expected)
    {
        CustomerGroup.NormalizeNameKey(name).Should().Be(expected);
    }

    [Fact]
    public void Ids_sind_eindeutig_und_lassen_sich_lesen()
    {
        var id = CustomerGroupId.New();

        id.IsEmpty.Should().BeFalse();
        CustomerGroupId.New().Should().NotBe(id);
        CustomerGroupId.TryParse(id.ToString(), out var parsed).Should().BeTrue();
        parsed.Should().Be(id);
        CustomerGroupId.TryParse("keine-id", out var invalid).Should().BeFalse();
        invalid.Should().Be(CustomerGroupId.Empty);
    }
}
