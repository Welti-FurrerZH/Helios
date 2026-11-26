namespace Helios.Modules.SystemAdmin.Domain.Companies;

/// <summary>
/// Angaben der Maske «Firma», wie sie gelesen und als Ganzes geändert werden. Die Markierung
/// «Anmeldung erlaubt» gehört nicht dazu: sie sperrt alle Benutzer der Firma aus und wird
/// deshalb getrennt und nur von einem Administrator gesetzt.
/// </summary>
/// <remarks>
/// Altsystem: <c>tblCompany</c> und die Adresszeile aus <c>tblCompanyDetail</c>. Mehrere Felder
/// des Altsystems dienten einem anderen Zweck, als ihr Name sagt; hier tragen sie den Namen
/// ihres tatsächlichen Zwecks (siehe die einzelnen Eigenschaften).
/// </remarks>
public sealed record CompanyProfile
{
    // ---- Allgemein -----------------------------------------------------------

    /// <summary>Feld «Name» (<c>strCompanyName</c>). Erforderlich.</summary>
    public string? Name { get; init; }

    /// <summary>Feld «Geschäft» (<c>strBusiness</c>): Tätigkeit der Firma, erscheint auf Auswertungen.</summary>
    public string? Business { get; init; }

    /// <summary>
    /// Feld «Währung» (<c>intCurrencyID</c>): Hauswährung der Firma als Id einer Währung der
    /// Finanz-Stammdaten. Das Modul kennt jene Stammdaten nicht; ob es die Währung gibt, prüft
    /// es nicht.
    /// </summary>
    public Guid? CurrencyId { get; init; }

    /// <summary>
    /// Feld «Preisliste» (<c>intPriceID</c>): Standardpreisliste der Firma als Id einer Preisliste
    /// des Moduls Artikel (Maske «Artikelpreise»). Das Modul kennt jene Stammdaten nicht; ob es
    /// die Preisliste gibt, prüft es nicht.
    /// </summary>
    public Guid? PriceListId { get; init; }

    /// <summary>Feld «USt-Nr.» (<c>strVATNo</c>): Mehrwertsteuer-Nummer, erscheint auf Rechnungen.</summary>
    public string? VatNumber { get; init; }

    /// <summary>
    /// Feld «Valutadatum (Rechnung) mutierbar». Im Altsystem hiess die Spalte <c>IsWorkFlow</c>;
    /// sie steuert ausschliesslich, ob das Valutadatum einer Rechnung geändert werden darf.
    /// </summary>
    public bool IsInvoiceValueDateEditable { get; init; }

    /// <summary>
    /// Buchungsabschluss (<c>dtmPeriodClosingDate</c>): bis und mit diesem Tag ist die Periode
    /// abgeschlossen. Im Altsystem hatte die Spalte kein Feld in der Maske.
    /// </summary>
    public DateOnly? PeriodClosingDate { get; init; }

    // ---- Zahlungsangaben der Rechnung ------------------------------------------

    /// <summary>
    /// Feld «QR IBAN». Im Altsystem stand sie in der Spalte <c>strRedPaperPrinter</c>, die
    /// zugleich als Drucker-Vorgabe der Anmeldung gelesen wurde.
    /// </summary>
    public string? QrIban { get; init; }

    /// <summary>
    /// Feld «Postkonto-Nr.» (<c>intPostAccountNo</c>) als Zahl ohne Trennzeichen. Leer bedeutet:
    /// die Zahlungsreferenz wird mit den Angaben der Bank der Rechnung gebildet.
    /// </summary>
    public int? PostAccountNumber { get; init; }

    /// <summary>Feld «Postkonto-Format» (<c>strPostAccountNo</c>): das Postkonto, wie es gedruckt wird.</summary>
    public string? PostAccountDisplay { get; init; }

    /// <summary>Feld «ESR Rekordtyp» (<c>intRecordType</c>): Belegart, die ersten zwei Stellen der Codierzeile.</summary>
    public int? EsrRecordType { get; init; }

    /// <summary>
    /// Ziffern, die im Kundenteil der Zahlungsreferenz vor der Kundennummer stehen. Im Altsystem
    /// stand der Wert in der Spalte <c>strFolder</c> (Feld «Ordner»).
    /// </summary>
    public string? PaymentReferencePrefix { get; init; }

    /// <summary>
    /// Die Zahlungsreferenz enthält keine Kundennummer (zehn Nullen, vor der Rechnungsnummer).
    /// Im Altsystem galt das, wenn im Feld «Drucker (Rechnung)» der Wert «1» stand.
    /// </summary>
    public bool OmitCustomerInPaymentReference { get; init; }

    /// <summary>
    /// Reiter «ESR Werbetext» (<c>strAdvertisementText</c>): Text auf dem Zahlteil der Rechnung,
    /// als reiner Text.
    /// </summary>
    public string? AdvertisementText { get; init; }

