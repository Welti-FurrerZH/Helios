using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Application.OfferPrinting;

/// <summary>
/// Alles, was der Druck einer Offerte braucht, als reine Daten (Entwurf «Offerte» 5.7, Paket 4):
/// Kopf, Empfänger, Personen, Beträge, MwSt.-Zeilen, Etappen mit Adressen und Positionen,
/// Verkehrsträger, Texte, Sprache und Währung. <see cref="OfferPrintModelLoader"/> stellt es aus der
/// Offerte und den Ports zusammen; <see cref="OfferPrintComposer"/> macht daraus mit der Druckvorlage
/// ein <c>PrintDocument</c>.
/// </summary>
/// <remarks>
/// Das Modell trägt fertige Namen und Bezeichnungen (Bereich, Typen, Personen, Länder), keine
/// Verweise. Beträge sind die gespeicherten Werte der Offerte; der Druck rechnet nicht selbst
/// (Entwurf 4.9, F-09 und F-18). Leere Texte sind <c>""</c>, nie <c>null</c>.
/// </remarks>
public sealed record OfferPrintModel
{
    /// <summary>Offertnummer.</summary>
    public required string Number { get; init; }

    /// <summary>Titel der Offerte.</summary>
    public string Title { get; init; } = "";

    /// <summary>Offertdatum.</summary>
    public DateOnly OfferDate { get; init; }

    /// <summary>Erster Kundenkontakt.</summary>
    public DateOnly? FirstContactDate { get; init; }

    /// <summary>Besichtigungstermin.</summary>
    public DateOnly? SurveyDate { get; init; }

    /// <summary>Sprache des Dokuments: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</summary>
    public string Language { get; init; } = "de";

    /// <summary>Name des Bereichs.</summary>
    public string DepartmentName { get; init; } = "";

    /// <summary>Name der Sparte.</summary>
    public string BranchName { get; init; } = "";

    /// <summary>Kundennummer; leer ohne Kunde.</summary>
    public string CustomerNumber { get; init; } = "";

    /// <summary>Referenz des Kunden.</summary>
    public string Reference { get; init; } = "";

    /// <summary>Bezeichnung der Zahlungskondition (Typ 1273) in der Sprache des Dokuments.</summary>
    public string PaymentTermText { get; init; } = "";

    /// <summary>Bezeichnung der Kontaktart (Typ 1226) in der Sprache des Dokuments.</summary>
    public string ContactTypeText { get; init; } = "";

    /// <summary>Feld «Volumen».</summary>
    public string VolumeText { get; init; } = "";

    /// <summary>Feld «Objekt» (Altsystem: <c>strValue</c>, Marke <c>[[Wert]]</c>).</summary>
    public string ObjectText { get; init; } = "";

    /// <summary>Kundenadresse mit Kontaktperson; <c>null</c> ohne Adresse.</summary>
    public OfferPrintRecipient? Recipient { get; init; }

    /// <summary>Rechnungsadresse; <c>null</c> ohne.</summary>
    public OfferPrintRecipient? InvoiceRecipient { get; init; }

    /// <summary>Kontaktangaben der Offerte (Reiter «weitere Angaben»).</summary>
    public OfferPrintContactDetails ContactDetails { get; init; } = OfferPrintContactDetails.None;

    /// <summary>Sachbearbeiter.</summary>
    public OfferPrintPerson? Clerk { get; init; }

    /// <summary>Berater/Vermittler (Marke «Aussendienstmitarbeiter»).</summary>
    public OfferPrintPerson? Consultant { get; init; }

    /// <summary>Verkäufer.</summary>
    public OfferPrintPerson? Sales { get; init; }

    /// <summary>Währung des Dokuments.</summary>
    public OfferPrintCurrency Currency { get; init; } = OfferPrintCurrency.Home(OfferPrintCurrency.DefaultHomeCode);

    /// <summary>Die gespeicherten Summen der Offerte.</summary>
    public OfferPrintAmounts Amounts { get; init; } = OfferPrintAmounts.Zero;

    /// <summary>MwSt. je Code in Hauswährung, wie die Summen sie führen.</summary>
    public IReadOnlyList<OfferPrintVatLine> VatLines { get; init; } = [];

    /// <summary>Modus «Pauschal»: der Gesamtbetrag ist von Hand gesetzt.</summary>
    public bool IsFlatRate { get; init; }

    /// <summary>Gesamtrabatt des Kopfs in Prozent.</summary>
    public decimal DiscountPercent { get; init; }

    /// <summary>
    /// Zählen die Positionen optionaler Etappen zum Total (Schalter des Rechenkerns,
    /// <c>PricingOptions.OptionStagesCountInTotal</c>)? Danach richten sich die Zeilen der
    /// Kostenzusammenstellung, damit sie das Total ergeben.
    /// </summary>
    public bool OptionStagesCountInTotal { get; init; } = true;

