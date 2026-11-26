using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Invoice.Domain.Invoices;

/// <summary>
/// Namen der Regeln, die das Aggregat selbst durchsetzt (<see cref="BusinessRuleViolationException.Rule"/>).
/// Die Anwendungsschicht bildet sie auf Fehler ab (<c>InvoiceErrors</c>).
/// </summary>
public static class InvoiceRules
{
    /// <summary>R-70: Nur ein Entwurf (Status 35) ist änderbar.</summary>
    public const string NotEditable = "invoice.invoice.not_editable";

    /// <summary>R-70, R-78: Nur ein Entwurf ist löschbar.</summary>
    public const string NotDeletable = "invoice.invoice.not_deletable";

    /// <summary>R-74: ohne Position nicht abschliessbar.</summary>
    public const string NoLines = "invoice.invoice.no_lines";

    /// <summary>R-74: Position ohne Kontonummer.</summary>
    public const string LineWithoutAccount = "invoice.invoice.line_without_account";

    /// <summary>R-74: Position ohne MwSt.-Code.</summary>
    public const string LineWithoutVatCode = "invoice.invoice.line_without_vat_code";

    /// <summary>R-43, R-74: Position mit einem MwSt.-Code, für den am Stichtag kein Satz gilt.</summary>
    public const string LineWithoutVatRate = "invoice.invoice.line_without_vat_rate";

    /// <summary>R-60: Rechnungsnummer fehlt oder ist nicht grösser als 0.</summary>
    public const string NumberInvalid = "invoice.invoice.number_invalid";

    /// <summary>R-62, R-64, R-74: Zahlungsreferenz ungültig.</summary>
    public const string PaymentReferenceInvalid = "invoice.invoice.payment_reference_invalid";

    /// <summary>R-76: Eine Gutschrift erhält keinen Zahlteil.</summary>
    public const string CreditNoteWithoutSlip = "invoice.invoice.credit_note_without_payment_slip";

    /// <summary>
    /// R-61, R-74 (F-19, F-20): Die Angaben des fälligen QR-Zahlteils verletzen die Norm (zu lange
    /// Angabe, nicht erlaubtes Zeichen, Pflichtangabe fehlt, Referenz passt nicht). Sie werden vor dem
    /// Abschliessen gemeldet und nie still gekürzt.
    /// </summary>
    public const string PaymentSlipInvalid = "invoice.invoice.payment_slip_invalid";

    /// <summary>Die Beträge passen nicht zu den Positionen (Schlüssel fehlt oder doppelt).</summary>
    public const string AmountsMismatch = "invoice.invoice.amounts_mismatch";

    /// <summary>Dieselbe Position (Id) steht zweimal in der Liste.</summary>
    public const string DuplicateLine = "invoice.invoice.duplicate_line";

    /// <summary>R-52: Akonto-Abzug ungültig (eigene Rechnung, doppelt oder negativ).</summary>
    public const string AdvanceDeductionInvalid = "invoice.invoice.advance_deduction_invalid";

    /// <summary>R-51: Akonto negativ.</summary>
    public const string AdvanceNegative = "invoice.invoice.advance_negative";

    /// <summary>Pflichtfeld des Kopfs fehlt (R-71); der Name des Felds folgt nach dem Punkt.</summary>
    public const string RequiredPrefix = "invoice.invoice.required.";

    /// <summary>4.13: Die Rechnung hat keinen Übergabesatz (Entwurf, übernommen oder Übergabe ausgeschaltet).</summary>
    public const string LedgerNotQueued = "invoice.ledger.not_queued";

    /// <summary>4.13: Der Übergabesatz ist bereits bestätigt; nur ein Administrator stellt ihn erneut ein.</summary>
    public const string LedgerAlreadyExported = "invoice.ledger.already_exported";

    /// <summary>Text eines Felds ist zu lang.</summary>
    public const string TextTooLong = "invoice.invoice.text_too_long";

    /// <summary>Zahl ausserhalb des zulässigen Bereichs.</summary>
    public const string ValueOutOfRange = "invoice.invoice.value_out_of_range";

    /// <summary>Lauf der Serie ist abgeschlossen.</summary>
    public const string SeriesRunFinalized = "invoice.series.run_finalized";

    internal static BusinessRuleViolationException Violation(string rule, string message) => new(rule, message);
}
