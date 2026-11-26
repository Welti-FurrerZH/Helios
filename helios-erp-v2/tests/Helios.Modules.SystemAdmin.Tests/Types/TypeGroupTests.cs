using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.SystemAdmin.Tests.Types;

public sealed class TypeGroupTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);

    private static TypeGroup ItemGroupType() => TypeGroup.Create(TypeGroupId.New(), 1078, "Artikelgruppentyp", legacyId: 1078);

    [Fact]
    public void Create_uebernimmt_Schluessel_und_schneidet_Leerraum_ab()
    {
        var group = TypeGroup.Create(TypeGroupId.New(), 1072, "  Mengeneinheit ", legacyId: 1072);

        group.Key.Should().Be(1072);
        group.Name.Should().Be("Mengeneinheit");
        group.LegacyId.Should().Be(1072);
        group.Values.Should().BeEmpty();
        group.NextNumber().Should().Be(1, "der erste Wert eines Typs erhält wie im Altsystem die Nummer 1");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_ohne_Beschreibung_wird_abgelehnt(string? name)
    {
        var act = () => TypeGroup.Create(TypeGroupId.New(), 1072, name);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.type.name_invalid");
    }

    [Fact]
    public void Create_lehnt_zu_lange_Beschreibung_leere_Id_und_Schluessel_bis_0_ab()
    {
        var tooLong = () => TypeGroup.Create(TypeGroupId.New(), 1072, new string('a', TypeGroup.NameMaxLength + 1));
        var emptyId = () => TypeGroup.Create(TypeGroupId.Empty, 1072, "Mengeneinheit");
        var noKey = () => TypeGroup.Create(TypeGroupId.New(), 0, "Mengeneinheit");

        tooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.type.name_invalid");
        emptyId.Should().Throw<ArgumentException>();
        noKey.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.type.key_invalid");
    }

    [Fact]
    public void Rename_aendert_nur_die_Beschreibung()
    {
        var group = ItemGroupType();

        group.Rename(" Artikelgruppenart ");

        group.Name.Should().Be("Artikelgruppenart");
        group.Key.Should().Be(1078);
        group.LegacyId.Should().Be(1078);
    }

    [Fact]
    public void AddValue_legt_Wert_mit_Nummer_Beschreibung_und_Abkuerzung_an()
    {
        var group = ItemGroupType();

        var value = group.AddValue(TypeValueId.New(), 2, " Dienstleistung ", " DL ", legacyId: 1080);

        group.Values.Should().ContainSingle().Which.Should().BeSameAs(value);
        value.Number.Should().Be(2);
        value.Name.Should().Be("Dienstleistung");
        value.Abbreviation.Should().Be("DL");
        value.LegacyId.Should().Be(1080);
        value.IsDeleted.Should().BeFalse();
        value.Translations.Should().BeEmpty();
    }

    [Fact]
    public void AddValue_erlaubt_die_Nummer_0_und_lehnt_negative_ab()
    {
        var group = ItemGroupType();

        group.AddValue(TypeValueId.New(), 0, "Keine", null).Number.Should().Be(0);
        var negative = () => group.AddValue(TypeValueId.New(), -1, "Ungültig", null);

        negative.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.type.value_number_negative");
        group.Values.Should().ContainSingle();
    }

    [Fact]
    public void AddValue_ohne_Beschreibung_oder_mit_zu_langer_Abkuerzung_wird_abgelehnt()
    {
        var group = ItemGroupType();

        var noName = () => group.AddValue(TypeValueId.New(), 1, " ", null);
        var longAbbreviation = () => group.AddValue(TypeValueId.New(), 1, "Verkauf", new string('x', TypeValue.AbbreviationMaxLength + 1));

        noName.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.type.value_name_invalid");
        longAbbreviation.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.type.value_abbreviation_too_long");
        group.Values.Should().BeEmpty();
    }

    [Fact]
    public void Eine_Nummer_wird_im_Typ_nur_einmal_vergeben()
    {
        var group = ItemGroupType();
        group.AddValue(TypeValueId.New(), 1, "Verkauf", null);

        var act = () => group.AddValue(TypeValueId.New(), 1, "Miete", null);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.type.value_number_taken");
        group.Values.Should().ContainSingle();
    }

    [Fact]
    public void Die_Nummer_eines_geloeschten_Werts_wird_nicht_neu_vergeben()
    {
        var group = ItemGroupType();
        var sales = group.AddValue(TypeValueId.New(), 1, "Verkauf", null);
        var rent = group.AddValue(TypeValueId.New(), 2, "Miete", null);
        group.RemoveValue(rent.Id, Now, "test");

        var reuse = () => group.AddValue(TypeValueId.New(), 2, "Gebühren", null);

        reuse.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.type.value_number_taken");
        group.NextNumber().Should().Be(3, "auch die Nummer des gelöschten Werts bleibt belegt");
        group.ActiveValues.Should().ContainSingle().Which.Should().BeSameAs(sales);
        group.Values.Should().HaveCount(2, "der gelöschte Wert bleibt als Historie erhalten");
    }

    [Fact]
    public void Dieselbe_Nummer_darf_in_verschiedenen_Typen_vorkommen()
    {
        var itemGroupType = ItemGroupType();
        var accountType = TypeGroup.Create(TypeGroupId.New(), 1152, "Kontoart");

        itemGroupType.AddValue(TypeValueId.New(), 1, "Verkauf", null);
        var act = () => accountType.AddValue(TypeValueId.New(), 1, "FIBU Konto", null);

        act.Should().NotThrow();
    }

    [Fact]
    public void ChangeValue_aendert_Beschreibung_und_Abkuerzung_die_Nummer_bleibt()
    {
        var group = ItemGroupType();
        var value = group.AddValue(TypeValueId.New(), 3, "Miete", null);

        group.ChangeValue(value.Id, " Vermietung ", " VM ");

        value.Name.Should().Be("Vermietung");
        value.Abbreviation.Should().Be("VM");
        value.Number.Should().Be(3);
    }

    [Fact]
    public void ChangeValue_und_RemoveValue_lehnen_unbekannte_und_geloeschte_Werte_ab()
    {
        var group = ItemGroupType();
        var value = group.AddValue(TypeValueId.New(), 3, "Miete", null);
        group.RemoveValue(value.Id, Now, "test");

        var changeDeleted = () => group.ChangeValue(value.Id, "Vermietung", null);
        var removeTwice = () => group.RemoveValue(value.Id, Now, "test");
        var changeUnknown = () => group.ChangeValue(TypeValueId.New(), "Vermietung", null);

        changeDeleted.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.type.value_not_found");
        removeTwice.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.type.value_not_found");
        changeUnknown.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.type.value_not_found");
        value.Name.Should().Be("Miete");
    }

    [Fact]
    public void RemoveValue_markiert_den_Wert_als_geloescht()
    {
        var group = ItemGroupType();
        var value = group.AddValue(TypeValueId.New(), 3, "Miete", null);

        group.RemoveValue(value.Id, Now, "m.muster");

        value.IsDeleted.Should().BeTrue();
        value.DeletedAt.Should().Be(Now);
        value.DeletedBy.Should().Be("m.muster");
    }

    [Fact]
    public void RemoveAllValues_loescht_nur_die_aktiven_Werte()
    {
        var group = ItemGroupType();
        var earlier = group.AddValue(TypeValueId.New(), 1, "Verkauf", null);
        var active = group.AddValue(TypeValueId.New(), 2, "Miete", null);
        group.RemoveValue(earlier.Id, Now.AddDays(-1), "frueher");

        group.RemoveAllValues(Now, "m.muster");

        group.ActiveValues.Should().BeEmpty();
        active.DeletedBy.Should().Be("m.muster");
        earlier.DeletedBy.Should().Be("frueher", "ein bereits gelöschter Wert behält seine Angaben");
        earlier.DeletedAt.Should().Be(Now.AddDays(-1));
    }

    [Fact]
    public void NameIn_liefert_den_Text_der_Sprache_und_sonst_den_deutschen()
    {
        var group = TypeGroup.Create(TypeGroupId.New(), 1015, "Anrede");
        var mister = group.AddValue(TypeValueId.New(), 1, "Herr", null);
        var company = group.AddValue(TypeValueId.New(), 4, "Firma", null);
        group.SetValueTranslation(mister.Id, "en-GB", " Mr. ");

        mister.NameIn("en-GB").Should().Be("Mr.");
        mister.NameIn("EN-gb").Should().Be("Mr.", "der Sprachcode wird ohne Rücksicht auf Gross- und Kleinschreibung verglichen");
        mister.NameIn("en").Should().Be("Mr.", "die Sprache allein findet auch den Text einer Region");
        mister.NameIn("en-US").Should().Be("Mr.");
        mister.NameIn("fr").Should().Be("Herr", "ohne Text in der Sprache gilt der deutsche");
        mister.NameIn(null).Should().Be("Herr");
        mister.NameIn("  ").Should().Be("Herr");
        company.NameIn("en").Should().Be("Firma");
    }

    [Fact]
    public void SetValueTranslation_ersetzt_und_entfernt_Texte_auch_bei_geloeschten_Werten()
    {
        var group = TypeGroup.Create(TypeGroupId.New(), 1015, "Anrede");
        var value = group.AddValue(TypeValueId.New(), 1, "Herr", null);
        group.SetValueTranslation(value.Id, "en-GB", "Mister");
        group.SetValueTranslation(value.Id, "fr-FR", "Monsieur");
        var before = value.Translations;

        group.SetValueTranslation(value.Id, "EN-GB", "Mr.");
        group.SetValueTranslation(value.Id, "fr-FR", "  ");
        group.RemoveValue(value.Id, Now, "test");
        group.SetValueTranslation(value.Id, "it-IT", "Signor");

        value.Translations.Should().HaveCount(2);
        value.Translations["en-gb"].Should().Be("Mr.");
        value.Translations["it-IT"].Should().Be("Signor");
        value.Translations.Should().NotBeSameAs(before, "jede Änderung erzeugt ein neues Verzeichnis, damit der Speicher sie erkennt");
        before.Should().HaveCount(2, "das frühere Verzeichnis bleibt unverändert");
    }

    [Fact]
    public void SetValueTranslation_lehnt_fehlenden_Sprachcode_und_unbekannten_Wert_ab()
    {
        var group = TypeGroup.Create(TypeGroupId.New(), 1015, "Anrede");
        var value = group.AddValue(TypeValueId.New(), 1, "Herr", null);

        var noLanguage = () => group.SetValueTranslation(value.Id, " ", "Mr.");
        var unknown = () => group.SetValueTranslation(TypeValueId.New(), "en-GB", "Mr.");

        noLanguage.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.type.language_invalid");
        unknown.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.type.value_not_found");
    }
}
