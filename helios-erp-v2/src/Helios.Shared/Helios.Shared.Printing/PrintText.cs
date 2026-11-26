using System.Text;
using MigraDoc.DocumentObjectModel;

namespace Helios.Shared.Printing;

/// <summary>Platz für reinen Text: verfügbare Breite, Schrift und womit gemessen wird.</summary>
/// <param name="Measurer">Misst in der Schrift des Dokuments.</param>
/// <param name="WidthMm">Verfügbare Breite einer Zeile.</param>
/// <param name="FontSizePt">Schriftgrösse.</param>
/// <param name="Bold">Fett gesetzt.</param>
internal sealed record TextFit(PrintTextMeasurer Measurer, double WidthMm, double FontSizePt, bool Bold = false);

/// <summary>
/// Bringt Text aus Daten ins PDF. Der Text bleibt Text: Nichts darin wird als Formatierung, Feld
/// oder Steuerzeichen der PDF-Bibliothek gedeutet.
/// </summary>
/// <remarks>
/// Zeilenumbruch und Tabulator bleiben erhalten, ebenso mehrere Leerzeichen hintereinander
/// (<c>white-space: pre-wrap</c> der Oberfläche). Steuerzeichen, einzelne Hälften von
/// Zeichenpaaren und unsichtbare Formatzeichen entfallen; besondere Leerzeichen werden zu
/// solchen, die jede Schrift kennt.
/// </remarks>
internal static class PrintText
{
    private const char NoBreakSpace = '\x00A0';
    private const char Dropped = '\0';
    private const double PointsPerMillimeter = 72 / 25.4;

    /// <summary>Breitestes Zeichen einer Schrift im Verhältnis zur Schriftgrösse, reichlich bemessen.</summary>
    private const double WidestCharacterEm = 1.1;

    /// <summary>Reserve am Rand, damit Rundungen der Bibliothek ein umbrochenes Stück nicht doch überlaufen lassen.</summary>
    private const double FitToleranceMm = 0.3;

    /// <summary>Bereinigter Text; <c>null</c> ergibt <c>""</c>. Zeilenumbrüche sind danach <c>\n</c>.</summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var first = -1;
        for (var index = 0; index < text.Length; index++)
        {
            // Das Nullzeichen ist zugleich die Marke «entfällt» von Map und muss eigens geprüft werden.
            var character = text[index];
            if (character == Dropped || char.IsSurrogate(character) || Map(character) != character)
            {
                first = index;
                break;
            }
        }

        if (first < 0)
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        result.Append(text, 0, first);
        for (var index = first; index < text.Length; index++)
        {
            var character = text[index];
            if (char.IsHighSurrogate(character))
            {
                // Nur vollständige Paare; eine einzelne Hälfte ist kein Zeichen.
                if (index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
                {
                    result.Append(character).Append(text[index + 1]);
                    index++;
                }

                continue;
            }

            if (char.IsLowSurrogate(character))
            {
                continue;
            }

            if (character == '\r')
            {
                if (index + 1 >= text.Length || text[index + 1] != '\n')
                {
                    result.Append('\n');
                }

                continue;
            }

            var mapped = Map(character);
            if (mapped != Dropped)
            {
                result.Append(mapped);
            }
        }

        return result.ToString();
    }

    /// <summary>Wahr, wenn der Text kein sichtbares Zeichen enthält.</summary>
    public static bool IsBlank(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        foreach (var character in Clean(text))
        {
            if (!char.IsWhiteSpace(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Hängt reinen Text an einen Absatz an.</summary>
    /// <param name="paragraph">Ziel.</param>
    /// <param name="text">Der Text.</param>
    /// <param name="fit">Platz für den Text; Wörter, die breiter sind, werden umbrochen. <c>null</c> = nicht prüfen.</param>
    public static void Append(Paragraph paragraph, string? text, TextFit? fit = null)
    {
        var atLineStart = paragraph.Elements.Count == 0;
        Append(paragraph.Elements, text, ref atLineStart, fit);
    }

    /// <summary>
    /// Fügt in Wörter, die breiter sind als der Platz, Zeilenumbrüche ein, wenn möglich hinter
    /// einem Bindestrich (wie <c>overflow-wrap: break-word</c> der Oberfläche). Die PDF-Bibliothek
    /// trennt ein Wort nie; eine lange Artikelnummer oder Adresse liefe sonst über den Rand der
    /// Spalte in die Nachbarspalte.
    /// </summary>
    /// <param name="text">Bereinigter Text (<see cref="Clean"/>).</param>
    /// <param name="fit">Platz, Schrift und Messung.</param>
    public static string BreakLongWords(string text, TextFit fit)
    {
        var available = fit.WidthMm - FitToleranceMm;
        if (text.Length == 0 || !(available > 0) || !(fit.FontSizePt > 0))
        {
            return text;
        }

        // Ein Wort, das auch aus lauter breitesten Zeichen in den Platz passt, wird nicht gemessen.
        var safeLength = (int)Math.Floor(available * PointsPerMillimeter / (fit.FontSizePt * WidestCharacterEm));
        if (LongestWord(text) <= safeLength)
        {
            return text;
        }

        var result = new StringBuilder(text.Length + 16);
        double width = 0;
        double afterHyphen = 0;
        var hyphenAt = -1;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character is ' ' or '\n' or '\t')
            {
                result.Append(character);
                width = 0;
                afterHyphen = 0;
                hyphenAt = -1;
                continue;
            }

            var length = char.IsHighSurrogate(character) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]) ? 2 : 1;
            var characterWidth = fit.Measurer.CharacterWidthMm(text, index, length, fit.FontSizePt, fit.Bold);
            if (width > 0 && width + characterWidth > available)
            {
                if (hyphenAt >= 0)
                {
                    result.Insert(hyphenAt, '\n');
                    width = afterHyphen;
                    hyphenAt = -1;
                }

                if (width > 0 && width + characterWidth > available)
                {
                    result.Append('\n');
                    width = 0;
                    afterHyphen = 0;
                }
            }

            result.Append(text, index, length);
            width += characterWidth;
            afterHyphen += characterWidth;
            if (character == '-')
            {
                hyphenAt = result.Length;
                afterHyphen = 0;
            }

            index += length - 1;
        }

        return result.ToString();
    }

