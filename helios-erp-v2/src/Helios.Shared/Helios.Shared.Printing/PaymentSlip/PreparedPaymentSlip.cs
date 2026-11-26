using Helios.Shared.Application.Printing;

namespace Helios.Shared.Printing.PaymentSlip;

/// <summary>
/// Ein geprüfter Zahlteil, fertig zum Zeichnen: Beschriftungen, die Texte in der gedruckten Schreibweise und die Matrix
/// des QR-Codes. Hängt als Marke am Platzhalter im Dokument der PDF-Bibliothek; daran findet der Renderer die Seite.
/// </summary>
internal sealed class PreparedPaymentSlip
{
    private PreparedPaymentSlip(
        PrintPaymentSlip source,
        PaymentSlipLabels labels,
        SwissQrContent content,
        SwissQrCode code)
    {
        Source = source;
        Labels = labels;
        Content = content;
        Code = code;

        AccountDisplay = PrintPaymentSlipRules.FormatIban(source.Account);
        CreditorLines = PartyLines(source.Creditor);
        DebtorLines = PrintPaymentSlipRules.HasParty(source.Debtor) ? PartyLines(source.Debtor!) : [];
        Currency = source.CurrencyIsoCode.Trim().ToUpperInvariant();
        AmountDisplay = source.Amount is { } amount ? PrintPaymentSlipRules.FormatAmount(amount) : null;
        ReferenceDisplay = string.IsNullOrWhiteSpace(source.ReferenceDisplay)
            ? PrintPaymentSlipRules.FormatReference(source.ReferenceType, source.Reference)
            : string.Join(' ', source.ReferenceDisplay.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (string.Equals(source.ReferenceType?.Trim(), PrintPaymentSlipRules.NoReference, StringComparison.OrdinalIgnoreCase))
        {
            ReferenceDisplay = string.Empty;
        }

        Message = (source.Message ?? string.Empty).Trim();
    }

    /// <summary>Der Baustein, wie ihn die Maske geliefert hat.</summary>
    public PrintPaymentSlip Source { get; }

    /// <summary>Beschriftungen in der Sprache des Dokuments.</summary>
    public PaymentSlipLabels Labels { get; }

    /// <summary>Inhalt des QR-Codes und was davon zusätzlich gedruckt wird.</summary>
    public SwissQrContent Content { get; }

    /// <summary>Die Matrix des QR-Codes.</summary>
    public SwissQrCode Code { get; }

    /// <summary>Die IBAN in Vierergruppen.</summary>
    public string AccountDisplay { get; }

    /// <summary>Name und Adresse des Zahlungsempfängers, je Zeile.</summary>
    public IReadOnlyList<string> CreditorLines { get; }

    /// <summary>Name und Adresse des Zahlungspflichtigen; leer = unbekannt (leeres Feld mit Eckmarken).</summary>
    public IReadOnlyList<string> DebtorLines { get; }

    /// <summary>Währung: <c>CHF</c> oder <c>EUR</c>.</summary>
    public string Currency { get; }

    /// <summary>Der Betrag in gedruckter Schreibweise; <c>null</c> = leeres Feld mit Eckmarken.</summary>
    public string? AmountDisplay { get; }

    /// <summary>Die Referenz in Gruppen; leer = ohne Referenz.</summary>
    public string ReferenceDisplay { get; }

    /// <summary>Die unstrukturierte Mitteilung.</summary>
    public string Message { get; }

    /// <summary>Prüft den Zahlteil und bereitet ihn zum Zeichnen vor.</summary>
    /// <param name="slip">Der Baustein.</param>
    /// <param name="language">Sprache des Dokuments.</param>
    /// <exception cref="PrintDocumentException">Die Angaben sind ungültig oder der Inhalt ist zu lang für den QR-Code.</exception>
    public static PreparedPaymentSlip Create(PrintPaymentSlip slip, string? language)
    {
        var content = PaymentSlipChecker.Resolve(slip);
        var code = SwissQrMatrix.Create(content.Payload);
        return new PreparedPaymentSlip(slip, PaymentSlipLabels.For(language), content, code);
    }

    /// <summary>
    /// Name und Adresse, wie sie gedruckt werden: Name; Strasse und Hausnummer (wenn vorhanden); Postleitzahl und Ort,
    /// bei einer Adresse ausserhalb der Schweiz mit vorangestelltem Länderkürzel (<c>DE-10115 Berlin</c>).
    /// </summary>
    internal static IReadOnlyList<string> PartyLines(PrintPaymentParty party)
    {
        var lines = new List<string> { party.Name.Trim() };
        var street = ((party.Street ?? string.Empty).Trim() + " " + (party.HouseNumber ?? string.Empty).Trim()).Trim();
        if (street.Length > 0)
        {
            lines.Add(street);
        }

        var country = party.CountryIsoCode.Trim().ToUpperInvariant();
        var prefix = country == "CH" ? string.Empty : country + "-";
        lines.Add(prefix + party.PostalCode.Trim() + " " + party.City.Trim());
        return lines;
    }
}
