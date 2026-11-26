using Helios.Shared.Application.Printing;

namespace Helios.Shared.Printing.Tests.PaymentSlip;

/// <summary>
/// Erfundene Angaben für die Tests des Zahlteils. Die Konten sind keine echten Bankverbindungen: Die
/// Instituts-Identifikationen 30999 (Bereich der QR-IBAN) und 99999 sind frei gewählt, nur die Prüfziffern sind
/// richtig gerechnet.
/// </summary>
internal static class PaymentSlipSamples
{
    /// <summary>QR-IBAN (Instituts-Identifikation 30999).</summary>
    public const string QrIban = "CH7330999000000012345";

    /// <summary>Gewöhnliche IBAN (Instituts-Identifikation 99999).</summary>
    public const string Iban = "CH4699999000000012345";

    /// <summary>Gewöhnliche IBAN aus Liechtenstein.</summary>
    public const string IbanLiechtenstein = "LI5599999000000054321";

    /// <summary>QR-IBAN mit Buchstaben in der Kontonummer, obere Grenze des Bereichs (31999).</summary>
    public const string QrIbanUpperBound = "CH08319990000000A1B2C";

    /// <summary>QR-IBAN an der unteren Grenze des Bereichs (30000).</summary>
    public const string QrIbanLowerBound = "CH3130000000000000001";

    /// <summary>Gewöhnliche IBAN knapp unter dem Bereich der QR-IBAN (29999).</summary>
    public const string IbanBelowQrRange = "CH2329999000000000001";

    /// <summary>Gewöhnliche IBAN knapp über dem Bereich der QR-IBAN (32000).</summary>
    public const string IbanAboveQrRange = "CH2632000000000000001";

    /// <summary>QR-Referenz: Bank 123456, Rechnung 1256965, Kunde 20000001, Prüfziffer 7.</summary>
    public const string QrReference = "123456000125696500200000017";

    /// <summary>Creditor Reference nach ISO 11649 (Prüfziffern 60).</summary>
    public const string CreditorReference = "RF6000012300000001256965";

    public static PrintPaymentParty Creditor { get; } = new("Helios Muster AG", "Werkstrasse", "5", "8000", "Zürich", "CH");

    public static PrintPaymentParty Debtor { get; } = new("Muster Immobilien AG", "Beispielstrasse", "12", "3000", "Bern", "CH");

    public static PrintPaymentParty ForeignDebtor { get; } = new("Beispiel GmbH", "Musterweg", "7a", "10115", "Berlin", "DE");

    /// <summary>QR-Referenz mit QR-IBAN, CHF, Betrag und Zahlungspflichtigem.</summary>
    public static PrintPaymentSlip Qrr { get; } = new(
        QrIban, Creditor, Debtor, 1949.75m, "CHF", "QRR", QrReference, "12 34560 00125 69650 02000 00017", "Rechnung 1256965", "");

    /// <summary>Creditor Reference mit gewöhnlicher IBAN, EUR, Zahlungspflichtiger im Ausland.</summary>
    public static PrintPaymentSlip Scor { get; } = new(
        Iban, Creditor, ForeignDebtor, 1234567.80m, "EUR", "SCOR", CreditorReference, "", "", "");

    /// <summary>Ohne Referenz, ohne Betrag, ohne Zahlungspflichtigen.</summary>
    public static PrintPaymentSlip Blank { get; } = new(
        Iban, Creditor, null, null, "CHF", "NON", "", "", "Spende", "");
}
