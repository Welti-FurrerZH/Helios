using FluentAssertions;
using Helios.Shared.Domain.Text;

namespace Helios.Shared.Tests.Domain.Text;

public sealed class RichTextTests
{
    private static readonly string[] AllowedTags =
    [
        "<p>", "</p>", "<br>", "<strong>", "</strong>", "<em>", "</em>", "<u>", "</u>",
        "<ul>", "</ul>", "<ol>", "</ol>", "<li>", "</li>",
    ];

    /// <summary>Ausser den erlaubten Marken darf im Ergebnis keine spitze Klammer stehen.</summary>
    private static void ShouldContainOnlyAllowedMarkup(string richText)
    {
        var rest = richText;
        foreach (var tag in AllowedTags)
        {
            rest = rest.Replace(tag, string.Empty, StringComparison.Ordinal);
        }

        rest.Should().NotContain("<").And.NotContain(">");
    }

    private static string Repeat(string part, int count) => string.Concat(Enumerable.Repeat(part, count));

    private static string Describe(IReadOnlyList<RichTextBlock> blocks) =>
        string.Join(
            "\n",
            blocks.Select(block => block.Kind + "#" + block.Number + ":" + string.Join("|", block.Runs.Select(DescribeRun))));

    private static string DescribeRun(RichTextRun run) =>
        run.IsLineBreak
            ? "<br>"
            : (run.Bold ? "B" : string.Empty) + (run.Italic ? "I" : string.Empty) + (run.Underline ? "U" : string.Empty) + "[" + run.Text + "]";

    // ---- Abschnitt 1: Format ----

    [Theory]
    [InlineData("<p>Absatz</p>")]
    [InlineData("<p>a</p><p></p><p>b</p>")]
    [InlineData("<p>Zeile 1<br>Zeile 2</p>")]
    [InlineData("<p><strong>fett</strong>, <em>kursiv</em>, <u>unterstrichen</u></p>")]
    [InlineData("<p><strong><em><u>alles</u></em></strong></p>")]
    [InlineData("<ul><li>eins</li><li>zwei</li></ul>")]
    [InlineData("<ol><li>eins</li><li><strong>zwei</strong><br>drei</li></ol>")]
    [InlineData("<p>vor</p><ul><li>a</li></ul><ol><li>b</li></ol><p>nach</p>")]
    [InlineData("<p>a &amp; b &lt; c &gt; d</p>")]
    [InlineData("<p>Guten Tag [[BriefAnrede]], Rabatt [[Rabatt]] %</p>")]
    [InlineData("<p>\tEinzug\t\tmit   Leerzeichen  </p>")]
    [InlineData("<p>  zwei Leerzeichen <strong>davor</strong></p>")]
    [InlineData("<p>Zeile 1\nZeile 2</p>")]
    [InlineData("<ul><li>a</li><li></li><li>b</li></ul>")]
    public void Text_in_Normalform_bleibt_unveraendert(string richText)
    {
        RichText.Sanitize(richText).Should().Be(richText);
    }

