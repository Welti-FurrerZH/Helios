using System.Globalization;
using Helios.Modules.Quotation.Domain.OfferMailing;

namespace Helios.Modules.Quotation.Application.OfferMailing;

/// <summary>Entwurf der Offert-Mail für den Dialog «Mailen» (Entwurf «Offerte» 5.8).</summary>
/// <param name="OfferId">Die Offerte.</param>
/// <param name="TemplateId">Die Druckvorlage (PDF-Anhang und Mailtext).</param>
/// <param name="TemplateName">Bezeichnung der Druckvorlage.</param>
/// <param name="To">Vorgeschlagene Empfänger: E-Mail der Kontaktperson, sonst der Kundenadresse; leer, wenn keine bekannt ist.</param>
/// <param name="Subject">Betreff «Offerte {Nummer}».</param>
/// <param name="Body">Text des Mailtexts der Vorlage (formatierter Text) mit ersetzten Platzhaltern.</param>
/// <param name="SenderMode"><c>shared</c>: Vorgabe-Absender des Servers mit Antwort an den Sachbearbeiter; <c>clerk</c>: Absender ist der Sachbearbeiter.</param>
/// <param name="From">Absender, wenn er feststeht (Sachbearbeiter); leer = Vorgabe-Absender des Servers.</param>
/// <param name="ReplyTo">Antwortadresse; <c>null</c> ohne.</param>
/// <param name="AttachmentFileName">Dateiname des PDF-Anhangs.</param>
/// <param name="CanAttachContract">Die Druckvorlage nennt einen Vertrag; er kann als zweites PDF beiliegen (wie im Druck).</param>
/// <param name="Unresolved">Platzhalter ohne Wert oder unbekannt; sie stehen im Text und müssen vor dem Senden ersetzt werden.</param>
/// <param name="Split">Platzhalter, die durch Formatierung zerrissen sind.</param>
/// <param name="Warnings">Hinweise (z. B. was beim Lesen der Offerte fehlte).</param>
public sealed record OfferMailDraftDto(
    Guid OfferId,
    Guid TemplateId,
    string TemplateName,
    IReadOnlyList<string> To,
    string Subject,
    string Body,
    string SenderMode,
    string From,
    string? ReplyTo,
    string AttachmentFileName,
    bool CanAttachContract,
    IReadOnlyList<string> Unresolved,
    IReadOnlyList<string> Split,
    IReadOnlyList<string> Warnings)
{
    /// <summary>Dateiname des Vertrags als zweites PDF; <c>null</c>, wenn die Vorlage keinen Vertrag nennt.</summary>
    public string? ContractFileName { get; init; }
}

/// <summary>Ergebnis des Versands der Offert-Mail.</summary>
/// <param name="RecipientCount">Anzahl Empfänger.</param>
/// <param name="AttachmentFileName">Dateiname des PDF-Anhangs.</param>
/// <param name="Unresolved">Marken der Druckvorlage (und des Vertrags), die im PDF nicht ersetzt werden konnten.</param>
/// <param name="Warnings">Hinweise des Drucks.</param>
public sealed record OfferMailSentDto(int RecipientCount, string AttachmentFileName, IReadOnlyList<string> Unresolved, IReadOnlyList<string> Warnings)
{
    /// <summary>Dateiname des Vertrags als zweiter Anhang; <c>null</c> ohne Vertrag.</summary>
    public string? ContractFileName { get; init; }
}

