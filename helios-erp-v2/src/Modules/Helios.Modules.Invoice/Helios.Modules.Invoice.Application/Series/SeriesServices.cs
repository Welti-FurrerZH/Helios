using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Invoice.Application.Series;

// ---------------------------------------------------------------------------
// Serienfakturierung: Nähte zu Einzelrechnung, Druck und Mail; Fehler
// ---------------------------------------------------------------------------

/// <summary>
/// Was die Serie von der Einzelrechnung (Paket R2) und von Druck und Mail (Paket R4) braucht. Die
/// Serie erzeugt, rechnet und schliesst keine Rechnung selbst: Jede Rechnung des Laufs geht für sich
/// durch dieselben Dienste wie eine Rechnung der Maske «Rechnung» (R-82, R-84, R-85, R-88).
/// </summary>
public interface ISeriesInvoiceActions
{
    /// <summary>Eine gespeicherte Rechnung, wie die Maske «Rechnung» sie zeigt; <c>null</c>, wenn es sie nicht (mehr) gibt.</summary>
    Task<InvoiceDto?> LoadAsync(Guid invoiceId, CancellationToken ct);

    /// <summary>Die Rechnung trägt im Journal bereits einen Eintrag «gemailt».</summary>
    Task<bool> WasMailedAsync(Guid invoiceId, CancellationToken ct);

    /// <summary>Rechnet eine Rechnung mit dem Rechenkern der Rechnung (Entwurf 5.3); speichert nichts.</summary>
    Task<Result<InvoiceCalculationDto>> CalculateAsync(InvoiceCalculationInput input, CancellationToken ct);

    /// <summary>
    /// Speichert eine Rechnung des Laufs als Entwurf mit dem Kennzeichen «Serie» und dem Lauf (Entwurf
    /// 5.4) und schreibt sie sofort fest: Was dieser Aufruf gespeichert hat, bleibt gespeichert, auch
    /// wenn die nächste Rechnung des Laufs scheitert.
    /// </summary>
    Task<Result<InvoiceSavedDto>> SaveDraftAsync(SeriesDraft draft, CancellationToken ct);

    /// <summary>Schliesst eine Rechnung ab (Entwurf 5.5); auf eine bereits definitive Rechnung angewendet ohne Schaden.</summary>
    Task<Result<InvoiceFinalizedDto>> FinalizeAsync(Guid invoiceId, CancellationToken ct);

    /// <summary>Ein PDF mit allen genannten Rechnungen, jede auf neuer Seite mit eigenem Zahlteil (Paket R4).</summary>
    Task<Result<InvoicePdf>> BuildPdfAsync(IReadOnlyList<Guid> invoiceIds, bool asCopy, CancellationToken ct);

    /// <summary>
    /// Hält im Journal der Rechnung «gedruckt» fest, wie beim Druck einer einzelnen Rechnung (Paket R4:
    /// nur definitive Rechnungen, je Benutzer einmal am Tag). <c>true</c>, wenn ein Eintrag entstand.
    /// </summary>
    Task<Result<bool>> RecordPrintedAsync(Guid invoiceId, bool asCopy, CancellationToken ct);

    /// <summary>
    /// Mailt eine definitive Rechnung mit ihrem PDF an den Empfänger des Mailvorschlags (Entwurf 5.8).
    /// Ohne Empfänger mit E-Mail-Adresse ist das Ergebnis <see cref="SeriesMailDelivery.NoAddress"/>.
    /// </summary>
    Task<Result<SeriesMailDelivery>> MailAsync(Guid invoiceId, CancellationToken ct);
}

/// <summary>Eine Rechnung des Laufs, wie sie gespeichert werden soll.</summary>
/// <param name="InvoiceId">Vorgegebene Id der neuen Rechnung: Sie steht schon in der Zeile des Laufs, bevor gespeichert wird.</param>
/// <param name="SeriesRunId">Lauf, zu dem die Rechnung gehört.</param>
public sealed record SeriesDraft(
    Guid InvoiceId,
    Guid SeriesRunId,
    InvoiceHeaderInput Header,
    IReadOnlyList<InvoiceLineInput> Lines);

