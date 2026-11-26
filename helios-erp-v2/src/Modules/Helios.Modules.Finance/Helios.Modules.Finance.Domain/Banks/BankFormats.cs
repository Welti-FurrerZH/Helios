using System.Text;

namespace Helios.Modules.Finance.Domain.Banks;

/// <summary>
/// Prüf- und Darstellungsregeln für Kontoangaben: IBAN, QR-IBAN, BIC und
/// Postkonto-Nummer. Die Methoden sind seiteneffektfrei.
/// </summary>
/// <remarks>
/// Die IBAN-Prüfung in <c>Helios.Shared.Application.Validation.SwissFormats</c> lässt nur
/// schweizerische und liechtensteinische IBAN zu. Ein Konto der Firma kann aber bei einer
/// ausländischen Bank liegen (z. B. ein EUR-Konto), deshalb gilt hier die allgemeine Regel
/// nach ISO 13616; für CH und LI zusätzlich die feste Länge von 21 Zeichen.
/// </remarks>
public static class BankFormats
{
    /// <summary>Länge einer schweizerischen bzw. liechtensteinischen IBAN.</summary>
    public const int SwissIbanLength = 21;

    /// <summary>Kürzeste IBAN nach ISO 13616 (Norwegen).</summary>
    public const int IbanMinLength = 15;

    /// <summary>Längste IBAN nach ISO 13616.</summary>
    public const int IbanMaxLength = 34;

    /// <summary>Erste Instituts-Identifikation (IID), die für QR-IBAN reserviert ist.</summary>
    public const int QrIidFrom = 30000;

    /// <summary>Letzte Instituts-Identifikation (IID), die für QR-IBAN reserviert ist.</summary>
    public const int QrIidTo = 31999;

    private static readonly int[] Modulo10Carry = [0, 9, 4, 6, 8, 2, 7, 1, 3, 5];

    /// <summary>Entfernt alle Leerzeichen und wandelt in Grossbuchstaben um (Speicherform einer IBAN).</summary>
    public static string Compact(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (!char.IsWhiteSpace(character))
            {
                builder.Append(char.ToUpperInvariant(character));
            }
        }

