using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Notifications;

// Ausgangsliste und Versand der Portal-Mails (Entwurf «WMS-Portal» 5.11, 8.5, Paket WP4; Original BL:893-1517). Die Mails
// entstehen als Einträge in wms_portal_notifications in derselben Speicherung wie der Portalbefehl (E-P5); der
// Hintergrunddienst PortalNotificationWorker sendet sie über den Mailversand von Helios (IMailSender) mit Wiederholung
// nach WR-P55. Intern zeigt der Bereich «Portal» der Maske «Lagerkunde» offene und fehlgeschlagene Mails (6.5).

/// <summary>
/// Fertige Mail einer Benachrichtigung. <see cref="Cc"/> sind die Kopie-Empfänger des Originals; der Mailversand von
/// Helios kennt keine Kopie, der Versand setzt sie deshalb als weitere Empfänger ein.
/// </summary>
public sealed record PortalMail(IReadOnlyList<string> To, IReadOnlyList<string> Cc, string Subject, string HtmlBody, MailAttachment? Attachment)
{
    /// <summary>Nur Anzahlen: Adressen, Betreff und Inhalt gehören in kein Protokoll.</summary>
    public override string ToString() =>
        $"{nameof(PortalMail)} {{ An = {To?.Count ?? 0}, Kopie = {Cc?.Count ?? 0}, Anhang = {(Attachment is null ? 0 : 1)} }}";
}

/// <summary>Stellt die Mail einer Benachrichtigung zusammen (WR-P49 bis WR-P57); ändert nichts.</summary>
public interface IPortalMailComposer
{
    /// <summary>
    /// Die Mail oder ein Fehler mit Code aus <see cref="PortalMailCodes"/> (z. B. <c>pdf_failed</c>, <c>no_recipient</c>);
    /// <see cref="PortalMailCodes.Obsolete"/> heisst: nicht mehr senden (Konto deaktiviert oder schon angemeldet).
    /// </summary>
    Task<Result<PortalMail>> ComposeAsync(PortalNotification notification, CancellationToken cancellationToken);
}

/// <summary>Ein Versandlauf für den Mandanten des Bereichs; Antwort: Anzahl gesendeter Mails.</summary>
public sealed record RunPortalNotifications(int Take) : ICommand<int>;

/// <summary>Eintrag der Ausgangsliste für die interne Ansicht (ohne Adressen und Inhalte).</summary>
public sealed record PortalNotificationDto(
    Guid Id,
    PortalNotificationKind Kind,
    PortalNotificationVariant? Variant,
    string? OrderNumber,
    PortalNotificationStatus Status,
    int Attempts,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt);

/// <summary>Ausgangsliste eines Lagerkunden, neueste zuerst (<c>GET notifications?clientId=&amp;status=</c>).</summary>
public sealed record ListPortalNotifications(Guid ClientId, PortalNotificationStatus? Status) : IQuery<IReadOnlyList<PortalNotificationDto>>;

/// <summary>«Erneut senden» (WR-P55): fehlgeschlagen → offen.</summary>
public sealed record ResendPortalNotification(Guid Id) : ICommand;

/// <summary>«Abbrechen»: offen oder fehlgeschlagen → abgebrochen.</summary>
public sealed record CancelPortalNotification(Guid Id) : ICommand;

/// <summary>Systembenutzer des Versanddienstes.</summary>
public static class PortalNotificationPermissions
{
    /// <summary>Der Dienst erscheint als <c>system:wms-portal-mail</c>.</summary>
    public const string JobName = "wms-portal-mail";

    /// <summary>Rechte des Systembenutzers: Ausgangsliste bearbeiten, Aufträge und Lagerkunden lesen (für das PDF).</summary>
    public static IReadOnlyList<string> JobPermissions { get; } =
    [
        WmsPermissions.PortalAccessEdit,
        WmsPermissions.OrdersView,
        WmsPermissions.ClientsView,
    ];
}

/// <summary>Fehlercodes in <c>last_error</c> und im Protokoll (nie Adressen oder Inhalte, WR-P55).</summary>
public static class PortalMailCodes
{
    /// <summary>Kein Empfänger (weder Bestätigungsempfänger noch Disposition eingetragen).</summary>
    public const string NoRecipient = "no_recipient";

