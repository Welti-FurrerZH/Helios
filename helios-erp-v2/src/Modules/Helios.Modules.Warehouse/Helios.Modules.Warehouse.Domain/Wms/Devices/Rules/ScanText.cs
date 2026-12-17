using System.Text;
using Helios.Modules.Warehouse.Domain.Wms.Rules;

namespace Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;

/// <summary>Die vier Teile eines Platzcodes «Lager-Geschoss-Regal-Fach» (das Fach darf «-» enthalten).</summary>
public sealed record LocationCodeParts(string Warehouse, string Floor, string Rack, string Bin);

/// <summary>
/// Bereinigung und Erkennung eines Scans (Entwurf «Scanner-App» WR-S10, WR-S11, WR-S15); rein, ohne Datenzugriff.
/// </summary>
public static class ScanText
{
    /// <summary>Höchstens so viele Zeichen hat ein Code nach der Bereinigung.</summary>
    public const int MaxLength = 200;

    /// <summary>
    /// WR-S10: Zeilenumbrüche und Steuerzeichen entfernt, Leerzeichen am Rand entfernt; mit
    /// <paramref name="removeAllWhitespace"/> («Hinzufügen») alle Leerzeichen. Die Länge prüft der Aufrufer
    /// (<see cref="MaxLength"/>); gekürzt wird nie.
    /// </summary>
    public static string Normalize(string? raw, bool removeAllWhitespace)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(raw.Length);
        foreach (var character in raw)
        {
            if (char.IsControl(character) || (removeAllWhitespace && char.IsWhiteSpace(character)))
            {
                continue;
            }

            builder.Append(character);
        }

        return builder.ToString().Trim();
    }

    /// <summary>
    /// WR-S11: trennt eine AIM-Kennung (<c>]</c>, Kennbuchstabe, Zusatzzeichen) ab: <c>]C</c> Code 128, <c>]A</c>
    /// Code 39, <c>]Q</c> QR, <c>]d</c> DataMatrix, jede andere Kennung <see cref="ScanSymbology.Other"/>. Ohne
    /// Kennung bleibt der Text, die Symbologie ist <c>null</c>.
    /// </summary>
    public static (string Text, ScanSymbology? Symbology) StripAimPrefix(string? text)
    {
        if (text is null || text.Length < 3 || text[0] != ']' || !char.IsLetterOrDigit(text[1]))
        {
            return (text ?? string.Empty, null);
        }

        ScanSymbology symbology = text[1] switch
        {
            'C' => ScanSymbology.Code128,
            'A' => ScanSymbology.Code39,
            'Q' => ScanSymbology.QrCode,
            'd' => ScanSymbology.DataMatrix,
            _ => ScanSymbology.Other,
        };
        return (text[3..], symbology);
    }

    /// <summary>
    /// Symbologie aus der Angabe des Geräts oder der Kamera (z. B. <c>CODE_128</c>, <c>QR_CODE</c>, <c>DATA_MATRIX</c>,
    /// <c>LABEL-TYPE-CODE39</c>, <c>QrCode</c>, <c>3</c>); leer = <c>null</c>, Unbekanntes = <see cref="ScanSymbology.Other"/>.
    /// </summary>
    public static ScanSymbology? ParseSymbology(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var key = new string([.. value.Where(char.IsLetterOrDigit)]).ToUpperInvariant();
        if (key.StartsWith("LABELTYPE", StringComparison.Ordinal))
        {
            key = key["LABELTYPE".Length..];
        }

        return key switch
        {
            "1" or "CODE128" or "C128" or "GS1128" => ScanSymbology.Code128,
            "2" or "CODE39" or "C39" => ScanSymbology.Code39,
            "3" or "QRCODE" or "QR" => ScanSymbology.QrCode,
            "4" or "DATAMATRIX" or "DM" => ScanSymbology.DataMatrix,
            _ => ScanSymbology.Other,
        };
    }

    /// <summary>
    /// WR-S11, WR-S15: mindestens vier nicht leere «-»-Teile (das Fach darf «-» enthalten). Ob der Code ein Fach trifft,
    /// prüft erst die Auflösung von Teil 1 (<c>IWmsScanLookup.ResolveLocationCodeAsync</c>). Ersetzt den Indexfehler bei
    /// kurzen Codes (VF-S06).
    /// </summary>
    public static bool TrySplitLocation(string? text, out LocationCodeParts parts)
    {
        if (WmsLocationCode.TryParse(text, out var split))
        {
            parts = new LocationCodeParts(split.Warehouse, split.Floor, split.Rack, split.Bin);
            return true;
        }

        parts = new LocationCodeParts(string.Empty, string.Empty, string.Empty, string.Empty);
        return false;
    }
}
