using System.Globalization;
using System.Text;
using FluentResults;
using Helios.Modules.Warehouse.Application.Rental.Transfers;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Notifications;

/// <summary>
/// Stellt die Mails der Ausgangsliste zusammen (2.6, WR-P49 bis WR-P57; Original <c>BL:893-1517</c>):
/// <list type="bullet">
/// <item>Bestätigung an «E-Mail für Bestätigung» des Lagerkunden, sonst an die Disposition, Kopie an die Kontakt-E-Mail
/// des Auftrags; Text des Lagerkunden, sonst ein kurzer fester Text (WR-P53, berichtigt WF-P08); PDF beim Senden über
/// <see cref="IWmsOrderConfirmationDocument"/> (WR-P54; scheitert es, wird wiederholt statt still nichts gesendet,
/// berichtigt WF-P18).</item>
/// <item>Hinweis an die Disposition, Kopie an den Sachbearbeiter des Dossiers (WR-P50 b).</item>
/// <item>Löschmeldung an die Empfänger der Bestätigung und immer an die Disposition, Kopie an Sachbearbeiter und
/// Kontakt (WR-P51, A-P07), aus der Momentaufnahme (WR-P56).</item>
/// <item>Einladung und «Passwort zurücksetzen» mit dem Link, der erst jetzt entsteht; «Passwort geändert» als Hinweis
/// (WR-P57, E-P5).</item>
/// </list>
/// «Sofort! » steht einmal vor Betreff und Text, wenn die Benachrichtigung dringend ist (WR-P49, berichtigt WF-P06).
/// Der Betreff ist einzeilig und höchstens 255 Zeichen lang (<see cref="PortalMailSubjects"/>), sonst lehnte der Mailversand
/// jeden Versuch ab. Kontomails gehen nur an aktive bzw. eingeladene Konten eines Lagerkunden mit freigegebenem Portal
/// (3.6: Konto deaktiviert oder Lagerkunde gesperrt → abgebrochen).
/// </summary>
public sealed class PortalMailComposer(
    IPortalClientSettingsRepository clientSettings,
    IPortalAccountRepository accounts,
    IPortalStaffDirectory staff,
    IPortalCredentialLinks links,
    IWmsOrderConfirmationDocument confirmations,
    PortalSettings settings,
    IDateTimeProvider clock) : IPortalMailComposer
{
    /// <summary>Kopf des Textes, wenn die Mail dringend ist.</summary>
    public const string UrgentLine = "<p><strong>Sofort!</strong></p>";

    public async Task<Result<PortalMail>> ComposeAsync(PortalNotification notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return notification.Kind switch
        {
            PortalNotificationKind.Confirmation => await ConfirmationAsync(notification, cancellationToken).ConfigureAwait(false),
            PortalNotificationKind.DispositionNotice => await DispositionNoticeAsync(notification, cancellationToken).ConfigureAwait(false),
            PortalNotificationKind.DeletionNotice => await DeletionNoticeAsync(notification, cancellationToken).ConfigureAwait(false),
            PortalNotificationKind.Invitation
                or PortalNotificationKind.PasswordReset
                or PortalNotificationKind.PasswordChanged => await AccountMailAsync(notification, cancellationToken).ConfigureAwait(false),
            _ => Fail(PortalMailCodes.Obsolete),
        };
    }

    private async Task<Result<PortalMail>> ConfirmationAsync(PortalNotification notification, CancellationToken cancellationToken)
    {
        if (notification.Snapshot is not { } snapshot || notification.OrderId is not { } orderId || notification.TaskId is not { } taskId)
        {
            return Fail(PortalMailCodes.SnapshotMissing);
        }

        var variant = notification.Variant ?? PortalNotificationVariant.New;
        var client = await clientSettings.GetByClientAsync(notification.WmsClientId, cancellationToken).ConfigureAwait(false);
        var to = PortalMailAddresses.Valid(client?.ConfirmationRecipients);
        if (to.Count == 0)
        {
            to = PortalMailAddresses.Valid([settings.DispositionMail]);
        }

        if (to.Count == 0)
        {
            return Fail(PortalMailCodes.NoRecipient);
        }

        var language = await LanguageAsync(notification.AccountId, cancellationToken).ConfigureAwait(false);
        var pdf = await confirmations.RenderAsync(orderId, taskId, KindOf(variant), language, cancellationToken).ConfigureAwait(false);
        if (pdf.IsFailed || pdf.Value.Content is not { Length: > 0 })
        {
            return Fail(PortalMailCodes.PdfFailed);
        }

        // Dateiname von OD (Firma aus dem Briefkopf, WR-P52); ohne Namen der Name nach Portalregel ohne Firma.
        var fileName = string.IsNullOrWhiteSpace(pdf.Value.FileName)
            ? PortalMailTexts.ConfirmationFileName(variant, string.Empty, clock.Today, snapshot.OrderNumber, snapshot.TaskNumber)
            : pdf.Value.FileName;
        var body = PortalMailBodies.Confirmation(ConfirmationTextOf(client), snapshot);
        return Result.Ok(new PortalMail(
            to,
            PortalMailAddresses.Except(PortalMailAddresses.Valid([snapshot.ContactEmail]), to),
            PortalMailSubjects.Clean(PortalMailTexts.ConfirmationSubject(variant, snapshot.OrderNumber, snapshot.Title, notification.IsUrgent)),
            PortalMailBodies.Urgent(body, notification.IsUrgent),
            new MailAttachment(fileName, "application/pdf", pdf.Value.Content)));
    }

    private async Task<Result<PortalMail>> DispositionNoticeAsync(PortalNotification notification, CancellationToken cancellationToken)
    {
        if (notification.Snapshot is not { } snapshot)
        {
            return Fail(PortalMailCodes.SnapshotMissing);
        }

        var to = PortalMailAddresses.Valid([settings.DispositionMail]);
        if (to.Count == 0)
        {
            return Fail(PortalMailCodes.NoRecipient);
        }

        var variant = notification.Variant ?? PortalNotificationVariant.New;
        var responsible = await ResponsibleAsync(snapshot.ResponsibleUserId, cancellationToken).ConfigureAwait(false);
        return Result.Ok(new PortalMail(
            to,
            PortalMailAddresses.Except(responsible, to),
            PortalMailSubjects.Clean(PortalMailTexts.DispositionSubject(variant, snapshot.OrderNumber, notification.IsUrgent)),
            PortalMailBodies.Urgent(PortalMailBodies.DispositionNotice(variant, snapshot), notification.IsUrgent),
            null));
    }

    private async Task<Result<PortalMail>> DeletionNoticeAsync(PortalNotification notification, CancellationToken cancellationToken)
    {
        if (notification.Snapshot is not { } snapshot)
        {
            return Fail(PortalMailCodes.SnapshotMissing);
        }

        var client = await clientSettings.GetByClientAsync(notification.WmsClientId, cancellationToken).ConfigureAwait(false);
        var disposition = PortalMailAddresses.Valid([settings.DispositionMail]);
        var to = PortalMailAddresses.Union(PortalMailAddresses.Valid(client?.ConfirmationRecipients), disposition);
        if (to.Count == 0)
        {
            return Fail(PortalMailCodes.NoRecipient);
        }

        var variant = notification.Variant ?? PortalNotificationVariant.New;
        var responsible = await ResponsibleAsync(snapshot.ResponsibleUserId, cancellationToken).ConfigureAwait(false);
        var cc = PortalMailAddresses.Union(responsible, PortalMailAddresses.Valid([snapshot.ContactEmail]));
        return Result.Ok(new PortalMail(
            to,
            PortalMailAddresses.Except(cc, to),
            PortalMailSubjects.Clean(PortalMailTexts.DeletionSubject(variant, snapshot.OrderNumber, snapshot.Title, notification.IsUrgent)),
            PortalMailBodies.Urgent(PortalMailBodies.DeletionNotice(variant, snapshot), notification.IsUrgent),
            null));
    }

    private async Task<Result<PortalMail>> AccountMailAsync(PortalNotification notification, CancellationToken cancellationToken)
    {
        if (notification.AccountId is not { } accountId)
        {
            return Fail(PortalMailCodes.Obsolete);
        }

        var account = await accounts.GetAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (account is null || account.Status == PortalAccountStatus.Deactivated)
        {
            return Fail(PortalMailCodes.Obsolete);
        }

        // 3.6: Lagerkunde gesperrt (oder nie freigegeben, WR-P06) → abbrechen. Beim Sperren bricht WP2 die offenen Mails
        // ab; diese Prüfung fängt Einträge, die danach noch entstehen oder wieder angestossen werden.
        var client = await clientSettings.GetByClientAsync(account.WmsClientId, cancellationToken).ConfigureAwait(false);
        if (client is not { IsEnabled: true })
        {
            return Fail(PortalMailCodes.Obsolete);
        }

        var to = PortalMailAddresses.Valid([account.Email]);
        if (to.Count == 0)
        {
            return Fail(PortalMailCodes.NoRecipient);
        }

        var name = PortalMailBodies.Name(account.Contact.FirstName, account.Contact.LastName);
        switch (notification.Kind)
        {
            case PortalNotificationKind.Invitation:
            {
                // Eine angenommene Einladung braucht keine Mail mehr; ein neuer Link würde nur den alten widerrufen.
                if (account.Status != PortalAccountStatus.Invited)
                {
                    return Fail(PortalMailCodes.Obsolete);
                }

                var link = await links.CreateLinkAsync(accountId, PortalTokenPurpose.Invitation, cancellationToken).ConfigureAwait(false);
                return link.IsFailed
                    ? Fail(PortalMailCodes.LinkFailed)
                    : Result.Ok(new PortalMail(to, [], PortalMailBodies.InvitationSubject, PortalMailBodies.Invitation(name, link.Value, settings.InvitationHours), null));
            }

            case PortalNotificationKind.PasswordReset:
            {
                if (account.Status != PortalAccountStatus.Active)
                {
                    return Fail(PortalMailCodes.Obsolete);
                }

                var link = await links.CreateLinkAsync(accountId, PortalTokenPurpose.PasswordReset, cancellationToken).ConfigureAwait(false);
                return link.IsFailed
                    ? Fail(PortalMailCodes.LinkFailed)
                    : Result.Ok(new PortalMail(to, [], PortalMailBodies.PasswordResetSubject, PortalMailBodies.PasswordReset(name, link.Value, settings.PasswordResetMinutes), null));
            }

            default:
                return Result.Ok(new PortalMail(to, [], PortalMailBodies.PasswordChangedSubject, PortalMailBodies.PasswordChanged(name), null));
        }
    }

    private async Task<string> LanguageAsync(PortalAccountId? accountId, CancellationToken cancellationToken)
    {
        if (accountId is not { } id)
        {
            return PortalLanguages.Default;
        }

        var account = await accounts.GetAsync(id, cancellationToken).ConfigureAwait(false);
        return PortalLanguages.Of(account?.Contact.Language);
    }

    private async Task<IReadOnlyList<string>> ResponsibleAsync(Guid? userId, CancellationToken cancellationToken)
    {
        if (userId is not { } id || id == Guid.Empty || !staff.IsAvailable)
        {
            return [];
        }

        var contacts = await staff.GetContactsAsync([id], cancellationToken).ConfigureAwait(false);
        return PortalMailAddresses.Valid(contacts.Where(contact => contact.UserId == id).Select(contact => contact.Email));
    }

    private static string? ConfirmationTextOf(PortalClientSettings? client) => client?.ConfirmationText;

    /// <summary>
    /// Art des PDF: die Änderung geht vor, auch bei einer Reservation (Original <c>blnUpd</c> übersteuert Status 14: Titel
    /// «Änderungsbestätigung», Datei «Aenderungsbestaetigung», BL:1108-1119; wie <see cref="PortalMailTexts.ConfirmationFileName"/>).
    /// </summary>
    private static WmsConfirmationKind KindOf(PortalNotificationVariant variant) => variant switch
    {
        PortalNotificationVariant.Reservation => WmsConfirmationKind.Reservation,
        PortalNotificationVariant.Change or PortalNotificationVariant.ReservationChange => WmsConfirmationKind.Change,
        _ => WmsConfirmationKind.Order,
    };

    private static Result<PortalMail> Fail(string code) =>
        Result.Fail<PortalMail>(new BusinessRuleError(code, "Die Mail lässt sich nicht zusammenstellen."));
}