/// <summary>Ausgang des Mailens einer Rechnung.</summary>
/// <param name="Recipients">Empfänger; leer, wenn keine Adresse bekannt ist.</param>
public sealed record SeriesMailDelivery(IReadOnlyList<string> Recipients)
{
    public static SeriesMailDelivery NoAddress { get; } = new([]);

    public bool WasSent => Recipients.Count > 0;
}

/// <summary>
/// Schreibt den Stand des Laufs fest, nach jeder Rechnung für sich: Bricht ein Lauf ab, steht in der
/// Datenbank, was bis dahin geschehen ist, und der Lauf lässt sich fortsetzen (R-84, R-85).
/// </summary>
public interface ISeriesRunCheckpoint
{
    /// <summary>Speichert die offenen Änderungen; ein Fehler dabei ist ein Ergebnis, keine Ausnahme.</summary>
    Task<Result> CommitAsync(CancellationToken ct);
}

/// <summary>Fehler der Serienfakturierung.</summary>
public static class SeriesErrors
{
    /// <summary>Kurzname des Ports zum Mietkonto (Muster <c>integration.&lt;port&gt;.unavailable</c>).</summary>
    public const string RentSourcePort = "invoice_rent_source";

    public const string RunFinalizedRule = "invoice.series.run_finalized";
    public const string DossierLockedRule = "invoice.series.dossier_locked";
    public const string NothingSelectedRule = "invoice.series.nothing_selected";
    public const string NothingSavedRule = "invoice.series.nothing_saved";
    public const string NothingToPrintRule = "invoice.series.nothing_to_print";
    public const string RunMismatchRule = "invoice.series.run_mismatch";
    public const string NoOpenRentItemsRule = "invoice.series.no_open_rent_items";
    public const string CheckpointFailedRule = "invoice.series.checkpoint_failed";
    public const string PrintPartOutOfRangeRule = "invoice.series.print_part_out_of_range";

    /// <summary>Code des Konflikts, wenn sich die Auswahl des Sammeldrucks zwischen zwei Teilen geändert hat (Befund serie/B6).</summary>
    public const string PrintChangedCode = "invoice.series.print_changed";

    public const string NoOpenRentItemsMessage = "Für diesen Auftrag gibt es bis zum Periodenende keine offenen Mietpositionen mehr.";

    /// <summary>R-86 beim Speichern: Eine Periode steht inzwischen auf einer anderen Rechnung (gleichzeitiger Lauf oder Einzelrechnung).</summary>
    public const string PeriodsAlreadyBilledMessage =
        "Eine Mietperiode dieses Auftrags steht inzwischen auf einer anderen Rechnung (gleichzeitiger Lauf oder Einzelrechnung). Bitte den Vorschlag neu laden.";

    /// <summary>Die Positionen des Auftrags liessen sich nicht lesen: Ohne sie fehlen Preis, Rabatt und Gebühren (Befund serie/B1).</summary>
    public const string OrderPositionsFailedMessage =
        "Die Positionen des Auftrags liessen sich nicht lesen: Preis, Rabatt und Gebühren fehlen. Bitte den Vorschlag neu laden.";

    /// <summary>Hinweis, solange der Auftrag seine Positionen der Serie nicht ohne Statusfilter liefert.</summary>
    public const string OrderPositionsUnavailableWarning =
        "Die Positionen des Auftrags sind für die Serie nicht angeschlossen: Preise kommen nur aus noch nicht fakturierten Auftragspositionen, sonst aus der Preisliste; die Gebühren des Auftrags fehlen.";

    public static NotFoundError RunNotFound(Guid id) => new("Serienlauf", id);

    public static NotFoundError DossierNotFound(Guid id) => new("Dossier", id);

    public static BusinessRuleError RunFinalized() =>
        Rule(RunFinalizedRule, "Der Lauf ist abgeschlossen: Alle seine Rechnungen sind definitiv.");

    public static BusinessRuleError DossierLocked() =>
        Rule(DossierLockedRule, "Kein gültiges oder aktives Gutschrifts-Dossier!");

