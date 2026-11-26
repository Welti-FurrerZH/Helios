using System.Text;
using Helios.Modules.SystemAdmin.Domain.Companies;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Identity;

/// <summary>
/// Firma, in der sich Benutzer anmelden. Die Id der Firma ist zugleich der Mandant aller
/// firmenbezogenen Daten.
/// </summary>
/// <remarks>
/// <para>
/// Altsystem: <c>tblCompany</c> mit der Adresszeile aus <c>tblCompanyDetail</c>. Name und
/// «Anmeldung erlaubt» braucht die Anmeldung; die übrigen Angaben pflegt die Maske «Firma»
/// (<see cref="ChangeProfile"/>).
/// </para>
/// <para>
/// <c>tblCompanyDetail</c> erlaubte mehrere Adresszeilen je Firma. Gelesen wurde davon immer
/// nur eine (Rechnungen die erste, Auswertungen jene mit <c>intType = 1</c>); Auswertungen ohne
/// diese Einschränkung lieferten bei mehreren Zeilen doppelte Ergebnisse. Die Firma hat hier
/// deshalb genau eine Adresse.
/// </para>
/// </remarks>
public sealed class Company : GlobalEntity<TenantId>
{
    public const int NameMaxLength = 200;
    public const int BusinessMaxLength = 200;
    public const int VatNumberMaxLength = 50;
    public const int PostAccountNumberMax = 999_999_999;
    public const int PostAccountDisplayMaxLength = 50;
    public const int EsrRecordTypeMax = 99;
    public const int PaymentReferencePrefixMaxLength = 10;
    public const int AdvertisementTextMaxLength = 2000;
    public const int PrinterMaxLength = 100;
    public const int PathMaxLength = 260;
    public const int ContactPersonMaxLength = 200;
    public const int StreetMaxLength = 200;
    public const int HouseNumberMaxLength = 50;
    public const int PostalCodeMaxLength = 20;
    public const int CityMaxLength = 100;
    public const int StateMaxLength = 100;
    public const int PhoneMaxLength = 50;
    public const int EmailMaxLength = 200;
    public const int WebsiteMaxLength = 200;

    private Company(TenantId id)
        : base(id)
    {
    }

