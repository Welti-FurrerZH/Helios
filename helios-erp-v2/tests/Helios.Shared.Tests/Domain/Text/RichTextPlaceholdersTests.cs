using FluentAssertions;
using Helios.Shared.Domain.Text;

namespace Helios.Shared.Tests.Domain.Text;

/// <summary>Platzhalter nach <c>docs/druck/druckgrundlage.md</c>, Abschnitt 2.</summary>
public sealed class RichTextPlaceholdersTests
{
    private static Dictionary<string, string?> Values(params (string Name, string? Value)[] values) =>
        values.ToDictionary(value => value.Name, value => value.Value, StringComparer.Ordinal);

    // ---- Find ----

    [Fact]
    public void Find_liefert_jeden_Namen_einmal_in_der_Reihenfolge_des_ersten_Vorkommens()
    {
        RichTextPlaceholders.Find("<p>[[B]] und [[A]]</p><ul><li>[[B]] [[C_1]]</li></ul><p><strong>[[VerkäuferName]]</strong></p>")
            .Should().Equal("B", "A", "C_1", "VerkäuferName");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<p>ohne Platzhalter</p>")]
    [InlineData("<p>[[]] [[ Name ]] [[Na-me]] [Name] [[Name]</p>")]
    [InlineData("<p>[[Brief<strong>Anrede</strong>]]</p>")]
    [InlineData("<p>[[Brief</p><p>Anrede]]</p>")]
    [InlineData("<script>[[Versteckt]]</script>")]
    public void Find_kennt_nur_ganze_Platzhalter_im_sichtbaren_Text(string? richText)
    {
        RichTextPlaceholders.Find(richText).Should().BeEmpty();
    }

    [Fact]
    public void Find_liest_reinen_Text_und_aufgeloeste_Zeichenreferenzen()
    {
        RichTextPlaceholders.Find("Guten Tag [[Anrede]]").Should().Equal("Anrede");
        RichTextPlaceholders.Find("<p>&#91;&#91;Kodiert]] [[[Dreifach]]]</p>").Should().Equal("Kodiert", "Dreifach");
    }

    // ---- Fill ----

    [Fact]
    public void Fill_maskiert_Werte_und_macht_aus_Zeilenumbruechen_br()
    {
        var result = RichTextPlaceholders.Fill(
            "<p>Guten Tag [[Name]]</p><p>[[Adresse]]</p>",
            Values(("Name", "Müller & <Söhne>"), ("Adresse", "Weg 1\r\nPostfach\n3000 Bern\rSchweiz")));

        result.Text.Should().Be("<p>Guten Tag Müller &amp; &lt;Söhne&gt;</p><p>Weg 1<br>Postfach<br>3000 Bern<br>Schweiz</p>");
        result.Unresolved.Should().BeEmpty();
        RichText.Sanitize(result.Text).Should().Be(result.Text, "das Ergebnis ist formatierter Text in Normalform");
    }

    [Fact]
    public void Fill_deutet_Werte_nie_als_Formatierung()
    {
        var result = RichTextPlaceholders.Fill("<p>[[Wert]]</p>", Values(("Wert", "<strong>fett</strong><script>alert(1)</script>&amp;")));

        result.Text.Should().Be("<p>&lt;strong&gt;fett&lt;/strong&gt;&lt;script&gt;alert(1)&lt;/script&gt;&amp;amp;</p>");
        RichText.ToPlainText(result.Text).Should().Be("<strong>fett</strong><script>alert(1)</script>&amp;");
    }

    [Fact]
    public void Fill_ist_einpassig()
    {
        var result = RichTextPlaceholders.Fill(
            "<p>[[A]] [[B]]</p>",
            Values(("A", "[[B]]"), ("B", "[[A]]")));

        result.Text.Should().Be("<p>[[B]] [[A]]</p>");
        result.Unresolved.Should().BeEmpty();
    }

    [Fact]
    public void Fill_uebernimmt_die_Auszeichnung_eines_ganzen_Platzhalters()
    {
        RichTextPlaceholders.Fill("<p><strong>[[Anrede]]</strong>, <em>[[Ort]]</em></p>", Values(("Anrede", "Frau Beispiel"), ("Ort", "Bern")))
            .Text.Should().Be("<p><strong>Frau Beispiel</strong>, <em>Bern</em></p>");
    }

    [Theory]
    [InlineData("<p>[[Brief<strong>Anrede</strong>]]</p>")]
    [InlineData("<p>[[Brief<em>Anrede]]</em></p>")]
    [InlineData("<p>[[Brief</p><p>Anrede]]</p>")]
    public void Fill_laesst_zerrissene_Platzhalter_stehen(string richText)
    {
        var result = RichTextPlaceholders.Fill(richText, Values(("BriefAnrede", "Sehr geehrte Frau Beispiel"), ("Brief", "x"), ("Anrede", "y")));

        result.Text.Should().Be(RichText.Sanitize(richText));
        result.Unresolved.Should().BeEmpty("ein zerrissener Platzhalter ist kein Platzhalter");
    }

    [Fact]
    public void Fill_ersetzt_null_durch_nichts()
    {
        var values = Values(("Leer", null), ("Auch", ""));

        RichTextPlaceholders.Fill("<p>Vor [[Leer]]nach[[Auch]]</p>", values).Text.Should().Be("<p>Vor nach</p>");
        RichTextPlaceholders.Fill("<p>[[Leer]]</p><p>b</p>", values).Text.Should().Be("<p></p><p>b</p>");
        RichTextPlaceholders.Fill("<p>a</p><p>[[Leer]]</p>", values).Text.Should().Be("<p>a</p>", "leere Absätze am Ende entfallen");
        RichTextPlaceholders.Fill("<p>[[Leer]]</p>", values).Text.Should().BeEmpty();
    }

    [Fact]
    public void Fill_laesst_fehlende_Schluessel_stehen_und_meldet_sie_je_einmal()
    {
        var result = RichTextPlaceholders.Fill("<p>[[A]] [[Bekannt]] [[B]] [[A]]</p>", Values(("Bekannt", "ja")));

        result.Text.Should().Be("<p>[[A]] ja [[B]] [[A]]</p>");
        result.Unresolved.Should().Equal("A", "B");
    }

    [Fact]
    public void Fill_unterscheidet_Gross_und_Kleinschreibung_auch_bei_anderem_Vergleich_des_Verzeichnisses()
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["anrede"] = "x" };

