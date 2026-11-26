using Helios.Modules.Quotation.Application.Offers;

namespace Helios.Modules.Quotation.Application.OfferMailing;

/// <summary>
/// Rechte für Mail und Nachfassen der Offerte (Paket 5). Mailen verlangt das Änderungsrecht der
/// Offerte, auch bei einer umgewandelten (wie der Druck bleibt es dort möglich); den Lauf von Hand
/// startet nur ein Administrator.
/// </summary>
public static class OfferMailPermissions
{
    /// <summary>
    /// Recht des Systembenutzers des Hintergrunddienstes für <c>RunOfferFollowUp</c>. Es gehört zu
    /// keiner Maske und wird keiner Rolle gegeben; Benutzer brauchen dafür <c>system.administrator</c>.
    /// </summary>
    public const string RunFollowUp = OfferPermissions.Prefix + ".follow_up.run";

    /// <summary>Name des Hintergrunddienstes; der Systembenutzer heisst <c>system:offer-follow-up</c>.</summary>
    public const string FollowUpJobName = "offer-follow-up";

    /// <summary>Die Rechte des Systembenutzers: genau das, was <c>RunOfferFollowUp</c> braucht.</summary>
    public static IReadOnlyCollection<string> FollowUpJobPermissions { get; } =
        [OfferPermissions.View, OfferPermissions.Edit, RunFollowUp];
}

/// <summary>Einstellungen des Mailversands der Offerte (Abschnitt <c>Helios:Quotation:Mail</c>).</summary>
/// <remarks>
/// Register C-042 (Absender) hat noch keine Antwort. Vorsichtige Vorgabe: Der Server sendet mit
/// seinem Vorgabe-Absender (<c>Helios:Mail:DefaultFrom</c>, z. B. eine gemeinsame Adresse) und setzt
/// die E-Mail des Sachbearbeiters als Antwortadresse. Das gelingt mit jedem Mailkonto. Mit
/// <see cref="SendAsClerk"/> = <c>true</c> sendet er mit der Adresse des Sachbearbeiters; das braucht
/// beim Mailkonto das Recht «Senden als» und die Adresse in <c>Helios:Mail:AllowedFrom</c>. Die
/// Einstellung gilt für die Offert-Mail und für die Nachfass-Mail.
/// </remarks>
/// <param name="SendAsClerk">Absender ist der Sachbearbeiter (statt Vorgabe-Absender mit Antwort an ihn).</param>
public sealed record OfferMailSettings(bool SendAsClerk = false)
{
    /// <summary>Konfigurationsabschnitt.</summary>
    public const string SectionName = "Helios:Quotation:Mail";

    /// <summary>Vorgabe: gemeinsamer Absender, Antwort an den Sachbearbeiter.</summary>
    public static OfferMailSettings Default { get; } = new();

    /// <summary>Schreibweise für die Oberfläche: <c>clerk</c> oder <c>shared</c>.</summary>
    public string SenderMode => SendAsClerk ? "clerk" : "shared";
}

/// <summary>
/// Einstellungen des automatischen Nachfassens (Abschnitt <c>Helios:Quotation:FollowUp</c>;
/// Entwurf «Offerte» 8.5, Register C-022 und C-043).
/// </summary>
/// <remarks>
/// Vorgaben nach der vorläufigen Antwort zu C-043: ohne Anhang, Versand Montag bis Freitag von
/// 08:00 bis 17:00, Pauschalofferten mit Rabatt auf den Pauschalbetrag. Alle drei lassen sich hier
/// ändern. Der Hintergrunddienst ist abschaltbar (<see cref="Enabled"/>); ohne Angabe läuft er
/// ausserhalb der Entwicklung und ist in der Entwicklung aus.
/// </remarks>
public sealed record OfferFollowUpSettings
{
    /// <summary>Konfigurationsabschnitt.</summary>
    public const string SectionName = "Helios:Quotation:FollowUp";

    /// <summary>Vorgabe für <see cref="CreatedAfter"/> (Stichdatum der Altdaten, F-21).</summary>
    public static readonly DateOnly DefaultCreatedAfter = new(2026, 4, 27);

    public const int DefaultIntervalMinutes = 60;
    public const int MinimumIntervalMinutes = 5;
    public const int MaximumIntervalMinutes = 24 * 60;
    public const int DefaultMaxAttempts = 3;
    public const int MaximumAttempts = 20;

    /// <summary>Vorgaben (Dienst aus).</summary>
    public static OfferFollowUpSettings Default { get; } = new();

    /// <summary>Der Hintergrunddienst läuft. Ein Lauf von Hand ist auch ohne möglich.</summary>
    public bool Enabled { get; init; }

    /// <summary>Nur Offerten, die nach diesem Tag (00:00 Schweizer Zeit) erstellt sind.</summary>
    public DateOnly CreatedAfter { get; init; } = DefaultCreatedAfter;

    /// <summary>Beginn des Versandfensters (Schweizer Zeit), eingeschlossen.</summary>
    public TimeOnly WindowFrom { get; init; } = new(8, 0);

    /// <summary>Ende des Versandfensters (Schweizer Zeit), ausgeschlossen.</summary>
    public TimeOnly WindowTo { get; init; } = new(17, 0);

    /// <summary>Abstand der Läufe des Hintergrunddienstes im Fenster, in Minuten.</summary>
    public int IntervalMinutes { get; init; } = DefaultIntervalMinutes;

    /// <summary>So oft wird eine Nachfass-Mail höchstens gesendet, bevor der Eintrag aufgegeben wird.</summary>
    public int MaxAttempts { get; init; } = DefaultMaxAttempts;

    /// <summary>Die neue Offerte liegt als PDF bei (C-043 vorläufig: nein). Druckvorlage: die erste des Bereichs, sonst die erste für alle.</summary>
    public bool AttachPdf { get; init; }

    /// <summary>Pauschalofferten werden nachgefasst, mit Rabatt auf den Pauschalbetrag (C-043 vorläufig: ja).</summary>
    public bool IncludeFlatRateOffers { get; init; } = true;
}