    // ---- Drucker (Vorgabe für Benutzer ohne eigene Drucker) -------------------------

    /// <summary>Erster Drucker (<c>strRedPaperPrinter</c>), soweit dort ein Drucker stand.</summary>
    public string? RedPaperPrinter { get; init; }

    /// <summary>Feld «Drucker (Blue Paper)» (<c>strBluePaperPrinter</c>).</summary>
    public string? BluePaperPrinter { get; init; }

    /// <summary>Feld «Drucker (Rechnung)» (<c>strInvoicePrinter</c>).</summary>
    public string? InvoicePrinter { get; init; }

    // ---- Verzeichnisse der Dokumente (Vorgabe für Bereiche ohne eigene Angabe) --------

    /// <summary>Feld «Verzeichnis für Dokumente» (<c>strQuotationDocumentPath</c>).</summary>
    public string? DocumentPath { get; init; }

    /// <summary>Feld «Verzeichnis für Dokumentenvorlagen» (<c>strQuotationTemplatePath</c>).</summary>
    public string? TemplatePath { get; init; }

    /// <summary>Feld «Verzeichnis für gespeicherte Dokumente» (<c>strQuotationSavePath</c>).</summary>
    public string? SavePath { get; init; }

    // ---- Adresse und Kontakt (Altsystem: tblCompanyDetail) --------------------------

    /// <summary>Feld «Name» der Gruppe «Kontakt» (<c>strContactPerson</c>).</summary>
    public string? ContactPerson { get; init; }

    /// <summary>Feld «Strasse» (<c>strAddress1</c>).</summary>
    public string? Street { get; init; }

    /// <summary>Feld «Hausnummer» (<c>strAddress2</c>).</summary>
    public string? HouseNumber { get; init; }

    /// <summary>Feld «Plz.» (<c>strZip</c>).</summary>
    public string? PostalCode { get; init; }

    /// <summary>Feld «Ort» (<c>strCity</c>).</summary>
    public string? City { get; init; }

    /// <summary>Feld «Kanton» (<c>strState</c>).</summary>
    public string? State { get; init; }

    /// <summary>Feld «Telefon» (<c>strPhone1</c>).</summary>
    public string? Phone { get; init; }

    /// <summary>Feld «Telefon G» (<c>strPhone2</c>).</summary>
    public string? Phone2 { get; init; }

    /// <summary>Feld «Mobil» (<c>strMobile</c>).</summary>
    public string? Mobile { get; init; }

    /// <summary>Feld «Telefax» (<c>strFax</c>).</summary>
    public string? Fax { get; init; }

    /// <summary>Feld «E-mail» (<c>strEmail</c>).</summary>
    public string? Email { get; init; }

    /// <summary>Feld «URL» (<c>strURL</c>).</summary>
    public string? Website { get; init; }
}

/// <summary>Prüfung einer IBAN (ISO 13616): Aufbau und Prüfziffer.</summary>
public static class Iban
{
    public const int MaxLength = 34;

    private const int MinLength = 15;

    /// <summary>Entfernt Leerraum und schreibt Buchstaben gross: die Form, in der eine IBAN gespeichert wird.</summary>
    public static string Normalize(string? value)
    {
        var source = value ?? string.Empty;
        var builder = new System.Text.StringBuilder(source.Length);
        foreach (var character in source)
        {
            if (!char.IsWhiteSpace(character))
            {
                builder.Append(char.ToUpperInvariant(character));
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Ob der Text (bereits in der Form von <see cref="Normalize"/>) eine IBAN ist: zwei
    /// Buchstaben, zwei Ziffern, danach Buchstaben und Ziffern, Prüfziffer nach Modulo 97.
    /// </summary>
    public static bool IsValid(string normalized)
    {
        ArgumentNullException.ThrowIfNull(normalized);
        if (normalized.Length is < MinLength or > MaxLength
            || !IsLetter(normalized[0])
            || !IsLetter(normalized[1])
            || !IsDigit(normalized[2])
            || !IsDigit(normalized[3]))
        {
            return false;
        }

        // Die ersten vier Zeichen wandern ans Ende; Buchstaben zählen als 10 bis 35.
        var remainder = 0;
        for (var index = 0; index < normalized.Length; index++)
        {
            var character = normalized[(index + 4) % normalized.Length];
            if (IsDigit(character))
            {
                remainder = ((remainder * 10) + (character - '0')) % 97;
            }
            else if (IsLetter(character))
            {
                remainder = ((remainder * 100) + (character - 'A' + 10)) % 97;
            }
            else
            {
                return false;
            }
        }

        return remainder == 1;
    }

    private static bool IsLetter(char character) => character is >= 'A' and <= 'Z';

    private static bool IsDigit(char character) => character is >= '0' and <= '9';
}
