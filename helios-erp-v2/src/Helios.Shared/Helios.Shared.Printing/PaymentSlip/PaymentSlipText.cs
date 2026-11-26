namespace Helios.Shared.Printing.PaymentSlip;

/// <summary>Ein Abschnitt aus Überschrift und Werten, z. B. «Konto / Zahlbar an» mit IBAN, Name und Adresse.</summary>
/// <param name="Heading">Die Überschrift.</param>
/// <param name="Values">Die Werte, je einer pro Zeile (lange Werte werden umbrochen).</param>
/// <param name="BoxWidthMm">Breite eines leeren Felds mit Eckmarken unter der Überschrift; 0 = keines.</param>
/// <param name="BoxHeightMm">Höhe des leeren Felds.</param>
internal sealed record SlipSection(string Heading, IReadOnlyList<string> Values, double BoxWidthMm = 0, double BoxHeightMm = 0);

/// <summary>Schriftgrössen und Zeilenabstand eines Textbereichs.</summary>
/// <param name="HeadingPt">Grösse der Überschriften (fett).</param>
/// <param name="ValuePt">Grösse der Werte.</param>
/// <param name="PitchPt">Abstand von Grundlinie zu Grundlinie.</param>
/// <param name="SingleLine">Jeder Wert steht in einer Zeile und wird nötigenfalls mit «…» gekürzt, statt umbrochen zu werden.</param>
internal sealed record SlipTextStyle(double HeadingPt, double ValuePt, double PitchPt, bool SingleLine);

/// <summary>Eine gesetzte Zeile.</summary>
/// <param name="Text">Der Text.</param>
/// <param name="IsHeading">Überschrift (fett, kleiner).</param>
/// <param name="BaselinePt">Grundlinie ab Oberkante des Bereichs.</param>
internal sealed record SlipTextLine(string Text, bool IsHeading, double BaselinePt);

/// <summary>Ein leeres Feld mit Eckmarken.</summary>
/// <param name="TopPt">Oberkante ab Oberkante des Bereichs.</param>
/// <param name="WidthMm">Breite.</param>
/// <param name="HeightMm">Höhe.</param>
internal sealed record SlipBox(double TopPt, double WidthMm, double HeightMm);

/// <summary>Der gesetzte Text eines Bereichs.</summary>
/// <param name="Style">Die Schriftgrössen, mit denen gesetzt wurde.</param>
/// <param name="Lines">Die Zeilen.</param>
/// <param name="Boxes">Die leeren Felder.</param>
/// <param name="HeightPt">Höhe von der Oberkante bis zum tiefsten Punkt.</param>
internal sealed record SlipTextLayout(SlipTextStyle Style, IReadOnlyList<SlipTextLine> Lines, IReadOnlyList<SlipBox> Boxes, double HeightPt);

/// <summary>Breite eines Textes in Punkt.</summary>
/// <param name="text">Der Text.</param>
/// <param name="sizePt">Schriftgrösse.</param>
/// <param name="bold">Fett.</param>
internal delegate double SlipTextWidth(string text, double sizePt, bool bold);

/// <summary>
/// Setzt die Abschnitte eines Textbereichs von Empfangsschein oder Zahlteil: Überschrift, Werte, eine Leerzeile
/// zwischen den Abschnitten. Passt der Text nicht in die Höhe, gilt die nächste Stufe (kleinere Schrift, zuletzt eine
/// Zeile je Wert). Reine Funktionen; gemessen wird über <see cref="SlipTextWidth"/>.
/// </summary>
internal static class PaymentSlipText
{
    /// <summary>Höhe der Grossbuchstaben im Verhältnis zur Schriftgrösse (Arial, Helvetica, Liberation Sans).</summary>
    public const double CapHeight = 0.716;

    /// <summary>Unterlänge im Verhältnis zur Schriftgrösse.</summary>
    public const double Descent = 0.21;

    private const double PointsPerMillimeter = 72 / 25.4;
    private const string Ellipsis = "\x2026";

