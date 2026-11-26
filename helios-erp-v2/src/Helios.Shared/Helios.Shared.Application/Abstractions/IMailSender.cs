using FluentResults;

namespace Helios.Shared.Application.Abstractions;

/// <summary>
/// Versendet Mails im Namen von Helios (Geschäftskern-Vertrag, Vorarbeit V-08). Im Betrieb
/// sendet die Umsetzung über SMTP; ohne eingetragenen Mailserver hält eine Ersatz-Umsetzung nur
/// fest, dass gesendet würde.
/// </summary>
/// <remarks>
/// Vor dem Senden prüft jede Umsetzung die Mail: mindestens ein Empfänger, gültige Adressen,
/// erlaubter Absender, keine Zeilenumbrüche in Betreff und Adressen, begrenzte Grösse der
/// Anhänge, bereinigte Dateinamen. Was nicht passt, kommt als fehlgeschlagenes
/// <see cref="Result"/> zurück, ebenso ein Fehler des Mailservers. Eine Ausnahme gibt es nur beim
/// Abbruch über das <see cref="CancellationToken"/>. Fehlermeldungen und Protokoll nennen weder
/// Adressen noch Betreff, Text oder Anhänge.
/// </remarks>
public interface IMailSender
{
    /// <summary>Prüft eine Mail und sendet sie.</summary>
    /// <param name="message">Die Mail.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>
    /// Erfolg, wenn der Mailserver die Mail angenommen hat (in der Entwicklung: wenn sie
    /// festgehalten ist); sonst die Fehler der Prüfung oder des Versands.
    /// </returns>
    Task<Result> SendAsync(MailMessage message, CancellationToken cancellationToken);
}

/// <summary>Eine Mail mit HTML-Text.</summary>
/// <param name="From">
/// Absender. Leer: der eingetragene Vorgabe-Absender. Sonst muss die Adresse zu den erlaubten
/// Absendern gehören.
/// </param>
/// <param name="ReplyTo">Antwortadresse; <c>null</c> oder leer, wenn Antworten an den Absender gehen.</param>
/// <param name="To">
/// Empfänger, mindestens einer. Je Eintrag genau eine Adresse, wahlweise mit Namen
/// (<c>Anna Muster &lt;anna@example.ch&gt;</c>).
/// </param>
/// <param name="Subject">Betreff, einzeilig.</param>
/// <param name="HtmlBody">Text als HTML.</param>
/// <param name="Attachments">Anhänge; leer, wenn es keine gibt.</param>
public sealed record MailMessage(
    string From,
    string? ReplyTo,
    IReadOnlyList<string> To,
    string Subject,
    string HtmlBody,
    IReadOnlyList<MailAttachment> Attachments)
{
    /// <summary>Nur Anzahlen: Adressen, Betreff, Text und Anhänge gehören in kein Protokoll.</summary>
    /// <returns>Die Beschreibung ohne Inhalte.</returns>
    public override string ToString() =>
        $"{nameof(MailMessage)} {{ Empfänger = {To?.Count ?? 0}, Anhänge = {Attachments?.Count ?? 0} }}";
}

/// <summary>Anhang einer Mail.</summary>
/// <param name="FileName">
/// Dateiname, wie ihn der Empfänger sieht. Vor dem Senden wird er bereinigt: ohne Pfad, ohne
/// Steuerzeichen und ohne Zeichen, die in Dateinamen unzulässig sind.
/// </param>
/// <param name="ContentType">MIME-Typ, zum Beispiel <c>application/pdf</c>; leer: <c>application/octet-stream</c>.</param>
/// <param name="Content">Inhalt der Datei.</param>
public sealed record MailAttachment(string FileName, string ContentType, byte[] Content)
{
    /// <summary>Nur die Grösse: Name und Inhalt gehören in kein Protokoll.</summary>
    /// <returns>Die Beschreibung ohne Inhalte.</returns>
    public override string ToString() => $"{nameof(MailAttachment)} {{ Bytes = {Content?.Length ?? 0} }}";
}