        var result = RichTextPlaceholders.Fill("<p>[[Anrede]] [[anrede]]</p>", values);

        result.Text.Should().Be("<p>[[Anrede]] x</p>");
        result.Unresolved.Should().Equal("Anrede");
    }

    [Fact]
    public void Fill_prueft_den_Text_zuerst()
    {
        RichTextPlaceholders.Fill("Hallo [[Name]]<script>[[Name]]</script>", Values(("Name", "Welt")))
            .Text.Should().Be("<p>Hallo Welt</p>");
        RichTextPlaceholders.Fill(null, Values()).Text.Should().BeEmpty();
        RichTextPlaceholders.Fill("", Values()).Unresolved.Should().BeEmpty();
    }

    [Fact]
    public void Fill_ohne_Verzeichnis_ist_ein_Programmierfehler()
    {
        var act = () => RichTextPlaceholders.Fill("<p>x</p>", null!);

        act.Should().Throw<ArgumentNullException>();
    }

    // ---- FillPlain ----

    [Fact]
    public void FillPlain_setzt_Werte_ohne_Maskierung_ein()
    {
        var result = RichTextPlaceholders.FillPlain(
            "Offerte [[Nummer]] für [[Kunde]] [[Fehlt]]",
            Values(("Nummer", "OF-1"), ("Kunde", "Müller & <Söhne>")));

        result.Text.Should().Be("Offerte OF-1 für Müller & <Söhne> [[Fehlt]]");
        result.Unresolved.Should().Equal("Fehlt");
    }

    [Fact]
    public void FillPlain_ist_einpassig_und_ersetzt_null_durch_nichts()
    {
        RichTextPlaceholders.FillPlain("[[A]]-[[B]]-[[C]]", Values(("A", "[[B]]"), ("B", null), ("C", "[[C]]")))
            .Text.Should().Be("[[B]]--[[C]]");
    }

    [Fact]
    public void FillPlain_laesst_Text_ohne_Platzhalter_unveraendert()
    {
        RichTextPlaceholders.FillPlain(null, Values()).Text.Should().BeEmpty();
        RichTextPlaceholders.FillPlain("  <p>[[ x ]]\n", Values(("x", "y"))).Text.Should().Be("  <p>[[ x ]]\n");
        RichTextPlaceholders.FillPlain("[[Name]", Values(("Name", "y"))).Unresolved.Should().BeEmpty();
    }
}
