using FluentAssertions;
using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Address.Tests.FilterTerms;

public sealed class FilterTermGroupTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private static FilterTermGroup LineOfBusiness() =>
        FilterTermGroup.Create(FilterTermGroupId.New(), FilterTermGroup.LineOfBusinessNumber, "Branche");

    // ---- Gruppe ------------------------------------------------------------

    [Fact]
    public void Create_normalisiert_den_Namen_und_uebernimmt_Nummer_und_alte_Id()
    {
        var group = FilterTermGroup.Create(FilterTermGroupId.New(), 2, "  Branche ", legacyId: 2);

        group.Number.Should().Be(2);
        group.Name.Should().Be("Branche");
        group.LegacyId.Should().Be(2);
        group.Terms.Should().BeEmpty();
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var act = () => FilterTermGroup.Create(FilterTermGroupId.Empty, 1, "Kategorie");

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_verlangt_eine_Nummer_ueber_null(int number)
    {
        var act = () => FilterTermGroup.Create(FilterTermGroupId.New(), number, "Kategorie");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(FilterTermGroup.GroupNumberInvalidRule);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Name_der_Gruppe_ist_Pflicht(string? name)
    {
        var act = () => FilterTermGroup.Create(FilterTermGroupId.New(), 1, name);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(FilterTermGroup.GroupNameInvalidRule);
    }

    [Fact]
    public void Rename_lehnt_zu_langen_Namen_ab_und_laesst_den_alten_stehen()
    {
        var group = LineOfBusiness();

        var act = () => group.Rename(new string('x', FilterTermGroup.NameMaxLength + 1));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(FilterTermGroup.GroupNameInvalidRule);
        group.Name.Should().Be("Branche");
    }

    [Fact]
    public void Standardnamen_gibt_es_nur_fuer_die_Gruppen_der_Adresse()
    {
        FilterTermGroup.StandardNumbers.Should().Equal(1, 2);
        FilterTermGroup.StandardNameOf(FilterTermGroup.CategoryNumber).Should().Be("Kategorie");
        FilterTermGroup.StandardNameOf(FilterTermGroup.LineOfBusinessNumber).Should().Be("Branche");
        FilterTermGroup.StandardNameOf(3).Should().BeNull();
    }

    // ---- Begriffe ----------------------------------------------------------

    [Fact]
    public void AddTerm_normalisiert_den_Text_und_uebernimmt_die_alte_Id()
    {
        var group = LineOfBusiness();

        var term = group.AddTerm(FilterTermId.New(), "  Architekt ", legacyId: 17);

        term.Name.Should().Be("Architekt");
        term.LegacyId.Should().Be(17);
        term.IsDeleted.Should().BeFalse();
        group.ActiveTerms.Should().ContainSingle().Which.Should().BeSameAs(term);
    }

    [Fact]
    public void AddTerm_gibt_dem_Begriff_den_Mandanten_der_Gruppe()
    {
        var tenant = Guid.NewGuid();
        var group = LineOfBusiness();
        group.SetTenant(tenant);

        var term = group.AddTerm(FilterTermId.New(), "Architekt");

        term.TenantId.Should().Be(tenant);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void AddTerm_verlangt_einen_Text(string? name)
    {
        var group = LineOfBusiness();

        var act = () => group.AddTerm(FilterTermId.New(), name);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(FilterTermGroup.TermNameInvalidRule);
        group.Terms.Should().BeEmpty();
    }

    [Fact]
    public void AddTerm_lehnt_zu_langen_Text_ab()
    {
        var group = LineOfBusiness();

        var act = () => group.AddTerm(FilterTermId.New(), new string('x', FilterTerm.NameMaxLength + 1));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(FilterTermGroup.TermNameInvalidRule);
    }

    [Fact]
    public void AddTerm_lehnt_denselben_Text_ein_zweites_Mal_ab_ohne_auf_die_Schreibung_zu_achten()
    {
        var group = LineOfBusiness();
        group.AddTerm(FilterTermId.New(), "Architekt");

        var act = () => group.AddTerm(FilterTermId.New(), " ARCHITEKT ");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(FilterTermGroup.TermNameTakenRule);
        group.Terms.Should().ContainSingle();
    }

    [Fact]
    public void AddTerm_erlaubt_den_Text_eines_geloeschten_Begriffs_erneut()
    {
        var group = LineOfBusiness();
        var old = group.AddTerm(FilterTermId.New(), "Architekt");
        group.RemoveTerm(old.Id, Now, "anna");

        var again = group.AddTerm(FilterTermId.New(), "Architekt");

        again.Id.Should().NotBe(old.Id, "der gelöschte Begriff behält seine Id; Adressen verweisen noch darauf");
        group.Terms.Should().HaveCount(2);
        group.ActiveTerms.Should().ContainSingle().Which.Should().BeSameAs(again);
    }

    [Fact]
    public void AddTerm_lehnt_eine_bereits_vergebene_Id_ab()
    {
        var group = LineOfBusiness();
        var term = group.AddTerm(FilterTermId.New(), "Architekt");

        var act = () => group.AddTerm(term.Id, "Galerie");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(FilterTermGroup.TermDuplicateRule);
    }

    [Fact]
    public void AddRemovedTerm_uebernimmt_einen_geloeschten_Begriff_auch_bei_gleichem_Text()
    {
        var group = LineOfBusiness();
        group.AddTerm(FilterTermId.New(), "Architekt");

        var removed = group.AddRemovedTerm(FilterTermId.New(), "Architekt", 9, Now, "altsystem:3");

        removed.IsDeleted.Should().BeTrue();
        removed.DeletedAt.Should().Be(Now);
        removed.DeletedBy.Should().Be("altsystem:3");
        removed.LegacyId.Should().Be(9);
        group.ActiveTerms.Should().ContainSingle();
        group.Terms.Should().HaveCount(2);
    }

    [Fact]
    public void RenameTerm_aendert_den_Text_und_laesst_die_Id_stehen()
    {
        var group = LineOfBusiness();
        var term = group.AddTerm(FilterTermId.New(), "Architekt");
        var id = term.Id;

        group.RenameTerm(term.Id, " Architektin ");

        term.Name.Should().Be("Architektin");
        term.Id.Should().Be(id);
    }

    [Fact]
    public void RenameTerm_darf_nur_die_Schreibung_des_eigenen_Texts_aendern()
    {
        var group = LineOfBusiness();
        var term = group.AddTerm(FilterTermId.New(), "architekt");

        group.RenameTerm(term.Id, "Architekt");

        term.Name.Should().Be("Architekt");
    }

    [Fact]
    public void RenameTerm_lehnt_den_Text_eines_anderen_Begriffs_ab()
    {
        var group = LineOfBusiness();
        group.AddTerm(FilterTermId.New(), "Architekt");
        var gallery = group.AddTerm(FilterTermId.New(), "Galerie");

        var act = () => group.RenameTerm(gallery.Id, "architekt");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(FilterTermGroup.TermNameTakenRule);
        gallery.Name.Should().Be("Galerie");
    }

    [Fact]
    public void RenameTerm_lehnt_leeren_Text_ab()
    {
        var group = LineOfBusiness();
        var term = group.AddTerm(FilterTermId.New(), "Architekt");

        var act = () => group.RenameTerm(term.Id, " ");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(FilterTermGroup.TermNameInvalidRule);
        term.Name.Should().Be("Architekt");
    }

    [Fact]
    public void RemoveTerm_markiert_den_Begriff_und_behaelt_ihn()
    {
        var group = LineOfBusiness();
        var term = group.AddTerm(FilterTermId.New(), "Architekt");

        group.RemoveTerm(term.Id, Now, "anna");

        term.IsDeleted.Should().BeTrue();
        term.DeletedAt.Should().Be(Now);
        term.DeletedBy.Should().Be("anna");
        group.Terms.Should().ContainSingle();
        group.ActiveTerms.Should().BeEmpty();
    }

    [Fact]
    public void Geloeschter_oder_unbekannter_Begriff_laesst_sich_weder_aendern_noch_loeschen()
    {
        var group = LineOfBusiness();
        var term = group.AddTerm(FilterTermId.New(), "Architekt");
        group.RemoveTerm(term.Id, Now, "anna");

        var renameDeleted = () => group.RenameTerm(term.Id, "Galerie");
        var removeDeleted = () => group.RemoveTerm(term.Id, Now, "anna");
        var renameUnknown = () => group.RenameTerm(FilterTermId.New(), "Galerie");

        renameDeleted.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(FilterTermGroup.TermNotFoundRule);
        removeDeleted.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(FilterTermGroup.TermNotFoundRule);
        renameUnknown.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(FilterTermGroup.TermNotFoundRule);
    }

    [Fact]
    public void FindActiveTermByName_findet_ohne_Ruecksicht_auf_Schreibung_und_Rand_aber_keine_geloeschten()
    {
        var group = LineOfBusiness();
        var architect = group.AddTerm(FilterTermId.New(), "Architekt");
        var gallery = group.AddTerm(FilterTermId.New(), "Galerie");
        group.RemoveTerm(gallery.Id, Now, "anna");

        group.FindActiveTermByName("  architekt ").Should().BeSameAs(architect);
        group.FindActiveTermByName("Galerie").Should().BeNull();
        group.FindActiveTermByName("Museum").Should().BeNull();
        group.FindActiveTermByName(null).Should().BeNull();
    }
}
