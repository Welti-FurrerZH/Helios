using Helios.Modules.Invoice.Domain.Invoices;

namespace Helios.Modules.Invoice.Domain.Calculation;

/// <summary>Zahlungsempfänger oder Zahlungspflichtiger des QR-Zahlteils (strukturierte Adresse «S»; Entwurf 4.11).</summary>
public sealed record PaymentSlipParty(string Name, string Street, string HouseNumber, string PostalCode, string City, string CountryIsoCode);

/// <summary>
/// Eingabe für <see cref="QrBillPayload"/> (Entwurf 4.11, 8.3); Paket R4 bildet daraus den
/// Druckbaustein <c>PrintPaymentSlip</c>.
/// </summary>
/// <param name="Account">QR-IBAN (QRR) oder IBAN (SCOR, ohne Referenz), ohne Leerzeichen.</param>
/// <param name="Creditor">Zahlungsempfänger (Firma).</param>
/// <param name="Debtor">Zahlungspflichtiger (Rechnungsadresse).</param>
/// <param name="Amount">Betrag des Zahlteils (R-65).</param>
/// <param name="CurrencyIsoCode">Währung: <c>CHF</c> oder <c>EUR</c>.</param>
/// <param name="ReferenceType">Referenzart.</param>
/// <param name="Reference">Referenz ohne Leerzeichen; leer bei <see cref="PaymentReferenceType.None"/>.</param>
/// <param name="Message">Mitteilung (unstrukturiert); in der Regel leer.</param>
public sealed record PaymentSlipData(
    string Account,
    PaymentSlipParty Creditor,
    PaymentSlipParty Debtor,
    decimal Amount,
    string CurrencyIsoCode,
    PaymentReferenceType ReferenceType,
    string Reference,
    string Message)
{
    /// <summary>Land des Zahlungsempfängers, solange die Firma keines führt (Entwurf 4.11, Annahme).</summary>
    public const string DefaultCreditorCountry = "CH";

    /// <summary>
    /// R-61: Ein Zahlteil wird gedruckt, wenn die Rechnung eine Rechnung (keine Gutschrift) mit
    /// Zahlteil «QR» ist, der Zahlbetrag grösser als 0 ist, die Währung CHF oder EUR ist und ein
    /// Konto (IBAN oder QR-IBAN) feststeht. Sonst stehen die Bankangaben als Text auf der Rechnung.
    /// </summary>
    /// <param name="kind">Rechnungsart.</param>
    /// <param name="slipKind">Art des Zahlteils der Rechnung.</param>
    /// <param name="payment">Momentaufnahme der Zahlungsangaben.</param>
    public static bool IsDue(InvoiceKind kind, PaymentSlipKind slipKind, InvoicePaymentSnapshot payment)
    {
        ArgumentNullException.ThrowIfNull(payment);

        var currency = (payment.CurrencyIsoCode ?? string.Empty).Trim().ToUpperInvariant();
        return kind == InvoiceKind.Invoice
            && slipKind == PaymentSlipKind.Qr
            && payment.PayableAmount > 0m
            && currency is "CHF" or "EUR"
            && !string.IsNullOrWhiteSpace(payment.Account);
    }

    /// <summary>Höchstlänge der Hausnummer, die <see cref="SplitStreetAndNumber"/> abtrennt (Norm: 16 Zeichen).</summary>
    public const int MaxSplitHouseNumberLength = 16;

    /// <summary>
    /// Die Angaben des Zahlteils aus den Momentaufnahmen des Abschliessens (3.6, 4.11): Konto,
    /// Zahlungsempfänger (Firma; ohne Land <c>CH</c>), Zahlungspflichtiger (Rechnungsadresse: ihr
    /// Name ist die erste nicht leere Zeile des festgeschriebenen Adressblocks, sonst der Name des
    /// Kunden), Zahlbetrag und Währung, Referenz; Mitteilung leer. Dieselbe Zuordnung prüft das
    /// Abschliessen und druckt der Zahlteil.
    /// </summary>
    /// <remarks>
    /// Die Angaben der Parteien stehen in der Schreibweise der Norm (<see cref="QrBillPayload.Clean"/>),
    /// wie im Druck, aber ungekürzt: Eine zu lange Angabe meldet <see cref="QrBillPayload.Validate"/>.
    /// Konto, Referenz und Ländercodes sind ohne Leerraum. Berichtigt (zahlteil/B1): Vorher gingen die
    /// Angaben ungereinigt in die Prüfung des Abschliessens; ein typografischer Apostroph in der
    /// Rechnungsadresse verhinderte das Abschliessen, obwohl Vorprüfung und Druck ihn ersetzen. Der
    /// Adressblock der Momentaufnahme bleibt unverändert: Er ist auch die gedruckte Anschrift.
    /// </remarks>
    public static PaymentSlipData FromSnapshots(InvoiceDebtorSnapshot debtor, InvoicePaymentSnapshot payment)
    {
        ArgumentNullException.ThrowIfNull(debtor);
        ArgumentNullException.ThrowIfNull(payment);

        var debtorName = FirstNonEmpty(
            (debtor.AddressLines ?? []).FirstOrDefault(line => !string.IsNullOrWhiteSpace(line)),
            debtor.CustomerName);

        return new PaymentSlipData(
            QrBillPayload.Compact(payment.Account),
            Party(
                payment.CreditorName,
                payment.CreditorStreet,
                payment.CreditorHouseNumber,
                payment.CreditorPostalCode,
                payment.CreditorCity,
                FirstNonEmpty(payment.CreditorCountryIsoCode, DefaultCreditorCountry)),
            Party(debtorName, debtor.Street, debtor.HouseNumber, debtor.PostalCode, debtor.City, debtor.CountryIsoCode),
            payment.PayableAmount,
            (payment.CurrencyIsoCode ?? string.Empty).Trim().ToUpperInvariant(),
            payment.ReferenceType,
            QrBillPayload.Compact(payment.Reference),
            string.Empty);
    }

    /// <summary>
    /// R-61, R-63 (Reg. C-013, A-027): Konto und Referenzart einer Rechnung. Abschliessen und Druck des
    /// Entwurfs bzw. der übernommenen Rechnung wählen damit dasselbe Konto (zahlteil/B6).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ein Zahlteil ist fällig bei einer Rechnung (keine Gutschrift) mit Art «QR», Zahlbetrag grösser als 0,
    /// Währung CHF oder EUR und einem Konto. Dann gilt QRR mit der QR-IBAN der Bank, ersatzweise mit der
    /// QR-IBAN der Firma; sonst SCOR mit der IBAN der Bank. Ohne Zahlteil gilt die IBAN der Bank.
    /// </para>
    /// <para>
    /// Berichtigt (zahlteil/B3): Die QR-IBAN der Firma ist das Postkonto in CHF (das Original kannte nur
    /// CHF-Zahlteile). Sie gilt ersatzweise nur für eine Rechnung in CHF über eine Bank in CHF (oder ohne
    /// Währung). Eine EUR-Rechnung über die EUR-Bank ohne QR-IBAN erhält SCOR mit der IBAN dieser Bank,
    /// nicht mehr einen Zahlteil in EUR auf das CHF-Konto der Firma.
    /// </para>
    /// </remarks>
    /// <param name="kind">Rechnungsart.</param>
    /// <param name="slipKind">Art des Zahlteils der Rechnung.</param>
    /// <param name="payableAmount">Zahlbetrag in der Rechnungswährung (R-65).</param>
    /// <param name="currencyIsoCode">Währung der Rechnung.</param>
    /// <param name="bankQrIban">QR-IBAN der Bank der Rechnung.</param>
    /// <param name="bankIban">IBAN der Bank der Rechnung.</param>
    /// <param name="bankCurrencyIsoCode">Währung der Bank; leer, wenn sie keine führt.</param>
    /// <param name="companyQrIban">QR-IBAN der Firma.</param>
    public static PaymentSlipAccount ChooseAccount(
        InvoiceKind kind,
        PaymentSlipKind slipKind,
        decimal payableAmount,
        string? currencyIsoCode,
        string? bankQrIban,
        string? bankIban,
        string? bankCurrencyIsoCode,
        string? companyQrIban)
    {
        var currency = (currencyIsoCode ?? string.Empty).Trim().ToUpperInvariant();
        var bankCurrency = (bankCurrencyIsoCode ?? string.Empty).Trim().ToUpperInvariant();
        var ownQrIban = QrBillPayload.Compact(bankQrIban).ToUpperInvariant();
        var iban = QrBillPayload.Compact(bankIban).ToUpperInvariant();
        var companyAllowed = currency == CompanyQrIbanCurrency && bankCurrency is "" or CompanyQrIbanCurrency;
        var companyAccount = companyAllowed ? QrBillPayload.Compact(companyQrIban).ToUpperInvariant() : string.Empty;
        var qrIban = ownQrIban.Length > 0 ? ownQrIban : companyAccount;
        var isCompany = ownQrIban.Length == 0 && companyAccount.Length > 0;

        var hasSlip = kind == InvoiceKind.Invoice
            && slipKind == PaymentSlipKind.Qr
            && payableAmount > 0m
            && currency is "CHF" or "EUR"
            && (qrIban.Length > 0 || iban.Length > 0);
        var referenceType = !hasSlip ? PaymentReferenceType.None : qrIban.Length > 0 ? PaymentReferenceType.Qrr : PaymentReferenceType.Scor;
        var account = referenceType == PaymentReferenceType.Qrr ? qrIban : iban;
        return new PaymentSlipAccount(account, referenceType, qrIban, iban, referenceType == PaymentReferenceType.Qrr && isCompany);
    }

    /// <summary>Währung der QR-IBAN der Firma (Postkonto; R-63, zahlteil/B3).</summary>
    public const string CompanyQrIbanCurrency = "CHF";

    /// <summary>
    /// Strasse und Hausnummer aus dem Feld «Strasse und Nr.» (zahlteil/B4): Der Port der Adressen liefert
    /// beides in einem Feld, das Modul Adressen setzt es als «Strasse Hausnummer» zusammen. Die strukturierte
    /// Adresse «S» des Zahlteils verlangt die Hausnummer im eigenen Feld. Hausnummer ist das letzte Wort,
    /// wenn es mit einer Ziffer beginnt und höchstens 16 Zeichen hat (12, 12a, 12-14, 3/5); sonst bleibt
    /// alles Strasse (z. B. «Rue du Lac 3 bis», «Postfach»).
    /// </summary>
    /// <param name="streetAndNumber">Strasse und Hausnummer in einem Feld.</param>
    public static (string Street, string HouseNumber) SplitStreetAndNumber(string? streetAndNumber)
    {
        var text = (streetAndNumber ?? string.Empty).Trim();
        var gap = -1;
        for (var index = text.Length - 1; index >= 0; index--)
        {
            if (char.IsWhiteSpace(text[index]))
            {
                gap = index;
                break;
            }
        }

        if (gap <= 0)
        {
            return (text, string.Empty);
        }

        var number = text[(gap + 1)..];
        var street = text[..gap].TrimEnd();
        return street.Length > 0 && number.Length <= MaxSplitHouseNumberLength && char.IsAsciiDigit(number[0])
            ? (street, number)
            : (text, string.Empty);
    }

    private static PaymentSlipParty Party(string? name, string? street, string? houseNumber, string? postalCode, string? city, string? country) =>
        new(
            QrBillPayload.Clean(name),
            QrBillPayload.Clean(street),
            QrBillPayload.Clean(houseNumber),
            QrBillPayload.Clean(postalCode),
            QrBillPayload.Clean(city),
            QrBillPayload.Compact(country).ToUpperInvariant());

    private static string FirstNonEmpty(string? first, string? second) =>
        !string.IsNullOrWhiteSpace(first) ? first.Trim() : (second ?? string.Empty).Trim();
}

