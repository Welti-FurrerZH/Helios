namespace Helios.Modules.Invoice.Application.Printing;

// ---------------------------------------------------------------------------
// Druckmodell der Rechnung (Entwurf «Rechnung» 5.7): alles, was das gedruckte Dokument zeigt, als
// reine Lesedaten. Der Lader (InvoicePrintModelLoader) füllt es aus der Rechnung, bei einer
// definitiven Rechnung aus ihren Momentaufnahmen (Entwurf 3.6); InvoicePrintComposer macht daraus
// das Druckdokument. Das Modell kennt weder Datenbank noch Ports.
// ---------------------------------------------------------------------------

/// <summary>Sachbearbeiter der Rechnung mit den Angaben für Dokumente (Register C-051).</summary>
/// <param name="DisplayName">Vor- und Nachname.</param>
/// <param name="Phone">Telefon direkt; leer, wenn keines bekannt ist.</param>
/// <param name="Email">E-Mail; leer, wenn keine bekannt ist.</param>
public sealed record InvoicePrintClerk(string DisplayName, string Phone, string Email);

/// <summary>Eine Position der gedruckten Rechnung. Beträge stehen in der Rechnungswährung (R-92).</summary>
public sealed record InvoicePrintLine
{
    /// <summary>Auftragsnummer als Zahl (30000001); 0 = Position ohne Auftrag.</summary>
    public int OrderNumber { get; init; }

    /// <summary>Dokument der Etappe: «A» (Auftrag) oder «M» (Miete) mit Etappennummer, z. B. «A1»; leer ohne Etappe.</summary>
    public string DocumentLabel { get; init; } = string.Empty;

    /// <summary>Stichtag der Position (Datum der Etappe bzw. Lieferdatum); <c>null</c> ohne.</summary>
    public DateOnly? ServiceDate { get; init; }

    /// <summary>Referenz des Kunden am Auftrag; leer ohne.</summary>
    public string OrderReference { get; init; } = string.Empty;

    /// <summary>Menge.</summary>
    public decimal Quantity { get; init; }

    /// <summary>Bezeichnung in der Sprache der Rechnung, bei überschreibbarem Artikel der Text des Benutzers.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Textblock der Position als reiner Text; er steht unter der Bezeichnung. Leer ohne.</summary>
    public string TextBlock { get; init; } = string.Empty;

    /// <summary>Stunden bzw. Periode (Menge der Einheit); 1, wo die Art keine kennt.</summary>
    public decimal Factor { get; init; } = 1m;

    /// <summary>Bezeichnung der Einheit in der Sprache der Rechnung («Std.», «Stk.»); leer, wenn unbekannt.</summary>
    public string UnitText { get; init; } = string.Empty;

    /// <summary>Preis je Einheit.</summary>
    public decimal UnitPrice { get; init; }

    /// <summary>Wirksamer Rabatt der Zeile in Prozent; 0 = keiner.</summary>
    public decimal DiscountPercent { get; init; }

    /// <summary>Betrag der Zeile vor Rabatt und MwSt. (N, R-30).</summary>
    public decimal NetAmount { get; init; }

    /// <summary>MwSt.-Satz in Prozent; <c>null</c>, wenn die Zeile keinen Satz trägt.</summary>
    public decimal? VatRatePercent { get; init; }

    /// <summary>Miete: Beginn des Zeitraums; <c>null</c> ohne.</summary>
    public DateOnly? DateFrom { get; init; }

    /// <summary>Miete: Ende des Zeitraums; <c>null</c> ohne.</summary>
    public DateOnly? DateTo { get; init; }
}

/// <summary>Eine Rabattstufe des Summenblocks (R-93): nur gedruckt, wenn der Betrag nicht 0 ist.</summary>
/// <param name="Level">Stufe 1 bis 4 (1 «Rabatt», 2 «Projektrabatt», 3 «Skonto», 4 «Allg. Abzug»).</param>
/// <param name="Percent">Satz der Stufe in Prozent; <c>null</c>, wenn die Zeilen verschiedene Sätze tragen.</param>
/// <param name="Amount">Betrag der Stufe über alle Zeilen, positiv.</param>
public sealed record InvoicePrintDiscount(int Level, decimal? Percent, decimal Amount);

/// <summary>Eine MwSt.-Gruppe des Summenblocks (R-93): je Code und Satz eine Zeile, ohne Obergrenze.</summary>
/// <param name="RatePercent">Satz in Prozent; <c>null</c> = ohne Satz.</param>
/// <param name="BaseAmount">Bemessungsgrundlage.</param>
/// <param name="VatAmount">Steuerbetrag.</param>
public sealed record InvoicePrintVatGroup(decimal? RatePercent, decimal BaseAmount, decimal VatAmount);

/// <summary>Die Summen der gedruckten Rechnung in der Rechnungswährung (R-92, R-93).</summary>
public sealed record InvoicePrintTotals
{
    /// <summary>Summe der Zeilenbeträge vor Rabatt (Σ N).</summary>
    public decimal NetAmount { get; init; }

