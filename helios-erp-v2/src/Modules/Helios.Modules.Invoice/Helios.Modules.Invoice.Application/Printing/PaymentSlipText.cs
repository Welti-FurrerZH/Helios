using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Invoice.Application.Printing;

/// <summary>
/// Schreibweise der Angaben des QR-Zahlteils nach der Norm (Zeichenvorrat und Höchstlängen aus
/// <see cref="PrintPaymentSlipRules"/>). Dieselben bereinigten Angaben gehen in den QR-Code
/// (<c>QrBillPayload.Build</c>) und in den Druckbaustein: Der Renderer vergleicht beide Zeile für
/// Zeile und lehnt einen Zahlteil mit unerlaubten Zeichen oder überlangen Angaben ab. Ohne diese
/// Bereinigung liesse ein typografischer Apostroph im Firmennamen den ganzen Druck scheitern.
/// </summary>
/// <remarks>
/// Die Bereinigung selbst liegt in der Domäne (<see cref="QrBillPayload.Clean"/>), damit die Prüfung
/// beim Abschliessen (<c>InvoiceDocument.Finalize</c>) genau dieselben Werte prüft, die gedruckt
/// werden (zahlteil/B1).
/// </remarks>
public static class PaymentSlipText
{
    /// <summary>
    /// Eine Angabe in der Schreibweise der Norm: Zeilenumbrüche, Tabulatoren und mehrfacher Leerraum
    /// werden zu einem Leerzeichen; typografische Zeichen werden ersetzt (’ zu ', – zu -), Buchstaben mit
    /// Zeichen, die die Norm nicht kennt, verlieren das Zeichen (ș bleibt, ŏ wird o); was dann noch nicht
    /// erlaubt ist, wird ein Leerzeichen. Danach auf <paramref name="maxLength"/> Zeichen gekürzt.
    /// </summary>
    public static string Clean(string? value, int maxLength) => QrBillPayload.Clean(value, maxLength);

    /// <summary>Konto, Referenz oder Ländercode: ohne jeden Leerraum.</summary>
    public static string Compact(string? value) => PrintPaymentSlipRules.Compact(value);
}
