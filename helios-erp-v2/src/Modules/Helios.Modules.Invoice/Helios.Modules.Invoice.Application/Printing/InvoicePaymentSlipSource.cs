using Helios.Shared.Application.Printing;

namespace Helios.Modules.Invoice.Application.Printing;

/// <summary>Der Druckbaustein des Zahlteils oder die Gründe, weshalb keiner gedruckt wird.</summary>
/// <param name="Block">Der Druckbaustein; <c>null</c>, wenn kein Zahlteil gedruckt wird.</param>
/// <param name="Findings">Gründe ohne Druckbaustein (deutsche Sätze); leer, wenn es einen gibt.</param>
public sealed record InvoicePaymentSlipBlock(PrintBlock? Block, IReadOnlyList<string> Findings)
{
    /// <summary>Ein Druckbaustein ohne Befund.</summary>
    public static InvoicePaymentSlipBlock Of(PrintBlock block) => new(block, []);

    /// <summary>Kein Druckbaustein, mit den Gründen.</summary>
    public static InvoicePaymentSlipBlock None(IReadOnlyList<string> findings) => new(null, findings);
}

/// <summary>
/// Naht zum Druckbaustein des Zahlteils (Paket R3, Entwurf «Rechnung» 8.5): macht aus den Angaben
/// des Zahlteils den Baustein, den <see cref="IPdfRenderer"/> als Empfangsschein und Zahlteil mit
/// QR-Code an den Fuss der letzten Seite setzt.
/// </summary>
/// <remarks>
/// Eingetragen ist <see cref="PrintPaymentSlipSource"/> (Paket R3 ist gebaut). Die Ersatz-Umsetzung
/// <see cref="UnavailableInvoicePaymentSlipSource"/> bleibt für einen Host ohne Druckbaustein: Das
/// PDF entsteht dann ohne Zahlteil, die Zahlungsangaben stehen als Text auf der Rechnung und der
/// Druck meldet einen Hinweis.
/// </remarks>
public interface IInvoicePaymentSlipSource
{
    /// <summary><c>true</c>, wenn der Druckbaustein des Zahlteils zur Verfügung steht.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Der Druckbaustein des Zahlteils. Ohne Druckbaustein oder mit Angaben, die die Norm der
    /// QR-Rechnung nicht zulassen, liefert sie keinen Baustein, aber die Gründe: Die Rechnung wird
    /// dann mit den Bankangaben als Text gedruckt, statt dass der ganze Druck scheitert.
    /// </summary>
    /// <param name="slip">Die Angaben des Zahlteils aus der Momentaufnahme der Rechnung.</param>
    InvoicePaymentSlipBlock Create(InvoicePrintPaymentSlip slip);
}

/// <summary>Ersatz-Umsetzung für einen Host ohne Druckbaustein des Zahlteils: kein Zahlteil.</summary>
public sealed class UnavailableInvoicePaymentSlipSource : IInvoicePaymentSlipSource
{
    /// <summary>Grund ohne Druckbaustein.</summary>
    public const string Finding = "Der Druckbaustein des QR-Zahlteils ist nicht eingetragen.";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public InvoicePaymentSlipBlock Create(InvoicePrintPaymentSlip slip) => InvoicePaymentSlipBlock.None([Finding]);
}

/// <summary>
/// Umsetzung mit dem Druckbaustein des Pakets R3: übergibt die Angaben des Zahlteils Feld für Feld
/// an <see cref="PrintPaymentSlip"/> (Entwurf 8.5) und prüft sie vorher mit
/// <see cref="PrintPaymentSlipRules.Validate"/>, denn der Renderer lehnt einen ungültigen Zahlteil mit
/// einer Ausnahme ab und das ganze PDF fiele aus.
/// </summary>
public sealed class PrintPaymentSlipSource : IInvoicePaymentSlipSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public InvoicePaymentSlipBlock Create(InvoicePrintPaymentSlip slip)
    {
        ArgumentNullException.ThrowIfNull(slip);
        var block = new PrintPaymentSlip(
            slip.Account,
            Party(slip.Creditor),
            slip.Debtor is null ? null : Party(slip.Debtor),
            slip.Amount,
            slip.CurrencyIsoCode,
            slip.ReferenceType,
            slip.Reference,
            slip.ReferenceDisplay,
            slip.Message,
            slip.QrPayload);

        var findings = PrintPaymentSlipRules.Validate(block);
        return findings.Count == 0 ? InvoicePaymentSlipBlock.Of(block) : InvoicePaymentSlipBlock.None(findings);
    }

    private static PrintPaymentParty Party(InvoicePrintParty party) =>
        new(party.Name, party.Street, party.HouseNumber, party.PostalCode, party.City, party.CountryIsoCode);
}