    /// <summary>Die Rabattstufen mit Betrag ≠ 0.</summary>
    public IReadOnlyList<InvoicePrintDiscount> Discounts { get; init; } = [];

    /// <summary>Die MwSt.-Gruppen.</summary>
    public IReadOnlyList<InvoicePrintVatGroup> VatGroups { get; init; } = [];

    /// <summary>Rundung auf fünf Rappen (Betrag, der zum Gesamtbetrag führt, R-36); 0 = keine.</summary>
    public decimal RoundingDifference { get; init; }

    /// <summary>Gesamtbetrag inklusive MwSt.</summary>
    public decimal GrossAmount { get; init; }

    /// <summary>Angerechnetes Akonto; 0 = keines.</summary>
    public decimal AdvanceAmount { get; init; }

    /// <summary>Zu bezahlen (R-37): Gesamtbetrag abzüglich Akonto, mindestens 0.</summary>
    public decimal PayableAmount { get; init; }

    /// <summary>Fakturawert netto: Summe nach Rabatt, vor MwSt.</summary>
    public decimal NetAfterDiscount => NetAmount - Discounts.Sum(discount => discount.Amount);
}

/// <summary>Partei des Zahlteils (Zahlungsempfänger oder Zahlungspflichtiger) mit strukturierter Adresse.</summary>
public sealed record InvoicePrintParty(string Name, string Street, string HouseNumber, string PostalCode, string City, string CountryIsoCode)
{
    /// <summary>Ohne Namen und Adresse: Personendaten gehören in kein Protokoll.</summary>
    public override string ToString() => $"{nameof(InvoicePrintParty)} {{ Land = {CountryIsoCode} }}";
}

/// <summary>
/// Die Angaben des QR-Zahlteils (Entwurf 4.11), wie sie beim Abschliessen festgeschrieben wurden.
/// Entspricht Feld für Feld dem Druckbaustein <c>PrintPaymentSlip</c> des Pakets R3 (Entwurf 8.5).
/// </summary>
/// <param name="Account">QR-IBAN (QRR) oder IBAN (SCOR, ohne Referenz), ohne Leerzeichen.</param>
/// <param name="Creditor">Zahlungsempfänger: die Firma.</param>
/// <param name="Debtor">Zahlungspflichtiger: die Rechnungsadresse; <c>null</c> ohne.</param>
/// <param name="Amount">Zahlbetrag (R-65).</param>
/// <param name="CurrencyIsoCode"><c>CHF</c> oder <c>EUR</c>.</param>
/// <param name="ReferenceType"><c>QRR</c>, <c>SCOR</c> oder <c>NON</c>.</param>
/// <param name="Reference">Referenz ohne Leerzeichen; leer bei <c>NON</c>.</param>
/// <param name="ReferenceDisplay">Referenz in Gruppen, wie sie gedruckt wird (R-66).</param>
/// <param name="Message">Mitteilung; leer.</param>
/// <param name="QrPayload">Inhalt des QR-Codes (<c>QrBillPayload.Build</c>, Paket R1).</param>
public sealed record InvoicePrintPaymentSlip(
    string Account,
    InvoicePrintParty Creditor,
    InvoicePrintParty? Debtor,
    decimal Amount,
    string CurrencyIsoCode,
    string ReferenceType,
    string Reference,
    string ReferenceDisplay,
    string Message,
    string QrPayload)
{
    /// <summary>Ohne Kontoangaben und Namen: Der Zahlteil gehört in kein Protokoll.</summary>
    public override string ToString() => $"{nameof(InvoicePrintPaymentSlip)} {{ Referenzart = {ReferenceType}, Währung = {CurrencyIsoCode} }}";
}

/// <summary>
/// Bankangaben als Text auf der Rechnung, wenn kein Zahlteil gedruckt wird (R-61) oder der
/// Druckbaustein des Zahlteils fehlt.
/// </summary>
/// <param name="BankName">Name der Bank; leer, wenn unbekannt.</param>
/// <param name="Account">Kontonummer (IBAN oder QR-IBAN), ohne Leerzeichen.</param>
/// <param name="AccountHolder">Kontoinhaber: Name und Ort der Firma, einzeilig; leer, wenn unbekannt.</param>
/// <param name="ReferenceDisplay">Zahlungsreferenz in Gruppen; leer ohne Referenz.</param>
public sealed record InvoicePrintBank(string BankName, string Account, string AccountHolder, string ReferenceDisplay)
{
    /// <summary>Ohne Kontoangaben.</summary>
    public override string ToString() => $"{nameof(InvoicePrintBank)} {{ Bank = {(BankName.Length > 0 ? "bekannt" : "unbekannt")} }}";
}

/// <summary>Die Rechnung, wie sie gedruckt wird.</summary>
public sealed record InvoicePrintModel
{
    /// <summary>Die Rechnung.</summary>
    public Guid InvoiceId { get; init; }

