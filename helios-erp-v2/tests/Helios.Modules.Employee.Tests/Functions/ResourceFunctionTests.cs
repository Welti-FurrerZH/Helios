using FluentAssertions;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Tests.Functions;

public sealed class ResourceFunctionTests
{
    private static ResourceFunction Driver() =>
        ResourceFunction.Create(
            ResourceFunctionId.New(), "Chauffeur", "Chauffeur C/E", ResourceFunctionKinds.Function,
            ResourceFunctionSpecifications.Driver, 10, isActive: true);

    [Fact]
    public void Create_normalisiert_Eingaben()
    {
        var function = ResourceFunction.Create(
            ResourceFunctionId.New(), "  Möbel-\r\n  träger ", "  Trägt   Möbel ", ResourceFunctionKinds.Function,
            ResourceFunctionSpecifications.General, 20, isActive: true, legacyId: 7);

        function.Name.Should().Be("Möbel- träger", "Zeilenumbrüche und mehrfacher Leerraum werden zu einem Leerzeichen");
        function.NameKey.Should().Be("MÖBEL- TRÄGER");
        function.Description.Should().Be("Trägt Möbel");
        function.Kind.Should().Be(1);
        function.Specification.Should().Be(1);
        function.SortOrder.Should().Be(20);
        function.IsActive.Should().BeTrue();
        function.SubstituteFunctionId.Should().BeNull();
        function.LegacyId.Should().Be(7);
        function.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var act = () => ResourceFunction.Create(
            ResourceFunctionId.Empty, "Chauffeur", null, ResourceFunctionKinds.Function, null, 0, isActive: true);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_erlaubt_leeren_Namen_und_fehlende_Art_fuer_migrierte_Altdaten()
    {
        var function = ResourceFunction.Create(ResourceFunctionId.New(), null, null, 0, null, 0, isActive: false, legacyId: 9);

        function.Name.Should().BeEmpty();
        function.NameKey.Should().BeEmpty();
        function.Description.Should().BeEmpty();
        function.Kind.Should().Be(0);
        function.IsActive.Should().BeFalse();
    }

    [Fact]
    public void Spezifikation_0_heisst_keine_Spezifikation()
    {
        var function = ResourceFunction.Create(
            ResourceFunctionId.New(), "Packer", null, ResourceFunctionKinds.Function, 0, 0, isActive: true);

        function.Specification.Should().BeNull();
    }

    [Theory]
    [InlineData(ResourceFunctionKinds.Function, false)]
    [InlineData(ResourceFunctionKinds.Skill, false)]
    [InlineData(ResourceFunctionKinds.Assessment, false)]
    [InlineData(ResourceFunctionKinds.VehicleType, true)]
    public void Nur_Fahrzeugtypen_gehoeren_zu_Fahrzeugen(int kind, bool expected)
    {
        var function = ResourceFunction.Create(ResourceFunctionId.New(), "X", null, kind, null, 0, isActive: true);

        function.IsForVehicles.Should().Be(expected);
        ResourceFunctionKinds.IsForVehicles(kind).Should().Be(expected);
    }

    [Fact]
    public void Change_aendert_alle_Angaben()
    {
        var function = Driver();
        var substitute = ResourceFunctionId.New();

        function.Change("Stapeln", "Kann stapeln", ResourceFunctionKinds.Skill, null, 5, false, substitute);

        function.Name.Should().Be("Stapeln");
        function.NameKey.Should().Be("STAPELN");
        function.Description.Should().Be("Kann stapeln");
        function.Kind.Should().Be(ResourceFunctionKinds.Skill);
        function.Specification.Should().BeNull();
        function.SortOrder.Should().Be(5);
        function.IsActive.Should().BeFalse();
        function.SubstituteFunctionId.Should().Be(substitute);
    }

    [Fact]
    public void Change_lehnt_zu_langen_Namen_ab_und_laesst_die_Funktion_unveraendert()
    {
        var function = Driver();

        var act = () => function.Change(
            new string('x', ResourceFunction.NameMaxLength + 1), "Neu", ResourceFunctionKinds.Skill, null, 99, false, null);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.function.name_too_long");
        function.Name.Should().Be("Chauffeur");
        function.Description.Should().Be("Chauffeur C/E");
        function.Kind.Should().Be(ResourceFunctionKinds.Function);
        function.SortOrder.Should().Be(10);
        function.IsActive.Should().BeTrue();
    }

    [Fact]
    public void Change_lehnt_zu_lange_Beschreibung_ab()
    {
        var function = Driver();

        var act = () => function.Change(
            "Chauffeur", new string('x', ResourceFunction.DescriptionMaxLength + 1), ResourceFunctionKinds.Function, null, 10, true, null);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.function.description_too_long");
        function.Description.Should().Be("Chauffeur C/E");
    }

    [Fact]
    public void Change_lehnt_negative_Art_und_Spezifikation_ab()
    {
        var function = Driver();

        var kind = () => function.Change("Chauffeur", null, -1, null, 10, true, null);
        var specification = () => function.Change("Chauffeur", null, ResourceFunctionKinds.Function, -1, 10, true, null);

        kind.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.function.kind_invalid");
        specification.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.function.specification_invalid");
        function.Specification.Should().Be(ResourceFunctionSpecifications.Driver);
    }

    [Fact]
    public void Eine_Funktion_ist_nicht_ihre_eigene_Ersatzfunktion()
    {
        var function = Driver();

        var act = () => function.ChangeSubstitute(function.Id);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.function.substitute_is_self");
        function.SubstituteFunctionId.Should().BeNull();
    }

    [Fact]
    public void ChangeSubstitute_setzt_und_entfernt_nur_die_Ersatzfunktion()
    {
        var function = Driver();
        var substitute = ResourceFunctionId.New();

        function.ChangeSubstitute(substitute);
        function.SubstituteFunctionId.Should().Be(substitute);
        function.Name.Should().Be("Chauffeur");
        function.SortOrder.Should().Be(10);

        function.ChangeSubstitute(ResourceFunctionId.Empty);
        function.SubstituteFunctionId.Should().BeNull("eine leere Id heisst keine Ersatzfunktion");
    }

    [Fact]
    public void Name_und_Beschreibung_duerfen_die_Hoechstlaenge_ausschoepfen()
    {
        var function = ResourceFunction.Create(
            ResourceFunctionId.New(),
            new string('x', ResourceFunction.NameMaxLength),
            new string('y', ResourceFunction.DescriptionMaxLength),
            ResourceFunctionKinds.Function,
            null,
            0,
            isActive: true);

        function.Name.Should().HaveLength(ResourceFunction.NameMaxLength);
        function.Description.Should().HaveLength(ResourceFunction.DescriptionMaxLength);
    }

    [Theory]
    [InlineData("Chauffeur", "CHAUFFEUR")]
    [InlineData("  chauffeur  ", "CHAUFFEUR")]
    [InlineData("Chauffeur\tC/E", "CHAUFFEUR C/E")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeNameKey_ignoriert_Schreibweise_und_Leerraum(string? name, string expected)
    {
        ResourceFunction.NormalizeNameKey(name).Should().Be(expected);
    }

    [Fact]
    public void Ids_sind_eindeutig_und_lassen_sich_lesen()
    {
        var id = ResourceFunctionId.New();

        id.IsEmpty.Should().BeFalse();
        ResourceFunctionId.New().Should().NotBe(id);
        ResourceFunctionId.TryParse(id.ToString(), out var parsed).Should().BeTrue();
        parsed.Should().Be(id);
        ResourceFunctionId.TryParse("keine-id", out var invalid).Should().BeFalse();
        invalid.Should().Be(ResourceFunctionId.Empty);
    }
}
