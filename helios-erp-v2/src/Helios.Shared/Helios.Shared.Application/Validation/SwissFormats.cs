using System.Text.RegularExpressions;

namespace Helios.Shared.Application.Validation;

/// <summary>
/// Prüfalgorithmen für schweizerische Geschäftsformate (PLZ, IBAN, UID, ESR/QR-Referenz,
/// AHV-Nummer). Die Methoden sind seiteneffektfrei und werden von
/// <see cref="SwissValidators"/> sowie von Domänencode verwendet.
/// </summary>
public static partial class SwissFormats
{
    private static readonly int[] EsrCarryTable = [0, 9, 4, 6, 8, 2, 7, 1, 3, 5];
    private static readonly int[] UidWeights = [5, 4, 3, 2, 7, 6, 5, 4];

    /// <summary>Länge einer schweizerischen bzw. liechtensteinischen IBAN.</summary>
    public const int SwissIbanLength = 21;

    /// <summary>Länge einer ESR-/QR-Referenz inklusive Prüfziffer.</summary>
    public const int EsrReferenceLength = 27;

    /// <summary>Länge einer AHV-Nummer (AHVN13).</summary>
    public const int AhvNumberLength = 13;

    /// <summary>Prüft eine schweizerische Postleitzahl (1000–9999).</summary>
    /// <param name="value">Die Eingabe.</param>
    /// <returns><c>true</c>, wenn die PLZ gültig ist.</returns>
    public static bool IsValidSwissPostalCode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalized = value.Trim();
        return SwissPostalCodePattern().IsMatch(normalized);
    }

    /// <summary>
    /// Prüft eine schweizerische oder liechtensteinische IBAN inklusive
    /// Mod-97-Prüfsumme gemäss ISO 7064.
    /// </summary>
    /// <param name="value">Die Eingabe, Leerzeichen sind erlaubt.</param>
    /// <returns><c>true</c>, wenn die IBAN gültig ist.</returns>
    public static bool IsValidIban(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalized = Normalize(value);

        if (normalized.Length != SwissIbanLength)
        {
            return false;
        }

        if (!normalized.StartsWith("CH", StringComparison.Ordinal)
            && !normalized.StartsWith("LI", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var character in normalized)
        {
            if (!char.IsAsciiLetterUpper(character) && !char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        var rearranged = string.Concat(normalized.AsSpan(4), normalized.AsSpan(0, 4));
        var remainder = 0;

        foreach (var character in rearranged)
        {
            if (char.IsAsciiDigit(character))
            {
                remainder = ((remainder * 10) + (character - '0')) % 97;
            }
            else
            {
                var numeric = character - 'A' + 10;
                remainder = ((remainder * 100) + numeric) % 97;
            }
        }

        return remainder == 1;
    }

    /// <summary>
    /// Prüft eine schweizerische Unternehmens-Identifikationsnummer (UID) im
    /// Format <c>CHE-123.456.789</c> inklusive Modulo-11-Prüfziffer.
    /// </summary>
    /// <param name="value">Die Eingabe, Punkte und Bindestriche sind optional.</param>
    /// <returns><c>true</c>, wenn die UID gültig ist.</returns>
    public static bool IsValidUid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalized = value.Trim().ToUpperInvariant().Replace(" ", string.Empty, StringComparison.Ordinal);

        if (!UidPattern().IsMatch(normalized))
        {
            return false;
        }

        var digits = new int[9];
        var index = 0;

        foreach (var character in normalized)
        {
            if (char.IsAsciiDigit(character))
            {
                digits[index++] = character - '0';
            }
        }

        var sum = 0;

        for (var position = 0; position < UidWeights.Length; position++)
        {
            sum += digits[position] * UidWeights[position];
        }

        var remainder = sum % 11;
        var checkDigit = 11 - remainder;

        if (checkDigit == 10)
        {
            return false;
        }

        if (checkDigit == 11)
        {
            checkDigit = 0;
        }

        return checkDigit == digits[8];
    }

    /// <summary>
    /// Prüft eine ESR-/QR-Referenz (27 Stellen) mit rekursiver
    /// Modulo-10-Prüfziffer.
    /// </summary>
    /// <param name="value">Die Eingabe, Leerzeichen sind erlaubt.</param>
    /// <returns><c>true</c>, wenn die Referenz gültig ist.</returns>
    public static bool IsValidEsrReference(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalized = Normalize(value);

        if (normalized.Length != EsrReferenceLength)
        {
            return false;
        }

        foreach (var character in normalized)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        var payload = normalized[..(EsrReferenceLength - 1)];
        var expected = ComputeEsrCheckDigit(payload);

        return expected == normalized[^1] - '0';
    }

    /// <summary>
    /// Berechnet die Prüfziffer einer ESR-/QR-Referenz nach dem Verfahren
    /// "Modulo 10, rekursiv".
    /// </summary>
    /// <param name="payload">Die Stellen ohne Prüfziffer (nur Ziffern).</param>
    /// <returns>Die Prüfziffer.</returns>
    public static int ComputeEsrCheckDigit(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var carry = 0;

        foreach (var character in payload)
        {
            if (!char.IsAsciiDigit(character))
            {
                continue;
            }

            carry = EsrCarryTable[(carry + (character - '0')) % 10];
        }

        return (10 - carry) % 10;
    }

    /// <summary>
    /// Prüft eine AHV-Nummer (AHVN13) im Format <c>756.1234.5678.97</c>
    /// inklusive EAN-13-Prüfziffer.
    /// </summary>
    /// <param name="value">Die Eingabe, Punkte sind optional.</param>
    /// <returns><c>true</c>, wenn die AHV-Nummer gültig ist.</returns>
    public static bool IsValidAhvNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var digits = new List<int>(AhvNumberLength);

        foreach (var character in value)
        {
            if (char.IsAsciiDigit(character))
            {
                digits.Add(character - '0');
            }
            else if (character is not ('.' or ' ' or '-'))
            {
                return false;
            }
        }

        if (digits.Count != AhvNumberLength)
        {
            return false;
        }

        if (digits[0] != 7 || digits[1] != 5 || digits[2] != 6)
        {
            return false;
        }

        var sum = 0;

        for (var position = 0; position < AhvNumberLength - 1; position++)
        {
            sum += digits[position] * (position % 2 == 0 ? 1 : 3);
        }

        var checkDigit = (10 - (sum % 10)) % 10;

        return checkDigit == digits[^1];
    }

    /// <summary>Formatiert eine AHV-Nummer als <c>756.1234.5678.97</c>.</summary>
    /// <param name="value">Die Eingabe (13 Ziffern, Trennzeichen optional).</param>
    /// <returns>Die formatierte Nummer oder <c>null</c> bei ungültiger Eingabe.</returns>
    public static string? FormatAhvNumber(string? value)
    {
        if (!IsValidAhvNumber(value))
        {
            return null;
        }

        var digits = new string([.. value!.Where(char.IsAsciiDigit)]);

        return $"{digits[..3]}.{digits[3..7]}.{digits[7..11]}.{digits[11..]}";
    }

    /// <summary>Formatiert eine IBAN in Vierergruppen.</summary>
    /// <param name="value">Die Eingabe.</param>
    /// <returns>Die formatierte IBAN oder <c>null</c> bei ungültiger Eingabe.</returns>
    public static string? FormatIban(string? value)
    {
        if (!IsValidIban(value))
        {
            return null;
        }

        var normalized = Normalize(value!);
        var groups = new List<string>();

        for (var index = 0; index < normalized.Length; index += 4)
        {
            groups.Add(normalized.Substring(index, Math.Min(4, normalized.Length - index)));
        }

        return string.Join(' ', groups);
    }

    private static string Normalize(string value) =>
        value.Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .Trim()
            .ToUpperInvariant();

    [GeneratedRegex("^[1-9][0-9]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex SwissPostalCodePattern();

    [GeneratedRegex(@"^CHE-?[0-9]{3}\.?[0-9]{3}\.?[0-9]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex UidPattern();
}