    private Company()
    {
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Nur Firmen mit dieser Markierung erscheinen in der Anmeldung (<c>IsLoginAllowed</c>).</summary>
    public bool IsLoginAllowed { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblCompany.intCompanyID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    // ---- Allgemein -----------------------------------------------------------

    /// <summary>Tätigkeit der Firma (Feld «Geschäft»).</summary>
    public string Business { get; private set; } = string.Empty;

    /// <summary>Hauswährung: Id einer Währung der Finanz-Stammdaten; nicht geprüft, siehe <see cref="CompanyProfile.CurrencyId"/>.</summary>
    public Guid? CurrencyId { get; private set; }

    /// <summary>
    /// Preisliste der Firma: Id einer Preisliste des Moduls Artikel (Maske «Artikelpreise»); nicht
    /// geprüft, siehe <see cref="CompanyProfile.PriceListId"/>. Sie ist die Standardpreisliste der
    /// Preisfindung, wenn weder Beleg noch Kunde noch Bereich eine Preisliste nennen.
    /// </summary>
    public Guid? PriceListId { get; private set; }

    /// <summary>Mehrwertsteuer-Nummer.</summary>
    public string VatNumber { get; private set; } = string.Empty;

    /// <summary>Das Valutadatum einer Rechnung darf geändert werden (Altsystem: <c>IsWorkFlow</c>).</summary>
    public bool IsInvoiceValueDateEditable { get; private set; }

    /// <summary>Buchungsabschluss: bis und mit diesem Tag ist die Periode abgeschlossen.</summary>
    public DateOnly? PeriodClosingDate { get; private set; }

    // ---- Zahlungsangaben der Rechnung ------------------------------------------

    /// <summary>QR-IBAN ohne Leerzeichen, in Grossbuchstaben; leer, wenn keine erfasst ist.</summary>
    public string QrIban { get; private set; } = string.Empty;

    /// <summary>Postkonto als Zahl; <c>null</c>, wenn die Zahlungsreferenz mit den Angaben der Bank gebildet wird.</summary>
    public int? PostAccountNumber { get; private set; }

    /// <summary>Postkonto, wie es gedruckt wird.</summary>
    public string PostAccountDisplay { get; private set; } = string.Empty;

    /// <summary>Belegart der Codierzeile (0 bis 99).</summary>
    public int? EsrRecordType { get; private set; }

    /// <summary>Ziffern vor der Kundennummer in der Zahlungsreferenz.</summary>
    public string PaymentReferencePrefix { get; private set; } = string.Empty;

    /// <summary>Die Zahlungsreferenz enthält keine Kundennummer.</summary>
    public bool OmitCustomerInPaymentReference { get; private set; }

    /// <summary>Text auf dem Zahlteil der Rechnung als reiner Text; Zeilenumbrüche sind <c>\n</c>.</summary>
    public string AdvertisementText { get; private set; } = string.Empty;

    // ---- Drucker ---------------------------------------------------------------

    public string RedPaperPrinter { get; private set; } = string.Empty;

    public string BluePaperPrinter { get; private set; } = string.Empty;

    public string InvoicePrinter { get; private set; } = string.Empty;

    // ---- Verzeichnisse der Dokumente ---------------------------------------------

    public string DocumentPath { get; private set; } = string.Empty;

    public string TemplatePath { get; private set; } = string.Empty;

    public string SavePath { get; private set; } = string.Empty;

    // ---- Adresse und Kontakt ------------------------------------------------------

    public string ContactPerson { get; private set; } = string.Empty;

    public string Street { get; private set; } = string.Empty;

    public string HouseNumber { get; private set; } = string.Empty;

    public string PostalCode { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    public string State { get; private set; } = string.Empty;

    public string Phone { get; private set; } = string.Empty;

    public string Phone2 { get; private set; } = string.Empty;

    public string Mobile { get; private set; } = string.Empty;

    public string Fax { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string Website { get; private set; } = string.Empty;

    // ---- Verweise des Altsystems auf Stammdaten, die es hier noch nicht gibt ------------

    /// <summary>Sprache der Firma (<c>tblCompany.intLanguageID</c>): Vorgabe für neue Kunden.</summary>
    public int? LanguageLegacyId { get; private set; }

    /// <summary>
    /// Preisliste der Firma als Schlüssel des Altsystems (<c>tblCompany.intPriceID</c>): Vorgabe
    /// für Kunden und Rechnungen ohne eigene Preisliste. Die Datenübernahme setzt daraus
    /// <see cref="PriceListId"/> (<see cref="AdoptLegacyPriceList"/>), sobald die Preislisten
    /// übernommen sind. Ändert oder leert ein Benutzer die Preisliste, entfällt der Schlüssel:
    /// Was der Benutzer entschieden hat, überschreibt eine erneute Übernahme nicht.
    /// </summary>
    public int? PriceListLegacyId { get; private set; }

    /// <summary>Land der Adresse (<c>tblCompanyDetail.intCountryID</c>).</summary>
    public int? CountryLegacyId { get; private set; }

    /// <summary>Adresszeile des Altsystems, aus der Adresse und Kontakt stammen (<c>tblCompanyDetail.intCompanyDID</c>).</summary>
    public int? ContactLegacyId { get; private set; }

    public static Company Create(TenantId id, string? name, bool isLoginAllowed, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Firma darf nicht leer sein.", nameof(id));
        }

        var company = new Company(id) { LegacyId = legacyId };
        company.Change(name, isLoginAllowed);
        return company;
    }

    public void Change(string? name, bool isLoginAllowed)
    {
        Name = RequiredName(name);
        IsLoginAllowed = isLoginAllowed;
    }

    /// <summary>Ordnet einer bestehenden Firma den Schlüssel des Altsystems zu (Datenübernahme).</summary>
    public void LinkLegacy(int legacyId) => LegacyId = legacyId;

    /// <summary>Erlaubt oder sperrt die Anmeldung in dieser Firma. Gesperrt kann sich niemand mehr anmelden.</summary>
    public void SetLoginAllowed(bool isLoginAllowed) => IsLoginAllowed = isLoginAllowed;

    /// <summary>Die Angaben der Maske «Firma» im gespeicherten Stand.</summary>
    public CompanyProfile ToProfile() => new()
    {
        Name = Name,
        Business = Business,
        CurrencyId = CurrencyId,
        PriceListId = PriceListId,
        VatNumber = VatNumber,
        IsInvoiceValueDateEditable = IsInvoiceValueDateEditable,
        PeriodClosingDate = PeriodClosingDate,
        QrIban = QrIban,
        PostAccountNumber = PostAccountNumber,
        PostAccountDisplay = PostAccountDisplay,
        EsrRecordType = EsrRecordType,
        PaymentReferencePrefix = PaymentReferencePrefix,
        OmitCustomerInPaymentReference = OmitCustomerInPaymentReference,
        AdvertisementText = AdvertisementText,
        RedPaperPrinter = RedPaperPrinter,
        BluePaperPrinter = BluePaperPrinter,
        InvoicePrinter = InvoicePrinter,
        DocumentPath = DocumentPath,
        TemplatePath = TemplatePath,
        SavePath = SavePath,
        ContactPerson = ContactPerson,
        Street = Street,
        HouseNumber = HouseNumber,
        PostalCode = PostalCode,
        City = City,
        State = State,
        Phone = Phone,
        Phone2 = Phone2,
        Mobile = Mobile,
        Fax = Fax,
        Email = Email,
        Website = Website,
    };

    /// <summary>
    /// Ändert die Angaben der Maske «Firma». Alle Werte werden zuerst geprüft; nach einem Fehler
    /// ist die Firma unverändert.
    /// </summary>
    public void ChangeProfile(CompanyProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var name = RequiredName(profile.Name);
        var business = Line(profile.Business, BusinessMaxLength, "systemadmin.company.business_invalid", "Das Geschäft");
        var vatNumber = Line(profile.VatNumber, VatNumberMaxLength, "systemadmin.company.vat_number_invalid", "Die MWST-Nummer");
        var qrIban = ValidIban(profile.QrIban);
        var postAccountNumber = InRange(
            profile.PostAccountNumber, PostAccountNumberMax, "systemadmin.company.post_account_number_invalid", "Die Postkonto-Nummer");
        var postAccountDisplay = Line(
            profile.PostAccountDisplay, PostAccountDisplayMaxLength, "systemadmin.company.post_account_display_invalid", "Das Postkonto-Format");
        var esrRecordType = InRange(profile.EsrRecordType, EsrRecordTypeMax, "systemadmin.company.esr_record_type_invalid", "Die Belegart");
        var referencePrefix = Digits(profile.PaymentReferencePrefix);
        var advertisementText = MultiLine(profile.AdvertisementText);
        var redPaperPrinter = Line(profile.RedPaperPrinter, PrinterMaxLength, "systemadmin.company.red_paper_printer_invalid", "Der erste Drucker");
        var bluePaperPrinter = Line(profile.BluePaperPrinter, PrinterMaxLength, "systemadmin.company.blue_paper_printer_invalid", "Der Drucker (Blue Paper)");
        var invoicePrinter = Line(profile.InvoicePrinter, PrinterMaxLength, "systemadmin.company.invoice_printer_invalid", "Der Drucker (Rechnung)");
        var documentPath = Line(profile.DocumentPath, PathMaxLength, "systemadmin.company.document_path_invalid", "Das Verzeichnis für Dokumente");
        var templatePath = Line(profile.TemplatePath, PathMaxLength, "systemadmin.company.template_path_invalid", "Das Verzeichnis für Dokumentenvorlagen");
        var savePath = Line(profile.SavePath, PathMaxLength, "systemadmin.company.save_path_invalid", "Das Verzeichnis für gespeicherte Dokumente");
        var contactPerson = Line(profile.ContactPerson, ContactPersonMaxLength, "systemadmin.company.contact_person_invalid", "Der Name des Kontakts");
        var street = Line(profile.Street, StreetMaxLength, "systemadmin.company.street_invalid", "Die Strasse");
        var houseNumber = Line(profile.HouseNumber, HouseNumberMaxLength, "systemadmin.company.house_number_invalid", "Die Hausnummer");
        var postalCode = Line(profile.PostalCode, PostalCodeMaxLength, "systemadmin.company.postal_code_invalid", "Die Postleitzahl");
        var city = Line(profile.City, CityMaxLength, "systemadmin.company.city_invalid", "Der Ort");
        var state = Line(profile.State, StateMaxLength, "systemadmin.company.state_invalid", "Der Kanton");
        var phone = Line(profile.Phone, PhoneMaxLength, "systemadmin.company.phone_invalid", "Die Telefonnummer");
        var phone2 = Line(profile.Phone2, PhoneMaxLength, "systemadmin.company.phone2_invalid", "Die Telefonnummer G");
        var mobile = Line(profile.Mobile, PhoneMaxLength, "systemadmin.company.mobile_invalid", "Die Mobilnummer");
        var fax = Line(profile.Fax, PhoneMaxLength, "systemadmin.company.fax_invalid", "Die Faxnummer");
        var email = ValidEmail(profile.Email);
        var website = Line(profile.Website, WebsiteMaxLength, "systemadmin.company.website_invalid", "Die URL");
        Guid? priceListId = profile.PriceListId is { } listId && listId != Guid.Empty ? listId : null;

        Name = name;
        Business = business;
        CurrencyId = profile.CurrencyId is { } currencyId && currencyId != Guid.Empty ? currencyId : null;

        // Wer die Preisliste ändert oder leert, hat entschieden: Der Schlüssel des Altsystems
        // entfällt, damit die Datenübernahme die alte Preisliste nicht wieder einträgt.
        if (priceListId != PriceListId)
        {
            PriceListLegacyId = null;
        }

        PriceListId = priceListId;
        VatNumber = vatNumber;
        IsInvoiceValueDateEditable = profile.IsInvoiceValueDateEditable;
        PeriodClosingDate = profile.PeriodClosingDate;
        QrIban = qrIban;
        PostAccountNumber = postAccountNumber;
        PostAccountDisplay = postAccountDisplay;
        EsrRecordType = esrRecordType;
        PaymentReferencePrefix = referencePrefix;
        OmitCustomerInPaymentReference = profile.OmitCustomerInPaymentReference;
        AdvertisementText = advertisementText;
        RedPaperPrinter = redPaperPrinter;
        BluePaperPrinter = bluePaperPrinter;
        InvoicePrinter = invoicePrinter;
        DocumentPath = documentPath;
        TemplatePath = templatePath;
        SavePath = savePath;
        ContactPerson = contactPerson;
        Street = street;
        HouseNumber = houseNumber;
        PostalCode = postalCode;
        City = city;
        State = state;
        Phone = phone;
        Phone2 = phone2;
        Mobile = mobile;
        Fax = fax;
        Email = email;
        Website = website;
    }

    /// <summary>
    /// Hält die Verweise des Altsystems auf Stammdaten fest, die es hier noch nicht gibt
    /// (Datenübernahme). <c>null</c> lässt den jeweiligen Wert unverändert.
    /// </summary>
    public void LinkLegacyReferences(int? languageId, int? priceListId, int? countryId, int? contactId)
    {
        LanguageLegacyId = languageId ?? LanguageLegacyId;
        PriceListLegacyId = priceListId ?? PriceListLegacyId;
        CountryLegacyId = countryId ?? CountryLegacyId;
        ContactLegacyId = contactId ?? ContactLegacyId;
    }

    /// <summary>
    /// Nur für die Datenübernahme: trägt die Preisliste ein, sobald die Preislisten übernommen sind.
    /// </summary>
    /// <remarks>
    /// Eingetragen wird nur, wenn die Firma den Schlüssel des Altsystems noch führt
    /// (<see cref="PriceListLegacyId"/>) und noch keine Preisliste eingetragen ist. Hat ein
    /// Benutzer die Preisliste geändert oder geleert, fehlt der Schlüssel (siehe
    /// <see cref="ChangeProfile"/>), und die Übernahme lässt die Angabe in Ruhe. Der Schlüssel
    /// bleibt nach dem Eintragen bestehen; er zeigt, woher die Preisliste stammt.
    /// </remarks>
    /// <param name="priceListId">Preisliste zu <see cref="PriceListLegacyId"/>; <c>null</c> lässt die Firma unverändert.</param>
    /// <returns>Ob die Preisliste eingetragen wurde.</returns>
    public bool AdoptLegacyPriceList(Guid? priceListId)
    {
        if (PriceListLegacyId is null || PriceListId is not null || priceListId is not { } id || id == Guid.Empty)
        {
            return false;
        }

        PriceListId = id;
        return true;
    }

    private static string RequiredName(string? name) =>
        Text.Required(name, NameMaxLength, "systemadmin.company.name_invalid", "Der Name der Firma");

    /// <summary>Einzeiliger Text: Steuerzeichen werden zu Leerzeichen, Leerraum am Rand entfällt.</summary>
    private static string Line(string? value, int maxLength, string rule, string what) =>
        Text.Limit(SingleLine(value), maxLength, rule, what);

    private static string SingleLine(string? value)
    {
        var source = value ?? string.Empty;
        var builder = new StringBuilder(source.Length);
        foreach (var character in source)
        {
            builder.Append(char.IsControl(character) ? ' ' : character);
        }

        return builder.ToString();
    }

    /// <summary>Mehrzeiliger reiner Text: Zeilenumbrüche werden zu <c>\n</c>, übrige Steuerzeichen (ausser Tabulator) entfallen.</summary>
    private static string MultiLine(string? value)
    {
        var source = (value ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var builder = new StringBuilder(source.Length);
        foreach (var character in source)
        {
            if (character is '\n' or '\t' || !char.IsControl(character))
            {
                builder.Append(character);
            }
        }

        var text = builder.ToString().Trim();
        if (text.Length > AdvertisementTextMaxLength)
        {
            throw new BusinessRuleViolationException(
                "systemadmin.company.advertisement_text_invalid",
                $"Der Werbetext darf höchstens {AdvertisementTextMaxLength} Zeichen lang sein.");
        }

        return text;
    }

    private static int? InRange(int? value, int max, string rule, string what)
    {
        if (value is < 0 || value > max)
        {
            throw new BusinessRuleViolationException(rule, $"{what} muss zwischen 0 und {max} liegen.");
        }

        return value;
    }

    private static string Digits(string? value)
    {
        const string rule = "systemadmin.company.payment_reference_prefix_invalid";
        var text = Text.Limit(value, PaymentReferencePrefixMaxLength, rule, "Der Vorsatz der Zahlungsreferenz");
        if (text.Any(character => character is < '0' or > '9'))
        {
            throw new BusinessRuleViolationException(rule, "Der Vorsatz der Zahlungsreferenz darf nur Ziffern enthalten.");
        }

        return text;
    }

    private static string ValidIban(string? value)
    {
        var iban = Iban.Normalize(value);
        if (iban.Length > 0 && !Iban.IsValid(iban))
        {
            throw new BusinessRuleViolationException("systemadmin.company.qr_iban_invalid", "Die QR-IBAN ist keine gültige IBAN.");
        }

        return iban;
    }

    private static string ValidEmail(string? value)
    {
        const string rule = "systemadmin.company.email_invalid";
        var email = Line(value, EmailMaxLength, rule, "Die E-Mail-Adresse");
        if (email.Length == 0)
        {
            return email;
        }

        var at = email.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at != email.LastIndexOf('@') || at == email.Length - 1 || email.Any(char.IsWhiteSpace))
        {
            throw new BusinessRuleViolationException(rule, "Die E-Mail-Adresse ist ungültig.");
        }

        return email;
    }
}