    public static BusinessRuleError NothingSelected() =>
        Rule(NothingSelectedRule, "Es ist keine Rechnung angekreuzt.");

    public static BusinessRuleError NothingSaved() =>
        Rule(NothingSavedRule, "Der Lauf hat keine gespeicherte Rechnung, die sich abschliessen lässt.");

    public static BusinessRuleError NothingToPrint() =>
        Rule(NothingToPrintRule, "Der Lauf hat keine definitive Rechnung für diese Ausgabe.");

    public static BusinessRuleError RunMismatch() =>
        Rule(RunMismatchRule, "Der Lauf gehört zu einem anderen Dossier oder Periodenende.");

    public static ConflictError RunChanged() =>
        new("Der Lauf wurde inzwischen geändert. Bitte neu laden.");

    public static BusinessRuleError NoOpenRentItems() =>
        Rule(NoOpenRentItemsRule, NoOpenRentItemsMessage);

    public static BusinessRuleError NoFinalInvoice() =>
        Rule(NothingToPrintRule, "Der Lauf hat keine definitive Rechnung.");

    /// <summary>Der Stand des Laufs liess sich nicht festschreiben (technischer Fehler beim Speichern).</summary>
    public static BusinessRuleError CheckpointFailed() =>
        Rule(CheckpointFailedRule, "Der Stand des Laufs konnte nicht gespeichert werden. Bitte den Lauf neu laden und fortsetzen.");

    /// <summary>Der verlangte Teil des Sammeldrucks besteht nicht.</summary>
    public static BusinessRuleError PrintPartOutOfRange(int part, int partCount) =>
        Rule(PrintPartOutOfRangeRule, $"Den Teil {part} gibt es nicht: Der Sammeldruck hat {partCount} Teil(e).");

    /// <summary>
    /// Die Auswahl des Sammeldrucks ist nicht mehr die, aus der die schon gedruckten Teile stammen
    /// (Befund serie/B6): Die Grenzen der Teile haben sich verschoben. Die Oberfläche verwirft die
    /// gedruckten Teile und verlangt den Druck ab Teil 1.
    /// </summary>
    public static ConflictError PrintSelectionChanged(int invoiceCount, int partCount)
    {
        var error = new ConflictError(
            PrintChangedCode,
            $"Die Rechnungen des Sammeldrucks haben sich seit dem ersten Teil geändert (jetzt {invoiceCount} Rechnung(en) in {partCount} Teil(en)). Bitte ab Teil 1 neu drucken.");
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, PrintChangedCode);
        return error;
    }

    /// <summary>
    /// Der Sammeldruck gibt Rechnungen aus und vermerkt den Druck in ihrem Journal; beides verlangt wie
    /// beim Druck einer einzelnen Rechnung das Recht der Maske «Rechnung» (Befund D-serie, Nachprüfung 5).
    /// </summary>
    public static ForbiddenError InvoiceViewMissing()
    {
        var error = new ForbiddenError(
            $"Der Sammeldruck verlangt zusätzlich das Recht «Rechnung lesen» ({InvoicePermissions.View}). Bitte die Berechtigung beim Administrator anfragen.");
        error.WithMetadata("permission", InvoicePermissions.View);
        return error;
    }

    /// <summary>
    /// Speichern und Abschliessen einer Serie gehen durch die Dienste der Rechnung (R-84, R-85) und
    /// verlangen darum auch deren Recht; die Serie prüft es, bevor ein Lauf entsteht (Befund ablauf/B8).
    /// </summary>
    /// <param name="action">Was verlangt wurde, etwa «speichern und abschliessen» oder «mailen».</param>
    public static ForbiddenError InvoiceEditMissing(string action = "speichern und abschliessen")
    {
        var error = new ForbiddenError(
            $"Serienrechnungen {action} verlangt zusätzlich das Recht «Rechnung bearbeiten» ({InvoicePermissions.Edit}). Bitte die Berechtigung beim Administrator anfragen.");
        error.WithMetadata("permission", InvoicePermissions.Edit);
        return error;
    }

    private static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }
}
