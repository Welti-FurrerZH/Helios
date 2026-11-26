using System.Globalization;

namespace Helios.Modules.Disposition.Domain.Rules;

/// <summary>
/// Statusmodell der Agentur-Bestellung (Entwurf Disposition 3.2, R-43; Original
/// <c>clsOrder.cs:2101-2124</c>): 1 bereit → 54 gesendet oder 9 Fehler; 9 → 54 beim nächsten
/// gelungenen Versand; 54 → 54 bei erneutem Versand. Kein Rückweg auf 1.
/// </summary>
public static class AgencyOrderRules
{
    /// <summary>Bereit zum Senden (noch nicht gesendet).</summary>
    public const int Ready = 1;

    /// <summary>Der letzte Versand ist gescheitert.</summary>
    public const int Failed = 9;

    /// <summary>Gesendet.</summary>
    public const int Sent = 54;

    /// <summary>Vermerk einer Bestellung, die noch nie gesendet wurde (R-40).</summary>
    public const string NotSentNote = "noch nicht gesendet";

    /// <summary>Die Nummer ist ein Status der Agentur-Bestellung.</summary>
    public static bool IsKnown(int status) => status is Ready or Failed or Sent;

    /// <summary>
    /// Status nach einem Versandversuch: gelungen → 54; gescheitert → 9. Auch ein gescheiterter
    /// erneuter Versand einer schon gesendeten Bestellung zeigt 9 (R-43: bei Fehler Status 9); der
    /// nächste gelungene Versand hebt ihn wieder auf 54.
    /// </summary>
    /// <param name="current">Bisheriger Status.</param>
    /// <param name="sendSucceeded">Der Versand ist gelungen.</param>
    /// <exception cref="ArgumentOutOfRangeException">Der bisherige Status ist keiner der Agentur-Bestellung.</exception>
    public static int NextStatus(int current, bool sendSucceeded)
    {
        if (!IsKnown(current))
        {
            throw new ArgumentOutOfRangeException(nameof(current), current, "Unbekannter Status einer Agentur-Bestellung.");
        }

        return sendSucceeded ? Sent : Failed;
    }

    /// <summary>Der Übergang ist erlaubt: nie zurück auf 1, sonst nach <see cref="NextStatus"/>.</summary>
    public static bool CanChange(int from, int to) =>
        IsKnown(from) && to is Sent or Failed;

    /// <summary>Vermerk nach gelungenem Versand: «Versendet am TT.MM.JJJJ HH:MM» (R-43), in der Ortszeit des Aufrufers.</summary>
    public static string SentNote(DateTime localTime) =>
        "Versendet am " + localTime.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Vermerk nach gescheitertem Versand: «Fehler: …» (R-43).</summary>
    public static string FailedNote(string? message) =>
        string.IsNullOrWhiteSpace(message) ? "Fehler: unbekannt" : "Fehler: " + message.Trim();
}
