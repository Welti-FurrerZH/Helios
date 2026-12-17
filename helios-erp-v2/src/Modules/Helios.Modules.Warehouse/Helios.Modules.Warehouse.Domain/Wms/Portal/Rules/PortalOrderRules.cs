using System.Globalization;
using System.Text;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;

/// <summary>Portalstatus eines Auftrags (WR-P39) und erlaubte Werte beim Speichern (WR-P40).</summary>
public static class PortalOrderStatus
{
    /// <summary>Reservation.</summary>
    public const int Reservation = 14;

    /// <summary>Erfasst (Auftrag).</summary>
    public const int Entered = 15;

    /// <summary>Bestätigt: die Etappe wird in der Disposition angezeigt.</summary>
    public const int Confirmed = 21;

    /// <summary>Erledigt: das Dossier ist abgeschlossen; beim Ändern «Status nicht ändern».</summary>
    public const int Done = 99;

    /// <summary>Ab diesem Etappenstatus gilt «in Disposition angezeigt» nicht mehr als «bestätigt».</summary>
    private const int ConfirmedBelow = 22;

    /// <summary>
    /// Status der Etappe 1 im Portal: 99, wenn das Dossier ein Abschlussdatum vor heute hat; sonst 21, wenn die Etappe in
    /// der Disposition angezeigt wird und ihr Status unter 22 liegt; sonst der Etappenstatus. Das Original zeigt 99 nur
    /// beim Filter 99 (A-P24).
    /// </summary>
    public static int From(int taskStatus, bool isShownInScheduling, DateOnly? dossierClosingDate, DateOnly today)
    {
        if (dossierClosingDate is { } closing && closing < today)
        {
            return Done;
        }

        return isShownInScheduling && taskStatus < ConfirmedBelow ? Confirmed : taskStatus;
    }

    /// <summary>
    /// Prüft den vom Portal gesandten Status (WR-P40): beim Erfassen 14 oder 15; beim Ändern zusätzlich 99 = «Status nicht
    /// ändern», sonst nur derselbe Status oder 14 → 15. Das Original speicherte jeden Wert ungeprüft (A-P12).
    /// </summary>
    public static PortalResult Validate(int requested, bool isNew, int currentTaskStatus)
    {
        if (isNew)
        {
            return requested is Reservation or Entered
                ? PortalResult.Ok()
                : Rejected(requested, "Ein neuer Auftrag hat den Status 14 (Reservation) oder 15 (Auftrag).");
        }

        if (requested == Done || (requested is Reservation or Entered && requested == currentTaskStatus))
        {
            return PortalResult.Ok();
        }

        return requested == Entered && currentTaskStatus == Reservation
            ? PortalResult.Ok()
            : Rejected(requested, "Beim Ändern ist nur 99 (Status nicht ändern) oder der Wechsel von 14 (Reservation) zu 15 (Auftrag) erlaubt.");
    }

    private static PortalResult Rejected(int requested, string message) =>
        PortalResult.Fail(
            PortalResultCodes.StatusInvalid,
            "WR-P40",
            string.Create(CultureInfo.InvariantCulture, $"Status {requested} ist nicht zulässig. {message}"));
}

/// <summary>Wahl und Merkmale der Variante der Auftragsmails (WR-P52).</summary>
public static class PortalNotificationVariants
{
    /// <summary>
    /// Variante nach Status und «neu»: Status 14 ist beim Erfassen «Reservation» (berichtigt WF-P05), beim Ändern
    /// «Reservation geändert» (BL:1103-1111, :1172-1180); sonst «neu» bzw. «Änderung».
    /// </summary>
    public static PortalNotificationVariant For(int taskStatus, bool isNew) =>
        (taskStatus == PortalOrderStatus.Reservation, isNew) switch
        {
            (true, true) => PortalNotificationVariant.Reservation,
            (true, false) => PortalNotificationVariant.ReservationChange,
            (false, true) => PortalNotificationVariant.New,
            (false, false) => PortalNotificationVariant.Change,
        };

    /// <summary>Reservation (Status 14), erfasst oder geändert.</summary>
    public static bool IsReservation(this PortalNotificationVariant variant) =>
        variant is PortalNotificationVariant.Reservation or PortalNotificationVariant.ReservationChange;

    /// <summary>Änderung eines bestehenden Auftrags, auch einer Reservation (im Original <c>blnUpd</c>).</summary>
    public static bool IsChange(this PortalNotificationVariant variant) =>
        variant is PortalNotificationVariant.Change or PortalNotificationVariant.ReservationChange;
}

/// <summary>Betreff und Dateiname der Auftragsmails (2.6, WR-P49, WR-P52).</summary>
public static class PortalMailTexts
{
    /// <summary>Vorsatz, wenn das Ausführungsdatum heute ist; einmal (WR-P49; WF-P06: im Original doppelt).</summary>
    public const string UrgentPrefix = "Sofort! ";