        return builder.ToString();
    }

    /// <summary>Stellt eine IBAN in Vierergruppen dar, z. B. «CH93 0076 2011 6238 5295 7».</summary>
    public static string FormatInGroupsOfFour(string? value)
    {
        var compact = Compact(value);
        if (compact.Length <= 4)
        {
            return compact;
        }

        var builder = new StringBuilder(compact.Length + (compact.Length / 4));
        for (var index = 0; index < compact.Length; index++)
        {
            if (index > 0 && index % 4 == 0)
            {
                builder.Append(' ');
            }

            builder.Append(compact[index]);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Prüft eine IBAN: Ländercode, zwei Prüfziffern, Länge 15 bis 34 (CH/LI genau 21) und
    /// Prüfsumme Modulo 97 nach ISO 7064. Leerzeichen und Kleinbuchstaben sind erlaubt.
    /// </summary>
    public static bool IsValidIban(string? value)
    {
        var iban = Compact(value);
        if (iban.Length is < IbanMinLength or > IbanMaxLength)
        {
            return false;
        }

        if (!char.IsAsciiLetterUpper(iban[0]) || !char.IsAsciiLetterUpper(iban[1])
            || !char.IsAsciiDigit(iban[2]) || !char.IsAsciiDigit(iban[3]))
        {
            return false;
        }

        if (IsSwissOrLiechtenstein(iban) && iban.Length != SwissIbanLength)
        {
            return false;
        }

        var remainder = 0;
        for (var index = 0; index < iban.Length; index++)
        {
            // Die ersten vier Zeichen (Land und Prüfziffern) zählen am Schluss.
            var character = iban[(index + 4) % iban.Length];
            if (char.IsAsciiDigit(character))
            {
                remainder = ((remainder * 10) + (character - '0')) % 97;
            }
            else if (char.IsAsciiLetterUpper(character))
            {
                remainder = ((remainder * 100) + (character - 'A' + 10)) % 97;
            }
            else
            {
                return false;
            }
        }

        return remainder == 1;
    }

    /// <summary>
    /// Gibt an, ob die Angabe eine gültige QR-IBAN ist: eine gültige IBAN aus CH oder LI,
    /// deren Instituts-Identifikation im Bereich 30000 bis 31999 liegt.
    /// </summary>
    public static bool IsValidQrIban(string? value) => IsValidIban(value) && HasQrIid(Compact(value));

    /// <summary>
    /// Gibt an, ob eine (gültige oder ungültige) Angabe wie eine QR-IBAN aufgebaut ist:
    /// CH oder LI, 21 Zeichen, Instituts-Identifikation im QR-Bereich.
    /// </summary>
    public static bool LooksLikeQrIban(string? value) => HasQrIid(Compact(value));

    /// <summary>Prüft einen BIC (SWIFT-Code): 8 oder 11 Zeichen nach ISO 9362.</summary>
    public static bool IsValidBic(string? value)
    {
        var bic = Compact(value);
        if (bic.Length is not (8 or 11))
        {
            return false;
        }

        for (var index = 0; index < bic.Length; index++)
        {
            var character = bic[index];

            // Bankcode (4) und Ländercode (2) sind Buchstaben, Ort (2) und Filiale (3) Buchstaben oder Ziffern.
            var valid = index < 6
                ? char.IsAsciiLetterUpper(character)
                : char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character);
            if (!valid)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gibt an, ob der Text nur aus Ziffern besteht (und nicht leer ist).</summary>
    public static bool IsDigits(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        foreach (var character in value)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Prüft eine Postkonto-Nummer (ESR-Teilnehmernummer) und bringt sie in die Form
    /// «01-12345-6». Erlaubt sind diese Form und die neunstellige Form der Codierzeile
    /// («010123456»). Die letzte Ziffer ist die Prüfziffer (Modulo 10, rekursiv).
    /// </summary>
    /// <returns><c>true</c>, wenn die Nummer gültig ist; <paramref name="normalized"/> enthält sie dann in der Form mit Bindestrichen.</returns>
    public static bool TryNormalizePostalAccount(string? value, out string normalized)
    {
        normalized = string.Empty;
        var text = Compact(value);
        string prefix;
        string serial;
        string check;

        var parts = text.Split('-');
        if (parts.Length == 3)
        {
            prefix = parts[0];
            serial = parts[1];
            check = parts[2];
        }
        else if (parts.Length == 1 && text.Length == 9)
        {
            prefix = text[..2];
            serial = text[2..8];
            check = text[8..];
        }
        else
        {
            return false;
        }

        if (prefix.Length != 2 || serial.Length is < 1 or > 6 || check.Length != 1
            || !IsDigits(prefix) || !IsDigits(serial) || !IsDigits(check))
        {
            return false;
        }

        var padded = prefix + serial.PadLeft(6, '0');
        if (ComputeModulo10Recursive(padded) != check[0] - '0')
        {
            return false;
        }

        var shortSerial = serial.TrimStart('0');
        normalized = $"{prefix}-{(shortSerial.Length == 0 ? "0" : shortSerial)}-{check}";
        return true;
    }

    /// <summary>Prüfziffer nach dem Verfahren «Modulo 10, rekursiv» über die Ziffern des Textes.</summary>
    public static int ComputeModulo10Recursive(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);

        var carry = 0;
        foreach (var character in digits)
        {
            if (char.IsAsciiDigit(character))
            {
                carry = Modulo10Carry[(carry + (character - '0')) % 10];
            }
        }

        return (10 - carry) % 10;
    }

    private static bool IsSwissOrLiechtenstein(string compactIban) =>
        compactIban.StartsWith("CH", StringComparison.Ordinal) || compactIban.StartsWith("LI", StringComparison.Ordinal);

    private static bool HasQrIid(string compactIban)
    {
        if (compactIban.Length != SwissIbanLength || !IsSwissOrLiechtenstein(compactIban))
        {
            return false;
        }

        var iid = compactIban.Substring(4, 5);
        if (!IsDigits(iid))
        {
            return false;
        }

        var number = int.Parse(iid, System.Globalization.CultureInfo.InvariantCulture);
        return number is >= QrIidFrom and <= QrIidTo;
    }
}
