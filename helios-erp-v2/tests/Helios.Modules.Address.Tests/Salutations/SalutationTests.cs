using FluentAssertions;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Tests.Salutations;

public sealed class SalutationTests
{
    private static Salutation Herr() =>
        Salutation.Create(
            SalutationId.New(),
            "Herr",
            "Sehr geehrter Herr",
            false,
            [new SalutationText(LanguageCode.Fr, "Monsieur", "Monsieur"), new SalutationText(LanguageCode.En, "Mr", string.Empty)]);

    [Fact]
    public void Create_normalisiert_Eingaben()
    {
        var salutation = Salutation.Create(
            SalutationId.New(),
            "  Frau ",
            " Sehr geehrte Frau ",
            false,
            [new SalutationText(LanguageCode.Fr, " Madame ", " Madame ")],
            legacyId: 2);

        salutation.Name.Should().Be("Frau");
        salutation.LetterForm.Should().Be("Sehr geehrte Frau");
        salutation.NameFr.Should().Be("Madame");
        salutation.LetterFormFr.Should().Be("Madame");
        salutation.NameIt.Should().BeEmpty();
        salutation.IsImpersonal.Should().BeFalse();
        salutation.LegacyId.Should().Be(2);
    }

    [Fact]
    public void Create_erlaubt_leere_Anrede_fuer_migrierte_Altdaten()
    {
        var salutation = Salutation.Create(SalutationId.New(), null, null, false);

        salutation.Name.Should().BeEmpty();
        salutation.LetterForm.Should().BeEmpty();
        salutation.GetTranslations().Should().BeEmpty();
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var act = () => Salutation.Create(SalutationId.Empty, "Herr", null, false);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Zu_lange_Texte_werden_abgelehnt()
    {
        var tooLongName = new string('x', Salutation.NameMaxLength + 1);
        var tooLongLetterForm = new string('x', Salutation.LetterFormMaxLength + 1);

        var name = () => Salutation.Create(SalutationId.New(), tooLongName, null, false);
        var letterForm = () => Salutation.Create(SalutationId.New(), "Herr", tooLongLetterForm, false);
        var translation = () => Salutation.Create(
            SalutationId.New(), "Herr", null, false, [new SalutationText(LanguageCode.It, tooLongName, string.Empty)]);

        name.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("address.salutation.name_too_long");
        letterForm.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("address.salutation.letter_form_too_long");
        translation.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("address.salutation.name_too_long");
    }

    [Fact]
    public void Texte_mit_genau_der_Hoechstlaenge_sind_zulaessig()
    {
        var salutation = Salutation.Create(
            SalutationId.New(),
            new string('x', Salutation.NameMaxLength),
            new string('y', Salutation.LetterFormMaxLength),
            false);

        salutation.Name.Should().HaveLength(Salutation.NameMaxLength);
        salutation.LetterForm.Should().HaveLength(Salutation.LetterFormMaxLength);
    }

    [Fact]
    public void Deutsch_ist_keine_Uebersetzung()
    {
        var act = () => Salutation.Create(
            SalutationId.New(), "Herr", null, false, [new SalutationText(LanguageCode.De, "Herr", string.Empty)]);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("address.salutation.translation_in_default_language");
    }

    [Fact]
    public void Eine_Sprache_hat_hoechstens_eine_Uebersetzung()
    {
        var act = () => Salutation.Create(
            SalutationId.New(),
            "Herr",
            null,
            false,
            [new SalutationText(LanguageCode.Fr, "Monsieur", string.Empty), new SalutationText(LanguageCode.Fr, "M.", string.Empty)]);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("address.salutation.translation_duplicate");
    }

    [Fact]
    public void Change_ersetzt_die_Uebersetzungen_als_Ganzes()
    {
        var salutation = Herr();

        salutation.Change("Herrn", "Sehr geehrter Herr", true, [new SalutationText(LanguageCode.It, "Signor", "Egregio Signor")]);

        salutation.Name.Should().Be("Herrn");
        salutation.IsImpersonal.Should().BeTrue();
        salutation.NameFr.Should().BeEmpty("Französisch wurde nicht mehr mitgegeben");
        salutation.NameEn.Should().BeEmpty();
        salutation.GetTranslations().Should().ContainSingle()
            .Which.Should().Be(new SalutationText(LanguageCode.It, "Signor", "Egregio Signor"));
    }

    [Fact]
    public void Abgelehnte_Aenderung_laesst_die_Anrede_unberuehrt()
    {
        var salutation = Herr();

        var act = () => salutation.Change(
            "Neu", "Neu", true, [new SalutationText(LanguageCode.It, new string('x', Salutation.NameMaxLength + 1), string.Empty)]);

        act.Should().Throw<BusinessRuleViolationException>();
        salutation.Name.Should().Be("Herr");
        salutation.IsImpersonal.Should().BeFalse();
        salutation.NameFr.Should().Be("Monsieur");
    }

    [Fact]
    public void TextIn_liefert_die_Sprache_und_faellt_je_Feld_auf_Deutsch_zurueck()
    {
        var salutation = Herr();

        salutation.TextIn(LanguageCode.Fr).Should().Be(new SalutationText(LanguageCode.Fr, "Monsieur", "Monsieur"));
        salutation.TextIn(LanguageCode.En).Should().Be(
            new SalutationText(LanguageCode.En, "Mr", "Sehr geehrter Herr"), "die englische Briefanrede fehlt");
        salutation.TextIn(LanguageCode.It).Should().Be(
            new SalutationText(LanguageCode.It, "Herr", "Sehr geehrter Herr"), "auf Italienisch ist nichts erfasst");
        salutation.TextIn(LanguageCode.De).Should().Be(new SalutationText(LanguageCode.De, "Herr", "Sehr geehrter Herr"));
    }

    [Fact]
    public void OwnTextIn_faellt_nicht_zurueck()
    {
        var salutation = Herr();

        salutation.OwnTextIn(LanguageCode.En).Should().Be(new SalutationText(LanguageCode.En, "Mr", string.Empty));
        salutation.OwnTextIn(LanguageCode.It).Should().Be(new SalutationText(LanguageCode.It, string.Empty, string.Empty));
    }

    [Fact]
    public void GetTexts_liefert_Deutsch_zuerst_und_nur_erfasste_Uebersetzungen()
    {
        var texts = Herr().GetTexts();

        texts.Select(text => text.Language.Value).Should().Equal("de", "fr", "en");
        texts[0].Name.Should().Be("Herr");
    }
}
