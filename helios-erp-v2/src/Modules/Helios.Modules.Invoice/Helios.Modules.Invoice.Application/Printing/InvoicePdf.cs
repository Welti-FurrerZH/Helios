using FluentResults;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Invoice.Application.Printing;

/// <summary>Das PDF einer Rechnung (Entwurf «Rechnung» 8.4).</summary>
/// <param name="Content">Die Bytes der PDF-Datei.</param>
/// <param name="FileName">Dateiname nach R-95, z. B. «Rechnung-1256965.pdf».</param>
/// <param name="PageCount">Anzahl Seiten; 0, wenn sie nicht bekannt ist (PDF aus der Ablage).</param>
/// <param name="Warnings">Hinweise: was beim Lesen fehlte, nicht ersetzte Marken, fehlender Zahlteil.</param>
public sealed record InvoicePdf(byte[] Content, string FileName, int PageCount, IReadOnlyList<string> Warnings)
{
    /// <summary>
    /// Das Drucklayout konnte nicht gelesen werden oder ist nicht angeschlossen: Das PDF erscheint ohne
    /// Briefkopf (Logo, Firma, Adresse) und ist kein vollständiger Beleg; es wird nicht abgelegt
    /// (zahlteil/B5). Fehlt nur ein eingerichtetes Layout (eingebaute Vorgabe), ist das kein Mangel.
    /// </summary>
    public bool IsWithoutLayout { get; init; }

    /// <summary>Nur Grösse und Seitenzahl: Der Inhalt gehört in kein Protokoll.</summary>
    public override string ToString() => $"{nameof(InvoicePdf)} {{ Bytes = {Content?.Length ?? 0}, Seiten = {PageCount} }}";
}

/// <summary>
/// Erzeugt das PDF einer Rechnung (benutzt von der Vorschau, vom Abschliessen – Entwurf 5.5,
/// Schritt 5 –, von der Mail und vom Sammeldruck der Serie). Prüft keine Rechte und hat keine
/// Nebenwirkung: kein Journal, keine Ablage. Beides tun die aufrufende Abfrage oder der Befehl
/// (<see cref="IInvoicePdfArchive"/>).
/// </summary>
public interface IInvoicePdfBuilder
{
    /// <summary>
    /// Erzeugt das PDF neu aus der gespeicherten Rechnung; bei einer definitiven Rechnung aus ihren
    /// Momentaufnahmen (Entwurf 3.6), nicht aus den heutigen Stammdaten.
    /// </summary>
    /// <param name="id">Die Rechnung.</param>
    /// <param name="templateId">Druckvorlage; <c>null</c> = ohne Vorlage (Drucklayout des Bereichs).</param>
    /// <param name="asCopy">Zusatz «Kopie» im Titel (R-94); beim Entwurf ohne Wirkung.</param>
    /// <param name="ct">Abbruchsignal.</param>
    /// <returns>
    /// Das PDF; <c>NotFoundError</c> ohne Rechnung oder Vorlage, <c>BusinessRuleError</c>, wenn die
    /// Vorlage nicht für Rechnungen bestimmt ist oder das Dokument sich nicht darstellen lässt.
    /// </returns>
    Task<Result<InvoicePdf>> BuildAsync(Guid id, Guid? templateId, bool asCopy, CancellationToken ct);

    /// <summary>
    /// Sammeldruck: ein PDF mit allen Rechnungen in der Reihenfolge von <paramref name="ids"/>, jede
    /// beginnt auf einer neuen Seite. Ohne Druckvorlage (Drucklayout des Bereichs der ersten
    /// Rechnung). Gelesen wird gebündelt; höchstens <see cref="InvoicePrintLimits.MaxBatch"/> Rechnungen.
    /// </summary>
    /// <returns>Das PDF; <c>NotFoundError</c>, wenn eine der Rechnungen fehlt.</returns>
    Task<Result<InvoicePdf>> BuildManyAsync(IReadOnlyList<Guid> ids, bool asCopy, CancellationToken ct);
}

