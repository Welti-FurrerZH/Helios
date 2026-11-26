using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Application.PrintLayouts;

/// <summary>
/// Mustertexte und Musterwerte der Vorschau in den vier Systemsprachen. Erfundene Angaben, die wie
/// ein Brief aussehen; keine echten Namen oder Adressen.
/// </summary>
internal static class PrintPreviewSamples
{
    public const string DocumentNumber = "2026-0001";
    public const string Contact = "Max Beispiel";
    public const string SubtotalAmount = "684.00";
    public const string VatAmount = "55.40";
    public const string TotalAmount = "739.40";

    /// <summary>Menge, Preis und Betrag der drei Musterzeilen (fertig formatiert, wie der Druck sie erhält).</summary>
    public static IReadOnlyList<(string Quantity, string Price, string Amount)> ItemValues { get; } =
    [
        ("2", "4.50", "9.00"),
        ("1", "480.00", "480.00"),
        ("3", "65.00", "195.00"),
    ];

    /// <summary>Platzhalter, die ein Datum erhalten (Offerte, Auftrag, Rechnung; Auswahl aus dem Altsystem).</summary>
    public static IReadOnlySet<string> DateNames { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "Datum", "OffertDatum", "AuftragsDatum", "RechnungsDatum", "ErsterKundenkontakt", "BesichtigungsTermin",
        "Abholdatum1", "Auslieferungsdatum1", "Packdatum1", "ETSDatum1", "ETADatum1",
    };

