using System.Text;
using Helios.Shared.Application.Security;

namespace Helios.Modules.SystemAdmin.Application.Identity.Devices;

/// <summary>
/// Einmalcodes zum Einrichten eines Handgeräts (WR-S04): acht Zeichen, angezeigt als «ABCD-EF23».
/// Die Zeichen sind die 32 der Crockford-Schreibweise (ohne I, L, O, U); bei der Eingabe gelten
/// O als 0 und I oder L als 1, Gross- und Kleinschreibung, Leerzeichen und Bindestriche zählen nicht.
/// Der Zufall stammt aus <see cref="SessionTokens"/>; gespeichert wird nur der Hash.
/// </summary>
public static class EnrollmentCodes
{
    public const int Length = 8;

    /// <summary>Die 32 Zeichen eines Codes.</summary>
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    /// <summary>Zeichen des Sitzungs-Tokens (Base64url), in der Reihenfolge ihres Werts.</summary>
    private const string TokenAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

    /// <summary>Erzeugt einen neuen Code (zur Anzeige, mit Bindestrich) und seinen Hash.</summary>
    public static (string Code, string Hash) Create()
    {
        var (token, _) = SessionTokens.Create();
        var code = new StringBuilder(Length);
        foreach (var character in token.AsSpan(0, Length))
        {
            // Je Zeichen des Tokens 64 gleich wahrscheinliche Werte, auf 32 Zeichen: jedes Zeichen gleich wahrscheinlich.
            var value = TokenAlphabet.IndexOf(character, StringComparison.Ordinal);
            code.Append(Alphabet[value % Alphabet.Length]);
        }

        var normalized = code.ToString();
        return ($"{normalized[..4]}-{normalized[4..]}", SessionTokens.Hash(normalized));
    }

    /// <summary>Hash eines eingegebenen Codes; <c>null</c>, wenn die Eingabe kein Code sein kann.</summary>
    public static string? HashOfInput(string? input) =>
        Normalize(input) is { } normalized ? SessionTokens.Hash(normalized) : null;

    /// <summary>Eingabe in der gespeicherten Schreibweise; <c>null</c>, wenn sie kein Code sein kann.</summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 4 * Length)
        {
            return null;
        }

        var builder = new StringBuilder(Length);
        foreach (var character in input)
        {
            if (character is ' ' or '-')
            {
                continue;
            }

            var symbol = char.ToUpperInvariant(character) switch
            {
                'O' => '0',
                'I' or 'L' => '1',
                var other => other,
            };

            if (!Alphabet.Contains(symbol, StringComparison.Ordinal))
            {
                return null;
            }

            builder.Append(symbol);
        }

        return builder.Length == Length ? builder.ToString() : null;
    }
}