/// <summary>Ein Eintrag im Protokoll des Nachfassens.</summary>
/// <param name="Status"><c>pending</c> (offen), <c>sent</c> (gesendet) oder <c>failed</c> (aufgegeben).</param>
/// <param name="CanRetry">Noch nicht gesendet: «Erneut senden» ist möglich.</param>
public sealed record OfferFollowUpDto(
    Guid Id,
    Guid SourceOfferId,
    string SourceNumber,
    Guid CopyOfferId,
    string CopyNumber,
    DateOnly RunDate,
    decimal DiscountPercent,
    string Status,
    int Attempts,
    DateTimeOffset? LastAttemptAt,
    DateTimeOffset? SentAt,
    string LastError,
    string Recipient,
    string Subject,
    bool HasAttachment,
    string Warnings,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    bool CanRetry)
{
    public static OfferFollowUpDto From(OfferFollowUp entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new OfferFollowUpDto(
            entry.Id.Value,
            entry.SourceOfferId.Value,
            entry.SourceNumber,
            entry.CopyOfferId.Value,
            entry.CopyNumber,
            entry.RunDate,
            entry.DiscountPercent,
            StatusCode(entry.Status),
            entry.Attempts,
            entry.LastAttemptAt,
            entry.SentAt,
            entry.LastError,
            entry.Recipient,
            entry.Subject,
            entry.AttachmentTemplateId is not null,
            entry.Warnings,
            entry.CreatedAt,
            entry.CreatedBy,
            entry.CanSend);
    }

    /// <summary>Schreibweise des Status in der API.</summary>
    public static string StatusCode(OfferFollowUpStatus status) => status switch
    {
        OfferFollowUpStatus.Sent => "sent",
        OfferFollowUpStatus.Failed => "failed",
        _ => "pending",
    };
}

/// <summary>Die Einstellungen des Nachfassens, wie die Oberfläche sie zeigt.</summary>
/// <param name="IsEnabled">Der Hintergrunddienst läuft.</param>
/// <param name="WindowFrom">Beginn des Versandfensters «HH:mm».</param>
/// <param name="WindowTo">Ende des Versandfensters «HH:mm».</param>
/// <param name="IntervalMinutes">Abstand der Läufe im Fenster.</param>
/// <param name="MaxAttempts">Versuche je Mail.</param>
/// <param name="CreatedAfter">Stichdatum: nur Offerten, die danach erstellt sind.</param>
/// <param name="AttachPdf">Die neue Offerte liegt als PDF bei.</param>
/// <param name="IncludeFlatRateOffers">Pauschalofferten werden nachgefasst.</param>
/// <param name="SenderMode"><c>shared</c> oder <c>clerk</c> (Register C-042).</param>
/// <param name="CanRun">Der Benutzer darf einen Lauf von Hand starten (Administrator).</param>
public sealed record OfferFollowUpSettingsDto(
    bool IsEnabled,
    string WindowFrom,
    string WindowTo,
    int IntervalMinutes,
    int MaxAttempts,
    DateOnly CreatedAfter,
    bool AttachPdf,
    bool IncludeFlatRateOffers,
    string SenderMode,
    bool CanRun)
{
    public static OfferFollowUpSettingsDto From(OfferFollowUpSettings settings, OfferMailSettings mail, bool canRun)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(mail);
        return new OfferFollowUpSettingsDto(
            settings.Enabled,
            settings.WindowFrom.ToString("HH:mm", CultureInfo.InvariantCulture),
            settings.WindowTo.ToString("HH:mm", CultureInfo.InvariantCulture),
            settings.IntervalMinutes,
            settings.MaxAttempts,
            settings.CreatedAfter,
            settings.AttachPdf,
            settings.IncludeFlatRateOffers,
            mail.SenderMode,
            canRun);
    }
}

/// <summary>Das Protokoll des Nachfassens mit den Einstellungen.</summary>
public sealed record OfferFollowUpOverviewDto(OfferFollowUpSettingsDto Settings, IReadOnlyList<OfferFollowUpDto> Items);

/// <summary>Was ein Lauf mit einer Offerte getan hat oder täte.</summary>
/// <param name="Outcome">
/// <c>planned</c> (Probelauf: würde nachgefasst), <c>followedUp</c> (nachgefasst und gesendet),
/// <c>sendFailed</c> (nachgefasst, Versand wird wiederholt), <c>skipped</c> (übergangen),
/// <c>failed</c> (Nachfassen gescheitert, nichts geändert), <c>retried</c> (offene Mail gesendet),
/// <c>retryFailed</c> (offene Mail erneut gescheitert), <c>retryPlanned</c> (Probelauf: würde erneut gesendet).
/// </param>
/// <param name="Reason">Bei <c>skipped</c> der Grund als Schlüssel (z. B. <c>noRecipientEmail</c>); sonst leer.</param>
/// <param name="Message">Erklärung für die Anzeige.</param>
public sealed record OfferFollowUpRunItemDto(
    Guid OfferId,
    string Number,
    string Outcome,
    string Reason,
    string Message,
    Guid? CopyOfferId,
    string? CopyNumber,
    decimal? DiscountPercent,
    string? Recipient,
    Guid? FollowUpId);