    /// <summary>
    /// Musterwerte bekannter Platzhalter (Namen aus der Offerte, <c>docs/geschaeft/offerte-entwurf.md</c>
    /// 5.7). Welche Platzhalter eine Maske wirklich füllt, legt sie selbst fest; hier geht es nur
    /// darum, dass die Vorschau wie ein Brief aussieht.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Values { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["OffertNummer"] = "Q-" + DocumentNumber,
        ["OffertTitel"] = "Umzug Muster",
        ["AuftragsNummer"] = "A-" + DocumentNumber,
        ["RechnungsNummer"] = "R-" + DocumentNumber,
        ["ReferenzNr"] = "REF-4711",
        ["Kundennummer"] = "10001",
        ["Bereich"] = "Umzüge",
        ["Sparte"] = "Privat",
        ["KontaktArt"] = "Telefon",
        ["Zahlungskondition"] = "30 Tage netto",
        ["Rabatt"] = "5",
        ["RabattInProzent"] = "5",
        ["Volumen"] = "35",
        ["Wert"] = "50'000.00",
        ["Nachname"] = "Muster",
        ["Vorname"] = "Anna",
        ["Adresse"] = "Musterstrasse 12, 8000 Zürich",
        ["KontaktVorname"] = "Anna",
        ["KontaktName"] = "Muster",
        ["Kontaktperson1"] = "Anna Muster",
        ["Kontaktperson2"] = "Peter Muster",
        ["KontaktTelefon1"] = "+41 44 000 00 01",
        ["KontaktTelefon2"] = "+41 44 000 00 02",
        ["KontaktHandy"] = "+41 79 000 00 00",
        ["KontaktEMail"] = "anna.muster@example.ch",
        ["Sachbearbeiter"] = Contact,
        ["SachbearbeiterInitialen"] = "MB",
        ["SachbearbeiterName"] = "Beispiel",
        ["SachbearbeiterVorname"] = "Max",
        ["SachbearbeiterFunktion"] = "Disposition",
        ["TelDirekt"] = "+41 44 000 00 00",
        ["EMail"] = "max.beispiel@example.ch",
        ["Aussendienstmitarbeiter"] = "Eva Beispiel",
        ["AussendienstmitarbeiterTelefon"] = "+41 44 000 00 10",
        ["AussendienstmitarbeiterEMail"] = "eva.beispiel@example.ch",
        ["Verkäufer"] = "Urs Beispiel",
        ["VerkäuferTelefon"] = "+41 44 000 00 20",
        ["VerkäuferEMail"] = "urs.beispiel@example.ch",
        ["AbsenderAdresse"] = "Beispiel Umzüge AG, Beispielweg 1, 8000 Zürich",
        ["PauschalBetragNetto"] = SubtotalAmount,
        ["RabattBetrag"] = "34.20",
        ["PauschalBetragBrutto"] = "649.80",
        ["MwStBetrag"] = VatAmount,
        ["TotalInklMwSt"] = TotalAmount,
        ["WaehrungISOCode"] = "CHF",
        ["WaehrungsSymbol"] = "CHF",
        ["LadeAdresse1"] = "Musterstrasse 12",
        ["LadePLZ"] = "8000",
        ["LadeOrt"] = "Zürich",
        ["AbladeAdresse1"] = "Beispielgasse 3",
        ["AbladePLZ"] = "3000",
        ["AbladeOrt"] = "Bern",
    };

    public static Texts For(LanguageCode language) => language.Value switch
    {
        "fr" => French,
        "it" => Italian,
        "en" => English,
        _ => German,
    };

    private static Texts German { get; } = new(
        Address: ["Muster AG", "Frau Anna Muster", "Musterstrasse 12", "8000 Zürich"],
        DateLabel: "Datum",
        NumberLabel: "Nummer",
        ContactLabel: "Sachbearbeiter",
        Subject: "Mustertext",
        Salutation: "Sehr geehrte Frau Muster",
        Body: "<p>Sehr geehrte Frau Muster</p><p>Dies ist ein Mustertext für die Vorschau des Drucklayouts. Er zeigt Schrift, Schriftgrösse und Ränder, wie sie im gedruckten Dokument erscheinen. <strong>Fett</strong>, <em>kursiv</em> und <u>unterstrichen</u> werden übernommen.</p><ul><li>Aufzählung, erster Punkt</li><li>Aufzählung, zweiter Punkt</li></ul>",
        Outro: "<p>Für Fragen stehen wir Ihnen gerne zur Verfügung.</p>",
        TableTitle: "Mustertabelle",
        Quantity: "Menge",
        Description: "Bezeichnung",
        Price: "Preis",
        Amount: "Betrag",
        Items: ["Umzugskarton gross", "Transport Zürich – Bern", "Mitarbeiter je Stunde"],
        Subtotal: "Zwischentotal",
        Vat: "MwSt. 8.1 %",
        Total: "Total CHF",
        Closing: "Freundliche Grüsse",
        NoBody: "Die Druckvorlage hat keinen Haupttext.");

    private static Texts French { get; } = new(
        Address: ["Exemple SA", "Madame Anne Exemple", "Rue de l'Exemple 12", "1000 Lausanne"],
        DateLabel: "Date",
        NumberLabel: "Numéro",
        ContactLabel: "Responsable",
        Subject: "Texte d'exemple",
        Salutation: "Madame,",
        Body: "<p>Madame,</p><p>Ceci est un texte d'exemple pour l'aperçu de la mise en page. Il montre la police, la taille et les marges telles qu'elles apparaissent dans le document imprimé. Le <strong>gras</strong>, l'<em>italique</em> et le <u>souligné</u> sont repris.</p><ul><li>Énumération, premier point</li><li>Énumération, deuxième point</li></ul>",
        Outro: "<p>Nous restons volontiers à votre disposition pour toute question.</p>",
        TableTitle: "Tableau d'exemple",
        Quantity: "Quantité",
        Description: "Désignation",
        Price: "Prix",
        Amount: "Montant",
        Items: ["Carton de déménagement grand", "Transport Lausanne – Berne", "Collaborateur par heure"],
        Subtotal: "Sous-total",
        Vat: "TVA 8.1 %",
        Total: "Total CHF",
        Closing: "Meilleures salutations",
        NoBody: "Le modèle n'a pas de texte principal.");

    private static Texts Italian { get; } = new(
        Address: ["Esempio SA", "Signora Anna Esempio", "Via Esempio 12", "6900 Lugano"],
        DateLabel: "Data",
        NumberLabel: "Numero",
        ContactLabel: "Responsabile",
        Subject: "Testo di esempio",
        Salutation: "Gentile Signora Esempio",
        Body: "<p>Gentile Signora Esempio</p><p>Questo è un testo di esempio per l'anteprima del layout di stampa. Mostra il carattere, la dimensione e i margini come appaiono nel documento stampato. <strong>Grassetto</strong>, <em>corsivo</em> e <u>sottolineato</u> vengono ripresi.</p><ul><li>Elenco, primo punto</li><li>Elenco, secondo punto</li></ul>",
        Outro: "<p>Restiamo volentieri a disposizione per qualsiasi domanda.</p>",
        TableTitle: "Tabella di esempio",
        Quantity: "Quantità",
        Description: "Descrizione",
        Price: "Prezzo",
        Amount: "Importo",
        Items: ["Scatola per trasloco grande", "Trasporto Lugano – Berna", "Collaboratore all'ora"],
        Subtotal: "Totale parziale",
        Vat: "IVA 8.1 %",
        Total: "Totale CHF",
        Closing: "Cordiali saluti",
        NoBody: "Il modello non ha un testo principale.");

    private static Texts English { get; } = new(
        Address: ["Sample Ltd", "Ms Anna Sample", "Sample Street 12", "8000 Zurich"],
        DateLabel: "Date",
        NumberLabel: "Number",
        ContactLabel: "Contact",
        Subject: "Sample text",
        Salutation: "Dear Ms Sample",
        Body: "<p>Dear Ms Sample</p><p>This is a sample text for the print layout preview. It shows the font, font size and margins as they appear in the printed document. <strong>Bold</strong>, <em>italic</em> and <u>underlined</u> text is kept.</p><ul><li>Bullet list, first item</li><li>Bullet list, second item</li></ul>",
        Outro: "<p>Please do not hesitate to contact us if you have any questions.</p>",
        TableTitle: "Sample table",
        Quantity: "Quantity",
        Description: "Description",
        Price: "Price",
        Amount: "Amount",
        Items: ["Moving box large", "Transport Zurich – Bern", "Staff per hour"],
        Subtotal: "Subtotal",
        Vat: "VAT 8.1 %",
        Total: "Total CHF",
        Closing: "Kind regards",
        NoBody: "The template has no main text.");

    /// <summary>Die Mustertexte einer Sprache.</summary>
    internal sealed record Texts(
        IReadOnlyList<string> Address,
        string DateLabel,
        string NumberLabel,
        string ContactLabel,
        string Subject,
        string Salutation,
        string Body,
        string Outro,
        string TableTitle,
        string Quantity,
        string Description,
        string Price,
        string Amount,
        IReadOnlyList<string> Items,
        string Subtotal,
        string Vat,
        string Total,
        string Closing,
        string NoBody);
}
