using Helios.Shared.Application.Printing;

namespace Helios.Shared.Printing.Barcodes;

/// <summary>
/// Code 128 im Zeichensatz B (ISO/IEC 15417): Startzeichen B, je Zeichen der Wert «Zeichen − 32», Prüfziffer Modulo 103
/// (Startwert plus Summe aus Wert × Stelle), Stoppzeichen. Jedes Zeichen sind drei Striche und drei Lücken mit 11 Modulen
/// zusammen, das Stoppzeichen vier Striche und drei Lücken mit 13 Modulen.
/// </summary>
internal static class Code128
{
    /// <summary>Wert des Startzeichens B.</summary>
    public const int StartB = 104;

    /// <summary>Wert des Stoppzeichens.</summary>
    public const int Stop = 106;

    /// <summary>
    /// Breiten der Striche und Lücken je Wert 0 bis 106, abwechselnd Strich, Lücke, …, beginnend mit einem Strich.
    /// Werte 0 bis 102 sind Zeichen, 103 bis 105 die Startzeichen A, B, C, 106 das Stoppzeichen.
    /// </summary>
    internal static readonly string[] Patterns =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
    ];

    /// <summary>Die Werte der Zeichen: Startzeichen B, je Zeichen ein Wert, Prüfziffer, Stoppzeichen.</summary>
    /// <exception cref="PrintDocumentException">Der Text verletzt <see cref="PrintBarcodeRules"/>.</exception>
    public static IReadOnlyList<int> SymbolValues(string text)
    {
        var problem = PrintBarcodeRules.TextProblem(text, PrintBarcodeSymbology.Code128);
        if (problem is not null)
        {
            throw new PrintDocumentException(problem);
        }

        var values = new List<int>(text.Length + 3) { StartB };
        var sum = StartB;
        for (var index = 0; index < text.Length; index++)
        {
            var value = text[index] - ' ';
            values.Add(value);
            sum += value * (index + 1);
        }

        values.Add(sum % 103);
        values.Add(Stop);
        return values;
    }

    /// <summary>
    /// Die Breiten der Striche und Lücken in Modulen (1 bis 4), abwechselnd, beginnend und endend mit einem Strich;
    /// ohne Ruhezone.
    /// </summary>
    /// <exception cref="PrintDocumentException">Der Text verletzt <see cref="PrintBarcodeRules"/>.</exception>
    public static IReadOnlyList<int> Modules(string text)
    {
        var values = SymbolValues(text);
        var modules = new List<int>((values.Count * 6) + 1);
        foreach (var value in values)
        {
            foreach (var width in Patterns[value])
            {
                modules.Add(width - '0');
            }
        }

        return modules;
    }
}
