namespace Helios.Modules.Quotation.Domain.Offers;

/// <summary>
/// Kopf und Texte einer Offerte, wie die Maske sie mit «Speichern» schreibt (<see cref="Offer.Change"/>).
/// </summary>
/// <remarks>
/// <para>
/// Nicht hier: die Angaben der Preisrechnung (<see cref="OfferPricingData"/>, Kasten «Währung und
/// Beträge», Paket 2) und die drei Agenten (<see cref="OfferAgentsData"/>, Reiter «International»,
/// Paket 3). Sie werden mit eigenen Befehlen geändert, damit ein offenes Kopfformular sie nie mit
/// einem älteren Stand überschreibt.
/// </para>
/// <para>
/// Verweise auf andere Module stehen nur als Id, Typwerte als Nummer (0 = leer). Herkunft der
/// Felder: Entwurf Offerte 3.2.
/// </para>
/// </remarks>
public sealed record OfferData
{
    /// <summary>«Version» (Altsystem <c>intVersion</c>), mindestens 1.</summary>
    public int EditionNumber { get; init; } = 1;

    public string? Title { get; init; }

    /// <summary>Status (Typgruppe 1092); Regeln in <see cref="OfferStatusRules"/>.</summary>
    public int StatusNumber { get; init; } = OfferStatus.Captured;

    /// <summary>Ablehnungsgrund (Typgruppe 1214); nur bei Status 11, sonst geleert.</summary>
    public int? DeclineReasonNumber { get; init; }

    /// <summary>Ablehnungstext; nur bei Status 11, sonst geleert.</summary>
    public string? DeclineText { get; init; }

    public DateOnly OfferDate { get; init; }

    /// <summary>«Kontakt Datum».</summary>
    public DateOnly? FirstContactDate { get; init; }

    /// <summary>«Besichtigung».</summary>
    public bool IsSurveyRequired { get; init; }

    /// <summary>Datum der Besichtigung; gilt nur mit <see cref="IsSurveyRequired"/>.</summary>
    public DateOnly? SurveyDate { get; init; }

    public Guid DepartmentId { get; init; }

    /// <summary>Sparte des Bereichs.</summary>
    public Guid? BranchId { get; init; }

    /// <summary>Sachbearbeiter.</summary>
    public Guid? ClerkUserId { get; init; }

    /// <summary>Berater/Vermittler.</summary>
    public Guid? ConsultantUserId { get; init; }

    /// <summary>Verkäufer.</summary>
    public Guid? SalesUserId { get; init; }

    public Guid? CustomerId { get; init; }

    /// <summary>Kundenadresse.</summary>
    public Guid? AddressId { get; init; }

    /// <summary>Kontaktperson der Kundenadresse.</summary>
    public Guid? ContactId { get; init; }

    /// <summary>Rechnungsadresse («Firma/Account»).</summary>
    public Guid? InvoiceAddressId { get; init; }

    public Guid? InvoiceContactId { get; init; }

    /// <summary>«Kontakt» (Altsystem <c>strContacPerson1</c>).</summary>
    public string? ContactPerson1 { get; init; }

    /// <summary>«2. Kontakt».</summary>
    public string? ContactPerson2 { get; init; }

    public string? ContactPhone1 { get; init; }

    public string? ContactPhone2 { get; init; }

    public string? ContactMobile { get; init; }

    public string? ContactFax { get; init; }

    public string? ContactEmail { get; init; }

    /// <summary>«Zeiten der Erreichbarkeit» von.</summary>
    public TimeOnly? ReachableFrom { get; init; }

    /// <summary>«Zeiten der Erreichbarkeit» bis.</summary>
    public TimeOnly? ReachableTo { get; init; }

    /// <summary>Kontaktart (Typgruppe 1226); 0 = leer.</summary>
    public int ContactTypeNumber { get; init; }

    /// <summary>Versand (Typgruppe 1217); 0 = leer.</summary>
    public int DeliveryTypeNumber { get; init; }

    /// <summary>Zahlungskondition (Typgruppe 1273); 0 = leer.</summary>
    public int PaymentTermNumber { get; init; }

    /// <summary>«Referenz» (Altsystem <c>strCustomerOrderNo1</c>).</summary>
    public string? Reference { get; init; }

    /// <summary>«Volumen», mehrzeilig.</summary>
    public string? VolumeText { get; init; }

    /// <summary>«Objekt» (Altsystem <c>strValue</c>).</summary>
    public string? ObjectText { get; init; }

    /// <summary>Sprache der Offerte: de, fr, it oder en.</summary>
    public string? Language { get; init; } = "de";

    /// <summary>«Reinigungsfirma».</summary>
    public Guid? CleaningCompanyAddressId { get; init; }

    /// <summary>Status der Reinigungsofferte (Typgruppe 1244); 0 = leer.</summary>
    public int CleaningStatusNumber { get; init; }

    /// <summary>«Einleitung», formatierter Text.</summary>
    public string? IntroText { get; init; }

    /// <summary>«Unsere Leistungen», formatierter Text.</summary>
    public string? OurServicesText { get; init; }

    /// <summary>«Ihre Leistungen», formatierter Text.</summary>
    public string? YourServicesText { get; init; }

    /// <summary>«Spezielles», formatierter Text.</summary>
    public string? SpecialText { get; init; }

    /// <summary>«Bemerkungen», formatierter Text.</summary>
    public string? RemarksText { get; init; }

    /// <summary>«Abschluss», formatierter Text.</summary>
    public string? ClosingText { get; init; }

    /// <summary>«Transportgut», formatierter Text.</summary>
    public string? FreightText { get; init; }

    /// <summary>«Interne Notizen», reiner Text.</summary>
    public string? InternalNotes { get; init; }
}

