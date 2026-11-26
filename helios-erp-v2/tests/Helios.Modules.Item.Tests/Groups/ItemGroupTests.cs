using FluentAssertions;
using Helios.Modules.Item.Domain.Groups;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Tests.Groups;

public sealed class ItemGroupTests
{
    private static ItemGroup Rental() =>
        ItemGroup.Create(ItemGroupId.New(), 3, "30", "Mietmaterial", 20, isOrderable: true, isAccessories: false, isWarehouseRent: true);

    [Fact]
    public void Create_normalisiert_Eingaben_und_uebernimmt_alle_Angaben()
    {
        var group = ItemGroup.Create(
            ItemGroupId.New(), 2, "  G-01 ", "  Verpackungs-\r\n  material ", 5, true, true, false, legacyId: 7);

        group.TypeNumber.Should().Be(2);
        group.Number.Should().Be("G-01");
        group.Name.Should().Be("Verpackungs- material", "Zeilenumbrüche und mehrfacher Leerraum werden zu einem Leerzeichen");
        group.NameKey.Should().Be("VERPACKUNGS- MATERIAL");
        group.SortOrder.Should().Be(5);
        group.IsOrderable.Should().BeTrue();
        group.IsAccessories.Should().BeTrue();
        group.IsWarehouseRent.Should().BeFalse();
        group.LegacyId.Should().Be(7);
        group.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_ohne_Altschluessel_hat_keine_LegacyId()
    {
        var group = ItemGroup.Create(ItemGroupId.New(), ItemGroup.NoType, null, "Kartons", 0, false, false, false);

        group.TypeNumber.Should().Be(0);
        group.Number.Should().BeEmpty();
        group.LegacyId.Should().BeNull();
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var act = () => ItemGroup.Create(ItemGroupId.Empty, 1, "1", "Kartons", 0, false, false, false);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_erlaubt_leere_Beschreibung_fuer_migrierte_Altdaten()
    {
        var group = ItemGroup.Create(ItemGroupId.New(), 1, "9", null, 0, false, false, false, legacyId: 9);

        group.Name.Should().BeEmpty();
        group.NameKey.Should().BeEmpty();
    }

    [Fact]
    public void Create_lehnt_negativen_Typ_ab()
    {
        var act = () => ItemGroup.Create(ItemGroupId.New(), -1, "1", "Kartons", 0, false, false, false);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("item.group.type_negative");
    }

    [Fact]
    public void Change_aendert_alle_Angaben()
    {
        var group = Rental();

        group.Change(1, "10", "Verkaufsmaterial", -3, false, true, false);

        group.TypeNumber.Should().Be(1);
        group.Number.Should().Be("10");
        group.Name.Should().Be("Verkaufsmaterial");
        group.NameKey.Should().Be("VERKAUFSMATERIAL");
        group.SortOrder.Should().Be(-3, "die Sortierung ist eine beliebige ganze Zahl");
        group.IsOrderable.Should().BeFalse();
        group.IsAccessories.Should().BeTrue();
        group.IsWarehouseRent.Should().BeFalse();
    }

    [Theory]
    [InlineData(-1, "10", "Verkauf", "item.group.type_negative")]
    [InlineData(1, "123456789012345678901234567890123456789012345678901", "Verkauf", "item.group.number_too_long")]
    public void Change_lehnt_ungueltige_Werte_ab_und_laesst_die_Gruppe_unveraendert(
        int typeNumber, string number, string name, string rule)
    {
        var group = Rental();

        var act = () => group.Change(typeNumber, number, name, 99, false, true, false);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(rule);
        group.TypeNumber.Should().Be(3);
        group.Number.Should().Be("30");
        group.Name.Should().Be("Mietmaterial");
        group.SortOrder.Should().Be(20);
        group.IsOrderable.Should().BeTrue();
        group.IsAccessories.Should().BeFalse();
        group.IsWarehouseRent.Should().BeTrue();
    }

    [Fact]
    public void Change_lehnt_zu_lange_Beschreibung_ab_und_laesst_die_Gruppe_unveraendert()
    {
        var group = Rental();

        var act = () => group.Change(1, "10", new string('x', ItemGroup.NameMaxLength + 1), 0, false, false, false);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("item.group.name_too_long");
        group.TypeNumber.Should().Be(3);
        group.Name.Should().Be("Mietmaterial");
    }

    [Fact]
    public void Beschreibung_und_Nummer_duerfen_die_Hoechstlaenge_ausschoepfen()
    {
        var group = ItemGroup.Create(
            ItemGroupId.New(),
            1,
            new string('1', ItemGroup.NumberMaxLength),
            new string('x', ItemGroup.NameMaxLength),
            0,
            false,
            false,
            false);

        group.Number.Should().HaveLength(ItemGroup.NumberMaxLength);
        group.Name.Should().HaveLength(ItemGroup.NameMaxLength);
    }

    [Theory]
    [InlineData("Kartons", "KARTONS")]
    [InlineData("  kartons  ", "KARTONS")]
    [InlineData("Kartons\tgross", "KARTONS GROSS")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeNameKey_ignoriert_Schreibweise_und_Leerraum(string? name, string expected)
    {
        ItemGroup.NormalizeNameKey(name).Should().Be(expected);
    }

    [Fact]
    public void Ids_sind_eindeutig_und_lassen_sich_lesen()
    {
        var id = ItemGroupId.New();

        id.IsEmpty.Should().BeFalse();
        ItemGroupId.New().Should().NotBe(id);
        ItemGroupId.TryParse(id.ToString(), out var parsed).Should().BeTrue();
        parsed.Should().Be(id);
        ItemGroupId.TryParse("keine-id", out var invalid).Should().BeFalse();
        invalid.Should().Be(ItemGroupId.Empty);
    }
}