    /// <summary>Rechnungsnummer; <c>null</c> beim Entwurf.</summary>
    public long? Number { get; init; }

    /// <summary>Gutschrift statt Rechnung (R-94): eigener Titel, Beträge positiv, kein Zahlteil.</summary>
    public bool IsCreditNote { get; init; }

    /// <summary>Entwurf (Status 35): Vermerk «Entwurf», keine Nummer, kein Zahlteil (R-94).</summary>
    public bool IsDraft { get; init; }

    /// <summary>Kopie: Zusatz «Kopie» im Titel, sonst gleich (R-94).</summary>
    public bool IsCopy { get; init; }

    /// <summary>Sprache der Rechnung (R-91): <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</summary>
    public string Language { get; init; } = "de";

    /// <summary>Rechnungsdatum.</summary>
    public DateOnly InvoiceDate { get; init; }

    /// <summary>ISO-Code der Rechnungswährung (<c>CHF</c>, <c>EUR</c> …).</summary>
    public string CurrencyIsoCode { get; init; } = "CHF";

    /// <summary>Bezeichnung des Bereichs; leer, wenn unbekannt.</summary>
    public string DepartmentName { get; init; } = string.Empty;

    /// <summary>Sachbearbeiter; <c>null</c>, wenn unbekannt.</summary>
    public InvoicePrintClerk? Clerk { get; init; }

    /// <summary>MwSt.-Nummer der Firma; leer, wenn unbekannt.</summary>
    public string CompanyVatNumber { get; init; } = string.Empty;

    /// <summary>Ort der Firma für «Ort, 20. November 2026»; leer, wenn unbekannt.</summary>
    public string CompanyCity { get; init; } = string.Empty;

    /// <summary>Kundennummer; <c>null</c>, wenn unbekannt.</summary>
    public int? CustomerNumber { get; init; }

    /// <summary>Nummer des Dossiers; <c>null</c>, wenn unbekannt.</summary>
    public long? DossierNumber { get; init; }

    /// <summary>«Betrifft»: zweite Bezeichnung des Dossiers; leer ohne.</summary>
    public string Subject { get; init; } = string.Empty;

    /// <summary>Zeilen der Anschrift: der freie Adresstext der Rechnung, sonst der Adressblock der Rechnungsadresse.</summary>
    public IReadOnlyList<string> AddressLines { get; init; } = [];

    /// <summary>Briefanrede für den Mailtext: die der Rechnungsadresse, sonst die neutrale Anrede der Sprache; leer, wenn unbekannt.</summary>
    public string LetterSalutation { get; init; } = string.Empty;

    /// <summary>E-Mail des Kontakts, sonst der Rechnungsadresse (Vorschlag des Empfängers der Mail); leer, wenn unbekannt.</summary>
    public string RecipientEmail { get; init; } = string.Empty;

    /// <summary>Kopftext der Rechnung (formatierter Text).</summary>
    public string HeaderText { get; init; } = string.Empty;

    /// <summary>Fusstext der Rechnung (formatierter Text): der Schlusssatz.</summary>
    public string FooterText { get; init; } = string.Empty;

    /// <summary>Die Positionen in der Reihenfolge des Drucks (R-90).</summary>
    public IReadOnlyList<InvoicePrintLine> Lines { get; init; } = [];

    /// <summary>Die Summen.</summary>
    public InvoicePrintTotals Totals { get; init; } = new();

    /// <summary>Text der Zahlungskondition in der Sprache der Rechnung; leer, wenn unbekannt.</summary>
    public string PaymentTermText { get; init; } = string.Empty;

    /// <summary>Werbetext der zweiten Seite (formatierter Text): Bemerkung des Bereichs, sonst Werbetext der Firma.</summary>
    public string AdvertisementText { get; init; } = string.Empty;

    /// <summary>Angaben des Zahlteils; <c>null</c>, wenn nach R-61 und R-94 keiner gedruckt wird.</summary>
    public InvoicePrintPaymentSlip? PaymentSlip { get; init; }

    /// <summary>Bankangaben als Text; <c>null</c>, wenn keine Bank bekannt ist.</summary>
    public InvoicePrintBank? Bank { get; init; }
}

/// <summary>Die Texte einer Druckvorlage, die die Rechnung druckt (Entwurf 5.7): ohne den Haupttext.</summary>
/// <param name="Advertisement">Werbetext (formatierter Text); leer = Werbetext des Modells.</param>
/// <param name="Footer">Fusstext (formatierter Text): Fusszeile jeder Seite.</param>
/// <param name="Closing">Grussformel (formatierter Text): nach dem Schlusssatz.</param>
public sealed record InvoicePrintTexts(string Advertisement, string Footer, string Closing)
{
    /// <summary>Ohne Vorlage.</summary>
    public static InvoicePrintTexts None { get; } = new(string.Empty, string.Empty, string.Empty);
}
