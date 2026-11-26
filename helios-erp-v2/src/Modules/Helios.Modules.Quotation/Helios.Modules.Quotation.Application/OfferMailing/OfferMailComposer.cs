using System.Globalization;
using System.Net;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Modules.Quotation.Domain.OfferMailing;

namespace Helios.Modules.Quotation.Application.OfferMailing;

/// <summary>Die Werte der Platzhalter einer Offert- oder Nachfass-Mail, als reiner Text; leer, wo nichts bekannt ist.</summary>
/// <param name="LetterSalutation">Briefanrede der Kontaktperson, sonst der Kundenadresse (<c>[[BriefAnrede]]</c>).</param>
/// <param name="ClerkName">Vor- und Nachname des Sachbearbeiters (<c>[[Sachbearbeiter]]</c>).</param>
/// <param name="ClerkPhone">Telefon direkt des Sachbearbeiters (<c>[[TelDirekt]]</c>).</param>
/// <param name="ClerkEmail">E-Mail des Sachbearbeiters (<c>[[EMail]]</c>).</param>
/// <param name="PaymentTerms">Zahlungskondition der Offerte (<c>[[Zahlungskondition]]</c>).</param>
/// <param name="DiscountPercent">Nur Nachfass-Mail: Zusatzrabatt (<c>[[Rabatt]]</c>); <c>null</c> in der Offert-Mail.</param>
public sealed record OfferMailValues(
    string LetterSalutation,
    string ClerkName,
    string ClerkPhone,
    string ClerkEmail,
    string PaymentTerms,
    decimal? DiscountPercent);

/// <summary>Absender und Antwortadresse einer Mail der Offerte.</summary>
/// <param name="From">Absender; leer = Vorgabe-Absender des Servers (<c>Helios:Mail:DefaultFrom</c>).</param>
/// <param name="ReplyTo">Antwortadresse; <c>null</c> ohne.</param>
public sealed record OfferMailSender(string From, string? ReplyTo);

/// <summary>Ein gefüllter Text der Mail mit dem, was dabei auffiel.</summary>
/// <param name="Subject">Betreff (reiner Text).</param>
/// <param name="Body">Text (formatierter Text).</param>
/// <param name="Unresolved">Platzhalter, die stehen geblieben sind (ohne Wert oder unbekannt).</param>
/// <param name="Split">Platzhalter, die durch Formatierung zerrissen sind und nicht ersetzt werden.</param>
/// <param name="EmptyValues">Bekannte Platzhalter im Text, für die kein Wert vorlag (bei der Nachfass-Mail durch nichts ersetzt).</param>
public sealed record OfferMailText(
    string Subject,
    string Body,
    IReadOnlyList<string> Unresolved,
    IReadOnlyList<string> Split,
    IReadOnlyList<string> EmptyValues);

/// <summary>
/// Zusammensetzen der Mails der Offerte (Entwurf «Offerte» 5.8 und 5.9) als reine Funktionen:
/// Werte der Platzhalter, Betreff, Text, Absender und das HTML, das gesendet wird.
/// </summary>
/// <remarks>
/// Gefüllt wird mit <see cref="MailTextPlaceholders"/> in einem Durchgang; Werte werden im Text
/// maskiert (A-034, F-25). Die Offert-Mail kennt fünf Platzhalter (wie <c>BL:739-743</c>), die
/// Nachfass-Mail dazu <c>[[Rabatt]]</c> und auch <c>[[Zahlungskondition]]</c>, den das Original dort
/// nicht ersetzte (F-25).
/// </remarks>
public static class OfferMailComposer
{
    /// <summary>Höchstlänge des Betreffs (wie <c>MailMessageRules.MaxSubjectLength</c>).</summary>
    public const int SubjectMaxLength = 255;

    /// <summary>MIME-Typ des PDF-Anhangs.</summary>
    public const string PdfContentType = "application/pdf";

    /// <summary>Die Werte aus dem Druckmodell der Offerte (Offert-Mail).</summary>
    public static OfferMailValues FromPrintModel(OfferPrintModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new OfferMailValues(
            model.Recipient?.LetterSalutation ?? string.Empty,
            model.Clerk?.DisplayName ?? string.Empty,
            model.Clerk?.Phone ?? string.Empty,
            model.Clerk?.Email ?? string.Empty,
            model.PaymentTermText,
            null);
    }

    /// <summary>
    /// Die Werte nach Name des Platzhalters. Mit <paramref name="blankMissing"/> = <c>false</c>
    /// (Offert-Mail) fehlt ein Platzhalter ohne Wert im Verzeichnis: Er bleibt im Text stehen, der
    /// Dialog meldet ihn und der Benutzer ergänzt ihn. Mit <c>true</c> (Nachfass-Mail, ohne Benutzer)
    /// steht er mit <c>null</c> darin und wird durch nichts ersetzt. <c>[[Rabatt]]</c> steht nur
    /// darin, wenn ein Satz bekannt ist.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> Placeholders(OfferMailValues values, bool blankMissing)
    {
        ArgumentNullException.ThrowIfNull(values);
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (name, value) in Entries(values))
        {
            var text = value?.Trim() ?? string.Empty;
            if (text.Length > 0)
            {
                result[name] = text;
            }
            else if (blankMissing)
            {
                result[name] = null;
            }
        }