    /// <summary>
    /// Hängt reinen Text an die Teile eines Absatzes oder eines ausgezeichneten Textstücks an.
    /// </summary>
    /// <param name="elements">Ziel.</param>
    /// <param name="text">Der Text.</param>
    /// <param name="atLineStart">
    /// Ob die Ausgabe am Anfang einer Zeile steht; wird fortgeschrieben, damit mehrere Stücke
    /// eines Absatzes nacheinander angehängt werden können.
    /// </param>
    /// <param name="fit">Platz für den Text; Wörter, die breiter sind, werden umbrochen. <c>null</c> = nicht prüfen.</param>
    public static void Append(ParagraphElements elements, string? text, ref bool atLineStart, TextFit? fit = null)
    {
        var clean = Clean(text);
        if (clean.Length == 0)
        {
            return;
        }

        if (fit is not null)
        {
            clean = BreakLongWords(clean, fit);
        }

        var segment = new StringBuilder();
        for (var index = 0; index < clean.Length; index++)
        {
            var character = clean[index];
            switch (character)
            {
                case '\n':
                    Flush(elements, segment);
                    elements.AddLineBreak();
                    atLineStart = true;
                    break;
                case '\t':
                    Flush(elements, segment);
                    elements.AddTab();
                    atLineStart = true;
                    break;
                case ' ':
                    // Die PDF-Bibliothek fasst Leerzeichen zusammen und lässt sie am Zeilenanfang weg.
                    // Damit Einzüge und Lücken bleiben, steht nur unmittelbar vor einem Wort ein
                    // gewöhnliches Leerzeichen (dort darf umbrochen werden), sonst ein geschütztes.
                    var next = index + 1 < clean.Length ? clean[index + 1] : 'x';
                    segment.Append(atLineStart || next is ' ' or '\n' or '\t' ? NoBreakSpace : ' ');
                    break;
                default:
                    segment.Append(character);
                    atLineStart = false;
                    break;
            }
        }

        Flush(elements, segment);
    }

    private static int LongestWord(string text)
    {
        var longest = 0;
        var current = 0;
        foreach (var character in text)
        {
            current = character is ' ' or '\n' or '\t' ? 0 : current + 1;
            longest = Math.Max(longest, current);
        }

        return longest;
    }

    private static void Flush(ParagraphElements elements, StringBuilder segment)
    {
        if (segment.Length == 0)
        {
            return;
        }

        elements.Add(new Text(segment.ToString()));
        segment.Clear();
    }

    /// <summary>
    /// Bildet ein Zeichen ab, das keine Hälfte eines Zeichenpaars ist. <see cref="Dropped"/>
    /// heisst: Das Zeichen entfällt. Der Wagenrücklauf wird vom Aufrufer behandelt und gilt hier
    /// als «entfällt».
    /// </summary>
    private static char Map(char character)
    {
        if (character < 0x20)
        {
            return character switch
            {
                '\t' or '\n' => character,
                '\v' or '\f' => '\n',
                _ => Dropped,
            };
        }

        if (character < 0x7F)
        {
            return character;
        }

        if (character <= 0x9F)
        {
            return Dropped;
        }

        return character switch
        {
            '\x2028' or '\x2029' => '\n',
            '\x2007' or '\x202F' => NoBreakSpace,
            >= '\x2000' and <= '\x200A' => ' ',
            '\x205F' or '\x3000' => ' ',
            >= '\x200B' and <= '\x200F' => Dropped,
            >= '\x202A' and <= '\x202E' => Dropped,
            >= '\x2060' and <= '\x206F' => Dropped,
            '\xFEFF' or '\xFFFE' or '\xFFFF' => Dropped,
            _ => character,
        };
    }
}