/// <summary>Ergebnis eines Laufs (<c>RunOfferFollowUp</c>).</summary>
/// <param name="Today">Stichtag des Laufs.</param>
/// <param name="DryRun">Probelauf: nichts wurde geändert und nichts gesendet.</param>
/// <param name="IsWorkday">Werktag; am Wochenende wird nicht nachgefasst (offene Mails werden trotzdem gesendet).</param>
/// <param name="CandidateCount">Geprüfte Offerten.</param>
/// <param name="NotYetDueCount">Davon noch nicht fällig (nicht einzeln aufgeführt).</param>
/// <param name="Items">Was mit den übrigen geschah, offene Mails zuerst.</param>
public sealed record OfferFollowUpRunDto(
    DateOnly Today,
    bool DryRun,
    bool IsWorkday,
    int CandidateCount,
    int NotYetDueCount,
    IReadOnlyList<OfferFollowUpRunItemDto> Items)
{
    public int Count(string outcome) => Items.Count(item => string.Equals(item.Outcome, outcome, StringComparison.Ordinal));
}

/// <summary>Schlüssel und Texte der Ergebnisse eines Laufs.</summary>
public static class OfferFollowUpOutcomes
{
    public const string Planned = "planned";
    public const string FollowedUp = "followedUp";
    public const string SendFailed = "sendFailed";
    public const string Skipped = "skipped";
    public const string Failed = "failed";
    public const string Retried = "retried";
    public const string RetryFailed = "retryFailed";
    public const string RetryPlanned = "retryPlanned";

    /// <summary>Schlüssel eines Grundes für die API: <c>noRecipientEmail</c>, <c>zeroTotal</c>, …</summary>
    public static string ReasonCode(OfferFollowUpSkipReason reason)
    {
        var name = reason.ToString();
        return name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary>Erklärung eines Grundes.</summary>
    public static string Describe(OfferFollowUpSkipReason reason, OfferFollowUpSettings settings) => reason switch
    {
        OfferFollowUpSkipReason.Deleted => "Die Offerte ist gelöscht.",
        OfferFollowUpSkipReason.NotOpen => "Der Status ist nicht «Offerte erfasst».",
        OfferFollowUpSkipReason.Ordered => "Die Offerte ist in einen Auftrag umgewandelt.",
        OfferFollowUpSkipReason.CreatedTooEarly =>
            $"Die Offerte ist nicht nach dem Stichdatum {settings.CreatedAfter.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)} erstellt.",
        OfferFollowUpSkipReason.Weekend => "Am Wochenende wird nicht nachgefasst.",
        OfferFollowUpSkipReason.NotYetDue => "Die Offerte ist noch nicht fällig.",
        OfferFollowUpSkipReason.NoMailText => "Der Bereich hat keinen Mailtext mit der Verwendung «Nachfass-Mail».",
        OfferFollowUpSkipReason.NoTextBlock => "Der Mailtext «Nachfass-Mail» des Bereichs hat keinen Textblock.",
        OfferFollowUpSkipReason.FlatRateExcluded => "Pauschalofferten werden nach der Einstellung nicht nachgefasst.",
        OfferFollowUpSkipReason.ZeroTotal => "Das Total der Offerte ist 0; es gibt nichts zu rabattieren.",
        OfferFollowUpSkipReason.NoRecipientEmail => "Die Kundenadresse und ihre Kontaktperson haben keine E-Mail.",
        OfferFollowUpSkipReason.MailTextInvalid => "Der Textblock der Nachfass-Mail lässt sich nicht verwenden.",
        _ => string.Empty,
    };
}
