namespace Helios.Modules.Invoice.Application.Printing;

/// <summary>
/// Beschriftungen der gedruckten Rechnung in den vier Sprachen des Dokuments (Entwurf «Rechnung»
/// 5.7, R-91). Die deutschen Texte folgen der Muster-Rechnung des Auftraggebers («Rechnungs-Nr.»,
/// «Betrifft», «Fakturawert netto», «Zahlungskonditionen», «Ihre Kunden-Nr.» …); die Namen der
/// Rabattstufen 2 bis 4 den Feldern der Maske («Projektrabatt», «Skonto», «Allg. Abzug»).
/// </summary>
public sealed record InvoicePrintLabels
{
    public required string Language { get; init; }

    /// <summary>Titel des PDF einer Rechnung; <c>{0}</c> = Rechnungsnummer. Auch Betreff der Mail.</summary>
    public required string DocumentTitle { get; init; }

    /// <summary>Titel des PDF einer Gutschrift; <c>{0}</c> = Nummer.</summary>
    public required string CreditNoteDocumentTitle { get; init; }

    /// <summary>Überschrift der Rechnung; <c>{0}</c> = Rechnungsnummer.</summary>
    public required string InvoiceHeading { get; init; }

    /// <summary>Überschrift der Gutschrift; <c>{0}</c> = Nummer.</summary>
    public required string CreditNoteHeading { get; init; }

    /// <summary>Seitenangabe rechts neben der Überschrift, wie im Muster «Seite 1/2»; <c>{0}</c> = Seite, <c>{1}</c> = Anzahl Seiten.</summary>
    public required string PageOf { get; init; }

    /// <summary>Überschrift einer Rechnung ohne Nummer (Entwurf).</summary>
    public required string InvoiceWord { get; init; }

    /// <summary>Überschrift einer Gutschrift ohne Nummer (Entwurf).</summary>
    public required string CreditNoteWord { get; init; }

    /// <summary>Vermerk des Entwurfs.</summary>
    public required string Draft { get; init; }

    /// <summary>Zusatz der Kopie.</summary>
    public required string Copy { get; init; }

    public required string Department { get; init; }

    public required string Clerk { get; init; }

    public required string DirectPhone { get; init; }

    public required string Email { get; init; }

    public required string VatNumber { get; init; }

    public required string Date { get; init; }

    public required string CustomerNumber { get; init; }

    public required string DossierNumber { get; init; }

    public required string Subject { get; init; }

    public required string ColumnQuantity { get; init; }

    public required string ColumnDescription { get; init; }

    public required string ColumnUnit { get; init; }

    public required string ColumnPrice { get; init; }

    public required string ColumnAmount { get; init; }

    public required string ColumnVat { get; init; }

    /// <summary>Gruppenkopf; <c>{0}</c> = Auftragsnummer.</summary>
    public required string Order { get; init; }

    /// <summary>Gruppenkopf; <c>{0}</c> = Referenz des Kunden.</summary>
    public required string YourReference { get; init; }

    /// <summary>Unter der Bezeichnung einer Zeile mit Rabatt; <c>{0}</c> = Satz in Prozent.</summary>
    public required string LineDiscount { get; init; }

    public required string NetAmount { get; init; }

    public required string Discount1 { get; init; }

    public required string Discount2 { get; init; }

    public required string Discount3 { get; init; }

    public required string Discount4 { get; init; }

    public required string InvoiceValueNet { get; init; }

    /// <summary>MwSt.-Zeile; <c>{0}</c> = Satz in Prozent, <c>{1}</c> = Bemessungsgrundlage.</summary>
    public required string VatOf { get; init; }

    /// <summary>MwSt.-Zeile einer Gruppe ohne Satz; <c>{0}</c> = Bemessungsgrundlage.</summary>
    public required string VatNone { get; init; }

    public required string Rounding { get; init; }

    public required string Advance { get; init; }

    /// <summary>«Zu bezahlen»; <c>{0}</c> = Währung.</summary>
    public required string Payable { get; init; }

    public required string PaymentTerms { get; init; }

    public required string Bank { get; init; }

    public required string Account { get; init; }

    public required string PayableTo { get; init; }

    public required string Reference { get; init; }

    public required string YourCustomerNumber { get; init; }

    public required string YourDossierNumber { get; init; }

    public required string InvoiceNumber { get; init; }

    public required string CreditNoteNumber { get; init; }

    /// <summary>Neutrale Briefanrede für <c>[[BriefAnrede]]</c>, wenn zur Adresse keine eigene bekannt ist.</summary>
    public required string NeutralSalutation { get; init; }