    /// <summary>
    /// Betreff der Bestätigung: «Bestätigung Auftrag ‹Nr› / ‹Titel›», bei Reservation «Reservation Bestätigung …», bei Änderung
    /// «Anpassung Bestätigung …», bei geänderter Reservation «Anpassung Reservation Bestätigung …» (BL:1172-1180);
    /// «Sofort! » genau einmal vorn.
    /// </summary>
    public static string ConfirmationSubject(PortalNotificationVariant variant, string orderNumber, string title, bool urgent)
    {
        var subject = $"Bestätigung Auftrag {PortalText.Clean(orderNumber)} / {PortalText.Clean(title)}";
        subject = variant switch
        {
            PortalNotificationVariant.New => subject,
            PortalNotificationVariant.Change => "Anpassung " + subject,
            PortalNotificationVariant.Reservation => "Reservation " + subject,
            PortalNotificationVariant.ReservationChange => "Anpassung Reservation " + subject,
            _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unbekannte Variante."),
        };
        return Urgent(subject.TrimEnd(), urgent);
    }

    /// <summary>
    /// Betreff des Hinweises an die Disposition: neu «Neuer Auftrag ‹Nr› wurde via Portal erfasst!», Änderung «Der Auftrag
    /// ‹Nr› wurde via Portal mutiert!», Reservation «Reservation ‹Nr› im Portal!» (beim Ändern wie BL:983, auch beim
    /// Erfassen, WF-P05).
    /// </summary>
    public static string DispositionSubject(PortalNotificationVariant variant, string orderNumber, bool urgent)
    {
        var number = PortalText.Clean(orderNumber);
        var subject = variant switch
        {
            PortalNotificationVariant.New => $"Neuer Auftrag {number} wurde via Portal erfasst!",
            PortalNotificationVariant.Change => $"Der Auftrag {number} wurde via Portal mutiert!",
            PortalNotificationVariant.Reservation or PortalNotificationVariant.ReservationChange => $"Reservation {number} im Portal!",
            _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unbekannte Variante."),
        };
        return Urgent(subject, urgent);
    }

    /// <summary>Betreff der Löschmeldung: «Auftrag ‹Nr› wurde via Portal gelöscht! ‹Titel›».</summary>
    public static string DeletionSubject(string orderNumber, string title, bool urgent) =>
        DeletionSubject(PortalNotificationVariant.New, orderNumber, title, urgent);

    /// <summary>
    /// Betreff der Löschmeldung; für eine Reservation «Reservation ‹Nr› wurde via Portal gelöscht! ‹Titel›» (WF-P04: im
    /// Original blieb der Status fest 15, die Variante kam nie vor).
    /// </summary>
    public static string DeletionSubject(PortalNotificationVariant variant, string orderNumber, string title, bool urgent)
    {
        var lead = variant.IsReservation() ? "Reservation" : "Auftrag";
        var subject = $"{lead} {PortalText.Clean(orderNumber)} wurde via Portal gelöscht! {PortalText.Clean(title)}";
        return Urgent(subject.TrimEnd(), urgent);
    }

    /// <summary>
    /// Dateiname der Bestätigung: «‹Firma› Auftragsbestaetigung_‹TT.MM.JJJJ›_‹Nr›-A‹Etappe›.pdf», bei Reservation
    /// «Reservationsbestaetigung», bei Änderung, auch einer Reservation, «Aenderungsbestaetigung» (die Änderung geht vor,
    /// BL:1103-1111). Die Firma kommt aus den Stammdaten statt fest «Welti-Furrer» (WR-P52); Zeichen, die in Dateinamen
    /// nicht gehen, werden zu «_».
    /// </summary>
    public static string ConfirmationFileName(PortalNotificationVariant variant, string companyName, DateOnly date, string orderNumber, int taskNumber)
    {
        var kind = variant switch
        {
            PortalNotificationVariant.New => "Auftragsbestaetigung",
            PortalNotificationVariant.Change or PortalNotificationVariant.ReservationChange => "Aenderungsbestaetigung",
            PortalNotificationVariant.Reservation => "Reservationsbestaetigung",
            _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unbekannte Variante."),
        };

        var company = SafeFilePart(companyName);
        var name = string.Create(
            CultureInfo.InvariantCulture,
            $"{kind}_{date:dd.MM.yyyy}_{SafeFilePart(orderNumber)}-A{taskNumber}.pdf");
        return company.Length > 0 ? company + " " + name : name;
    }

    private static string Urgent(string subject, bool urgent)
    {
        var text = subject.StartsWith(UrgentPrefix, StringComparison.Ordinal) ? subject[UrgentPrefix.Length..] : subject;
        return urgent ? UrgentPrefix + text : text;
    }

    private static string SafeFilePart(string? value)
    {
        var text = PortalText.Clean(value);
        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            builder.Append(char.IsControl(character) || character is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : character);
        }

        return builder.ToString();
    }
}
