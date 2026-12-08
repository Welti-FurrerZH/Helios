namespace Helios.Modules.Warehouse.Domain.Stock;

/// <summary>
/// Regeln des Versuchszählers der Nachmeldung an den Auftrag (Abgleich; Nachzug zu Lager-Welle W3).
/// Eine Bewegung, deren Meldung scheitert, wartet mit wachsendem Abstand auf den nächsten Versuch und
/// rückt hinter die Bewegungen mit weniger Versuchen; so blockiert sie die übrigen nicht. Nach
/// <see cref="MaxAttempts"/> Versuchen bleibt sie stehen, bis jemand sie von Hand erneut meldet.
/// </summary>
public static class StockSyncRules
{
    /// <summary>So viele gescheiterte Versuche, dann bleibt die Bewegung stehen.</summary>
    public const int MaxAttempts = 10;

    /// <summary>Abstand nach dem ersten Fehlschlag; er verdoppelt sich mit jedem weiteren.</summary>
    public static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(15);

    /// <summary>Grösster Abstand zwischen zwei Versuchen.</summary>
    public static readonly TimeSpan MaxDelay = TimeSpan.FromHours(24);

    /// <summary>
    /// Abstand bis zum nächsten Versuch nach <paramref name="attempts"/> Fehlschlägen: 15 Minuten,
    /// 30 Minuten, 1 Stunde und so weiter, höchstens 24 Stunden; ohne Fehlschlag keiner.
    /// </summary>
    public static TimeSpan DelayAfter(int attempts)
    {
        if (attempts <= 0)
        {
            return TimeSpan.Zero;
        }

        // 15 Minuten · 2^(n − 1); ab dem achten Fehlschlag gilt die Obergrenze.
        var doublings = Math.Min(attempts - 1, 16);
        var delay = TimeSpan.FromTicks(FirstDelay.Ticks << doublings);
        return delay > MaxDelay ? MaxDelay : delay;
    }

    /// <summary>Die Bewegung bleibt stehen: Der Abgleich versucht sie nicht mehr von sich aus.</summary>
    public static bool IsStalled(int attempts) => attempts >= MaxAttempts;

    /// <summary>
    /// Der Abgleich darf die Bewegung jetzt versuchen: nicht stehen geblieben und der Abstand seit dem
    /// letzten Fehlschlag ist um.
    /// </summary>
    public static bool IsDue(int attempts, DateTimeOffset? lastAttemptAt, DateTimeOffset now)
    {
        if (IsStalled(attempts))
        {
            return false;
        }

        return attempts <= 0 || lastAttemptAt is not { } last || last <= DueBefore(attempts, now);
    }

    /// <summary>Bewegungen mit so vielen Fehlschlägen sind fällig, wenn ihr letzter Versuch nicht nach diesem Zeitpunkt liegt.</summary>
    public static DateTimeOffset DueBefore(int attempts, DateTimeOffset now) => now - DelayAfter(attempts);

    /// <summary>
    /// Vorsatz des Grunds eines unerwarteten Fehlschlags: eine Ausnahme oder ein unbekannter Fehler aus dem
    /// Befehl des Auftrags, kein benannter Fehler einer Meldung.
    /// </summary>
    public const string UnexpectedPrefix = "unexpected.";

    /// <summary>Höchstens so lang ist der Grund eines Fehlschlags an der Bewegung.</summary>
    public const int ReasonMaxLength = 100;

    /// <summary>
    /// Der letzte Fehlschlag war unerwartet. Der Abgleich meldet eine solche Bewegung nur noch allein:
    /// Nach einer Ausnahme sendet er im selben Lauf nichts mehr, und nur ein Aufruf mit einer einzigen
    /// Meldung zeigt, an welcher es liegt.
    /// </summary>
    /// <param name="reason">Der Grund an der Bewegung (<see cref="StockMovement.SyncNote"/>).</param>
    public static bool IsUnexpected(string? reason) =>
        reason is not null && reason.StartsWith(UnexpectedPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Der Grund eines Fehlschlags als kurzer Code (Regelname, Fehlercode oder Name einer Ausnahme): nur
    /// Buchstaben, Ziffern, «.», «_», «-» und «:», höchstens <see cref="ReasonMaxLength"/> Zeichen. Alles
    /// andere fällt weg, damit kein Text einer Meldung (mit Namen oder Inhalten) an die Bewegung oder ins
    /// Protokoll gerät.
    /// </summary>
    /// <param name="code">Der rohe Code; leer ergibt leer.</param>
    public static string ReasonCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return string.Empty;
        }

        var kept = code.Where(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-' or ':').ToArray();
        return kept.Length <= ReasonMaxLength ? new string(kept) : new string(kept, 0, ReasonMaxLength);
    }

    /// <summary>Der Grund eines unerwarteten Fehlschlags zu einem Namen (Typ der Ausnahme oder Fehlercode).</summary>
    /// <param name="name">Name ohne Vorsatz.</param>
    public static string UnexpectedReason(string? name)
    {
        var code = ReasonCode(name);
        return ReasonCode(UnexpectedPrefix + (code.Length == 0 ? "error" : code));
    }
}
