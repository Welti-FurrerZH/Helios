using FluentAssertions;
using Helios.Modules.Address.Domain.Countries;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Tests.Countries;

public sealed class CountryTests
{
    private static Country Schweiz() =>
        Country.Create(
            CountryId.New(),
            "Schweiz",
            "CH",
            "CHE",
            "CH",
            756,
            "+41",
            [new CountryName(LanguageCode.Fr, "Suisse"), new CountryName(LanguageCode.En, "Switzerland")],
            legacyId: 756);

    [Fact]
    public void Create_normalisiert_Eingaben()
    {
        var country = Country.Create(
            CountryId.New(),
            "  Deutschland ",
            " de ",
            " deu ",
            " d ",
            276,
            " +49 ",
            [new CountryName(LanguageCode.It, " Germania ")],
            legacyId: 276);

        country.Name.Should().Be("Deutschland");
        country.IsoAlpha2.Should().Be("DE");
        country.IsoAlpha3.Should().Be("DEU");
        country.AddressCode.Should().Be("D");
        country.IsoNumeric.Should().Be(276);
        country.PhonePrefix.Should().Be("+49");
        country.NameIt.Should().Be("Germania");
        country.NameFr.Should().BeEmpty();
        country.LegacyId.Should().Be(276);
        country.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_erlaubt_leere_Angaben_fuer_migrierte_Altdaten()
    {
        var country = Country.Create(CountryId.New(), null, null, null, isoNumeric: 0);

        country.Name.Should().BeEmpty();
        country.IsoAlpha2.Should().BeEmpty();
        country.IsoAlpha3.Should().BeEmpty();
        country.AddressCode.Should().BeEmpty();
        country.PhonePrefix.Should().BeEmpty();
        country.IsoNumeric.Should().BeNull("0 heisst im Altsystem «nicht erfasst»");
        country.LegacyId.Should().BeNull();
        country.GetNames().Should().Equal(new CountryName(LanguageCode.De, string.Empty));
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var act = () => Country.Create(CountryId.Empty, "Schweiz", "CH", "CHE");

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("name")]
    [InlineData("isoAlpha2")]
    [InlineData("isoAlpha3")]
    [InlineData("addressCode")]
    [InlineData("phonePrefix")]
    public void Create_lehnt_zu_lange_Angaben_ab(string field)
    {
        var act = () => Country.Create(
            CountryId.New(),
            field == "name" ? new string('x', Country.NameMaxLength + 1) : "Schweiz",
            field == "isoAlpha2" ? new string('x', Country.IsoAlpha2MaxLength + 1) : "CH",
            field == "isoAlpha3" ? new string('x', Country.IsoAlpha3MaxLength + 1) : "CHE",
            field == "addressCode" ? new string('x', Country.AddressCodeMaxLength + 1) : "CH",
            756,
            field == "phonePrefix" ? new string('x', Country.PhonePrefixMaxLength + 1) : "+41");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().StartWith("address.country.").And.EndWith("_too_long");
    }

    [Fact]
    public void Create_nimmt_Angaben_in_voller_Laenge_an()
    {
        var country = Country.Create(
            CountryId.New(),
            new string('x', Country.NameMaxLength),
            "CH",
            new string('x', Country.IsoAlpha3MaxLength),
            new string('x', Country.AddressCodeMaxLength),
            756,
            new string('1', Country.PhonePrefixMaxLength));

        country.Name.Should().HaveLength(Country.NameMaxLength);
        country.IsoAlpha3.Should().HaveLength(Country.IsoAlpha3MaxLength);
    }

    [Fact]
    public void Create_lehnt_zu_lange_Uebersetzung_ab()
    {
        var act = () => Country.Create(
            CountryId.New(),
            "Schweiz",
            "CH",
            "CHE",
            translations: [new CountryName(LanguageCode.Fr, new string('x', Country.NameMaxLength + 1))]);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("address.country.name_too_long");
    }

    [Fact]
    public void Create_lehnt_deutsche_Uebersetzung_ab()
    {
        var act = () => Country.Create(
            CountryId.New(),
            "Schweiz",
            "CH",
            "CHE",
            translations: [new CountryName(LanguageCode.De, "Schweiz")]);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("address.country.translation_in_default_language");
    }

    [Fact]
    public void Create_lehnt_zwei_Namen_in_derselben_Sprache_ab()
    {
        var act = () => Country.Create(
            CountryId.New(),
            "Schweiz",
            "CH",
            "CHE",
            translations: [new CountryName(LanguageCode.Fr, "Suisse"), new CountryName(LanguageCode.Fr, "La Suisse")]);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("address.country.translation_duplicate");
    }

    [Fact]
    public void NameIn_liefert_die_Sprache_sonst_Deutsch()
    {
        var country = Schweiz();

        country.NameIn(LanguageCode.De).Should().Be("Schweiz");
        country.NameIn(LanguageCode.Fr).Should().Be("Suisse");
        country.NameIn(LanguageCode.It).Should().Be("Schweiz", "auf Italienisch ist nichts erfasst");
        country.OwnNameIn(LanguageCode.It).Should().BeEmpty();
    }

    [Fact]
    public void GetNames_beginnt_mit_Deutsch_und_laesst_leere_Sprachen_weg()
    {
        Schweiz().GetNames().Should().Equal(
            new CountryName(LanguageCode.De, "Schweiz"),
            new CountryName(LanguageCode.Fr, "Suisse"),
            new CountryName(LanguageCode.En, "Switzerland"));
    }

    [Fact]
    public void TryGetCode_liefert_den_gueltigen_Alpha2_Code()
    {
        Schweiz().TryGetCode(out var code).Should().BeTrue();

        code.Should().Be(CountryCode.CH);
        code.IsSwitzerland.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("C")]
    [InlineData("1A")]
    public void TryGetCode_meldet_fehlenden_oder_ungueltigen_Code(string isoAlpha2)
    {
        var country = Country.Create(CountryId.New(), "Unbekannt", isoAlpha2, null);

        country.TryGetCode(out _).Should().BeFalse();
        country.IsoAlpha2.Should().Be(isoAlpha2, "der Code wird geführt, wie er ist");
    }
}