/// <summary>Adresslisten der Mails: nur gültige Adressen, ohne Doppel (ohne Rücksicht auf Gross-/Kleinschreibung).</summary>
public static class PortalMailAddresses
{
    /// <summary>Getrimmte, gültige Adressen; Einträge mit «;» oder «,» werden aufgeteilt.</summary>
    public static IReadOnlyList<string> Valid(IEnumerable<string?>? addresses)
    {
        if (addresses is null)
        {
            return [];
        }

        return addresses
            .SelectMany(address => (address ?? string.Empty).Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(PortalText.IsEmail)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Beide Listen ohne Doppel, die erste zuerst.</summary>
    public static IReadOnlyList<string> Union(IReadOnlyList<string> first, IReadOnlyList<string> second) =>
        first.Concat(second).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Die Adressen aus <paramref name="addresses"/>, die nicht in <paramref name="already"/> stehen.</summary>
    public static IReadOnlyList<string> Except(IReadOnlyList<string> addresses, IReadOnlyList<string> already) =>
        addresses.Where(address => !already.Contains(address, StringComparer.OrdinalIgnoreCase)).ToList();
}

/// <summary>
/// Betreff der Mails: einzeilig und höchstens so lang, wie der Mailversand von Helios annimmt (dort
/// <c>MailMessageRules.PrepareSubject</c>: Zeilenumbruch, Steuerzeichen oder mehr als 255 Zeichen lehnt er ab). Ein Titel
/// aus einem übernommenen oder intern geänderten Auftrag kann solche Zeichen tragen; ohne Bereinigung scheiterte jeder
/// Versuch, auch «Erneut senden».
/// </summary>
public static class PortalMailSubjects
{
    /// <summary>Grösste Länge des Betreffs (wie <c>MailMessageRules.MaxSubjectLength</c>).</summary>
    public const int MaxLength = 255;

    /// <summary>Zeilenumbruch oder Steuerzeichen (wie <c>MailAddressRules.IsLineBreakOrControl</c>).</summary>
    public static bool IsLineBreakOrControl(char character) => char.IsControl(character) || character is '\x2028' or '\x2029';

    /// <summary><c>true</c>, wenn <paramref name="text"/> einen Zeilenumbruch oder ein Steuerzeichen enthält.</summary>
    public static bool HasLineBreakOrControl(string? text) => text is not null && text.Any(IsLineBreakOrControl);

    /// <summary>Zeilenumbrüche und Steuerzeichen werden zu einem Leerzeichen; zu lang wird hinten gekürzt.</summary>
    public static string Clean(string? subject)
    {
        var builder = new StringBuilder(subject?.Length ?? 0);
        var lastWasSpace = false;
        foreach (var character in subject ?? string.Empty)
        {
            var replaced = IsLineBreakOrControl(character) ? ' ' : character;
            if (replaced == ' ' && lastWasSpace)
            {
                continue;
            }

            lastWasSpace = replaced == ' ';
            builder.Append(replaced);
        }

        var text = builder.ToString().Trim();
        if (text.Length <= MaxLength)
        {
            return text;
        }

        // Kein halbes Ersatzpaar am Ende.
        var length = char.IsHighSurrogate(text[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
        return text[..length].TrimEnd();
    }
}

/// <summary>Texte der Mails (2.6; Einladung und Passwort neu, WR-P57). Werte sind maskiert.</summary>
public static class PortalMailBodies
{
    /// <summary>Betreff der Einladung.</summary>
    public const string InvitationSubject = "Einladung zum Kundenportal";

    /// <summary>Betreff «Passwort zurücksetzen».</summary>
    public const string PasswordResetSubject = "Kundenportal: Passwort zurücksetzen";

    /// <summary>Betreff «Passwort geändert».</summary>
    public const string PasswordChangedSubject = "Kundenportal: Ihr Passwort wurde geändert";

    /// <summary>«Sofort!» einmal vor dem Text (WR-P49).</summary>
    public static string Urgent(string html, bool urgent) =>
        urgent && !html.StartsWith(PortalMailComposer.UrgentLine, StringComparison.Ordinal) ? PortalMailComposer.UrgentLine + html : html;

    /// <summary>
    /// Text der Bestätigung: der formatierte Text des Lagerkunden (geprüft), sonst ein kurzer fester Text mit
    /// Auftrags-Nr. und Titel (WR-P53).
    /// </summary>
    public static string Confirmation(string? clientText, PortalNotificationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!RichText.IsEmpty(clientText))
        {
            return RichText.Sanitize(clientText);
        }

        return Paragraph($"Besten Dank für Ihren Auftrag {snapshot.OrderNumber} «{snapshot.Title}».")
            + Paragraph("Im Anhang finden Sie die Bestätigung.");
    }

    /// <summary>Text des Hinweises an die Disposition (2.6: «Ein neuer Auftrag mit der Nummer … wurde im Dossier … erfasst.»).</summary>
    public static string DispositionNotice(PortalNotificationVariant variant, PortalNotificationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var dossier = Dossier(snapshot.DossierNumber);
        var lead = variant switch
        {
            PortalNotificationVariant.Change => $"Der Auftrag mit der Nummer {snapshot.OrderNumber} wurde im Dossier {dossier} via Portal mutiert.",
            PortalNotificationVariant.Reservation => $"Die Reservation mit der Nummer {snapshot.OrderNumber} wurde im Dossier {dossier} via Portal erfasst.",
            PortalNotificationVariant.ReservationChange => $"Die Reservation mit der Nummer {snapshot.OrderNumber} wurde im Dossier {dossier} via Portal mutiert.",
            _ => $"Ein neuer Auftrag mit der Nummer {snapshot.OrderNumber} wurde im Dossier {dossier} erfasst.",
        };
        return Paragraph(lead) + Paragraph($"Auftragstitel: {snapshot.Title}") + ExecutionDate(snapshot.ExecutionDate);
    }

    /// <summary>Text der Löschmeldung (2.6: «Der Auftrag mit der Nummer … wurde im Dossier … gelöscht.»).</summary>
    public static string DeletionNotice(PortalNotificationVariant variant, PortalNotificationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var what = variant.IsReservation() ? "Die Reservation" : "Der Auftrag";
        return Paragraph($"{what} mit der Nummer {snapshot.OrderNumber} wurde im Dossier {Dossier(snapshot.DossierNumber)} gelöscht.")
            + Paragraph($"Auftragstitel: {snapshot.Title}");
    }

    /// <summary>Einladung mit Link und Gültigkeit.</summary>
    public static string Invitation(string name, string link, int validHours) =>
        Greeting(name)
        + Paragraph("Sie wurden zum Kundenportal eingeladen. Über den folgenden Link legen Sie Ihr Passwort fest und melden sich an:")
        + Link(link)
        + Paragraph(string.Create(CultureInfo.InvariantCulture, $"Der Link ist {Math.Max(1, validHours)} Stunden gültig und lässt sich einmal verwenden."));

    /// <summary>«Passwort zurücksetzen» mit Link und Gültigkeit.</summary>
    public static string PasswordReset(string name, string link, int validMinutes) =>
        Greeting(name)
        + Paragraph("Sie haben verlangt, Ihr Passwort für das Kundenportal zurückzusetzen. Über den folgenden Link legen Sie ein neues Passwort fest:")
        + Link(link)
        + Paragraph(string.Create(CultureInfo.InvariantCulture, $"Der Link ist {Math.Max(1, validMinutes)} Minuten gültig und lässt sich einmal verwenden."))
        + Paragraph("Haben Sie das nicht verlangt, können Sie diese Mail löschen; Ihr Passwort bleibt unverändert.");

    /// <summary>Hinweis «Passwort geändert».</summary>
    public static string PasswordChanged(string name) =>
        Greeting(name)
        + Paragraph("Das Passwort Ihres Kontos im Kundenportal wurde soeben geändert.")
        + Paragraph("Waren Sie das nicht, melden Sie sich bitte umgehend bei uns.");

    /// <summary>Vor- und Nachname.</summary>
    public static string Name(string? firstName, string? lastName) =>
        string.Join(' ', new[] { firstName, lastName }.Select(PortalText.Clean).Where(part => part.Length > 0));

    private static string Greeting(string name) => Paragraph(name.Length > 0 ? $"Guten Tag {name}" : "Guten Tag");

    /// <summary>Dossier-Nr. wie in Listen und Lieferschein («226.11.04.003», <see cref="RentTransferRules.DossierNumber"/>).</summary>
    private static string Dossier(long? dossierNumber)
    {
        var formatted = RentTransferRules.DossierNumber(dossierNumber);
        return formatted.Length > 0 ? formatted : "–";
    }

    private static string ExecutionDate(DateOnly? date) =>
        date is { } day ? Paragraph(string.Create(CultureInfo.InvariantCulture, $"Ausführung: {day:dd.MM.yyyy}")) : string.Empty;

    private static string Paragraph(string text) => "<p>" + RichText.Encode(text) + "</p>";

    private static string Link(string url)
    {
        // Im Attribut auch Anführungszeichen maskieren.
        var encoded = RichText.Encode(url).Replace("\"", "&quot;", StringComparison.Ordinal);
        return $"<p><a href=\"{encoded}\">{encoded}</a></p>";
    }
}