    /// <summary>Setzt mit der ersten Stufe, die in die Höhe passt; passt keine, mit der letzten.</summary>
    public static SlipTextLayout Fit(
        IReadOnlyList<SlipSection> sections,
        double widthPt,
        double heightPt,
        IReadOnlyList<SlipTextStyle> styles,
        SlipTextWidth measure)
    {
        SlipTextLayout? layout = null;
        foreach (var style in styles)
        {
            layout = Compose(sections, widthPt, style, measure);
            if (layout.HeightPt <= heightPt + 0.01)
            {
                break;
            }
        }

        return layout ?? new SlipTextLayout(new SlipTextStyle(0, 0, 0, true), [], [], 0);
    }

    /// <summary>Setzt die Abschnitte mit einer Stufe. Die Oberkante der Grossbuchstaben der ersten Überschrift liegt auf der Oberkante des Bereichs.</summary>
    public static SlipTextLayout Compose(IReadOnlyList<SlipSection> sections, double widthPt, SlipTextStyle style, SlipTextWidth measure)
    {
        var lines = new List<SlipTextLine>();
        var boxes = new List<SlipBox>();
        var first = style.HeadingPt * CapHeight;
        double cursor = 0;
        double lowest = 0;
        var started = false;
        foreach (var section in sections)
        {
            if (started)
            {
                // Eine Leerzeile zwischen zwei Abschnitten.
                cursor += style.PitchPt;
            }

            started = true;
            lines.Add(new SlipTextLine(Truncate(section.Heading, widthPt, style.HeadingPt, true, measure), true, cursor + first));
            lowest = cursor + first + (style.HeadingPt * Descent);
            cursor += style.PitchPt;

            foreach (var value in section.Values)
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                IReadOnlyList<string> parts = style.SingleLine
                    ? [Truncate(value, widthPt, style.ValuePt, false, measure)]
                    : Wrap(value, widthPt, style.ValuePt, false, measure);
                foreach (var part in parts)
                {
                    lines.Add(new SlipTextLine(part, false, cursor + first));
                    lowest = cursor + first + (style.ValuePt * Descent);
                    cursor += style.PitchPt;
                }
            }

            if (section.BoxWidthMm > 0 && section.BoxHeightMm > 0)
            {
                boxes.Add(new SlipBox(cursor, section.BoxWidthMm, section.BoxHeightMm));
                cursor += section.BoxHeightMm * PointsPerMillimeter;
                lowest = cursor;
            }
        }

        return new SlipTextLayout(style, lines, boxes, lowest);
    }

    /// <summary>Bricht einen Text an Leerzeichen in Zeilen der gegebenen Breite; ein überlanges Wort wird zerlegt.</summary>
    public static List<string> Wrap(string text, double widthPt, double sizePt, bool bold, SlipTextWidth measure)
    {
        var result = new List<string>();
        var line = string.Empty;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = line.Length == 0 ? word : line + " " + word;
            if (measure(candidate, sizePt, bold) <= widthPt)
            {
                line = candidate;
                continue;
            }

            if (line.Length > 0)
            {
                result.Add(line);
                line = string.Empty;
            }

            var rest = word;
            while (rest.Length > 1 && measure(rest, sizePt, bold) > widthPt)
            {
                var take = rest.Length - 1;
                while (take > 1 && measure(rest[..take], sizePt, bold) > widthPt)
                {
                    take--;
                }

                result.Add(rest[..take]);
                rest = rest[take..];
            }

            line = rest;
        }

        if (line.Length > 0)
        {
            result.Add(line);
        }

        return result;
    }

    /// <summary>Der Text in einer Zeile; was nicht in die Breite passt, wird mit «…» gekürzt.</summary>
    public static string Truncate(string text, double widthPt, double sizePt, bool bold, SlipTextWidth measure)
    {
        var clean = text.Trim();
        if (clean.Length == 0 || measure(clean, sizePt, bold) <= widthPt)
        {
            return clean;
        }

        var length = clean.Length - 1;
        while (length > 1 && measure(clean[..length].TrimEnd() + Ellipsis, sizePt, bold) > widthPt)
        {
            length--;
        }

        return clean[..length].TrimEnd() + Ellipsis;
    }
}
