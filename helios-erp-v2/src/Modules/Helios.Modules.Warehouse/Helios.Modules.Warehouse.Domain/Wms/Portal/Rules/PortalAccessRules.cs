using System.Globalization;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;

/// <summary>Passwortregeln der Portalkonten (WR-P05; wie <c>PasswordPolicy</c> der internen Konten, Reg. C-009).</summary>
public static class PortalPasswordRules
{
    /// <summary>
    /// Liefert die Beanstandung oder <c>null</c>, wenn das Passwort zulässig ist: mindestens <paramref name="minLength"/>
    /// (nie unter 12), höchstens 128 Zeichen, die E-Mail des Kontos nicht enthalten. Das Original verlangte 6 Zeichen
    /// mit Zeichenklassen (A-P03). Die Meldung nennt nie das Passwort.
    /// </summary>
    public static string? Check(string? password, string email, int minLength)
    {
        var min = Math.Clamp(minLength, PortalLimits.PasswordMinLength, PortalLimits.PasswordMaxLength);
        if (string.IsNullOrWhiteSpace(password) || password.Length < min)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Das Passwort muss mindestens {min} Zeichen lang sein.");
        }

        if (password.Length > PortalLimits.PasswordMaxLength)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Das Passwort darf höchstens {PortalLimits.PasswordMaxLength} Zeichen lang sein.");
        }

        var normalized = PortalAccount.Normalize(email);
        if (normalized.Length >= 3 && password.Contains(normalized, StringComparison.OrdinalIgnoreCase))
        {
            return "Das Passwort darf die E-Mail-Adresse nicht enthalten.";
        }

        return null;
    }
}

/// <summary>Sperre nach Fehlversuchen (WR-P06; wie Reg. A-011).</summary>
public static class PortalSignInRules
{
    /// <summary><c>true</c>, solange die zeitliche Sperre läuft.</summary>
    public static bool IsLockedOut(DateTimeOffset? lockedOutUntil, DateTimeOffset now) => lockedOutUntil is { } until && until > now;

    /// <summary>
    /// Zählt einen Fehlversuch. Erreicht der Zähler <paramref name="max"/>, beginnt eine Sperre von
    /// <paramref name="lockout"/> und der Zähler steht wieder auf 0 (wie die interne Anmeldung).
    /// </summary>
    public static (int FailedSignIns, DateTimeOffset? LockedOutUntil) AfterFailure(int failed, DateTimeOffset now, int max, TimeSpan lockout)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(max, 1);
        if (lockout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(lockout), "Die Sperrdauer muss grösser als null sein.");
        }

        var next = Math.Max(failed, 0) + 1;
        return next >= max ? (0, now.Add(lockout)) : (next, null);
    }
}

/// <summary>Dauer einer Portalsitzung (WR-P07; Einstellungen 60 Minuten ohne Aktivität, höchstens 12 Stunden).</summary>
public static class PortalSessionRules
{
    /// <summary><c>true</c>, wenn die Sitzung zu lange untätig war oder ihre Höchstdauer erreicht hat.</summary>
    public static bool IsExpired(DateTimeOffset createdAt, DateTimeOffset lastSeenAt, DateTimeOffset now, TimeSpan idle, TimeSpan absolute) =>
        now - lastSeenAt >= idle || now - createdAt >= absolute;
}

/// <summary>Gültigkeit der Einmal-Links (WR-P04).</summary>
public static class PortalTokenRules
{
    /// <summary>Ablauf eines neuen Links des Zwecks <paramref name="purpose"/>.</summary>
    public static DateTimeOffset ExpiresAt(PortalTokenPurpose purpose, DateTimeOffset now, PortalTokenLifetimes lifetimes)
    {
        ArgumentNullException.ThrowIfNull(lifetimes);
        var lifetime = purpose switch
        {
            PortalTokenPurpose.Invitation => lifetimes.Invitation,
            PortalTokenPurpose.PasswordReset => lifetimes.PasswordReset,
            _ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "Unbekannter Zweck."),
        };

        if (lifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(lifetimes), "Die Gültigkeit muss grösser als null sein.");
        }

        return now.Add(lifetime);
    }
}

/// <summary>Rechte im Portal (WR-P03, WR-P14, WR-P15).</summary>
public static class PortalPermissionRules
{
    /// <summary>
    /// Erlaubt, wenn die Funktion im Katalog steht und für Lagerkunde und Rolle «berechtigt» gesetzt ist; eine fehlende
    /// Zeile heisst «nicht berechtigt» (WR-P14).
    /// </summary>
    public static bool IsAllowed(IReadOnlySet<string> enabledFunctions, string function)
    {
        ArgumentNullException.ThrowIfNull(enabledFunctions);
        return PortalFunctions.IsKnown(function) && enabledFunctions.Contains(function);
    }

    /// <summary>
    /// Eine Rolle darf im Portal nur vergeben, wer alle ihre Funktionen (für diesen Lagerkunden) selbst hat (WR-P03;
    /// Original: beliebige Rolle, auch die Admin-Rolle, S11).
    /// </summary>
    public static bool CanAssignRole(IReadOnlySet<string> actorFunctions, IReadOnlySet<string> targetRoleFunctions)
    {
        ArgumentNullException.ThrowIfNull(actorFunctions);
        ArgumentNullException.ThrowIfNull(targetRoleFunctions);
        return targetRoleFunctions.All(actorFunctions.Contains);
    }
}