    [Fact]
    public void Umlaute_Anfuehrungszeichen_und_geschuetztes_Leerzeichen_stehen_als_sie_selbst()
    {
        const string richText = "<p>Grüsse «aus» Zürich\x00A0– “gut”, 'so' und \"so\"\x00A0!</p>";

        RichText.Sanitize(richText).Should().Be(richText);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t\r\n ")]
    [InlineData("<p></p>")]
    [InlineData("<p></p><p></p>")]
    [InlineData("<p>&nbsp;</p><p><br></p>")]
    [InlineData("<div> </div>")]
    [InlineData("<ul><li></li></ul>")]
    [InlineData("<p><strong> </strong></p>")]
    [InlineData("<br><br>")]
    public void Text_ohne_sichtbares_Zeichen_wird_leer(string? html)
    {
        RichText.Sanitize(html).Should().BeEmpty();
        RichText.IsEmpty(html).Should().BeTrue();
    }

    [Fact]
    public void Leere_Absaetze_am_Ende_entfallen_die_in_der_Mitte_bleiben()
    {
        RichText.Sanitize("<p></p><p>a</p><p></p><p>b</p><p></p><p><br></p><p> </p>")
            .Should().Be("<p></p><p>a</p><p></p><p>b</p>");
        RichText.Sanitize("<ul><li>a</li><li></li></ul><p></p>").Should().Be("<ul><li>a</li></ul>");
    }

    [Fact]
    public void Verschachtelte_Listen_werden_in_die_aeussere_eingeebnet()
    {
        RichText.Sanitize("<ul><li>a<ul><li>b</li><li>c</li></ul></li><li>d</li></ul>")
            .Should().Be("<ul><li>a</li><li>b</li><li>c</li><li>d</li></ul>");
        RichText.Sanitize("<ol><li>eins<ul><li>darunter</li></ul>danach</li></ol>")
            .Should().Be("<ol><li>eins</li><li>darunter</li><li>danach</li></ol>");
        RichText.Sanitize("<ul><li><ul><li>nur innen</li></ul></li></ul>").Should().Be("<ul><li>nur innen</li></ul>");
    }

    [Fact]
    public void Ein_Eintrag_enthaelt_keine_Absaetze_sie_werden_Zeilenumbrueche()
    {
        RichText.Sanitize("<ul><li><p>a</p><p>b</p></li><li><div>c</div></li></ul>")
            .Should().Be("<ul><li>a<br>b</li><li>c</li></ul>");
    }

    [Fact]
    public void Auszeichnung_wird_in_fester_Reihenfolge_verschachtelt_und_zusammengefasst()
    {
        RichText.Sanitize("<p><u><em><strong>x</strong></em></u></p>").Should().Be("<p><strong><em><u>x</u></em></strong></p>");
        RichText.Sanitize("<p><b>a</b><b>b</b><i></i></p>").Should().Be("<p><strong>ab</strong></p>");
        RichText.Sanitize("<p><strong><strong>doppelt</strong></strong></p>").Should().Be("<p><strong>doppelt</strong></p>");
    }

    // ---- Abschnitt 2: Prüfung, je Zeile der Tabelle ----

    [Fact]
    public void B_und_i_werden_strong_und_em()
    {
        RichText.Sanitize("<p><b>fett</b> und <i>kursiv</i></p>").Should().Be("<p><strong>fett</strong> und <em>kursiv</em></p>");
    }

    [Fact]
    public void Blockelemente_werden_je_ein_Absatz_Ueberschriften_zusaetzlich_fett()
    {
        RichText.Sanitize("<div>a</div><blockquote>b</blockquote><pre>c</pre>").Should().Be("<p>a</p><p>b</p><p>c</p>");
        RichText.Sanitize("<h1>Eins</h1><h2>Zwei</h2><h3>Drei</h3><h4>Vier</h4><h5>Fünf</h5><h6>Sechs</h6><p>Text</p>")
            .Should().Be(
                "<p><strong>Eins</strong></p><p><strong>Zwei</strong></p><p><strong>Drei</strong></p>"
                + "<p><strong>Vier</strong></p><p><strong>Fünf</strong></p><p><strong>Sechs</strong></p><p>Text</p>");
        RichText.Sanitize("<table><tr><th>Kopf</th><td>A</td></tr><tr><td>B</td><td>C</td></tr></table>")
            .Should().Be("<p>Kopf</p><p>A</p><p>B</p><p>C</p>");
        RichText.Sanitize("<div><div>innen 1</div><div>innen 2</div></div>").Should().Be("<p>innen 1</p><p>innen 2</p>");
        RichText.Sanitize("<div>Zeile 1</div><div><br></div><div>Zeile 3</div>").Should().Be("<p>Zeile 1</p><p></p><p>Zeile 3</p>");
    }

    [Fact]
    public void Unbekannte_Elemente_entfallen_ihr_Inhalt_bleibt()
    {
        RichText.Sanitize(
                "<p><span style=\"color:red\">rot</span> <font face=\"Arial\">Schrift</font> <a href=\"https://www.example.ch\">Link</a> "
                + "<small>klein</small> H<sub>2</sub>O m<sup>2</sup> <mark>x</mark><o:p>y</o:p></p>")
            .Should().Be("<p>rot Schrift Link klein H2O m2 xy</p>");
    }

    [Theory]
    [InlineData("a<script>alert(1)</script>b")]
    [InlineData("a<style>p { color: red }</style>b")]
    [InlineData("a<title>Titel</title>b")]
    [InlineData("a<iframe src=\"https://example.ch\">innen</iframe>b")]
    [InlineData("a<object data=\"x\"><p>innen</p><object>tiefer</object></object>b")]
    [InlineData("a<svg onload=\"alert(1)\"><circle r=\"1\"/><text>innen</text></svg>b")]
    [InlineData("a<math><mi>x</mi></math>b")]
    [InlineData("a<!-- Kommentar <b>mit Marke</b> -->b")]
    [InlineData("a<head><title>Titel</title><meta charset=\"utf-8\"><style>p{}</style>Kopf</head>b")]
    public void Elemente_ohne_Text_entfallen_samt_Inhalt(string html)
    {
        RichText.Sanitize(html).Should().Be("<p>ab</p>");
    }

    [Fact]
    public void Ein_ganzes_HTML_Dokument_verliert_Kopf_und_Rahmen()
    {
        const string html =
            "<!DOCTYPE html>\r\n<html lang=\"de\">\r\n<head>\r\n<meta charset=\"utf-8\">\r\n<title>Titel</title>\r\n"
            + "<style>body { font-family: Arial }</style>\r\n</head>\r\n<body class=\"x\">\r\n<p>Erster</p>\r\n<p>Zweiter</p>\r\n</body>\r\n</html>\r\n";

        RichText.Sanitize(html).Should().Be("<p>Erster</p><p>Zweiter</p>");
    }

    [Fact]
    public void Attribute_entfallen_alle()
    {
        RichText.Sanitize(
                "<p style=\"color:red\" class=\"x\" id=\"y\" onclick=\"alert(1)\" data-x=\"1\">a</p>"
                + "<ul type=\"square\"><li value=\"3\">b</li></ul><ol start=\"5\"><li>c</li></ol><br clear=\"all\">")
            .Should().Be("<p>a</p><ul><li>b</li></ul><ol><li>c</li></ol>");
    }

    [Fact]
    public void Zeichenreferenzen_werden_aufgeloest_und_neu_maskiert()
    {
        RichText.Sanitize("<p>&nbsp;x&#228;&#x3C;&amp;&lt;&gt;&quot;&euro;&apos;</p>")
            .Should().Be("<p>\x00A0xä&lt;&amp;&lt;&gt;\"€'</p>");
        RichText.Sanitize("<p>&#8364; &#x20AC; &#128; &#0; &#xD800; &#1114112; &#65</p>")
            .Should().Be("<p>€ € € \xFFFD \xFFFD \xFFFD A</p>");
        RichText.Sanitize("<p>&amp &lt; &copy 2026 &unbekannt; & &; &#; &#x;</p>")
            .Should().Be("<p>&amp; &lt; © 2026 &amp;unbekannt; &amp; &amp;; &amp;#; &amp;#x;</p>");
    }

    [Fact]
    public void Text_und_Inline_Elemente_auf_oberster_Ebene_kommen_in_einen_Absatz()
    {
        RichText.Sanitize("Hallo <u>Welt</u><br>neue Zeile").Should().Be("<p>Hallo <u>Welt</u><br>neue Zeile</p>");
        RichText.Sanitize("davor<p>Absatz</p>danach").Should().Be("<p>davor</p><p>Absatz</p><p>danach</p>");
        RichText.Sanitize("<p>a</p>\r\n  <p>b</p>\r\n").Should().Be("<p>a</p><p>b</p>");
        RichText.Sanitize("<li>ohne Liste</li><li>zweiter</li>").Should().Be("<ul><li>ohne Liste</li><li>zweiter</li></ul>");
    }

    [Fact]
    public void Reiner_Text_wird_ein_Absatz_und_behaelt_seine_Zeilenumbrueche()
    {
        RichText.Sanitize("Zeile 1\r\nZeile 2\nZeile 3\rZeile 4").Should().Be("<p>Zeile 1\nZeile 2\nZeile 3\nZeile 4</p>");
        RichText.Sanitize("a < b & c > d").Should().Be("<p>a &lt; b &amp; c &gt; d</p>");
        RichText.Sanitize("  eingezogen\tmit Tabulator").Should().Be("<p>  eingezogen\tmit Tabulator</p>");
    }

    [Fact]
    public void Nicht_geschlossene_und_falsch_verschachtelte_Elemente_werden_geschlossen()
    {
        RichText.Sanitize("<p>a<b>b").Should().Be("<p>a<strong>b</strong></p>");
        RichText.Sanitize("<p>eins<p>zwei").Should().Be("<p>eins</p><p>zwei</p>");
        RichText.Sanitize("<b>a<i>b</b>c</i>d").Should().Be("<p><strong>a<em>b</em></strong><em>c</em>d</p>");
        RichText.Sanitize("<ul><li>a<li>b</ul>c").Should().Be("<ul><li>a</li><li>b</li></ul><p>c</p>");
        RichText.Sanitize("<p><b>fett</p><p>noch fett</b> normal</p>").Should().Be("<p><strong>fett</strong></p><p><strong>noch fett</strong> normal</p>");
        RichText.Sanitize("a</div></b></li></ul>b").Should().Be("<p>ab</p>");
        RichText.Sanitize("a</p>b").Should().Be("<p>a</p><p></p><p>b</p>");
        RichText.Sanitize("<div><p>a</div>b").Should().Be("<p>a</p><p>b</p>");
        RichText.Sanitize("<h1>eins<h2>zwei</h2>drei").Should().Be("<p><strong>eins</strong></p><p><strong>zwei</strong></p><p>drei</p>");
        RichText.Sanitize("<table><tr><td>1</td><td><b>2</td></tr></table>Ende").Should().Be("<p>1</p><p><strong>2</strong></p><p>Ende</p>");
    }

    [Fact]
    public void Zeilenumbrueche_am_Rand_eines_Absatzes_entfallen()
    {
        RichText.Sanitize("<p>abc<br></p>").Should().Be("<p>abc</p>");
        RichText.Sanitize("<p>abc<br><br> </p>").Should().Be("<p>abc</p>");
        RichText.Sanitize("<div>\r\n  Text\r\n</div>").Should().Be("<p>  Text</p>");
        RichText.Sanitize("<p><br>abc</p>").Should().Be("<p><br>abc</p>");
    }

    // ---- Eindeutigkeit ----

    [Theory]
    [InlineData("<div>a</div><h1>T</h1><ul><li><p>x</p><p>y</p><ul><li>z</li></ul></li></ul>")]
    [InlineData("<b>a<i>b</b>c</i>d<br><br>")]
    [InlineData("  Text mit <  und & und >  \r\n\r\n zweite Zeile ")]
    [InlineData("<p>abc<br><br></p><p> </p><p>\n x \n</p>")]
    [InlineData("<strong>a</strong><br><em>b</em><u> </u><strong>c</strong>")]
    [InlineData("<p>&lt;script&gt;alert(1)&lt;/script&gt;</p>")]
    [InlineData("<table><tr><td>1</td><td><b>2</td></tr></table>Ende")]
    [InlineData("<li>a</li>Text<li>b</li>")]
    [InlineData("<ol><li>a</li></ol><ol><li>b</li></ol><p></p><p>c</p>")]
    [InlineData("<em>a<strong>b</strong></em><strong>c<br></strong><u>d</u>")]
    [InlineData("<p><strong>a</strong><br><strong>b</strong><br>c<br><em>d</em></p>")]
    public void Die_Pruefung_ist_idempotent(string html)
    {
        var once = RichText.Sanitize(html);

        RichText.Sanitize(once).Should().Be(once);
        RichText.Sanitize(html).Should().Be(once);
        ShouldContainOnlyAllowedMarkup(once);
    }

    // ---- Angriffe ----

    [Theory]
    [InlineData("<script>alert(1)</script>", "")]
    [InlineData("<p>ok</p><script src=\"https://example.ch/x.js\"></script>", "<p>ok</p>")]
    [InlineData("<SCRIPT>alert(1)</SCRIPT><P>Text</P><B>x</B>", "<p>Text</p><p><strong>x</strong></p>")]
    [InlineData("<ScRiPt >alert(1)</sCrIpT ><p>ok</p>", "<p>ok</p>")]
    [InlineData("<script>alert('</p>')", "")]
    [InlineData("x<img src=x onerror=alert(1)>y", "<p>xy</p>")]
    [InlineData("<img src=\"x\" onerror=\"alert(1)\">", "")]
    [InlineData("<a href=\"javascript:alert(1)\">Klick</a>", "<p>Klick</p>")]
    [InlineData("<a href='JaVaScRiPt:alert(1)' onmouseover=alert(1)>Klick</a>", "<p>Klick</p>")]
    [InlineData("a<svg onload=alert(1)>", "<p>a</p>")]
    [InlineData("a<svg/onload=alert(1)>b", "<p>a</p>")]
    [InlineData("a<svg><script>alert(1)</script></svg>b", "<p>ab</p>")]
    [InlineData("<style>@import url(https://example.ch/x.css);</style>x", "<p>x</p>")]
    [InlineData("<p style=\"background:url(javascript:alert(1))\">x</p>", "<p>x</p>")]
    [InlineData("<iframe srcdoc=\"<script>alert(1)</script>\"></iframe>x", "<p>x</p>")]
    [InlineData("<math><mtext><script>alert(1)</script></mtext></math>x", "<p>x</p>")]
    [InlineData("<form action=\"https://example.ch\"><input name=\"a\" value=\"b\"><button>Senden</button></form>", "<p>Senden</p>")]
    [InlineData("<body onload=alert(1)><div onclick=\"alert(1)\">x</div>", "<p>x</p>")]
    [InlineData("<template><script>alert(1)</script>innen</template>x", "<p>x</p>")]
    public void Eingeschleustes_HTML_und_Skript_gelangt_nicht_ins_Ergebnis(string html, string expected)
    {
        var result = RichText.Sanitize(html);

        result.Should().Be(expected);
        ShouldContainOnlyAllowedMarkup(result);
    }

    [Theory]
    [InlineData("&lt;script&gt;alert(1)&lt;/script&gt;")]
    [InlineData("&#x3C;script&#x3E;alert(1)&#x3C;/script&#x3E;")]
    [InlineData("&#60;script&#62;alert(1)&#60;/script&#62;")]
    [InlineData("&LT;script&GT;alert(1)&LT;/script&GT;")]
    [InlineData("&ltscript&gtalert(1)&lt/script&gt")]
    public void Kodierte_Marken_bleiben_Text_auch_nach_wiederholter_Pruefung(string html)
    {
        const string expected = "<p>&lt;script&gt;alert(1)&lt;/script&gt;</p>";

        var once = RichText.Sanitize(html);

        once.Should().Be(expected);
        RichText.Sanitize(once).Should().Be(expected);
        RichText.Sanitize(RichText.Sanitize(once)).Should().Be(expected);
        RichText.ToPlainText(once).Should().Be("<script>alert(1)</script>");
    }

    [Theory]
    [InlineData("abc<scr", "<p>abc</p>")]
    [InlineData("abc<script", "<p>abc</p>")]
    [InlineData("abc<", "<p>abc&lt;</p>")]
    [InlineData("abc</", "<p>abc&lt;/</p>")]
    [InlineData("abc</scr", "<p>abc</p>")]
    [InlineData("abc<p title=\"x", "<p>abc</p>")]
    [InlineData("abc<!-", "<p>abc</p>")]
    [InlineData("abc<!-- offen", "<p>abc</p>")]
    [InlineData("a < b", "<p>a &lt; b</p>")]
    [InlineData("1<2 und 3>2", "<p>1&lt;2 und 3&gt;2</p>")]
    [InlineData("<>leer</>", "<p>&lt;&gt;leer</p>")]
    public void Abgeschnittene_Marken_und_einzelne_Klammern(string html, string expected)
    {
        var result = RichText.Sanitize(html);

        result.Should().Be(expected);
        ShouldContainOnlyAllowedMarkup(result);
    }

    [Theory]
    [InlineData("<p title=\"a>b\">Text</p>", "<p>Text</p>")]
    [InlineData("<p title='a>b\"c'>Text</p>", "<p>Text</p>")]
    [InlineData("<img alt=\"><script>alert(1)</script>\">x", "<p>x</p>")]
    [InlineData("<a title=\"</a><img src=x onerror=alert(1)>\">x</a>", "<p>x</p>")]
    [InlineData("<p title=a>b>Text</p>", "<p>b&gt;Text</p>")]
    public void Attribute_mit_spitzer_Klammer_im_Wert(string html, string expected)
    {
        var result = RichText.Sanitize(html);

        result.Should().Be(expected);
        ShouldContainOnlyAllowedMarkup(result);
    }

    [Theory]
    [InlineData("<!-- a --> b --> c", "<p> b --&gt; c</p>")]
    [InlineData("<!-- <script>alert(1)</script> -->x", "<p>x</p>")]
    [InlineData("<!--><script>alert(1)</script>-->x", "<p>--&gt;x</p>")]
    [InlineData("<!--->x-->y", "<p>x--&gt;y</p>")]
    [InlineData("a<!-- x --!>b", "<p>ab</p>")]
    [InlineData("a<!DOCTYPE html>b<?xml version=\"1.0\"?>c<![CDATA[d]]>e", "<p>abce</p>")]
    [InlineData("<![if !supportLists]>·<![endif]>Punkt", "<p>·Punkt</p>")]
    public void Kommentare_und_Erklaerungen(string html, string expected)
    {
        var result = RichText.Sanitize(html);

        result.Should().Be(expected);
        ShouldContainOnlyAllowedMarkup(result);
    }

    [Fact]
    public void Steuerzeichen_entfallen_auch_NUL()
    {
        RichText.Sanitize("a\0b").Should().Be("<p>ab</p>");
        RichText.Sanitize("<p>a\u0001\u0008\u000B\u000C\u001F\u007F\u0080\u009Fb</p>").Should().Be("<p>ab</p>");
        RichText.Sanitize("<p>a&#1;&#11;&#127;b&#13;&#10;c</p>").Should().Be("<p>ab\n\nc</p>");
        ShouldContainOnlyAllowedMarkup(RichText.Sanitize("<scr\0ipt>alert(1)</scr\0ipt><p>x\0</p><\0p>"));
    }

    [Fact]
    public void Halbe_Unicode_Zeichen_entfallen_ganze_bleiben()
    {
        RichText.Sanitize("<p>a😀b\uD83Dc\uDE00d</p>").Should().Be("<p>a😀bcd</p>");
        RichText.Sanitize("<p>&#128512;</p>").Should().Be("<p>😀</p>");
        RichText.Sanitize("<p>\uD83D</p>").Should().BeEmpty();
    }

    [Fact]
    public void Grosse_und_tief_verschachtelte_Eingaben_werden_ohne_Ausnahme_verarbeitet()
    {
        RichText.Sanitize(Repeat("<div>", 100_000) + "x" + Repeat("</div>", 100_000)).Should().Be("<p>x</p>");
        RichText.Sanitize(Repeat("<b><i><u>", 50_000) + "x").Should().Be("<p><strong><em><u>x</u></em></strong></p>");
        RichText.Sanitize(Repeat("<ul><li>", 20_000) + "x").Should().Be("<ul><li>x</li></ul>");
        RichText.Sanitize(Repeat("<p>", 100_000) + "x").Should().EndWith("<p>x</p>");
        RichText.Sanitize(Repeat("</div></b></li></ul></h1>", 100_000)).Should().BeEmpty();
        RichText.Sanitize(Repeat("<div>", 50_000) + Repeat("</span></td></ol>", 50_000) + "x").Should().Be("<p>x</p>");
        RichText.Sanitize(Repeat("<!-- x -->", 100_000) + "y").Should().Be("<p>y</p>");
        RichText.Sanitize(Repeat("<!--", 100_000)).Should().BeEmpty();
        RichText.Sanitize(Repeat("<script>", 50_000) + "x").Should().BeEmpty();
        RichText.Sanitize(Repeat("<svg>", 50_000) + "x").Should().BeEmpty();
        RichText.Sanitize("<p title=\"" + new string('x', 1_000_000)).Should().BeEmpty();
        RichText.Sanitize(new string('-', 500_000).Insert(0, "<!--")).Should().BeEmpty();

        var letters = new string('a', 2_000_000);
        RichText.Sanitize(letters).Should().Be("<p>" + letters + "</p>");

        var brackets = RichText.Sanitize(new string('<', 300_000));
        brackets.Should().Be("<p>" + Repeat("&lt;", 300_000) + "</p>");

        var ampersands = RichText.Sanitize(new string('&', 300_000));
        ampersands.Should().Be("<p>" + Repeat("&amp;", 300_000) + "</p>");

        ShouldContainOnlyAllowedMarkup(RichText.Sanitize(Repeat("<p <b <script <!-- ", 20_000)));
        ShouldContainOnlyAllowedMarkup(RichText.Sanitize(Repeat("<a href=\"x\"><img src=x onerror=alert(1)><svg><p>", 20_000)));
    }

    // ---- FromPlainText, ToPlainText, IsEmpty, Encode ----

    [Fact]
    public void FromPlainText_macht_je_Zeile_einen_Absatz_und_maskiert()
    {
        RichText.FromPlainText("Zeile 1\r\nZeile 2\n\nZeile 4\rZeile 5").Should().Be("<p>Zeile 1</p><p>Zeile 2</p><p></p><p>Zeile 4</p><p>Zeile 5</p>");
        RichText.FromPlainText("a < b & c > d").Should().Be("<p>a &lt; b &amp; c &gt; d</p>");
        RichText.FromPlainText("<script>alert(1)</script>").Should().Be("<p>&lt;script&gt;alert(1)&lt;/script&gt;</p>");
        RichText.FromPlainText("&lt;b&gt;").Should().Be("<p>&amp;lt;b&amp;gt;</p>");
        RichText.FromPlainText("  Einzug\tTab  ").Should().Be("<p>  Einzug\tTab  </p>");
        RichText.FromPlainText("Grüsse «aus» Zürich\x00A0!").Should().Be("<p>Grüsse «aus» Zürich\x00A0!</p>");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \t ")]
    [InlineData("\r\n\r\n")]
    [InlineData("\x00A0\n \n")]
    public void FromPlainText_ohne_sichtbares_Zeichen_ist_leer(string? text)
    {
        RichText.FromPlainText(text).Should().BeEmpty();
    }

    [Fact]
    public void FromPlainText_laesst_Leerzeilen_am_Ende_weg_und_Zeilen_ohne_Zeichen_leer()
    {
        RichText.FromPlainText("a\n\n\n").Should().Be("<p>a</p>");
        RichText.FromPlainText("\na\n   \nb\n").Should().Be("<p></p><p>a</p><p></p><p>b</p>");
    }

    [Theory]
    [InlineData("Zeile 1\nZeile 2\n\nZeile 4")]
    [InlineData("a < b & c > d \"e\" 'f'")]
    [InlineData("  Einzug\tmit Tabulator   und Leerzeichen")]
    [InlineData("Grüsse «aus» Zürich\x00A0– 100\x00A0€")]
    [InlineData("&amp; &lt;p&gt; &#228; bleiben wörtlich")]
    [InlineData("[[BriefAnrede]]\n\n[[Sachbearbeiter]]")]
    public void Reiner_Text_kommt_ueber_FromPlainText_und_ToPlainText_unveraendert_zurueck(string text)
    {
        var richText = RichText.FromPlainText(text);

        RichText.ToPlainText(richText).Should().Be(text);
        RichText.Sanitize(richText).Should().Be(richText);
        ShouldContainOnlyAllowedMarkup(richText);
    }

    [Fact]
    public void FromPlainText_entspricht_der_Umwandlung_der_Migration_nach_der_naechsten_Pruefung()
    {
        const string text = "Erste Zeile  \r\n<b> & Co.\r\n   \r\n\tletzte\r\n\r\n";
        var migrated = "<p>"
            + text.Replace("&", "&amp;", StringComparison.Ordinal)
                .Replace("<", "&lt;", StringComparison.Ordinal)
                .Replace(">", "&gt;", StringComparison.Ordinal)
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace("\r", "\n", StringComparison.Ordinal)
                .Replace("\n", "</p><p>", StringComparison.Ordinal)
            + "</p>";

        RichText.Sanitize(migrated).Should().Be(RichText.FromPlainText(text));
        RichText.FromPlainText(text).Should().Be("<p>Erste Zeile  </p><p>&lt;b&gt; &amp; Co.</p><p></p><p>\tletzte</p>");
    }

    [Fact]
    public void ToPlainText_setzt_Absaetze_Umbrueche_und_Listen_um()
    {
        RichText.ToPlainText("<p>Titel</p><p></p><p>a<br>b</p><ul><li>eins</li><li><strong>zwei</strong></li></ul><ol><li>x</li><li>y</li><li>z</li></ol><p>Ende</p>")
            .Should().Be("Titel\n\na\nb\n• eins\n• zwei\n1. x\n2. y\n3. z\nEnde");
        RichText.ToPlainText("<p>a &amp; b &lt;c&gt; &quot;d&quot; &#228;&nbsp;!</p>").Should().Be("a & b <c> \"d\" ä\x00A0!");
        RichText.ToPlainText("<div>fremd</div><script>alert(1)</script><b>fett</b>").Should().Be("fremd\nfett");
        RichText.ToPlainText(null).Should().BeEmpty();
        RichText.ToPlainText("<p></p>").Should().BeEmpty();
    }

    [Fact]
    public void IsEmpty_erkennt_sichtbare_Zeichen()
    {
        RichText.IsEmpty("<p>x</p>").Should().BeFalse();
        RichText.IsEmpty("<p>&nbsp;.</p>").Should().BeFalse();
        RichText.IsEmpty("x").Should().BeFalse();
        RichText.IsEmpty("<p>\x00A0\x200B\xFEFF</p>").Should().BeTrue();
        RichText.IsEmpty("<script>alert(1)</script>").Should().BeTrue();
        RichText.IsEmpty("<img src=\"x\">").Should().BeTrue();
    }

    [Fact]
    public void Encode_maskiert_genau_drei_Zeichen()
    {
        RichText.Encode(null).Should().BeEmpty();
        RichText.Encode(string.Empty).Should().BeEmpty();
        RichText.Encode("Müller & Söhne <AG> \"Zürich\" 'x'\x00A0").Should().Be("Müller &amp; Söhne &lt;AG&gt; \"Zürich\" 'x'\x00A0");
        RichText.Encode("&amp;").Should().Be("&amp;amp;");
        RichText.Sanitize("<p>Firma: " + RichText.Encode("<script>alert(1)</script> & Co.") + "</p>")
            .Should().Be("<p>Firma: &lt;script&gt;alert(1)&lt;/script&gt; &amp; Co.</p>");
    }

    // ---- Lesemodell ----

    [Fact]
    public void Parse_liefert_Absaetze_Listen_mit_Nummern_und_Stuecke_mit_Auszeichnung()
    {
        var blocks = RichText.Parse(
            "<p>Hallo <strong>fett <em>beides</em></strong><u>unter</u></p><p></p>"
            + "<ol><li>eins</li><li>zwei<br>drei</li></ol><ul><li>a &amp; b &lt;c&gt;</li></ul>"
            + "<ol><li>neu</li></ol><p>\tEnde  x</p>");

        Describe(blocks).Should().Be(
            "Paragraph#0:[Hallo ]|B[fett ]|BI[beides]|U[unter]\n"
            + "Paragraph#0:\n"
            + "NumberedItem#1:[eins]\n"
            + "NumberedItem#2:[zwei]|<br>|[drei]\n"
            + "BulletItem#0:[a & b <c>]\n"
            + "NumberedItem#1:[neu]\n"
            + "Paragraph#0:[\tEnde  x]");
        blocks[1].Runs.Should().BeEmpty();
        blocks[3].Runs[1].Should().Be(new RichTextRun(string.Empty, false, false, false, true));
    }

    [Fact]
    public void Parse_prueft_zuerst_und_fasst_gleiche_Auszeichnung_zusammen()
    {
        Describe(RichText.Parse("<div><b>a</b><strong>b</strong></div><script>alert(1)</script><h1>T&uuml;tel</h1>&lt;x&gt;"))
            .Should().Be("Paragraph#0:B[ab]\nParagraph#0:B[Tütel]\nParagraph#0:[<x>]");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<p></p>")]
    [InlineData("<p> </p><ul><li></li></ul>")]
    public void Parse_von_leerem_Text_ist_eine_leere_Liste(string? richText)
    {
        RichText.Parse(richText).Should().BeEmpty();
    }
}