    /// <summary>Das Bestätigungs-PDF liess sich nicht erzeugen (WR-P54).</summary>
    public const string PdfFailed = "pdf_failed";

    /// <summary>Der Link für Einladung oder Passwort liess sich nicht erzeugen.</summary>
    public const string LinkFailed = "link_failed";

    /// <summary>Die Momentaufnahme fehlt.</summary>
    public const string SnapshotMissing = "snapshot_missing";

    /// <summary>Nicht mehr senden: der Eintrag wird abgebrochen (Konto deaktiviert, Einladung schon angenommen).</summary>
    public const string Obsolete = "obsolete";

    /// <summary>Der Mailversand hat abgelehnt (ohne eigenen Code).</summary>
    public const string MailFailed = "mail_failed";

    /// <summary>
    /// Beim Zusammenstellen oder Senden kam eine Ausnahme statt eines Ergebnisses (z. B. ein Port eines anderen Moduls);
    /// der Eintrag wird wie jeder Fehlversuch wiederholt und hält die übrigen Mails nicht auf.
    /// </summary>
    public const string Unexpected = "exception";

    /// <summary>Länge von <c>last_error</c>.</summary>
    public const int MaxLength = 100;

    /// <summary>Der Code des ersten Fehlers, gekürzt; Meldungen bleiben draussen (sie können Inhalte tragen).</summary>
    public static string Of(IResultBase result, string fallback)
    {
        ArgumentNullException.ThrowIfNull(result);
        var code = result.Errors.Count > 0 && result.Errors[0] is Helios.Shared.Application.Errors.Error helios && !string.IsNullOrWhiteSpace(helios.Code)
            ? helios.Code
            : fallback;
        return code.Length <= MaxLength ? code : code[..MaxLength];
    }
}

/// <summary>Liest die Ausgangsliste für die interne Ansicht (Umsetzung in der Infrastruktur, begrenzt).</summary>
public interface IPortalNotificationReader
{
    /// <summary>Höchstens <paramref name="take"/> Einträge des Lagerkunden, neueste zuerst.</summary>
    Task<IReadOnlyList<PortalNotificationDto>> ListAsync(Guid wmsClientId, PortalNotificationStatus? status, int take, CancellationToken cancellationToken);
}

/// <summary>
/// Zwischenstand des Versandlaufs: speichert nach jeder Mail, damit eine gesendete Mail nicht noch einmal geht, wenn
/// eine spätere scheitert (Muster <c>IRentJobCheckpoint</c>).
/// </summary>
public interface IPortalNotificationCheckpoint
{
    /// <summary>Speichert und vergisst die verfolgten Objekte; ein Fehler kommt als Ergebnis, nicht als Ausnahme.</summary>
    Task<Result> CommitAsync(CancellationToken cancellationToken);

    /// <summary>Verwirft alle offenen Änderungen.</summary>
    void Discard();
}

/// <summary>Grenzen der Ausgangsliste.</summary>
public static class PortalNotificationLimits
{
    /// <summary>Höchstens so viele Einträge je Lauf.</summary>
    public const int MaxTake = 200;

    /// <summary>Höchstens so viele Einträge in der internen Liste.</summary>
    public const int MaxListed = 200;
}

public sealed class RunPortalNotificationsValidator : AbstractValidator<RunPortalNotifications>
{
    public RunPortalNotificationsValidator() => RuleFor(command => command.Take).InclusiveBetween(1, PortalNotificationLimits.MaxTake);
}

public sealed class ListPortalNotificationsValidator : AbstractValidator<ListPortalNotifications>
{
    public ListPortalNotificationsValidator()
    {
        RuleFor(query => query.ClientId).NotEmpty();
        RuleFor(query => query.Status).IsInEnum().When(query => query.Status is not null);
    }
}

public sealed class ResendPortalNotificationValidator : AbstractValidator<ResendPortalNotification>
{
    public ResendPortalNotificationValidator() => RuleFor(command => command.Id).NotEmpty();
}

public sealed class CancelPortalNotificationValidator : AbstractValidator<CancelPortalNotification>
{
    public CancelPortalNotificationValidator() => RuleFor(command => command.Id).NotEmpty();
}
