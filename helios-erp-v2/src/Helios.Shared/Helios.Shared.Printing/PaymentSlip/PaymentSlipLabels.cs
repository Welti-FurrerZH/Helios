namespace Helios.Shared.Printing.PaymentSlip;

/// <summary>
/// Die Beschriftungen von Empfangsschein und Zahlteil in der Sprache des Dokuments, im Wortlaut der Schweizer Norm für
/// die QR-Rechnung.
/// </summary>
/// <param name="Language">Sprachkürzel: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</param>
/// <param name="PaymentPart">Titel des Zahlteils.</param>
/// <param name="Receipt">Titel des Empfangsscheins.</param>
/// <param name="Account">Überschrift über Konto und Zahlungsempfänger.</param>
/// <param name="Reference">Überschrift der Referenz.</param>
/// <param name="AdditionalInformation">Überschrift der Mitteilung.</param>
/// <param name="PayableBy">Überschrift des Zahlungspflichtigen.</param>
/// <param name="PayableByBlank">Überschrift des leeren Felds für den Zahlungspflichtigen.</param>
/// <param name="Currency">Überschrift der Währung.</param>
/// <param name="Amount">Überschrift des Betrags.</param>
/// <param name="AcceptancePoint">Beschriftung der Annahmestelle.</param>
internal sealed record PaymentSlipLabels(
    string Language,
    string PaymentPart,
    string Receipt,
    string Account,
    string Reference,
    string AdditionalInformation,
    string PayableBy,
    string PayableByBlank,
    string Currency,
    string Amount,
    string AcceptancePoint)
{
    private static readonly PaymentSlipLabels German = new(
        "de", "Zahlteil", "Empfangsschein", "Konto / Zahlbar an", "Referenz", "Zusätzliche Informationen",
        "Zahlbar durch", "Zahlbar durch (Name/Adresse)", "Währung", "Betrag", "Annahmestelle");

    private static readonly PaymentSlipLabels French = new(
        "fr", "Section paiement", "Récépissé", "Compte / Payable à", "Référence", "Informations supplémentaires",
        "Payable par", "Payable par (nom/adresse)", "Monnaie", "Montant", "Point de dépôt");

    private static readonly PaymentSlipLabels Italian = new(
        "it", "Sezione pagamento", "Ricevuta", "Conto / Pagabile a", "Riferimento", "Informazioni supplementari",
        "Pagabile da", "Pagabile da (nome/indirizzo)", "Valuta", "Importo", "Punto di accettazione");

    private static readonly PaymentSlipLabels English = new(
        "en", "Payment part", "Receipt", "Account / Payable to", "Reference", "Additional information",
        "Payable by", "Payable by (name/address)", "Currency", "Amount", "Acceptance point");

    /// <summary>
    /// Die Beschriftungen zu einer Sprache; dieselbe Zuordnung wie <see cref="PrintLabels.For"/> (<c>fr-CH</c> ist
    /// <c>fr</c>, Unbekanntes ergibt Deutsch).
    /// </summary>
    public static PaymentSlipLabels For(string? language) => PrintLabels.For(language).Language switch
    {
        "fr" => French,
        "it" => Italian,
        "en" => English,
        _ => German,
    };
}
