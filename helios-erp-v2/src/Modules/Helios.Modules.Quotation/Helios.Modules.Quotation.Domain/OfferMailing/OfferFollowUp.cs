using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.OfferMailing;

/// <summary>Stand des Versands einer Nachfass-Mail.</summary>
/// <remarks>Gespeichert wird der Name; die Reihenfolge der Werte darf sich ändern, ihre Namen nicht.</remarks>
public enum OfferFollowUpStatus
{
    /// <summary>Noch nicht gesendet: neu oder nach einem gescheiterten Versuch, der wiederholt wird.</summary>
    Pending,

    /// <summary>Der Mailserver hat die Mail angenommen.</summary>
    Sent,

    /// <summary>Aufgegeben: alle Versuche gescheitert oder der Versand ist nicht mehr möglich. Von Hand wiederholbar.</summary>
    Failed,
}

/// <summary>Die Mail einer Nachfass-Kopie, wie sie gesendet wird.</summary>
/// <param name="Sender">Absender; leer = der eingetragene Vorgabe-Absender des Servers (Register C-042, vorläufig).</param>
/// <param name="ReplyTo">Antwortadresse (E-Mail des Sachbearbeiters); <c>null</c> ohne.</param>
/// <param name="Recipient">Empfänger: E-Mail der Kontaktperson, sonst der Kundenadresse.</param>
/// <param name="Subject">Betreff: Titel des Textblocks, «, Offerte» und die neue Nummer.</param>
/// <param name="Body">Text als formatierter Text, Platzhalter ersetzt.</param>
/// <param name="AttachmentTemplateId">Druckvorlage des PDF-Anhangs; <c>null</c> ohne Anhang (Register C-043, vorläufig).</param>
public sealed record OfferFollowUpMail(
    string Sender,
    string? ReplyTo,
    string Recipient,
    string Subject,
    string Body,
    Guid? AttachmentTemplateId);

/// <summary>
/// Ausgang und Protokoll des Nachfassens (Tabelle <c>quotation.offer_follow_ups</c>; Entwurf
/// «Offerte» 3.1 und 5.9): je nachgefasster Offerte ein Eintrag mit der Kopie, dem Satz und der
/// Mail, die gesendet wird oder wurde.
/// </summary>
/// <remarks>
/// <para>
/// Kopie, Statuswechsel und dieser Eintrag entstehen in einer Speicherung; gesendet wird danach
/// (F-22). Scheitert der Versand, bleibt der Eintrag «offen» und wird bis <c>MaxAttempts</c> mal
/// wiederholt, danach steht er auf «aufgegeben» und lässt sich von Hand wiederholen. So bleibt keine
/// Kopie ohne Mail und keine Mail ohne Kopie.
/// </para>
/// <para>
/// <see cref="LastError"/> trägt nur die Meldung des Versands; die Meldungen von
/// <c>IMailSender</c> nennen weder Adressen noch Inhalte.
/// </para>
/// </remarks>
public sealed class OfferFollowUp : AuditableEntity<OfferFollowUpId>
{
    public const int NumberMaxLength = Offer.NumberMaxLength + 12;
    public const int LanguageMaxLength = 2;
    public const int AddressMaxLength = 320;
    public const int SubjectMaxLength = 255;
    public const int BodyMaxLength = 200_000;
    public const int MessageMaxLength = 2000;

    private OfferFollowUp(OfferFollowUpId id)
        : base(id)
    {
    }

    private OfferFollowUp()
    {
    }

    /// <summary>Die nachgefasste Offerte (Status 2).</summary>
    public OfferId SourceOfferId { get; private set; }

    /// <summary>Nummer der nachgefassten Offerte zum Zeitpunkt des Nachfassens.</summary>
    public string SourceNumber { get; private set; } = string.Empty;

    /// <summary>Die Nachfass-Kopie mit dem Zusatzrabatt.</summary>
    public OfferId CopyOfferId { get; private set; }

    /// <summary>Nummer der Kopie, z. B. «ZH2026-1001-1».</summary>
    public string CopyNumber { get; private set; } = string.Empty;

    /// <summary>Bereich der Offerte.</summary>
    public Guid DepartmentId { get; private set; }

    /// <summary>Nachfass-Gruppe (Mailtext) und Textblock, aus denen die Mail stammt.</summary>
    public Guid MailTextId { get; private set; }

    public Guid MailTextBlockId { get; private set; }

    /// <summary>Zusatzrabatt in Prozentpunkten (Spalte «Rabatt» der Nachfass-Gruppe).</summary>
    public decimal DiscountPercent { get; private set; }

    /// <summary>Tag des Laufs.</summary>
    public DateOnly RunDate { get; private set; }

    /// <summary>Sprache der Mail (de, fr, it, en).</summary>
    public string Language { get; private set; } = Offer.DefaultLanguage;

    /// <summary>Absender; leer = Vorgabe-Absender des Servers.</summary>
    public string Sender { get; private set; } = string.Empty;

    public string? ReplyTo { get; private set; }

    public string Recipient { get; private set; } = string.Empty;

    public string Subject { get; private set; } = string.Empty;

    /// <summary>Text als formatierter Text.</summary>
    public string Body { get; private set; } = string.Empty;

    /// <summary>Druckvorlage des PDF-Anhangs; <c>null</c> ohne Anhang.</summary>
    public Guid? AttachmentTemplateId { get; private set; }

    public OfferFollowUpStatus Status { get; private set; } = OfferFollowUpStatus.Pending;

    /// <summary>Anzahl Versuche, die Mail zu senden.</summary>
    public int Attempts { get; private set; }

