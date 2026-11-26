namespace Helios.Modules.Quotation.Domain.Offers;

/// <summary>
/// Status einer Offerte: Nummer eines Werts der Typgruppe 1092 «Auftragsstatus», die Offerte und
/// Auftrag teilen (Altsystem <c>tblQuotation.intOrderStatus</c>; Entwurf Offerte 3.6).
/// </summary>
/// <remarks>
/// Die Nummern stehen in gespeicherten Daten und in den Auswertungen des Altsystems (&lt; 11 offen,
/// = 11 abgesagt, &gt; 14 erhalten); sie dürfen sich nicht ändern.
/// </remarks>
public static class OfferStatus
{
    /// <summary>Gruppenschlüssel der Typen «Auftragsstatus».</summary>
    public const int TypeGroupKey = 1092;

    /// <summary>«Offerte erfasst»: Vorgabe bei Neu und Kopie.</summary>
    public const int Captured = 1;

    /// <summary>«Offerte kopiert mit %»: setzt nur das Nachfassen, auf Original und Kopie.</summary>
    public const int FollowedUp = 2;

    /// <summary>«Offerte in Verhandlung».</summary>
    public const int Negotiating = 3;

    /// <summary>«Dossier eröffnet»: Wert des Dossiers; in der Offerte setzt ihn niemand (Vertrag 2.9).</summary>
    public const int DossierOpened = 10;

    /// <summary>«Offerte abgelehnt»: schaltet Ablehnungsgrund und -text frei.</summary>
    public const int Declined = 11;

    /// <summary>«Vorerfasst/Reserviert».</summary>
    public const int Reserved = 14;

    /// <summary>«Auftrag erfasst»: Folge der Umwandlung in einen Auftrag; von Hand wählbar.</summary>
    public const int Ordered = 15;
}

/// <summary>Regeln des Statusmodells (Entwurf Offerte 3.6), als reine Funktionen.</summary>
public static class OfferStatusRules
{
    private static readonly int[] ManualStatuses =
    [
        OfferStatus.Captured,
        OfferStatus.Negotiating,
        OfferStatus.Declined,
        OfferStatus.Reserved,
        OfferStatus.Ordered,
    ];

    /// <summary>Die Status, die ein Benutzer von Hand wählen kann, in der Reihenfolge ihrer Nummer.</summary>
    public static IReadOnlyList<int> Manual => ManualStatuses;

    /// <summary>
    /// Von Hand wählbar sind 1, 3, 11, 14 und 15. 2 setzt nur das Nachfassen, 10 niemand; die Werte
    /// 21 bis 50 gehören zum Auftrag (Annahme des Entwurfs).
    /// </summary>
    public static bool IsManual(int n) => Array.IndexOf(ManualStatuses, n) >= 0;

    /// <summary>Offen heisst wie in den Auswertungen des Altsystems: Status unter 11.</summary>
    public static bool IsOpen(int n) => n < OfferStatus.Declined;

    /// <summary>
    /// Ein Wechsel von <paramref name="current"/> nach <paramref name="next"/> ist von Hand zulässig,
    /// wenn das Ziel von Hand wählbar ist oder der Status unverändert bleibt (übernommene Offerten
    /// behalten so einen Wert, den man heute nicht mehr wählen kann).
    /// </summary>
    public static bool CanChangeManually(int current, int next) => next == current || IsManual(next);

    /// <summary>Ablehnungsgrund und -text gelten nur bei Status 11; bei jedem anderen werden sie geleert.</summary>
    public static bool AllowsDecline(int n) => n == OfferStatus.Declined;
}
