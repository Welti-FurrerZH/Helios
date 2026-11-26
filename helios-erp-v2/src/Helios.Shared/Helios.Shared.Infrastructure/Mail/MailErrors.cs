using Helios.Shared.Application.Errors;

namespace Helios.Shared.Infrastructure.Mail;

/// <summary>
/// Fehler des Mailversands. Die Meldungen nennen nie Adressen, Betreff oder Inhalte, weil
/// fehlgeschlagene Ergebnisse protokolliert werden (<c>LoggingBehavior</c>).
/// </summary>
/// <remarks>
/// Prüffehler einer Angabe sind <see cref="ValidationError"/> mit dem Namen der Angabe
/// (<c>To[2]</c>, <c>Attachments[0].ContentType</c>). Übrige Fehler tragen im Metadatum
/// <see cref="BusinessRuleError.RuleMetadataKey"/> einen der Regelnamen dieser Klasse.
/// </remarks>
public static class MailErrors
{
    /// <summary>Regelname: Der Absender gehört nicht zu den erlaubten.</summary>
    public const string SenderNotAllowedRule = "mail.sender_not_allowed";

    /// <summary>Regelname: Der Mailserver hat mindestens einen Empfänger abgelehnt.</summary>
    public const string RecipientRejectedRule = "mail.recipient_rejected";

    /// <summary>Regelname: Der Mailserver hat nicht innerhalb des Zeitlimits geantwortet.</summary>
    public const string TimeoutRule = "mail.timeout";

    /// <summary>Regelname: Der Mailserver ist nicht erreichbar oder hat die Mail abgelehnt.</summary>
    public const string SendFailedRule = "mail.send_failed";

    internal static ValidationError Required(string property, string message) =>
        new(property, message, attemptedValue: null, ErrorCodes.Validation.Required);

    internal static ValidationError InvalidFormat(string property, string message) =>
        new(property, message, attemptedValue: null, ErrorCodes.Validation.InvalidFormat);

    internal static ValidationError TooLong(string property, string message) =>
        new(property, message, attemptedValue: null, ErrorCodes.Validation.TooLong);

    internal static ValidationError OutOfRange(string property, string message) =>
        new(property, message, attemptedValue: null, ErrorCodes.Validation.OutOfRange);

    internal static Error SenderNotAllowed() =>
        new BusinessRuleError("Diese Absenderadresse ist für den Mailversand nicht freigegeben.")
            .WithMetadata(BusinessRuleError.RuleMetadataKey, SenderNotAllowedRule);

    internal static Error RecipientRejected() =>
        new BusinessRuleError("Der Mailserver hat mindestens einen Empfänger abgelehnt.")
            .WithMetadata(BusinessRuleError.RuleMetadataKey, RecipientRejectedRule);

    internal static Error Timeout() =>
        new Error(ErrorCodes.Technical.ExternalServiceUnavailable, "Der Mailserver hat nicht rechtzeitig geantwortet; die Mail ist nicht gesendet.")
            .WithMetadata(BusinessRuleError.RuleMetadataKey, TimeoutRule);

    internal static Error SendFailed() =>
        new Error(ErrorCodes.Technical.ExternalServiceUnavailable, "Die Mail konnte nicht gesendet werden: Der Mailserver ist nicht erreichbar oder hat sie abgelehnt.")
            .WithMetadata(BusinessRuleError.RuleMetadataKey, SendFailedRule);
}
