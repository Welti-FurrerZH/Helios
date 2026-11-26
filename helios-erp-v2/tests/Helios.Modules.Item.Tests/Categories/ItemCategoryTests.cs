using FluentAssertions;
using Helios.Modules.Item.Domain.Categories;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Tests.Categories;

public sealed class ItemCategoryTests
{
    [Fact]
    public void Create_normalisiert_Eingaben()
    {
        var category = ItemCategory.Create(ItemCategoryId.New(), "  K-01 ", "  Verpackungs-\r\n  material ", legacyId: 7);

        category.Number.Should().Be("K-01");
        category.Name.Should().Be("Verpackungs- material", "Zeilenumbrüche und mehrfacher Leerraum werden zu einem Leerzeichen");
        category.NameKey.Should().Be("VERPACKUNGS- MATERIAL");
        category.LegacyId.Should().Be(7);
        category.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_ohne_Altschluessel_hat_keine_LegacyId()
    {
        var category = ItemCategory.Create(ItemCategoryId.New(), null, "Kartons");

        category.Number.Should().BeEmpty();
        category.LegacyId.Should().BeNull();
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var act = () => ItemCategory.Create(ItemCategoryId.Empty, "1", "Kartons");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_erlaubt_leere_Bezeichnung_fuer_migrierte_Altdaten()
    {
        var category = ItemCategory.Create(ItemCategoryId.New(), "9", null, legacyId: 9);

        category.Name.Should().BeEmpty();
        category.NameKey.Should().BeEmpty();
    }

    [Fact]
    public void Change_aendert_Nummer_und_Bezeichnung()
    {
        var category = ItemCategory.Create(ItemCategoryId.New(), "1", "Kartons");

        category.Change("2", "Kisten");

        category.Number.Should().Be("2");
        category.Name.Should().Be("Kisten");
        category.NameKey.Should().Be("KISTEN");
    }

    [Fact]
    public void Change_lehnt_zu_lange_Nummer_ab_und_laesst_die_Kategorie_unveraendert()
    {
        var category = ItemCategory.Create(ItemCategoryId.New(), "1", "Kartons");

        var act = () => category.Change(new string('1', ItemCategory.NumberMaxLength + 1), "Kisten");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("item.category.number_too_long");
        category.Number.Should().Be("1");
        category.Name.Should().Be("Kartons");
    }

    [Fact]
    public void Change_lehnt_zu_lange_Bezeichnung_ab_und_laesst_die_Kategorie_unveraendert()
    {
        var category = ItemCategory.Create(ItemCategoryId.New(), "1", "Kartons");

        var act = () => category.Change("2", new string('x', ItemCategory.NameMaxLength + 1));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("item.category.name_too_long");
        category.Number.Should().Be("1");
        category.Name.Should().Be("Kartons");
    }

    [Fact]
    public void Bezeichnung_und_Nummer_duerfen_die_Hoechstlaenge_ausschoepfen()
    {
        var category = ItemCategory.Create(
            ItemCategoryId.New(),
            new string('1', ItemCategory.NumberMaxLength),
            new string('x', ItemCategory.NameMaxLength));

        category.Number.Should().HaveLength(ItemCategory.NumberMaxLength);
        category.Name.Should().HaveLength(ItemCategory.NameMaxLength);
    }

    [Theory]
    [InlineData("Kartons", "KARTONS")]
    [InlineData("  kartons  ", "KARTONS")]
    [InlineData("Kartons\tgross", "KARTONS GROSS")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeNameKey_ignoriert_Schreibweise_und_Leerraum(string? name, string expected)
    {
        ItemCategory.NormalizeNameKey(name).Should().Be(expected);
    }

    [Fact]
    public void Ids_sind_eindeutig_und_lassen_sich_lesen()
    {
        var id = ItemCategoryId.New();

        id.IsEmpty.Should().BeFalse();
        ItemCategoryId.New().Should().NotBe(id);
        ItemCategoryId.TryParse(id.ToString(), out var parsed).Should().BeTrue();
        parsed.Should().Be(id);
        ItemCategoryId.TryParse("keine-id", out var invalid).Should().BeFalse();
        invalid.Should().Be(ItemCategoryId.Empty);
    }
}
