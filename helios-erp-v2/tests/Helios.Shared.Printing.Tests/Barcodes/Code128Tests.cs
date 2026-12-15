using System.Text;
using FluentAssertions;
using Helios.Shared.Application.Printing;
using Helios.Shared.Printing.Barcodes;

namespace Helios.Shared.Printing.Tests.Barcodes;

/// <summary>Code 128, Zeichensatz B: Tabelle, Start und Stopp, Prüfziffer, Grenzen.</summary>
public sealed class Code128Tests
{
    /// <summary>Breiten als Folge von Modulen: 1 = Strich, 0 = Lücke.</summary>
    private static string Binary(string widths)
    {
        var result = new StringBuilder();
        for (var index = 0; index < widths.Length; index++)
        {
            result.Append(index % 2 == 0 ? '1' : '0', widths[index] - '0');
        }

        return result.ToString();
    }

    [Fact]
    public void Tabelle_hat_107_Zeichen_je_drei_Striche_und_drei_Luecken_mit_11_Modulen_und_gerader_Strichsumme()
    {
        Code128.Patterns.Should().HaveCount(107);
        Code128.Patterns.Should().OnlyHaveUniqueItems();
        for (var value = 0; value < 106; value++)
        {
            var pattern = Code128.Patterns[value];
            pattern.Should().HaveLength(6, $"Wert {value}");
            pattern.Sum(digit => digit - '0').Should().Be(11, $"Wert {value}");
            pattern.All(digit => digit is >= '1' and <= '4').Should().BeTrue($"Wert {value}");

            // Eigenschaft des Code 128: Striche zusammen gerade, Lücken ungerade – ein Tippfehler in der Tabelle fällt auf.
            var bars = (pattern[0] - '0') + (pattern[2] - '0') + (pattern[4] - '0');
            (bars % 2).Should().Be(0, $"Wert {value}");
        }

        Code128.Patterns[106].Should().Be("2331112");
    }

    [Fact]
    public void Start_und_Stopp_entsprechen_den_bekannten_Mustern()
    {
        Binary(Code128.Patterns[103]).Should().Be("11010000100", "Start A");
        Binary(Code128.Patterns[104]).Should().Be("11010010000", "Start B");
        Binary(Code128.Patterns[105]).Should().Be("11010011100", "Start C");
        Binary(Code128.Patterns[106]).Should().Be("1100011101011", "Stopp");
        Binary(Code128.Patterns[0]).Should().Be("11011001100", "Leerzeichen");
        Binary(Code128.Patterns['A' - ' ']).Should().Be("10100011000", "A");
    }

    [Fact]
    public void Pruefziffer_Modulo_103_ueber_Startwert_und_Wert_mal_Stelle()
    {
        // 104 + 48·1 + 42·2 + 42·3 + 17·4 + 18·5 + 19·6 + 35·7 = 879; 879 mod 103 = 55.
        Code128.SymbolValues("PJJ123C").Should().Equal(104, 48, 42, 42, 17, 18, 19, 35, 55, 106);

        // 104 + 55·1 + 73·2 + 75·3 + 73·4 + 80·5 + 69·6 + 68·7 + 73·8 + 65·9 = 3281; 3281 mod 103 = 88.
        Code128.SymbolValues("Wikipedia")[^2].Should().Be(88);

        // 104 + 33 = 137; 137 mod 103 = 34.
        Code128.SymbolValues("A").Should().Equal(104, 33, 34, 106);
    }

    [Fact]
    public void Module_beginnen_mit_Start_B_und_enden_mit_Stopp()
    {
        var modules = Code128.Modules("LAG-01-02-03");
        var binary = string.Concat(Enumerable.Range(0, modules.Count).Select(index => new string(index % 2 == 0 ? '1' : '0', modules[index])));

        binary.Should().StartWith("11010010000");
        binary.Should().EndWith("1100011101011");
        modules.Sum().Should().Be((11 * (12 + 2)) + 13, "Start, 12 Zeichen und Prüfziffer zu 11 Modulen, Stopp 13");
        (modules.Count % 2).Should().Be(1, "es beginnt und endet mit einem Strich");
        modules.Should().OnlyContain(width => width >= 1 && width <= 4);
    }

    [Fact]
    public void Alle_Zeichen_32_bis_126_lassen_sich_kodieren()
    {
        var all = new string(Enumerable.Range(32, 95).Select(code => (char)code).ToArray());

        Code128.Modules(all[..80]).Should().NotBeEmpty();
        Code128.Modules(all[80..]).Should().NotBeEmpty();
        Code128.SymbolValues(" ~").Skip(1).Take(2).Should().Equal(0, 94);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Lager Zürich")]
    [InlineData("A\tB")]
    public void Unzulaessiger_Text_fuehrt_zu_PrintDocumentException(string text)
    {
        var act = () => Code128.Modules(text);

        act.Should().Throw<PrintDocumentException>();
    }

    [Fact]
    public void Hoechstens_80_Zeichen()
    {
        Code128.Modules(new string('7', 80)).Should().NotBeEmpty();
        var act = () => Code128.Modules(new string('7', 81));

        act.Should().Throw<PrintDocumentException>().WithMessage("*81 Zeichen*höchstens 80*");
    }
}