/// <summary>
/// Angaben der Preisrechnung im Kopf (Kasten «Währung und Beträge»; geändert von Paket 2 über
/// <see cref="Offer.ChangePricing"/>).
/// </summary>
/// <param name="PriceListId">Preisliste; leer = Standardpreisliste der Firma.</param>
/// <param name="CurrencyId">Fremdwährung; leer = Hauswährung.</param>
/// <param name="ExchangeRate">
/// Wert einer Einheit der Fremdwährung in Hauswährung, höchstens vier Nachkommastellen. Ohne
/// Fremdwährung gilt immer 1 (Vertrag RK-11).
/// </param>
/// <param name="IsFlatRate">«Pauschal»: statt der Summe gilt der Pauschalbetrag.</param>
/// <param name="FlatTotal">Pauschalbetrag in Hauswährung; im Pauschalmodus grösser als 0.</param>
/// <param name="FlatTotalForeign">Pauschalbetrag in Fremdwährung.</param>
/// <param name="DiscountPercent">Gesamtrabatt in Prozent, 0 bis 100.</param>
public sealed record OfferPricingData(
    Guid? PriceListId,
    Guid? CurrencyId,
    decimal ExchangeRate,
    bool IsFlatRate,
    decimal FlatTotal,
    decimal FlatTotalForeign,
    decimal DiscountPercent);

/// <summary>Die drei Agenten des Reiters «International» (Buchung, Absender, Empfänger) mit Kontaktperson.</summary>
public sealed record OfferAgentsData(
    Guid? BookingAgentAddressId,
    Guid? BookingAgentContactId,
    Guid? OriginAgentAddressId,
    Guid? OriginAgentContactId,
    Guid? DestinationAgentAddressId,
    Guid? DestinationAgentContactId)
{
    /// <summary>Keine Agenten.</summary>
    public static OfferAgentsData None { get; } = new(null, null, null, null, null, null);
}

/// <summary>Angaben einer Etappe («Bestellung»; Entwurf Offerte 3.3).</summary>
/// <param name="Name">«Bezeichnung».</param>
/// <param name="DescriptionText">«weitere Angaben», formatierter Text.</param>
/// <param name="DateFrom">Datum von; leer = kein Datum.</param>
/// <param name="DateTo">Datum bis; nicht vor <paramref name="DateFrom"/>.</param>
/// <param name="TimeFrom">Zeit von; leer = keine Zeit.</param>
/// <param name="TimeTo">Zeit bis.</param>
/// <param name="DateTimeText">«Datum/Zeit (Text)».</param>
/// <param name="IsOption">«Optionen»: die Etappe ist eine Option.</param>
public sealed record OfferStageData(
    string? Name,
    string? DescriptionText,
    DateOnly? DateFrom,
    DateOnly? DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    string? DateTimeText,
    bool IsOption);

/// <summary>Lade- oder Abladeadresse einer Etappe: eine Abschrift, kein Verweis (Entwurf Offerte 3.3).</summary>
public sealed record OfferStageAddressData
{
    /// <summary>Typ (Typgruppe 1106): 1 Ladeadresse, 2 Abladeadresse; 0 = leer.</summary>
    public int TypeNumber { get; init; }

    public string? CompanyName { get; init; }

    public string? Name { get; init; }

    public string? FirstName { get; init; }

    public string? Street1 { get; init; }

    public string? Street2 { get; init; }

    public string? Zip { get; init; }

    public string? City { get; init; }

    public Guid? CountryId { get; init; }

    public string? Phone1 { get; init; }

    /// <summary>«Telefon G».</summary>
    public string? Phone2 { get; init; }

    public string? Mobile { get; init; }

    /// <summary>«Stockwerk».</summary>
    public string? Floor { get; init; }

    /// <summary>«Entfernung».</summary>
    public string? Distance { get; init; }

    /// <summary>«Aufzug».</summary>
    public string? Elevator { get; init; }

    /// <summary>Bemerkung, reiner Text.</summary>
    public string? Remarks { get; init; }
}

/// <summary>
/// Eine Offerte aus dem Altsystem für <see cref="Offer.FromLegacy"/> (Paket 6). Die Regeln für
/// neue Offerten gelten nicht: Status, Nummer und Beträge werden unverändert übernommen; geprüft
/// werden nur die Längen und die Sprache.
/// </summary>
public sealed record OfferLegacyData
{
    public required int LegacyId { get; init; }

    public required string Number { get; init; }

    public required OfferData Data { get; init; }

    public OfferPricingData Pricing { get; init; } = new(null, null, 1m, false, 0m, 0m, 0m);

    public OfferAgentsData Agents { get; init; } = OfferAgentsData.None;

    /// <summary>Gelesener Status, auch einer, den man heute nicht mehr wählen kann (2, 10, 21–50).</summary>
    public int StatusNumber { get; init; } = OfferStatus.Captured;

    public int? DeclineReasonNumber { get; init; }

    public string? DeclineText { get; init; }

    public DateTimeOffset? CreatedAt { get; init; }

    public string? CreatedBy { get; init; }

    public IReadOnlyList<OfferLegacyStage> Stages { get; init; } = [];
}

/// <summary>Eine Etappe aus dem Altsystem mit Nummer, Schlüssel und Adressen.</summary>
public sealed record OfferLegacyStage(int LegacyId, int Number, OfferStageData Data, IReadOnlyList<OfferLegacyStageAddress> Addresses);

/// <summary>Eine Etappenadresse aus dem Altsystem mit Sortierung und Schlüssel.</summary>
public sealed record OfferLegacyStageAddress(int LegacyId, int SortOrder, OfferStageAddressData Data);