        return result;
    }

    /// <summary>Füllt Titel und Text eines Textblocks (Nachfass-Mail) bzw. nur den Text (Offert-Mail).</summary>
    /// <param name="title">Titel des Textblocks; <c>null</c>, wenn der Betreff fest ist.</param>
    /// <param name="body">Text des Textblocks (formatierter Text).</param>
    /// <param name="values">Die Werte.</param>
    /// <param name="blankMissing">Siehe <see cref="Placeholders"/>.</param>
    public static OfferMailText Fill(string? title, string? body, OfferMailValues values, bool blankMissing)
    {
        var placeholders = Placeholders(values, blankMissing);
        var filledTitle = MailTextPlaceholders.FillTitle(title, placeholders);
        var filledBody = MailTextPlaceholders.FillBody(body, placeholders);

        var used = MailTextPlaceholders.FindInTitle(title).Concat(MailTextPlaceholders.FindInBody(body)).ToHashSet(StringComparer.Ordinal);
        var empty = placeholders
            .Where(entry => entry.Value is null && used.Contains(entry.Key))
            .Select(entry => entry.Key)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        return new OfferMailText(
            filledTitle.Text,
            filledBody.Text,
            filledTitle.Unresolved.Concat(filledBody.Unresolved).Distinct(StringComparer.Ordinal).ToList(),
            filledBody.Split,
            empty);
    }

    /// <summary>Betreff der Offert-Mail: «Offerte {Nummer}» in der Sprache der Offerte (Original fest deutsch, <c>BL:723-755</c>).</summary>
    public static string QuotationSubject(string number, string? language) =>
        string.Format(CultureInfo.InvariantCulture, OfferPrintLabels.For(language).DocumentTitle, (number ?? string.Empty).Trim());

    /// <summary>
    /// Betreff der Nachfass-Mail: Titel des Textblocks, «, » und «Offerte {neue Nummer}»; ohne Titel
    /// nur «Offerte {Nummer}» (Original <c>BLX:1052</c>). Zu lang wird der Titel gekürzt, nie die Nummer.
    /// </summary>
    public static string FollowUpSubject(string? filledTitle, string number, string? language)
    {
        var tail = QuotationSubject(number, language);
        var title = (filledTitle ?? string.Empty).Trim();
        if (title.Length == 0)
        {
            return tail;
        }

        var room = SubjectMaxLength - tail.Length - 2;
        if (room <= 0)
        {
            return tail.Length <= SubjectMaxLength ? tail : tail[..SubjectMaxLength];
        }

        return (title.Length <= room ? title : title[..room].TrimEnd()) + ", " + tail;
    }

    /// <summary>
    /// Absender nach <see cref="OfferMailSettings"/> (Register C-042): vorsichtige Vorgabe ist der
    /// Vorgabe-Absender des Servers mit Antwort an den Sachbearbeiter. Mit «als Sachbearbeiter senden»
    /// ist er der Absender; ohne bekannte E-Mail gilt wieder die Vorgabe.
    /// </summary>
    public static OfferMailSender Sender(OfferMailSettings settings, string? clerkEmail)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var clerk = string.IsNullOrWhiteSpace(clerkEmail) ? null : clerkEmail.Trim();
        return settings.SendAsClerk && clerk is not null
            ? new OfferMailSender(clerk, null)
            : new OfferMailSender(string.Empty, clerk);
    }

    /// <summary>
    /// Die Platzhalter, die in Betreff oder Text noch stehen. Eine Mail mit solchen geht nicht hinaus:
    /// Im Original gingen sie wörtlich an den Kunden (A-034).
    /// </summary>
    public static IReadOnlyList<string> RemainingPlaceholders(string? subject, string? body) =>
        MailTextPlaceholders.FindInTitle(subject)
            .Concat(MailTextPlaceholders.FindInBody(body))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>Die Platzhalter als Text für Meldungen: «[[TelDirekt]], [[EMail]]».</summary>
    public static string Tokens(IEnumerable<string> names) =>
        string.Join(", ", names.Select(MailTextPlaceholders.TokenOf));

    /// <summary>
    /// Das HTML, das gesendet wird: der formatierte Text (er ist geprüft und trägt keine Attribute)
    /// in einem schlichten Dokument. Tabulatoren und mehrere Leerzeichen bleiben wie im Editor
    /// erhalten (<c>white-space: pre-wrap</c>, <c>docs/druck/formatierte-texte.md</c> Regel 4).
    /// </summary>
    public static string HtmlDocument(string body, string? language)
    {
        var lang = OfferPrintFormat.Language(language);
        return "<!DOCTYPE html><html lang=\"" + WebUtility.HtmlEncode(lang) + "\"><head><meta charset=\"utf-8\">"
            + "<style>p{margin:0 0 0.6em 0}ul,ol{margin:0 0 0.6em 0}</style></head>"
            + "<body style=\"font-family:Arial,Helvetica,sans-serif;font-size:10pt;line-height:1.4;white-space:pre-wrap\">"
            + (body ?? string.Empty)
            + "</body></html>";
    }

    private static IEnumerable<(string Name, string? Value)> Entries(OfferMailValues values)
    {
        yield return (MailTextPlaceholders.LetterSalutation, values.LetterSalutation);
        yield return (MailTextPlaceholders.ClerkName, values.ClerkName);
        yield return (MailTextPlaceholders.DirectPhone, values.ClerkPhone);
        yield return (MailTextPlaceholders.Email, values.ClerkEmail);
        yield return (MailTextPlaceholders.PaymentTerms, values.PaymentTerms);
        if (values.DiscountPercent is { } rate)
        {
            yield return (MailTextPlaceholders.Discount, OfferFollowUpRules.FormatRate(rate));
        }
    }
}
