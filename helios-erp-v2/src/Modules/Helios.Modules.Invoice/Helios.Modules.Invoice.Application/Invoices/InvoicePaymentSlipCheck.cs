using FluentResults;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>
/// Prüfung des künftigen QR-Zahlteils vor dem Abschliessen (Abstimmung mit Paket R3). Aus den
/// Momentaufnahmen entsteht der Zahlteil wie im Druck (Paket R4,
/// <c>InvoicePrintModelLoader.PaymentSlip</c>: dieselben Felder, dieselbe Schreibweise der Zeichen);
/// <see cref="PrintPaymentSlipRules.Validate"/> prüft ihn. Eine Rechnung mit mangelhaftem Zahlteil
/// (zu lange Felder, Zahlungspflichtiger ohne Namen, ungültige IBAN oder Referenz) wird nicht
/// abgeschlossen: Sie wäre danach unveränderlich und liesse sich nur noch mit einer Gutschrift
/// berichtigen. Die Prüfung ist bewusst strenger als der Druck, der überlange Angaben kürzt und einen
/// Zahlungspflichtigen ohne Namen weglässt.
/// </summary>
internal static class InvoicePaymentSlipCheck
{
    /// <summary>Metadaten des Fehlers: der Befund der Prüfung im Wortlaut von <see cref="PrintPaymentSlipRules"/>.</summary>
    public const string FindingMetadataKey = "finding";

    /// <summary>
    /// Der Zahlteil der abzuschliessenden Rechnung; <c>null</c>, wenn sie keinen erhält (R-61: nur eine
    /// Rechnung, keine Gutschrift, mit Art «QR», Konto, Zahlbetrag grösser als 0 und Währung CHF oder EUR).
    /// </summary>
    public static PrintPaymentSlip? Build(
        InvoiceKind kind,
        PaymentSlipKind slipKind,
        InvoiceDebtorSnapshot debtor,
        InvoicePaymentSnapshot payment)
    {
        ArgumentNullException.ThrowIfNull(debtor);
        ArgumentNullException.ThrowIfNull(payment);

        var currency = (payment.CurrencyIsoCode ?? string.Empty).Trim().ToUpperInvariant();
        if (kind != InvoiceKind.Invoice
            || slipKind != PaymentSlipKind.Qr
            || string.IsNullOrWhiteSpace(payment.Account)
            || payment.PayableAmount <= 0m
            || currency is not ("CHF" or "EUR"))
        {
            return null;
        }

        // Dieselben bereinigten Angaben wie die Prüfung der Domäne (InvoiceDocument.Finalize) und der Druck
        // (zahlteil/B1): PaymentSlipData.FromSnapshots in der Schreibweise von QrBillPayload.Clean, ungekürzt.
        var data = PaymentSlipData.FromSnapshots(debtor, payment);
        return new PrintPaymentSlip(
            data.Account,
            Party(data.Creditor),
            // Strenger als der Druck: Dort fällt ein Zahlungspflichtiger ohne Namen weg; das Abschliessen
            // lehnt ihn ab (Abstimmung mit Paket R3), damit der Mangel in der Adresse behoben wird.
            Party(data.Debtor),
            Math.Round(data.Amount, 2, MidpointRounding.AwayFromZero),
            currency,
            QrBillPayload.ReferenceTypeCode(data.ReferenceType),
            data.Reference,
            PaymentReference.Format(data.Reference, data.ReferenceType),
            string.Empty,
            string.Empty);
    }

    /// <summary>
    /// Die Befunde als Fehler mit Regelname <see cref="InvoiceRuleNames.PaymentSlipInvalid"/>; leer, wenn
    /// der Zahlteil gedruckt werden kann oder die Rechnung keinen erhält.
    /// </summary>
    public static IReadOnlyList<IError> Validate(
        InvoiceKind kind,
        PaymentSlipKind slipKind,
        InvoiceDebtorSnapshot debtor,
        InvoicePaymentSnapshot payment)
    {
        var slip = Build(kind, slipKind, debtor, payment);
        if (slip is null)
        {
            return [];
        }

        return
        [
            .. PrintPaymentSlipRules.Validate(slip).Select(finding =>
            {
                var error = InvoiceSupport.Rule(InvoiceRuleNames.PaymentSlipInvalid, InvoiceMessages.PaymentSlipInvalid + finding + Hint(finding));
                error.WithMetadata(FindingMetadataKey, finding);
                return (IError)error;
            }),
        ];
    }

    /// <summary>Name des Zahlungspflichtigen wie im Druck: die erste Zeile des festgeschriebenen Adressblocks, sonst der Kunde.</summary>
    internal static string DebtorName(InvoiceDebtorSnapshot debtor) =>
        FirstNonEmpty(debtor.AddressLines?.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line)), debtor.CustomerName);

    /// <summary>
    /// Eine Partei in der Schreibweise des Drucks (<see cref="PaymentSlipText.Clean"/> bzw.
    /// <see cref="QrBillPayload.Clean"/>: Zeichen, die der Zahlteil nicht kennt, werden ersetzt), aber
    /// ungekürzt: Der Druck kürzt überlange Angaben, das Abschliessen meldet sie (Abstimmung mit Paket R3),
    /// damit kein gekürzter Name auf dem Beleg steht.
    /// </summary>
    private static PrintPaymentParty Party(PaymentSlipParty party) =>
        new(party.Name, party.Street, party.HouseNumber, party.PostalCode, party.City, party.CountryIsoCode);

    /// <summary>Wo der Mangel zu beheben ist.</summary>
    private static string Hint(string finding)
    {
        if (finding.StartsWith("Zahlungspflichtiger", StringComparison.Ordinal))
        {
            return " Bitte die Rechnungsadresse berichtigen.";
        }

        if (finding.StartsWith("Der Zahlungsempfänger", StringComparison.Ordinal) || finding.StartsWith("Zahlungsempfänger", StringComparison.Ordinal))
        {
            return " Bitte die Angaben der Firma berichtigen.";
        }

        return finding.Contains("IBAN", StringComparison.Ordinal) || finding.Contains("Konto", StringComparison.Ordinal)
            ? " Bitte die Kontoangaben der Bank (bzw. die QR-IBAN der Firma) prüfen."
            : string.Empty;
    }

    private static string FirstNonEmpty(params string?[] values) =>
        values.Select(value => (value ?? string.Empty).Trim()).FirstOrDefault(value => value.Length > 0) ?? string.Empty;
}
