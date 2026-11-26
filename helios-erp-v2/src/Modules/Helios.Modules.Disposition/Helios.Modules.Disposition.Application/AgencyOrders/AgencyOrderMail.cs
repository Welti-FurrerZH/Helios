using Helios.Shared.Domain.Text;

namespace Helios.Modules.Disposition.Application.AgencyOrders;

/// <summary>
/// Einstellungen der Bestell-Mail an Agenturen (Abschnitt <c>Helios:Disposition:AgencyOrderMail</c>).
/// Das Modul trägt die Vorgabe ein; der Host kann sie durch gelesene Werte ersetzen.
/// </summary>
/// <remarks>
/// Absender wie bei der Offert-Mail (Register C-042): Vorgabe ist der Vorgabe-Absender des Servers
/// (<c>Helios:Mail:DefaultFrom</c>) mit der Mail-Adresse des Benutzers als Antwortadresse. Das
/// gelingt mit jedem Mailkonto. Mit <see cref="SendAsUser"/> sendet der Server mit der Adresse des
/// Benutzers; das braucht beim Mailkonto das Recht «Senden als» und die Adresse in
/// <c>Helios:Mail:AllowedFrom</c>. Zugangsdaten stehen hier nie.
/// </remarks>
/// <param name="CompanyName">Firma im Betreff («Agenturbestellung &lt;Firma&gt; vom &lt;Datum&gt;»); leer: ohne Firma.</param>
/// <param name="SendAsUser">Absender ist der Benutzer (statt Vorgabe-Absender mit Antwort an ihn).</param>
public sealed record AgencyOrderMailSettings(string CompanyName = "", bool SendAsUser = false)
{
    /// <summary>Konfigurationsabschnitt.</summary>
    public const string SectionName = "Helios:Disposition:AgencyOrderMail";

    /// <summary>Vorgabe: ohne Firma im Betreff, gemeinsamer Absender, Antwort an den Benutzer.</summary>
    public static AgencyOrderMailSettings Default { get; } = new();
}

/// <summary>Absender und Antwortadresse der Bestell-Mail.</summary>
/// <param name="From">Absender; leer = Vorgabe-Absender des Servers.</param>
/// <param name="ReplyTo">Antwortadresse; <c>null</c> ohne.</param>
public sealed record AgencyOrderMailSender(string From, string? ReplyTo);

/// <summary>Der gefüllte Text der Bestell-Mail.</summary>
/// <param name="Html">Das HTML, das gesendet wird.</param>
/// <param name="Unresolved">Platzhalter des Mail-Texts, die sich nicht ersetzen liessen.</param>
/// <param name="UsedFallback">Die Agentur hat keinen Mail-Text; gesendet wird ein fester Satz.</param>
public sealed record AgencyOrderMailBody(string Html, IReadOnlyList<string> Unresolved, bool UsedFallback);

/// <summary>
/// Zusammensetzen der Bestell-Mail (R-42) als reine Funktionen. Empfänger und Text stammen aus den
/// Stammdaten der Agentur (Maske «Agentur Kontakt»), nie aus den Altdaten der Bestellung.
/// </summary>
public static class AgencyOrderMailComposer
{
    /// <summary>Der einzige Platzhalter des Mail-Texts (Original <c>BL:3190</c>): Name des Benutzers, der sendet.</summary>
    public const string ClerkPlaceholder = "Sachbearbeiter";

    /// <summary>MIME-Typ der Anhänge.</summary>
    public const string PdfContentType = "application/pdf";

    /// <summary>Höchstlänge des Betreffs (wie <c>MailMessageRules.MaxSubjectLength</c>).</summary>
    public const int SubjectMaxLength = 255;

    /// <summary>Text der Mail, wenn die Agentur keinen Mail-Text hat.</summary>
    public const string FallbackText = "Die Bestellung liegt als PDF bei.";

    private static readonly char[] _lineBreaks = ['\r', '\n', '\t'];

    /// <summary>
    /// Betreff «Agenturbestellung &lt;Firma&gt; vom &lt;Datum&gt;» (Original mit fest eingetragener
    /// Firma, <c>BL:3187</c>); einzeilig, ohne Firma «Agenturbestellung vom &lt;Datum&gt;».
    /// </summary>
    public static string Subject(string? companyName, DateOnly date)
    {
        var company = string.Join(' ', (companyName ?? string.Empty).Split(_lineBreaks, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var tail = " vom " + AgencyOrderFormat.Date(date);
        var head = company.Length == 0 ? "Agenturbestellung" : "Agenturbestellung " + company;
        var room = SubjectMaxLength - tail.Length;
        return (head.Length <= room ? head : head[..room].TrimEnd()) + tail;
    }

    /// <summary>
    /// Füllt den Mail-Text der Agentur (reiner Text) und macht daraus das HTML der Mail. Der Name des
    /// Benutzers wird als Text eingesetzt und maskiert; ohne Namen entfällt der Platzhalter.
    /// </summary>
    public static AgencyOrderMailBody Body(string? mailText, string? clerkName)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [ClerkPlaceholder] = string.IsNullOrWhiteSpace(clerkName) ? null : clerkName.Trim(),
        };
        var filled = RichTextPlaceholders.FillPlain(mailText, values);
        var isEmpty = string.IsNullOrWhiteSpace(filled.Text);
        var richText = RichText.FromPlainText(isEmpty ? FallbackText : filled.Text.TrimEnd());
        return new AgencyOrderMailBody(HtmlDocument(richText), filled.Unresolved, isEmpty);
    }

    /// <summary>
    /// Absender nach <see cref="AgencyOrderMailSettings"/>: Vorgabe ist der Vorgabe-Absender des
    /// Servers mit Antwort an den Benutzer; mit «als Benutzer senden» ist er der Absender. Ohne
    /// bekannte Mail-Adresse gilt die Vorgabe ohne Antwortadresse.
    /// </summary>
    public static AgencyOrderMailSender Sender(AgencyOrderMailSettings settings, string? userEmail)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var email = string.IsNullOrWhiteSpace(userEmail) ? null : userEmail.Trim();
        return settings.SendAsUser && email is not null
            ? new AgencyOrderMailSender(email, null)
            : new AgencyOrderMailSender(string.Empty, email);
    }

    /// <summary>Die Platzhalter als Text für Meldungen: «[[Firma]], [[Datum]]».</summary>
    public static string Tokens(IEnumerable<string> names) =>
        string.Join(", ", names.Select(name => $"[[{name}]]"));

    /// <summary>
    /// Das HTML, das gesendet wird: der formatierte Text (er ist geprüft und trägt keine Attribute) in
    /// einem schlichten Dokument.
    /// </summary>
    public static string HtmlDocument(string richText) =>
        "<!DOCTYPE html><html lang=\"de\"><head><meta charset=\"utf-8\">"
        + "<style>p{margin:0 0 0.6em 0}ul,ol{margin:0 0 0.6em 0}</style></head>"
        + "<body style=\"font-family:Arial,Helvetica,sans-serif;font-size:10pt;line-height:1.4;white-space:pre-wrap\">"
        + (richText ?? string.Empty)
        + "</body></html>";
}