    /// <summary>Die formatierten Texte der Offerte.</summary>
    public OfferPrintTexts Texts { get; init; } = OfferPrintTexts.Empty;

    /// <summary>Etappen in der Reihenfolge ihrer Nummer, mit Adressen und Positionen.</summary>
    public IReadOnlyList<OfferPrintStage> Stages { get; init; } = [];

    /// <summary>Verkehrsträger in ihrer Reihenfolge.</summary>
    public IReadOnlyList<OfferPrintCarrier> Carriers { get; init; } = [];
}

/// <summary>Empfänger: Adressblock und die Teile, die Marken einzeln einsetzen.</summary>
/// <param name="AddressLines">Zeilen des Adressblocks (Anrede, Name, Kontaktperson, Strasse, Ort).</param>
/// <param name="Name">Name der Adresse (Marke <c>[[Nachname]]</c>).</param>
/// <param name="FirstName">Vorname der Adresse (Marke <c>[[Vorname]]</c>).</param>
/// <param name="LetterSalutation">Briefanrede, z. B. «Sehr geehrter Herr Muster».</param>
/// <param name="ContactFirstName">Vorname der Kontaktperson.</param>
/// <param name="ContactName">Name der Kontaktperson.</param>
/// <param name="Email">E-Mail der Kontaktperson, ersatzweise der Adresse.</param>
public sealed record OfferPrintRecipient(
    IReadOnlyList<string> AddressLines,
    string Name,
    string FirstName,
    string LetterSalutation,
    string ContactFirstName,
    string ContactName,
    string Email);

/// <summary>Kontaktangaben, die an der Offerte selbst stehen.</summary>
public sealed record OfferPrintContactDetails(
    string Person1,
    string Person2,
    string Phone1,
    string Phone2,
    string Mobile,
    string Email)
{
    /// <summary>Ohne Angaben.</summary>
    public static OfferPrintContactDetails None { get; } = new("", "", "", "", "", "");
}

/// <summary>Eine zuständige Person (Benutzer).</summary>
/// <param name="DisplayName">Vor- und Nachname, wie Dokumente ihn schreiben.</param>
/// <param name="Function">Funktion, z. B. «Umzugsberater».</param>
/// <param name="Phone">Telefon direkt.</param>
public sealed record OfferPrintPerson(
    string DisplayName,
    string FirstName,
    string LastName,
    string Function,
    string Phone,
    string Email)
{
    /// <summary>Kürzel (Feld «Initiale»); darf leer sein.</summary>
    public string Initials { get; init; } = string.Empty;
}

/// <summary>Währung des Dokuments.</summary>
/// <param name="Code">ISO-Code der Währung der Offerte, z. B. «EUR»; ohne Fremdwährung die Hauswährung.</param>
/// <param name="Symbol">Symbol der Währung; darf leer sein.</param>
/// <param name="HomeCode">ISO-Code der Hauswährung.</param>
/// <param name="IsForeign">
/// Die Offerte führt eine Fremdwährung: Tabellen und Beträge stehen in ihr (Original: alles
/// ausser CHF, <c>FW:2758-2789</c>). MwSt. gibt es nur in Hauswährung (Vertrag RK-12).
/// </param>
public sealed record OfferPrintCurrency(string Code, string Symbol, string HomeCode, bool IsForeign)
{
    /// <summary>Hauswährung, solange der Druck sie nicht anders erfährt (Register C-005).</summary>
    public const string DefaultHomeCode = "CHF";

    /// <summary>Dokument in Hauswährung.</summary>
    public static OfferPrintCurrency Home(string code) => new(code, "", code, false);
}

/// <summary>Die gespeicherten Summen der Offerte (Paket 2, <c>OfferTotals</c>).</summary>
/// <param name="Subtotal">Nettobetrag (Summe der Zeilen vor Rabatt).</param>
/// <param name="Discount">Rabattbetrag.</param>
/// <param name="TotalExclVat">Gesamtbetrag ohne MwSt.; im Modus «Pauschal» der Pauschalbetrag.</param>
/// <param name="VatAmount">MwSt.; <c>null</c>, wenn keine gerechnet ist.</param>
/// <param name="TotalInclVat">Total inkl. MwSt.; <c>null</c>, wenn keines gerechnet ist.</param>
public sealed record OfferPrintAmounts(
    decimal Subtotal,
    decimal Discount,
    decimal TotalExclVat,
    decimal? VatAmount,
    decimal? TotalInclVat,
    decimal SubtotalForeign,
    decimal DiscountForeign,
    decimal TotalExclVatForeign)
{
    /// <summary>Alles 0.</summary>
    public static OfferPrintAmounts Zero { get; } = new(0m, 0m, 0m, null, null, 0m, 0m, 0m);
}

/// <summary>MwSt. eines Codes.</summary>
/// <param name="Code">Kurzbezeichnung des MwSt.-Codes; leer, wenn keine bekannt ist.</param>
public sealed record OfferPrintVatLine(string Code, decimal RatePercent, decimal BaseAmount, decimal VatAmount);

