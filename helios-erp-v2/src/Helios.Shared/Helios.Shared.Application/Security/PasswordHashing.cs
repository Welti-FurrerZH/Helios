namespace Helios.Shared.Application.Security;

/// <summary>Ergebnis einer Passwortprüfung.</summary>
/// <param name="Succeeded">Das Passwort stimmt.</param>
/// <param name="NeedsRehash">Der gespeicherte Hash verwendet veraltete Parameter und soll ersetzt werden.</param>
public readonly record struct PasswordVerification(bool Succeeded, bool NeedsRehash);

/// <summary>Einweg-Hash für Passwörter.</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    PasswordVerification Verify(string passwordHash, string password);

    /// <summary>
    /// Führt eine Prüfung mit gleichem Rechenaufwand aus, wenn es keinen Hash zu prüfen gibt.
    /// So verrät die Antwortzeit nicht, ob ein Anmeldename existiert.
    /// </summary>
    void VerifyAgainstNothing(string password);
}