/// <summary>
/// Das PDF einer definitiven Rechnung in der Dokumentablage (Entwurf 5.8, «Ablage»): Das beim
/// Abschliessen erzeugte PDF ist der Beleg; spätere Drucke liefern dieses PDF, «Kopie» erzeugt neu.
/// </summary>
public interface IInvoicePdfArchive
{
    /// <summary>
    /// Das PDF der Rechnung für Druck und Mail: bei einer definitiven Rechnung ohne «Kopie» das
    /// abgelegte PDF; fehlt es, wird es erzeugt und abgelegt (scheitert die Ablage, bleibt es bei einem
    /// Hinweis). Entwurf und Kopie werden immer neu erzeugt und nie abgelegt. Ein PDF ohne lesbares
    /// Drucklayout (<see cref="InvoicePdf.IsWithoutLayout"/>) wird geliefert, aber nicht abgelegt; die
    /// Ablage holt der nächste Druck nach, sobald das Layout lesbar ist. Der Beleg entsteht immer ohne
    /// Druckvorlage (wie beim Abschliessen); <paramref name="templateId"/> gilt nur für eine Kopie und den Entwurf.
    /// </summary>
    Task<Result<InvoicePdf>> GetAsync(Guid id, Guid? templateId, bool asCopy, CancellationToken ct);

    /// <summary>
    /// Erzeugt das PDF der definitiven Rechnung und legt es ab, sofern noch keines abgelegt ist
    /// (für das Abschliessen, Entwurf 5.5 Schritt 5; wiederholbar).
    /// </summary>
    /// <returns>
    /// Das abgelegte PDF; ein Fehler der Ablage ist ein Fehler des Ergebnisses (beim Abschliessen eine Warnung).
    /// Ist das Drucklayout nicht lesbar, das nicht abgelegte PDF mit dem Hinweis
    /// <see cref="InvoicePdfArchive.NotArchivedWithoutLayoutWarning"/>.
    /// </returns>
    Task<Result<InvoicePdf>> EnsureArchivedAsync(Guid id, CancellationToken ct);
}

/// <summary>Grenzen des Drucks der Rechnung.</summary>
public static class InvoicePrintLimits
{
    /// <summary>Höchstzahl der Rechnungen eines Sammeldrucks (wie die gebündelten Abfragen: 200 Ids je Aufruf).</summary>
    public const int MaxBatch = 200;
}

/// <summary>Fehler des Drucks der Rechnung.</summary>
public static class InvoicePrintErrors
{
    /// <summary>Regelname: Die Vorlage gehört zu einem anderen Dokument.</summary>
    public const string TemplateUsageRule = "invoice.print.template_usage";

    /// <summary>Regelname: Das Dokument lässt sich nicht darstellen.</summary>
    public const string NotPrintableRule = "invoice.print.not_printable";

    /// <summary>Regelname: zu viele Rechnungen für einen Sammeldruck.</summary>
    public const string BatchTooLargeRule = "invoice.print.batch_too_large";

    /// <summary>Regelname: Abgelegt und gemailt wird nur die definitive Rechnung.</summary>
    public const string NotFinalRule = "invoice.print.not_final";

    public static NotFoundError InvoiceNotFound(Guid id) => new("Rechnung", id);

    public static BusinessRuleError TemplateNotForInvoices(string templateName) =>
        Rule(TemplateUsageRule, $"Die Druckvorlage «{templateName}» ist nicht für Rechnungen bestimmt.");

    public static BusinessRuleError NotPrintable(string message) =>
        Rule(NotPrintableRule, $"Das PDF lässt sich nicht erstellen: {message}");

    public static BusinessRuleError BatchTooLarge(int count) =>
        Rule(BatchTooLargeRule, $"Ein Sammeldruck fasst höchstens {InvoicePrintLimits.MaxBatch} Rechnungen (verlangt: {count}).");

    public static BusinessRuleError NotFinal() =>
        Rule(NotFinalRule, "Abgelegt und gemailt wird erst die definitive Rechnung (Status «transferiert»); eine übernommene Rechnung bleibt im Altsystem belegt.");

    private static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }
}