    /// <summary>Name der Rabattstufe 1 bis 4.</summary>
    public string DiscountName(int level) => level switch
    {
        2 => Discount2,
        3 => Discount3,
        4 => Discount4,
        _ => Discount1,
    };

    /// <summary>Die Beschriftungen einer Sprache; unbekannte Sprachen gelten als Deutsch.</summary>
    public static InvoicePrintLabels For(string? language) => InvoicePrintFormat.Language(language) switch
    {
        "fr" => _french,
        "it" => _italian,
        "en" => _english,
        _ => _german,
    };

    private static readonly InvoicePrintLabels _german = new()
    {
        Language = "de",
        DocumentTitle = "Rechnung {0}",
        CreditNoteDocumentTitle = "Gutschrift {0}",
        InvoiceHeading = "Rechnungs-Nr.: {0}",
        CreditNoteHeading = "Gutschrift-Nr.: {0}",
        PageOf = "Seite {0}/{1}",
        InvoiceWord = "Rechnung",
        CreditNoteWord = "Gutschrift",
        Draft = "Entwurf",
        Copy = "Kopie",
        Department = "Bereich",
        Clerk = "Sachbearbeiter",
        DirectPhone = "Tel. direkt",
        Email = "E-Mail",
        VatNumber = "MwSt-Nr.",
        Date = "Datum",
        CustomerNumber = "Kunden-Nr.",
        DossierNumber = "Dossier-Nr.",
        Subject = "Betrifft",
        ColumnQuantity = "Menge",
        ColumnDescription = "Bezeichnung",
        ColumnUnit = "Einheit",
        ColumnPrice = "Preis",
        ColumnAmount = "Betrag",
        ColumnVat = "MwSt",
        Order = "Auftrag {0}",
        YourReference = "Ihre Referenz: {0}",
        LineDiscount = "Rabatt {0}%",
        NetAmount = "Nettobetrag",
        Discount1 = "Rabatt",
        Discount2 = "Projektrabatt",
        Discount3 = "Skonto",
        Discount4 = "Allg. Abzug",
        InvoiceValueNet = "Fakturawert netto",
        VatOf = "{0}% MwSt von {1}",
        VatNone = "ohne MwSt von {0}",
        Rounding = "Rundung",
        Advance = "Akonto",
        Payable = "Zu bezahlen {0}",
        PaymentTerms = "Zahlungskonditionen",
        Bank = "Bank",
        Account = "Konto",
        PayableTo = "Zahlbar an",
        Reference = "Referenz",
        YourCustomerNumber = "Ihre Kunden-Nr.",
        YourDossierNumber = "Ihre Dossier-Nr.",
        InvoiceNumber = "Rechnungs-Nr.",
        CreditNoteNumber = "Gutschrift-Nr.",
        NeutralSalutation = "Sehr geehrte Damen und Herren",
    };

    private static readonly InvoicePrintLabels _french = new()
    {
        Language = "fr",
        DocumentTitle = "Facture {0}",
        CreditNoteDocumentTitle = "Note de crédit {0}",
        InvoiceHeading = "Facture n° : {0}",
        CreditNoteHeading = "Note de crédit n° : {0}",
        PageOf = "Page {0}/{1}",
        InvoiceWord = "Facture",
        CreditNoteWord = "Note de crédit",
        Draft = "projet",
        Copy = "copie",
        Department = "Département",
        Clerk = "Responsable",
        DirectPhone = "Tél. direct",
        Email = "E-mail",
        VatNumber = "N° TVA",
        Date = "Date",
        CustomerNumber = "N° client",
        DossierNumber = "N° dossier",
        Subject = "Concerne",
        ColumnQuantity = "Quantité",
        ColumnDescription = "Désignation",
        ColumnUnit = "Unité",
        ColumnPrice = "Prix",
        ColumnAmount = "Montant",
        ColumnVat = "TVA",
        Order = "Commande {0}",
        YourReference = "Votre référence : {0}",
        LineDiscount = "Rabais {0}%",
        NetAmount = "Montant net",
        Discount1 = "Rabais",
        Discount2 = "Rabais de projet",
        Discount3 = "Escompte",
        Discount4 = "Déduction générale",
        InvoiceValueNet = "Valeur facturée nette",
        VatOf = "TVA {0}% de {1}",
        VatNone = "sans TVA de {0}",
        Rounding = "Arrondi",
        Advance = "Acompte",
        Payable = "À payer {0}",
        PaymentTerms = "Conditions de paiement",
        Bank = "Banque",
        Account = "Compte",
        PayableTo = "Payable à",
        Reference = "Référence",
        YourCustomerNumber = "Votre n° client",
        YourDossierNumber = "Votre n° dossier",
        InvoiceNumber = "Facture n°",
        CreditNoteNumber = "Note de crédit n°",
        NeutralSalutation = "Madame, Monsieur",
    };

