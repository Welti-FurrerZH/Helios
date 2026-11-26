using System.Diagnostics.CodeAnalysis;
using System.Net.Mail;

namespace Helios.Shared.Infrastructure.Mail;

/// <summary>
/// Prüfung einzelner Mailadressen und Kopfzeilen. Eine Adresse ist gültig, wenn sie genau eine
/// Adresse ist (wahlweise mit Namen), höchstens 320 Zeichen lang ist und weder Zeilenumbrüche
/// noch Steuerzeichen enthält; damit lässt sich keine weitere Kopfzeile einschleusen.
/// </summary>
internal static class MailAddressRules
{
    /// <summary>Höchstlänge einer Adresse samt Namen.</summary>
    public const int MaxAddressLength = 320;

    /// <summary>
    /// Zeilenumbruch oder Steuerzeichen: CR, LF, Tabulator, NUL und die übrigen Steuerzeichen,
    /// dazu die Unicode-Trennzeichen für Zeile und Absatz.
    /// </summary>
    public static bool IsLineBreakOrControl(char character) =>
        char.IsControl(character) || character is '\x2028' or '\x2029';

    /// <summary><c>true</c>, wenn <paramref name="value"/> einen Zeilenumbruch oder ein Steuerzeichen enthält.</summary>
    public static bool ContainsLineBreakOrControl(string value)
    {
        foreach (var character in value)
        {
            if (IsLineBreakOrControl(character))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Liest genau eine Adresse.</summary>
    /// <param name="value">Die Adresse, wahlweise mit Namen; umgebende Leerzeichen zählen nicht.</param>
    /// <param name="address">Die gelesene Adresse.</param>
    /// <returns><c>true</c>, wenn <paramref name="value"/> eine gültige Adresse ist.</returns>
    public static bool TryParse(string? value, [NotNullWhen(true)] out MailAddress? address)
    {
        address = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > MaxAddressLength || ContainsLineBreakOrControl(trimmed))
        {
            return false;
        }

        if (!MailAddress.TryCreate(trimmed, out var parsed)
            || parsed.User.Length == 0
            || parsed.Host.Length == 0
            || !IsSingleAddress(trimmed, parsed))
        {
            return false;
        }

        address = parsed;
        return true;
    }

    /// <summary>
    /// <see cref="MailAddress"/> nimmt auch Listen wie <c>a@x.ch, b@y.ch</c> an und liest daraus
    /// eine der Adressen. Zugelassen sind deshalb nur genau zwei Formen: die blosse Adresse oder
    /// <c>Name &lt;Adresse&gt;</c>, wobei ein Name mit Komma, Semikolon, «@» oder «:» in
    /// Anführungszeichen stehen muss.
    /// </summary>
    private static bool IsSingleAddress(string text, MailAddress parsed)
    {
        var open = text.IndexOf('<');
        if (open < 0)
        {
            return text.IndexOf('>') < 0 && string.Equals(text, parsed.Address, StringComparison.OrdinalIgnoreCase);
        }

        if (!text.EndsWith('>') || text.IndexOf('<', open + 1) >= 0 || text.IndexOf('>') != text.Length - 1)
        {
            return false;
        }

        var inner = text[(open + 1)..^1].Trim();
        if (!string.Equals(inner, parsed.Address, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var displayName = text[..open].Trim();
        if (displayName.Length >= 2 && displayName[0] == '"' && displayName[^1] == '"')
        {
            return displayName[1..^1].IndexOf('"') < 0;
        }

        return displayName.IndexOfAny([',', ';', '"', '@', ':']) < 0;
    }
}