/// <summary>Konto und Referenzart einer Rechnung (<see cref="PaymentSlipData.ChooseAccount"/>; R-61, R-63).</summary>
/// <param name="Account">Das Konto der Rechnung: QR-IBAN bei QRR, sonst IBAN der Bank; ohne Leerraum; leer, wenn keines feststeht.</param>
/// <param name="ReferenceType">QRR, SCOR oder <see cref="PaymentReferenceType.None"/> (kein Zahlteil).</param>
/// <param name="QrIban">QR-IBAN, die für die Rechnung gilt (der Bank, ersatzweise der Firma); leer ohne.</param>
/// <param name="Iban">IBAN der Bank; leer ohne.</param>
/// <param name="IsCompanyQrIban">Der Zahlteil läuft über die QR-IBAN der Firma (R-62: Teil B der Referenz ist dann <c>000000</c>).</param>
public sealed record PaymentSlipAccount(string Account, PaymentReferenceType ReferenceType, string QrIban, string Iban, bool IsCompanyQrIban)
{
    /// <summary>Ein Zahlteil ist fällig (R-61).</summary>
    public bool HasSlip => ReferenceType != PaymentReferenceType.None;

    /// <summary>
    /// Das Konto zu einer schon festgelegten Referenzart (übernommene Rechnung): Eine QR-Referenz gehört
    /// zur QR-IBAN, eine Creditor Reference zur IBAN; leer, wenn es dieses Konto nicht gibt.
    /// </summary>
    public string AccountFor(PaymentReferenceType referenceType) => referenceType switch
    {
        PaymentReferenceType.Qrr => QrIban,
        PaymentReferenceType.Scor => Iban,
        _ => Account,
    };

    /// <summary>Ohne Kontoangaben, damit sie nicht in Protokolle geraten.</summary>
    public override string ToString() => $"{nameof(PaymentSlipAccount)} {{ {ReferenceType} }}";
}