/// <summary>Die formatierten Texte der Offerte (Reiter «Textinhalte»).</summary>
public sealed record OfferPrintTexts(
    string Intro,
    string OurServices,
    string YourServices,
    string Special,
    string Remarks,
    string Closing,
    string Freight)
{
    /// <summary>Ohne Texte.</summary>
    public static OfferPrintTexts Empty { get; } = new("", "", "", "", "", "", "");
}

/// <summary>Etappe («Bestellung») mit ihren Adressen und Positionen.</summary>
public sealed record OfferPrintStage
{
    /// <summary>Id der Etappe.</summary>
    public Guid Id { get; init; }

    /// <summary>Nummer der Etappe.</summary>
    public int Number { get; init; }

    /// <summary>Bezeichnung.</summary>
    public string Name { get; init; } = "";

    /// <summary>Formatierte Beschreibung («weitere Angaben»).</summary>
    public string DescriptionText { get; init; } = "";

    /// <summary>Datum von.</summary>
    public DateOnly? DateFrom { get; init; }

    /// <summary>Datum bis.</summary>
    public DateOnly? DateTo { get; init; }

    /// <summary>Feld «Datum/Zeit (Text)».</summary>
    public string DateTimeText { get; init; } = "";

    /// <summary>Die Etappe ist eine Option.</summary>
    public bool IsOption { get; init; }

    /// <summary>Lade- und Abladeadressen in ihrer Reihenfolge.</summary>
    public IReadOnlyList<OfferPrintStageAddress> Addresses { get; init; } = [];

    /// <summary>Die Positionen der Etappe.</summary>
    public IReadOnlyList<OfferPrintPosition> Positions { get; init; } = [];
}

/// <summary>Lade- oder Abladeadresse einer Etappe (Abschrift an der Offerte).</summary>
public sealed record OfferPrintStageAddress
{
    /// <summary>Typ der Adresse (Typgruppe 1106): 1 Ladeadresse, 2 Abladeadresse.</summary>
    public int TypeNumber { get; init; }

    /// <summary>Reihenfolge innerhalb der Etappe.</summary>
    public int SortOrder { get; init; }

    public string CompanyName { get; init; } = "";

    public string Name { get; init; } = "";

    public string FirstName { get; init; } = "";

    public string Street1 { get; init; } = "";

    public string Street2 { get; init; } = "";

    public string Zip { get; init; } = "";

    public string City { get; init; } = "";

    /// <summary>Name des Landes in der Sprache des Dokuments.</summary>
    public string CountryName { get; init; } = "";

    public string Floor { get; init; } = "";

    public string Distance { get; init; } = "";

    public string Elevator { get; init; } = "";

    public string Remarks { get; init; } = "";
}

/// <summary>Position einer Etappe mit ihren gespeicherten Beträgen.</summary>
public sealed record OfferPrintPosition
{
    /// <summary>Art der Position.</summary>
    public PriceLineKind Kind { get; init; }

    /// <summary>Reihenfolge innerhalb der Etappe und Art.</summary>
    public int SortOrder { get; init; }

    /// <summary>Artikelnummer; danach ordnet der Druck die Zeilen.</summary>
    public string ItemNumber { get; init; } = "";

    /// <summary>Bezeichnung des Artikels.</summary>
    public string ItemName { get; init; } = "";

    /// <summary>Bezeichnung der Einheit (Typgruppe 1072) in der Sprache des Dokuments.</summary>
    public string UnitText { get; init; } = "";

    /// <summary>Stunden bzw. Periode.</summary>
    public decimal Period { get; init; }

    public decimal Quantity { get; init; }

    public decimal UnitPrice { get; init; }

    public decimal UnitPriceForeign { get; init; }

    public decimal DiscountPercent { get; init; }

    public decimal NetAmount { get; init; }

    public decimal DiscountAmount { get; init; }

    public decimal TotalAmount { get; init; }

    public decimal NetAmountForeign { get; init; }

    public decimal DiscountAmountForeign { get; init; }

    public decimal TotalAmountForeign { get; init; }
}

/// <summary>Verkehrsträger (Reiter «International»).</summary>
public sealed record OfferPrintCarrier
{
    /// <summary>Bezeichnung der Art (Typgruppe 1240).</summary>
    public string TypeText { get; init; } = "";

    public decimal VolumeM3 { get; init; }

    public decimal WeightKg { get; init; }

    public DateOnly? EtsDate { get; init; }

    public string EtsCity { get; init; } = "";

    public DateOnly? EtaDate { get; init; }

    public string EtaCity { get; init; } = "";

    /// <summary>Laufzeit (freier Text).</summary>
    public string Duration { get; init; } = "";

    public int CollisCount { get; init; }

    public DateOnly? PickupDate { get; init; }

    public DateOnly? DeliveryDate { get; init; }

    public DateOnly? PackingDate { get; init; }
}
