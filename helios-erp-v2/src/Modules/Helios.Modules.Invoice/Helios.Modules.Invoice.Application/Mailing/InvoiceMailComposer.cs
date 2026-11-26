using System.Net;
using System.Text.RegularExpressions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Invoice.Application.Mailing;

/// <summary>Absender und Antwortadresse einer Mail der Rechnung.</summary>
/// <param name="From">Absender; leer = Vorgabe-Absender des Servers (<c>Helios:Mail:DefaultFrom</c>).</param>
/// <param name="ReplyTo">Antwortadresse; <c>null</c> ohne.</param>
public sealed record InvoiceMailSender(string From, string? ReplyTo);

/// <summary>Der gefüllte Text einer Mail mit dem, was dabei auffiel.</summary>
/// <param name="Body">Text (formatierter Text).</param>
/// <param name="Unresolved">Marken, die stehen geblieben sind (ohne Wert oder unbekannt); vor dem Senden müssen sie weg.</param>
/// <param name="Split">Marken, die durch Formatierung zerrissen sind und nicht ersetzt werden.</param>
public sealed record InvoiceMailFill(string Body, IReadOnlyList<string> Unresolved, IReadOnlyList<string> Split);

/// <summary>
/// Zusammensetzen der Mail der Rechnung (Entwurf «Rechnung» 5.8) als reine Funktionen: Werte der
/// Marken, Betreff, Text, Absender und das HTML, das gesendet wird.
/// </summary>
/// <remarks>
/// Gefüllt wird in einem Durchgang mit <see cref="RichTextPlaceholders"/>; Werte werden im Text
/// maskiert. Eine Marke ohne Wert bleibt im Vorschlag stehen: Der Dialog meldet sie, der Benutzer
/// ergänzt oder entfernt sie. Eine Mail, in der noch eine Marke steht, geht nicht hinaus (im Original
/// gingen sie wörtlich an den Kunden).
/// </remarks>
public static partial class InvoiceMailComposer
{
    /// <summary>Höchstlänge des Betreffs (wie die Prüfung von <c>IMailSender</c>).</summary>
    public const int SubjectMaxLength = 255;

    /// <summary>MIME-Typ des PDF-Anhangs.</summary>
    public const string PdfContentType = "application/pdf";

    /// <summary>
    /// Die Werte der Marken für die Mail: nur Marken mit Wert. Eine Marke ohne Wert fehlt im
    /// Verzeichnis und bleibt im Text stehen.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> Placeholders(InvoicePrintModel model) =>
        InvoicePlaceholders.Values(model)
            .Where(entry => entry.Value is not null)
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);

    /// <summary>Füllt den Mailtext der Druckvorlage mit den Werten der Rechnung.</summary>
    public static InvoiceMailFill Fill(string? body, InvoicePrintModel model)
    {
        var source = RichText.Sanitize(body);
        if (RichText.IsEmpty(source))
        {
            return new InvoiceMailFill(string.Empty, [], []);
        }

        var whole = RichTextPlaceholders.Find(source).ToHashSet(StringComparer.Ordinal);
        var fill = RichTextPlaceholders.Fill(source, Placeholders(model));
        var split = NamesInPlainText(source).Where(name => !whole.Contains(name)).ToList();
        return new InvoiceMailFill(fill.Text, fill.Unresolved, split);
    }

    /// <summary>Betreff: «Rechnung {Nr}» in der Sprache der Rechnung.</summary>
    public static string Subject(InvoicePrintModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return InvoicePrintComposer.DocumentTitle(model, InvoicePrintLabels.For(model.Language));
    }

    /// <summary>
    /// Absender nach <see cref="InvoiceMailSettings"/> (wie die Offerte, Register C-042): Vorgabe ist
    /// der Vorgabe-Absender des Servers mit Antwort an den Sachbearbeiter. Mit «als Sachbearbeiter
    /// senden» ist er der Absender; ohne bekannte E-Mail gilt wieder die Vorgabe.
    /// </summary>
    public static InvoiceMailSender Sender(InvoiceMailSettings settings, string? clerkEmail)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var clerk = string.IsNullOrWhiteSpace(clerkEmail) ? null : clerkEmail.Trim();
        return settings.SendAsClerk && clerk is not null
            ? new InvoiceMailSender(clerk, null)
            : new InvoiceMailSender(string.Empty, clerk);
    }

    /// <summary>Schreibweise der Absenderart für die Oberfläche: <c>clerk</c> oder <c>shared</c>.</summary>
    public static string SenderMode(InvoiceMailSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.SendAsClerk ? "clerk" : "shared";
    }

    /// <summary>
    /// Die Marken, die in Betreff oder Text noch stehen, auch durch Formatierung zerrissene. Eine
    /// Mail mit solchen geht nicht hinaus.
    /// </summary>
    public static IReadOnlyList<string> RemainingPlaceholders(string? subject, string? body) =>
        NamesInPlainText(RichText.FromPlainText(subject))
            .Concat(NamesInPlainText(body))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>Der Betreff einzeilig: Zeilenumbrüche und Tabulatoren aus der Eingabe werden zu Leerzeichen.</summary>
    public static string SubjectLine(string? subject) =>
        string.Join(' ', (subject ?? string.Empty).Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();

    /// <summary>Die Empfänger ohne Rand, ohne leere und ohne doppelte Einträge (Gross- und Kleinschreibung gleich).</summary>
    public static IReadOnlyList<string> Recipients(IEnumerable<string>? to) =>
        (to ?? [])
            .Select(entry => (entry ?? string.Empty).Trim())
            .Where(entry => entry.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// Das HTML, das gesendet wird: der formatierte Text (er ist geprüft und trägt keine Attribute)
    /// in einem schlichten Dokument. Tabulatoren und mehrere Leerzeichen bleiben wie im Editor
    /// erhalten (<c>docs/druck/formatierte-texte.md</c>, Regel 4).
    /// </summary>
    public static string HtmlDocument(string? body, string? language)
    {
        var lang = InvoicePrintFormat.Language(language);
        return "<!DOCTYPE html><html lang=\"" + WebUtility.HtmlEncode(lang) + "\"><head><meta charset=\"utf-8\">"
            + "<style>p{margin:0 0 0.6em 0}ul,ol{margin:0 0 0.6em 0}</style></head>"
            + "<body style=\"font-family:Arial,Helvetica,sans-serif;font-size:10pt;line-height:1.4;white-space:pre-wrap\">"
            + RichText.Sanitize(body)
            + "</body></html>";
    }

    /// <summary>Namen der Marken im sichtbaren Text, auch wenn Formatierung sie zerreisst.</summary>
    private static List<string> NamesInPlainText(string? richText) =>
        MarkerPattern().Matches(RichText.ToPlainText(richText))
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    [GeneratedRegex(@"\[\[([\p{L}\p{Nd}_]+)\]\]", RegexOptions.CultureInvariant)]
    private static partial Regex MarkerPattern();
}
