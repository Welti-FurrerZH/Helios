using PdfSharp.Drawing;

namespace Helios.Shared.Printing;

/// <summary>
/// Misst die Breite von Text in der Schrift des Dokuments, damit Spalten für Bezeichnungen so
/// breit werden wie ihr längster Eintrag und überlange Wörter umbrochen werden können. Schlägt das
/// Messen fehl, wird geschätzt: Das Messen darf den Druck nie abbrechen.
/// </summary>
internal sealed class PrintTextMeasurer : IDisposable
{
    private const double PointsPerMillimeter = 72 / 25.4;

    private readonly string _fontName;
    private readonly Dictionary<(double Size, bool Bold), XFont> _fonts = [];
    private readonly Dictionary<(double Size, bool Bold, int CodePoint), double> _characters = [];
    private XGraphics? _graphics;

    public PrintTextMeasurer(string fontName) => _fontName = fontName;

    /// <summary>Breite eines Zeichens (oder Zeichenpaars) an der Stelle <paramref name="index"/> in Millimetern; je Zeichen einmal gemessen.</summary>
    /// <param name="text">Der Text.</param>
    /// <param name="index">Stelle des Zeichens.</param>
    /// <param name="length">1, bei einem Zeichenpaar 2.</param>
    /// <param name="fontSizePt">Schriftgrösse.</param>
    /// <param name="bold">Fett.</param>
    public double CharacterWidthMm(string text, int index, int length, double fontSizePt, bool bold)
    {
        var codePoint = length == 2 ? char.ConvertToUtf32(text[index], text[index + 1]) : text[index];
        if (!_characters.TryGetValue((fontSizePt, bold, codePoint), out var width))
        {
            width = WidthMm(text.Substring(index, length), fontSizePt, bold);
            _characters.Add((fontSizePt, bold, codePoint), width);
        }

        return width;
    }

    /// <summary>Breite einer Zeile Text in Millimetern.</summary>
    public double WidthMm(string text, double fontSizePt, bool bold = false)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        try
        {
            if (!_fonts.TryGetValue((fontSizePt, bold), out var font))
            {
                font = new XFont(_fontName, fontSizePt, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
                _fonts.Add((fontSizePt, bold), font);
            }

            _graphics ??= XGraphics.CreateMeasureContext(new XSize(2000, 2000), XGraphicsUnit.Point, XPageDirection.Downwards);
            return _graphics.MeasureString(text, font).Width / PointsPerMillimeter;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Etwas mehr als die mittlere Breite eines Zeichens in einer Grotesk.
            return text.Length * fontSizePt * 0.55 / PointsPerMillimeter;
        }
    }

    public void Dispose() => _graphics?.Dispose();
}