    private static readonly InvoicePrintLabels _italian = new()
    {
        Language = "it",
        DocumentTitle = "Fattura {0}",
        CreditNoteDocumentTitle = "Nota di credito {0}",
        InvoiceHeading = "Fattura n.: {0}",
        CreditNoteHeading = "Nota di credito n.: {0}",
        PageOf = "Pagina {0}/{1}",
        InvoiceWord = "Fattura",
        CreditNoteWord = "Nota di credito",
        Draft = "bozza",
        Copy = "copia",
        Department = "Reparto",
        Clerk = "Responsabile",
        DirectPhone = "Tel. diretto",
        Email = "E-mail",
        VatNumber = "N. IVA",
        Date = "Data",
        CustomerNumber = "N. cliente",
        DossierNumber = "N. dossier",
        Subject = "Oggetto",
        ColumnQuantity = "Quantità",
        ColumnDescription = "Descrizione",
        ColumnUnit = "Unità",
        ColumnPrice = "Prezzo",
        ColumnAmount = "Importo",
        ColumnVat = "IVA",
        Order = "Ordine {0}",
        YourReference = "Vs. riferimento: {0}",
        LineDiscount = "Sconto {0}%",
        NetAmount = "Importo netto",
        Discount1 = "Sconto",
        Discount2 = "Sconto progetto",
        Discount3 = "Sconto cassa",
        Discount4 = "Deduzione generale",
        InvoiceValueNet = "Valore fatturato netto",
        VatOf = "IVA {0}% di {1}",
        VatNone = "senza IVA di {0}",
        Rounding = "Arrotondamento",
        Advance = "Acconto",
        Payable = "Da pagare {0}",
        PaymentTerms = "Condizioni di pagamento",
        Bank = "Banca",
        Account = "Conto",
        PayableTo = "Pagabile a",
        Reference = "Riferimento",
        YourCustomerNumber = "Vs. n. cliente",
        YourDossierNumber = "Vs. n. dossier",
        InvoiceNumber = "Fattura n.",
        CreditNoteNumber = "Nota di credito n.",
        NeutralSalutation = "Gentili Signore, egregi Signori",
    };

    private static readonly InvoicePrintLabels _english = new()
    {
        Language = "en",
        DocumentTitle = "Invoice {0}",
        CreditNoteDocumentTitle = "Credit note {0}",
        InvoiceHeading = "Invoice no.: {0}",
        CreditNoteHeading = "Credit note no.: {0}",
        PageOf = "Page {0}/{1}",
        InvoiceWord = "Invoice",
        CreditNoteWord = "Credit note",
        Draft = "draft",
        Copy = "copy",
        Department = "Department",
        Clerk = "Contact person",
        DirectPhone = "Direct phone",
        Email = "E-mail",
        VatNumber = "VAT no.",
        Date = "Date",
        CustomerNumber = "Customer no.",
        DossierNumber = "File no.",
        Subject = "Subject",
        ColumnQuantity = "Quantity",
        ColumnDescription = "Description",
        ColumnUnit = "Unit",
        ColumnPrice = "Price",
        ColumnAmount = "Amount",
        ColumnVat = "VAT",
        Order = "Order {0}",
        YourReference = "Your reference: {0}",
        LineDiscount = "Discount {0}%",
        NetAmount = "Net amount",
        Discount1 = "Discount",
        Discount2 = "Project discount",
        Discount3 = "Cash discount",
        Discount4 = "General deduction",
        InvoiceValueNet = "Net invoice value",
        VatOf = "{0}% VAT on {1}",
        VatNone = "no VAT on {0}",
        Rounding = "Rounding",
        Advance = "Payment on account",
        Payable = "Amount due {0}",
        PaymentTerms = "Payment terms",
        Bank = "Bank",
        Account = "Account",
        PayableTo = "Payable to",
        Reference = "Reference",
        YourCustomerNumber = "Your customer no.",
        YourDossierNumber = "Your file no.",
        InvoiceNumber = "Invoice no.",
        CreditNoteNumber = "Credit note no.",
        NeutralSalutation = "Dear Sir or Madam",
    };
}
