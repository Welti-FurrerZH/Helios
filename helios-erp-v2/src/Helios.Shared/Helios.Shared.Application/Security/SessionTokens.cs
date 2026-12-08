using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Helios.Shared.Application.Security;

/// <summary>
/// Sitzungs-Token: 256 zufällige Bits, die nur der Browser kennt. In der Datenbank steht
/// der SHA-256-Hash. Weil das Token selbst zufällig und lang ist, genügt ein schneller Hash.
/// Dieselbe Form benutzen die Sitzungen der Mitarbeitenden, der Handgeräte und des Kundenportals.
/// </summary>
public static class SessionTokens
{
    private const int TokenBytes = 32;

    /// <summary>Länge eines Tokens in Zeichen (Base64url ohne Füllzeichen).</summary>
    public const int TokenLength = 43;

    /// <summary>Erzeugt ein neues Token und seinen Hash.</summary>
    public static (string Token, string Hash) Create()
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        return (token, Hash(token));
    }

    /// <summary>Hash eines Tokens, wie er in der Datenbank steht (64 Hexadezimalzeichen).</summary>
    public static string Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
    }

    /// <summary>Prüft die äussere Form, bevor mit dem Wert in der Datenbank gesucht wird.</summary>
    public static bool HasValidFormat(string? token) =>
        token is { Length: TokenLength } && token.All(IsTokenCharacter);

    /// <summary>Zeichen des Base64url-Alphabets; Leerraum und Füllzeichen gehören nicht dazu.</summary>
    private static bool IsTokenCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '-' or '_';
}
