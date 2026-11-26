using System.Globalization;
using System.Security.Cryptography;
using Helios.Modules.SystemAdmin.Application.Identity;

namespace Helios.Modules.SystemAdmin.Infrastructure.Security;

/// <summary>
/// Einweg-Hash für Passwörter mit PBKDF2 (HMAC-SHA256), ausschliesslich mit Mitteln der
/// Laufzeitbibliothek.
/// </summary>
/// <remarks>
/// <para>
/// Gespeicherte Form: <c>pbkdf2-sha256$&lt;Iterationen&gt;$&lt;Salz in Base64&gt;$&lt;Hash in Base64&gt;</c>.
/// Verfahren und Parameter stehen im Hash selbst. Ein mit weniger Iterationen berechneter
/// Hash bleibt damit prüfbar und wird als «neu zu berechnen» gemeldet.
/// </para>
/// <para>
/// Das Passwort wird weder protokolliert noch in Fehlermeldungen aufgenommen.
/// </para>
/// </remarks>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    /// <summary>Kennung des Verfahrens am Anfang jedes gespeicherten Hashs.</summary>
    public const string AlgorithmName = "pbkdf2-sha256";

    /// <summary>Vorgabe für die Anzahl Iterationen.</summary>
    public const int DefaultIterations = 600_000;

    /// <summary>Kleinste zulässige Anzahl Iterationen; so tief nur für Tests gedacht.</summary>
    public const int MinIterations = 1_000;

    /// <summary>Obergrenze, damit ein manipulierter Hash die Prüfung nicht beliebig verlängert.</summary>
    private const int MaxIterations = 10_000_000;

    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int MinStoredSaltSize = 8;
    private const int MinStoredKeySize = 16;
    private const int MaxStoredPartSize = 64;

    /// <summary>Länger ist kein von dieser Klasse erzeugter Hash; schützt vor grossen Eingaben.</summary>
    private const int MaxStoredLength = 256;

    private const char Separator = '$';

    /// <summary>Festes Salz für die Leerprüfung; es schützt nichts und muss nicht geheim sein.</summary>
    private static readonly byte[] DummySalt =
    [
        0x48, 0x65, 0x6C, 0x69, 0x6F, 0x73, 0x2D, 0x45, 0x52, 0x50, 0x2D, 0x64, 0x75, 0x6D, 0x6D, 0x79,
    ];

    private static readonly PasswordVerification Failed = new(false, false);

    private readonly int _iterations;

    /// <param name="iterations">Anzahl Iterationen für neue Hashes.</param>
    public Pbkdf2PasswordHasher(int iterations = DefaultIterations)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, MinIterations);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(iterations, MaxIterations);
        _iterations = iterations;
    }

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, _iterations, HashAlgorithmName.SHA256, KeySize);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{AlgorithmName}{Separator}{_iterations}{Separator}{Convert.ToBase64String(salt)}{Separator}{Convert.ToBase64String(key)}");
    }

    public PasswordVerification Verify(string passwordHash, string password)
    {
        // Ungültige Eingaben und beschädigte Hashes gelten als «stimmt nicht»; geworfen wird nie.
        if (password is null
            || string.IsNullOrEmpty(passwordHash)
            || passwordHash.Length > MaxStoredLength)
        {
            return Failed;
        }

        var parts = passwordHash.Split(Separator);
        if (parts.Length != 4 || !string.Equals(parts[0], AlgorithmName, StringComparison.Ordinal))
        {
            return Failed;
        }

        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var iterations)
            || iterations < 1
            || iterations > MaxIterations)
        {
            return Failed;
        }

        if (!TryDecode(parts[2], MinStoredSaltSize, out var salt)
            || !TryDecode(parts[3], MinStoredKeySize, out var expected))
        {
            return Failed;
        }

        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        var succeeded = CryptographicOperations.FixedTimeEquals(actual, expected);
        CryptographicOperations.ZeroMemory(actual);

        return new PasswordVerification(succeeded, succeeded && iterations < _iterations);
    }

    public void VerifyAgainstNothing(string password)
    {
        // Gleicher Rechenaufwand wie eine echte Prüfung; das Ergebnis wird verworfen.
        var discarded = Rfc2898DeriveBytes.Pbkdf2(
            password ?? string.Empty,
            DummySalt,
            _iterations,
            HashAlgorithmName.SHA256,
            KeySize);
        CryptographicOperations.ZeroMemory(discarded);
    }

    private static bool TryDecode(string text, int minSize, out byte[] bytes)
    {
        // Base64 liefert nie mehr Bytes, als der Text Zeichen hat.
        var buffer = new byte[text.Length];
        if (Convert.TryFromBase64String(text, buffer, out var written)
            && written >= minSize
            && written <= MaxStoredPartSize)
        {
            bytes = buffer[..written];
            return true;
        }

        bytes = [];
        return false;
    }
}
