namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Die änderbaren Angaben des Kopfs eines Auftrags (Entwurf Auftrag 3.2; Altsystem
/// <c>tblOrder</c>). Dient zum Anlegen und Ändern (<c>UpdateOrder</c>) und als Abbild für die
/// Anzeige.
/// </summary>
/// <remarks>
/// <para>
/// Nicht hier stehen die festen Angaben aus der Anlage (Nummer, Bereich, Sparte, Dossier, Offerte,
/// Haupt- und Referenzauftrag, Sprache; <see cref="OrderOrigin"/>), der Status (nie von Hand) und
/// der Kurs (<see cref="OrderEntry.SetExchangeRate"/>).
/// </para>
/// <para>
/// Felder ohne Oberfläche (Rechnungsadresse, verantwortliche Person, Barrechnung, Rabattstufen 2–4)
/// werden aufbewahrt: Die Oberfläche schickt sie unverändert zurück.
/// </para>
/// <para>
/// Leere Ids (<see cref="Guid.Empty"/>) heissen «kein Verweis». Typnummern sind 0, wenn nichts
/// gewählt ist.
/// </para>
/// </remarks>
public sealed record OrderHeaderData
{
    /// <summary>Auftragsart, Typgruppe <see cref="OrderTypeGroups.OrderType"/> (<c>intOrderTyp</c>).</summary>
    public int OrderTypeNumber { get; init; }

    /// <summary>Debitor (<c>intCustomerID</c>): Id eines Kunden. Pflicht beim Anlegen und Ändern prüft die Anwendung; Altdaten ohne Kunde bleiben unverändert.</summary>
    public Guid? CustomerId { get; init; }

    /// <summary>Kundenadresse (<c>intAddrID</c>); fehlt sie, gilt die Adresse des Kunden.</summary>
    public Guid? CustomerAddressId { get; init; }

    /// <summary>Kontaktperson der Kundenadresse (<c>intAddrDID</c>).</summary>
    public Guid? CustomerContactId { get; init; }

    /// <summary>Rechnungsadresse (<c>intAcountAddrID</c>); ohne Oberfläche, gelesen von Papieren und Auswertungen.</summary>
    public Guid? AccountAddressId { get; init; }

    /// <summary>Kontaktperson der Rechnungsadresse (<c>intAcountAddrDID</c>).</summary>
    public Guid? AccountContactId { get; init; }

    /// <summary>Buchender Agent (<c>intAgentAddrID</c>).</summary>
    public Guid? BookingAgentAddressId { get; init; }

    /// <summary>Kontaktperson des buchenden Agenten (<c>intAgentAddrDID</c>).</summary>
    public Guid? BookingAgentContactId { get; init; }

    /// <summary>Agent am Abgangsort (<c>intOriginAgentAddrID</c>).</summary>
    public Guid? OriginAgentAddressId { get; init; }

    /// <summary>Kontaktperson des Agenten am Abgangsort (<c>intOriginAgentAddrDID</c>).</summary>
    public Guid? OriginAgentContactId { get; init; }

    /// <summary>Agent am Bestimmungsort (<c>intDestinationAgentAddrID</c>).</summary>
    public Guid? DestinationAgentAddressId { get; init; }

    /// <summary>Kontaktperson des Agenten am Bestimmungsort (<c>intDestinationAgentAddrDID</c>).</summary>
    public Guid? DestinationAgentContactId { get; init; }

    /// <summary>Titel (<c>strOrderTitle</c>), höchstens 500 Zeichen.</summary>
    public string? Title { get; init; }

    /// <summary>Auftragsdatum (<c>dtmOrderDate</c>); Stichtag für Preis und Kurs (Reg. C-037). Pflicht.</summary>
    public DateOnly OrderDate { get; init; }

    /// <summary>Datum des Erstkontakts (<c>dtmFirstContactDate</c>).</summary>
    public DateOnly? FirstContactDate { get; init; }

    /// <summary>Datum der Besichtigung (<c>dtmSurveyDate</c>); nur mit <see cref="IsVisitRequired"/>, sonst geleert.</summary>
    public DateOnly? SurveyDate { get; init; }

    /// <summary>«Besichtigung» (<c>IsVisitRequired</c>).</summary>
    public bool IsVisitRequired { get; init; }

    /// <summary>Referenz des Kunden (<c>strCustomerOrderNo1</c>), höchstens 100 Zeichen.</summary>
    public string? CustomerReference { get; init; }

    /// <summary>Sachbearbeiter (<c>intOrderUserID</c>); zwischen Modulen <c>ResponsibleUserId</c>.</summary>
    public Guid? ResponsibleUserId { get; init; }

    /// <summary>Berater oder Vermittler (<c>intExternalUserID</c>); zwischen Modulen <c>ConsultantUserId</c>.</summary>
    public Guid? ExternalUserId { get; init; }

    /// <summary>Verkäufer (<c>intAccountManagerUserID</c>); zwischen Modulen <c>SalesUserId</c>.</summary>
    public Guid? AccountManagerUserId { get; init; }

    /// <summary>Verantwortliche Person (<c>strResponsiblePerson</c>); ohne Oberfläche, gedruckt.</summary>
    public string? ResponsiblePerson { get; init; }

    /// <summary>Kontaktperson 1 (<c>strContacPerson1</c>).</summary>
    public string? Contact1 { get; init; }

    /// <summary>Kontaktperson 2 (<c>strContacPerson2</c>).</summary>
    public string? Contact2 { get; init; }

    /// <summary>Telefon 1 (<c>strContacTel1</c>).</summary>
    public string? Phone1 { get; init; }

    /// <summary>Telefon 2 (<c>strContacTel2</c>).</summary>
    public string? Phone2 { get; init; }

    /// <summary>Mobile (<c>strContactMobile</c>).</summary>
    public string? Mobile { get; init; }

    /// <summary>Interne Kostenstelle (alt <c>strContactFax</c>, in der Maske «Mobile/Int. KST»).</summary>
    public string? InternalCostCenter { get; init; }

    /// <summary>E-Mail (<c>strContactEMail</c>).</summary>
    public string? Email { get; init; }

    /// <summary>Erreichbar von (<c>dtmContactTime1</c>).</summary>
    public TimeOnly? ReachableFrom { get; init; }

    /// <summary>Erreichbar bis (<c>dtmContactTime2</c>).</summary>
    public TimeOnly? ReachableTo { get; init; }

    /// <summary>Kontaktart, Typgruppe <see cref="OrderTypeGroups.ContactType"/>.</summary>
    public int ContactTypeNumber { get; init; }

    /// <summary>Lieferart, Typgruppe <see cref="OrderTypeGroups.DeliveryType"/>.</summary>
    public int DeliveryTypeNumber { get; init; }

    /// <summary>Zahlungskondition, Typgruppe <see cref="OrderTypeGroups.PaymentTerm"/>.</summary>
    public int PaymentTermNumber { get; init; }

    /// <summary>Preisliste (<c>intPriceID</c>); leer = Standardpreisliste der Firma.</summary>
    public Guid? PriceListId { get; init; }

    /// <summary>Währung (<c>intCurrencyID</c>); leer = Hauswährung, der Kurs ist dann 1.</summary>
    public Guid? CurrencyId { get; init; }

    /// <summary>Pauschal-Modus (<c>IsFlatRate</c>): der Benutzer gibt den Gesamtbetrag ein (R-21).</summary>
    public bool IsFlatRate { get; init; }

    /// <summary>Pauschalbetrag in Hauswährung (<c>decGrossFlatRate</c>); ohne Pauschal-Modus 0.</summary>
    public decimal FlatTotal { get; init; }

    /// <summary>Pauschalbetrag in Fremdwährung (<c>decGrossFlatRateFC</c>); ohne Pauschal-Modus 0.</summary>
    public decimal FlatTotalForeign { get; init; }

    /// <summary>Gesamtrabatt in Prozent, Stufe 1 (<c>decDiscount</c>).</summary>
    public decimal DiscountPercent { get; init; }

    /// <summary>Rabattstufe 2 in Prozent (<c>decDiscount2</c>); ohne Oberfläche.</summary>
    public decimal Discount2Percent { get; init; }

    /// <summary>Rabattstufe 3 in Prozent (<c>decDiscount3</c>); ohne Oberfläche.</summary>
    public decimal Discount3Percent { get; init; }

    /// <summary>Rabattstufe 4 in Prozent (<c>decDiscount4</c>); ohne Oberfläche.</summary>
    public decimal Discount4Percent { get; init; }

    /// <summary>Barrechnung (<c>IsCashInvoice</c>); ohne Oberfläche, gelesen von Rechnung und Auftragsscheinen.</summary>
    public bool IsCashInvoice { get; init; }

    /// <summary>Einleitung (Text-Schlüssel 5), formatiert.</summary>
    public string? TextIntroduction { get; init; }

    /// <summary>Unsere Leistungen (Text-Schlüssel 1), formatiert.</summary>
    public string? TextOurServices { get; init; }

    /// <summary>Ihre Leistungen (Text-Schlüssel 2), formatiert.</summary>
    public string? TextYourServices { get; init; }

    /// <summary>Spezielles (Text-Schlüssel 3), formatiert.</summary>
    public string? TextSpecial { get; init; }

    /// <summary>Bemerkungen (Text-Schlüssel 4), formatiert.</summary>
    public string? TextRemarks { get; init; }

    /// <summary>Schluss (Text-Schlüssel 6), formatiert.</summary>
    public string? TextClosing { get; init; }

    /// <summary>Transportgut (Text-Schlüssel 7), formatiert.</summary>
    public string? TextFreight { get; init; }

    /// <summary>Interne Notizen (<c>strNotes</c>), reiner Text.</summary>
    public string? InternalNotes { get; init; }

    /// <summary>Objekt (<c>strValue</c>).</summary>
    public string? ObjectDescription { get; init; }

    /// <summary>Volumen als Text (<c>strVolume</c>).</summary>
    public string? Volume { get; init; }

    /// <summary>Reinigungsfirma (<c>intCleaningOfferAddrID</c>): Id einer Adresse mit Kennzeichen Reinigung.</summary>
    public Guid? CleaningCompanyAddressId { get; init; }

    /// <summary>Status der Reinigungsofferte, Typgruppe <see cref="OrderTypeGroups.CleaningStatus"/>.</summary>
    public int CleaningStatusNumber { get; init; }
}

/// <summary>
/// Die festen Angaben, mit denen ein Auftrag entsteht (Entwurf Auftrag 3.2): Bereich und Sparte
/// (nach der Anlage nicht änderbar, <c>X:1733-1734</c>), Dossier, Offerte, Haupt- und
/// Referenzauftrag, Sprache und Kurs.
/// </summary>
public sealed record OrderOrigin
{
    /// <summary>Bereich (<c>intCompDepID</c>): Id eines Bereichs der Systemverwaltung. Pflicht.</summary>
    public required Guid DepartmentId { get; init; }

    /// <summary>Sparte (<c>intCompDepBraID</c>).</summary>
    public Guid? BranchId { get; init; }

    /// <summary>Dossier (<c>intProjectID</c>); Wahrheit der Beziehung Auftrag–Dossier (Vertrag 1.4).</summary>
    public Guid? DossierId { get; init; }

    /// <summary>Offerte, aus der der Auftrag entstand (<c>intQuotationID</c>).</summary>
    public Guid? QuotationId { get; init; }

    /// <summary>Version der Offerte (<c>intVersion</c>); ohne Offerte 1.</summary>
    public int QuotationVersion { get; init; } = 1;

    /// <summary>Hauptauftrag, wenn der Auftrag ein Unterauftrag ist (<c>intParentID</c>).</summary>
    public OrderEntryId? ParentOrderId { get; init; }

    /// <summary>Auftrag des auftraggebenden Bereichs (<c>intReferenceOrderID</c>; Entwurf 4.11).</summary>
    public OrderEntryId? SourceOrderId { get; init; }

    /// <summary>Sprache der Texte und Papiere (de, fr, it, en); aus der Offerte, sonst Deutsch (Vertrag 2.7).</summary>
    public string Language { get; init; } = OrderLanguages.Default;

    /// <summary>Kurs der Auftragswährung; ohne Fremdwährung 1 (R-15, RK-11).</summary>
    public decimal ExchangeRate { get; init; } = 1m;

    /// <summary>
    /// Status bei der Anlage. Neue Aufträge beginnen mit 15 «Auftrag erfasst»; nur die
    /// Datenübernahme gibt den Status des Altsystems mit.
    /// </summary>
    public int Status { get; init; } = OrderEntry.CapturedStatus;
}