    public DateTimeOffset? LastAttemptAt { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    /// <summary>Meldung des letzten gescheiterten Versuchs; leer ohne.</summary>
    public string LastError { get; private set; } = string.Empty;

    /// <summary>Hinweise beim Anlegen, z. B. Platzhalter ohne Wert; leer ohne.</summary>
    public string Warnings { get; private set; } = string.Empty;

    /// <summary>Noch nicht gesendet (offen oder aufgegeben): ein Versuch von Hand ist möglich.</summary>
    public bool CanSend => Status != OfferFollowUpStatus.Sent;

    /// <summary>Legt den Eintrag an, mit Status «offen» und ohne Versuch.</summary>
    public static OfferFollowUp Create(
        OfferId sourceOfferId,
        string sourceNumber,
        OfferId copyOfferId,
        string copyNumber,
        Guid departmentId,
        Guid mailTextId,
        Guid mailTextBlockId,
        decimal discountPercent,
        DateOnly runDate,
        string language,
        OfferFollowUpMail mail,
        string? warnings)
    {
        ArgumentNullException.ThrowIfNull(mail);
        if (sourceOfferId.IsEmpty || copyOfferId.IsEmpty || sourceOfferId == copyOfferId)
        {
            throw new ArgumentException("Offerte und Nachfass-Kopie müssen gesetzt und verschieden sein.", nameof(copyOfferId));
        }

        if (discountPercent is < 0m or > OfferFollowUpRules.MaximumPercent)
        {
            throw new ArgumentOutOfRangeException(nameof(discountPercent), discountPercent, "Der Satz muss zwischen 0 und 100 Prozent liegen.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(mail.Recipient);
        ArgumentException.ThrowIfNullOrWhiteSpace(mail.Subject);

        return new OfferFollowUp(OfferFollowUpId.New())
        {
            SourceOfferId = sourceOfferId,
            SourceNumber = Required(sourceNumber, NumberMaxLength, nameof(sourceNumber)),
            CopyOfferId = copyOfferId,
            CopyNumber = Required(copyNumber, NumberMaxLength, nameof(copyNumber)),
            DepartmentId = departmentId,
            MailTextId = mailTextId,
            MailTextBlockId = mailTextBlockId,
            DiscountPercent = discountPercent,
            RunDate = runDate,
            Language = Offer.NormalizeLanguage(language) ?? Offer.DefaultLanguage,
            Sender = Optional(mail.Sender, AddressMaxLength, nameof(mail.Sender)),
            ReplyTo = string.IsNullOrWhiteSpace(mail.ReplyTo) ? null : Optional(mail.ReplyTo, AddressMaxLength, nameof(mail.ReplyTo)),
            Recipient = Required(mail.Recipient, AddressMaxLength, nameof(mail.Recipient)),
            Subject = Required(mail.Subject, SubjectMaxLength, nameof(mail.Subject)),
            Body = Optional(mail.Body, BodyMaxLength, nameof(mail.Body)),
            AttachmentTemplateId = mail.AttachmentTemplateId is { } template && template != Guid.Empty ? template : null,
            Warnings = Cut(warnings, MessageMaxLength),
        };
    }

    /// <summary>Die Mail, wie sie gesendet wird.</summary>
    public OfferFollowUpMail ToMail() => new(Sender, ReplyTo, Recipient, Subject, Body, AttachmentTemplateId);

    /// <summary>Der Mailserver hat die Mail angenommen.</summary>
    public void RecordSent(DateTimeOffset at)
    {
        EnsureNotSent();
        Attempts++;
        LastAttemptAt = at;
        SentAt = at;
        LastError = string.Empty;
        Status = OfferFollowUpStatus.Sent;
    }

    /// <summary>
    /// Ein Versuch ist gescheitert. Nach <paramref name="maxAttempts"/> Versuchen oder mit
    /// <paramref name="giveUp"/> (der Versand ist nicht mehr möglich, z. B. Kopie gelöscht) steht der
    /// Eintrag auf «aufgegeben», sonst bleibt er «offen» und wird wiederholt.
    /// </summary>
    public void RecordFailure(DateTimeOffset at, string error, int maxAttempts, bool giveUp = false)
    {
        EnsureNotSent();
        Attempts++;
        LastAttemptAt = at;
        LastError = Cut(string.IsNullOrWhiteSpace(error) ? "Der Versand ist gescheitert." : error, MessageMaxLength);
        Status = giveUp || Attempts >= Math.Max(1, maxAttempts) ? OfferFollowUpStatus.Failed : OfferFollowUpStatus.Pending;
    }

    /// <summary>Wird vom Hintergrunddienst wiederholt: offen und noch nicht alle Versuche verbraucht.</summary>
    public bool IsRetryDue(int maxAttempts) => Status == OfferFollowUpStatus.Pending && Attempts < Math.Max(1, maxAttempts);

    private void EnsureNotSent()
    {
        if (Status == OfferFollowUpStatus.Sent)
        {
            throw new InvalidOperationException("Die Nachfass-Mail ist bereits gesendet.");
        }
    }

    private static string Required(string? value, int maxLength, string name)
    {
        var text = (value ?? string.Empty).Trim();
        ArgumentException.ThrowIfNullOrWhiteSpace(text, name);
        return text.Length <= maxLength
            ? text
            : throw new ArgumentException($"Der Wert ist länger als {maxLength} Zeichen.", name);
    }

    private static string Optional(string? value, int maxLength, string name)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= maxLength
            ? text
            : throw new ArgumentException($"Der Wert ist länger als {maxLength} Zeichen.", name);
    }

    private static string Cut(string? value, int maxLength)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }
}
