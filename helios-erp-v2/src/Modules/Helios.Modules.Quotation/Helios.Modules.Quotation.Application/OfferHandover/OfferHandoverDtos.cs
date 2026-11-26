using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Business;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Application.OfferHandover;

// Datensätze der Übergabe an Dossier und Auftrag (Geschäftskern-Vertrag 2.6; Entwurf Offerte 5.10,
// Paket 7). Kurzangaben tragen Ids und eigene Felder, keine fremden Namen und keine Beträge (K-1);
// nur OfferOptionDto trägt den Namen des Empfängers für die Auswahl (K-2), nur der Snapshot trägt
// Beträge (Recht quotation.offers.view, M-9).

/// <summary>Kurzangabe einer Offerte für das Dossier (Port P-6; Vertrag 2.6).</summary>
/// <param name="Id">Die Offerte.</param>
/// <param name="Number">Offertnummer.</param>
/// <param name="EditionNumber">«Version».</param>
/// <param name="Title">Titel.</param>
/// <param name="OfferDate">Offertdatum.</param>
/// <param name="StatusNumber">Status (Typgruppe 1092).</param>
/// <param name="DepartmentId">Bereich.</param>
/// <param name="BranchId">Sparte.</param>
/// <param name="CustomerId">Kunde.</param>
/// <param name="AddressId">Kundenadresse.</param>
/// <param name="IsOrdered">Mindestens ein Auftrag ist aus ihr entstanden und besteht noch.</param>
/// <param name="IsDeleted">Die Offerte ist gelöscht (Vertrag K-4: gelöschte werden geliefert).</param>
public sealed record OfferSummaryDto(
    Guid Id,
    string Number,
    int EditionNumber,
    string Title,
    DateOnly OfferDate,
    int StatusNumber,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    Guid? AddressId,
    bool IsOrdered,
    bool IsDeleted);

/// <summary>Auswahlzeile «Offerte wählen» des Dossiers (Vertrag 2.6), ohne Betrag.</summary>
/// <param name="Id">Die Offerte.</param>
/// <param name="Number">Offertnummer.</param>
/// <param name="EditionNumber">«Version».</param>
/// <param name="Title">Titel.</param>
/// <param name="OfferDate">Offertdatum.</param>
/// <param name="StatusNumber">Status (Typgruppe 1092).</param>
/// <param name="DepartmentId">Bereich.</param>
/// <param name="BranchId">Sparte.</param>
/// <param name="CustomerId">Kunde.</param>
/// <param name="AddressId">Kundenadresse.</param>
/// <param name="AddresseeName">Name und Vorname der Kundenadresse; leer ohne Adresse oder ohne angeschlossenes Adressbuch.</param>
public sealed record OfferOptionDto(
    Guid Id,
    string Number,
    int EditionNumber,
    string Title,
    DateOnly OfferDate,
    int StatusNumber,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    Guid? AddressId,
    string AddresseeName);

/// <summary>Vorschlag für ein neues Dossier aus einer Offerte (Vertrag 2.2, Dossier-Entwurf R-05).</summary>
/// <param name="OfferId">Die Offerte.</param>
/// <param name="Number">Offertnummer (Anzeigekopie des Dossiers, K-3).</param>
/// <param name="Title">Titel der Offerte.</param>
/// <param name="DepartmentId">Bereich.</param>
/// <param name="BranchId">Sparte.</param>
/// <param name="CustomerId">Kunde der Offerte; leer, wenn sie keinen trägt.</param>
/// <param name="InvoiceAddressId">Rechnungsadresse («Firma/Account»).</param>
/// <param name="AddressId">Kundenadresse.</param>
/// <param name="Responsibles">Sachbearbeiter, Berater/Vermittler, Verkäufer (K-5).</param>
/// <param name="FirstStageDate">«Datum von» der Etappe mit der kleinsten Nummer.</param>
public sealed record OfferDossierProposalDto(
    Guid OfferId,
    string Number,
    string Title,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    Guid? InvoiceAddressId,
    Guid? AddressId,
    BusinessResponsibles Responsibles,
    DateOnly? FirstStageDate);

/// <summary>Was die Maske «Offerte» an Anschlüssen vorfindet (Vertrag 1.1, M-7).</summary>
/// <param name="Dossiers">Das Modul Projekt ist angeschlossen (Port P-8).</param>
public sealed record OfferCapabilitiesDto(bool Dossiers);

/// <summary>
/// Vollständiger Stand einer Offerte zum Kopieren in einen Auftrag (Vertrag 2.6, Zuordnung 2.7).
/// Gelesen wird ohne zu speichern; Kalkulationszeilen, die ihren Betrag aus den Positionen holen,
/// sind dabei frisch gerechnet.
/// </summary>
public sealed record OfferSnapshotDto
{
    public required Guid OfferId { get; init; }

    public required string Number { get; init; }

    public required int EditionNumber { get; init; }

    /// <summary>de, fr, it oder en: Sprache der Texte.</summary>
    public required string Language { get; init; }

    public required DateOnly OfferDate { get; init; }

    public required int StatusNumber { get; init; }

    public required Guid DepartmentId { get; init; }

    public required Guid? BranchId { get; init; }

    public required string Title { get; init; }

    public required string Reference { get; init; }

    public required Guid? CustomerId { get; init; }

    public required Guid? AddressId { get; init; }

    public required Guid? ContactId { get; init; }

    public required Guid? InvoiceAddressId { get; init; }

    public required Guid? InvoiceContactId { get; init; }

    public required Guid? BookingAgentAddressId { get; init; }

    public required Guid? BookingAgentContactId { get; init; }

    public required Guid? OriginAgentAddressId { get; init; }

    public required Guid? OriginAgentContactId { get; init; }

    public required Guid? DestinationAgentAddressId { get; init; }

    public required Guid? DestinationAgentContactId { get; init; }

    /// <summary>Sachbearbeiter, Berater/Vermittler, Verkäufer (K-5).</summary>
    public required BusinessResponsibles Responsibles { get; init; }

    public required DateOnly? FirstContactDate { get; init; }

    public required bool IsSurveyRequired { get; init; }

    public required DateOnly? SurveyDate { get; init; }

    public required string ContactPerson1 { get; init; }

    public required string ContactPerson2 { get; init; }

    public required string ContactPhone1 { get; init; }

    public required string ContactPhone2 { get; init; }

    public required string ContactMobile { get; init; }

    public required string ContactFax { get; init; }

    public required string ContactEmail { get; init; }

    public required TimeOnly? ReachableFrom { get; init; }

    public required TimeOnly? ReachableTo { get; init; }

    public required int ContactTypeNumber { get; init; }

    public required int DeliveryTypeNumber { get; init; }

    public required int PaymentTermNumber { get; init; }

    public required Guid? PriceListId { get; init; }

    public required Guid? CurrencyId { get; init; }

    /// <summary>Kurs der Offerte; ohne Fremdwährung 1. Der Auftrag übernimmt ihn, statt ihn neu zu lesen (2.7).</summary>
    public required decimal ExchangeRate { get; init; }

    public required bool IsFlatRate { get; init; }

    public required decimal FlatTotal { get; init; }

    public required decimal FlatTotalForeign { get; init; }

    /// <summary>Gesamtrabatt (Stufe 1); die Stufen 2 bis 4 führt die Offerte nicht (Vertrag W-10).</summary>
    public required decimal DiscountPercent { get; init; }

    /// <summary>Formatierter Text (wie alle sieben Kopftexte).</summary>
    public required string IntroText { get; init; }

    public required string OurServicesText { get; init; }

    public required string YourServicesText { get; init; }

    public required string SpecialText { get; init; }

    public required string RemarksText { get; init; }

    public required string ClosingText { get; init; }

    public required string FreightText { get; init; }

    /// <summary>Reiner Text.</summary>
    public required string InternalNotes { get; init; }

    public required string VolumeText { get; init; }

    public required string ObjectText { get; init; }

    public required Guid? CleaningCompanyAddressId { get; init; }

    public required int CleaningStatusNumber { get; init; }

    /// <summary>Die Beträge stammen aus der Übernahme und sind noch nicht neu gerechnet.</summary>
    public required bool IsLegacySnapshot { get; init; }

    /// <summary>Die nicht gelöschten Etappen nach Nummer, auch Optionen.</summary>
    public required IReadOnlyList<OfferSnapshotStage> Stages { get; init; }

    /// <summary>Die nicht gelöschten Verkehrsträger nach Sortierung.</summary>
    public required IReadOnlyList<OfferSnapshotCarrier> Carriers { get; init; }
}

/// <summary>Etappe des Snapshots mit Adressen und Positionen.</summary>
/// <param name="StageId">Die Etappe der Offerte.</param>
/// <param name="Number">«Nr.».</param>
/// <param name="Name">Bezeichnung.</param>
/// <param name="DescriptionText">«weitere Angaben», formatierter Text.</param>
/// <param name="IsOption">«Optionen».</param>
/// <param name="DateFrom">Datum von.</param>
/// <param name="DateTo">Datum bis.</param>
/// <param name="TimeFrom">Zeit von (im Auftrag Kunden-Zeit).</param>
/// <param name="TimeTo">Zeit bis (im Auftrag Kunden-Zeit).</param>
/// <param name="DateTimeText">«Datum/Zeit (Text)».</param>
/// <param name="Addresses">Lade- und Abladeadressen nach «Nr.».</param>
/// <param name="Positions">Positionen in der Reihenfolge der Anzeige.</param>
public sealed record OfferSnapshotStage(
    Guid StageId,
    int Number,
    string Name,
    string DescriptionText,
    bool IsOption,
    DateOnly? DateFrom,
    DateOnly? DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    string DateTimeText,
    IReadOnlyList<OfferSnapshotAddress> Addresses,
    IReadOnlyList<OfferSnapshotPosition> Positions);

/// <summary>Lade- oder Abladeadresse einer Etappe (Abschrift; Feldbedeutung wie Entwurf Offerte 3.3).</summary>
/// <param name="SortOrder">«Nr.» innerhalb der Etappe.</param>
/// <param name="TypeNumber">Typgruppe 1106: 1 Ladeadresse, 2 Abladeadresse.</param>
/// <param name="CompanyName">Firma.</param>
/// <param name="Name">Name.</param>
/// <param name="FirstName">Vorname.</param>
/// <param name="Street1">Strasse 1.</param>
/// <param name="Street2">Strasse 2.</param>
/// <param name="Zip">PLZ.</param>
/// <param name="City">Ort.</param>
/// <param name="CountryId">Land.</param>
/// <param name="Phone1">Telefon 1.</param>
/// <param name="Phone2">Telefon 2.</param>
/// <param name="Mobile">Mobil.</param>
/// <param name="Floor">Stockwerk.</param>
/// <param name="Distance">Distanz.</param>
/// <param name="Elevator">Lift.</param>
/// <param name="Remarks">Bemerkung, reiner Text.</param>
public sealed record OfferSnapshotAddress(
    int SortOrder,
    int TypeNumber,
    string CompanyName,
    string Name,
    string FirstName,
    string Street1,
    string Street2,
    string Zip,
    string City,
    Guid? CountryId,
    string Phone1,
    string Phone2,
    string Mobile,
    string Floor,
    string Distance,
    string Elevator,
    string Remarks);

/// <summary>Position mit den Momentaufnahmen und allen Beträgen der Offerte (unverändert zu übernehmen, Vertrag 2.7).</summary>
/// <param name="SortOrder">Reihenfolge innerhalb der Etappe.</param>
/// <param name="Kind">Art (31 = Lagermiete; der Auftrag übersetzt sie in Art 3 mit «Lagermiete»).</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="ItemNumber">Artikelnummer (Abschrift).</param>
/// <param name="ItemName">Bezeichnung in der Sprache der Offerte (Abschrift).</param>
/// <param name="UnitNumber">Mengeneinheit (Typ 1072).</param>
/// <param name="IsDiscountAllowed">«Rabatt berechtigt».</param>
/// <param name="IsFlatPrice">«Pauschalpreis».</param>
/// <param name="VatCodeId">MwSt.-Code (Abschrift).</param>
/// <param name="Quantity">Menge.</param>
/// <param name="Period">Stunden bzw. Periode (im Auftrag <c>Factor</c>).</param>
/// <param name="UnitPrice">Preis in Hauswährung.</param>
/// <param name="UnitPriceForeign">Preis in Fremdwährung.</param>
/// <param name="DiscountPercent">Wirksamer Rabatt der Zeile.</param>
/// <param name="Home">Beträge in Hauswährung; <c>Discount1</c> = Rabattbetrag der Offerte, Stufen 2 bis 4 = 0.</param>
/// <param name="Foreign">Dasselbe in Fremdwährung.</param>
public sealed record OfferSnapshotPosition(
    int SortOrder,
    PriceLineKind Kind,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    int UnitNumber,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    Guid? VatCodeId,
    decimal Quantity,
    decimal Period,
    decimal UnitPrice,
    decimal UnitPriceForeign,
    decimal DiscountPercent,
    PriceAmounts Home,
    PriceAmounts Foreign);

/// <summary>
/// Verkehrsträger des Snapshots: alle Felder nach Entwurf Offerte 3.5 ohne Freigabe-Benutzer und
/// -Zeitpunkt (Vertrag 2.6), dazu seine Kalkulationszeilen.
/// </summary>
public sealed record OfferSnapshotCarrier
{
    /// <summary>Id des Verkehrsträgers der Offerte (im Auftrag <c>SourceCarrierId</c>). Ergänzung zu Vertrag 2.6.</summary>
    public required Guid CarrierId { get; init; }

    public required int SortOrder { get; init; }

    /// <summary>Typgruppe 1240; 0 = keiner.</summary>
    public required int CarrierTypeNumber { get; init; }

    public required string Description { get; init; }

    public required Guid? ShippingAddressId { get; init; }

    public required Guid? ShippingContactId { get; init; }

    public required string Duration { get; init; }

    public required decimal VolumeM3 { get; init; }

    public required decimal VolumeCuft { get; init; }

    public required decimal WeightCuft { get; init; }

    public required decimal WeightKg { get; init; }

    public required decimal WeightLbs { get; init; }

    /// <summary>Anzahl Collis (im Auftrag <c>PieceCount</c>).</summary>
    public required int CollisCount { get; init; }

    public required DateOnly? PickupDate { get; init; }

    public required DateOnly? DeliveryDate { get; init; }

    public required DateOnly? PackingDate { get; init; }

    public required string Airline { get; init; }

    public required string ShipName { get; init; }

    public required string Awb { get; init; }

    public required string BillOfLadingNo { get; init; }

    public required string SealNo { get; init; }

    public required string ContainerNo { get; init; }

    public required DateOnly? EtsDate { get; init; }

    public required string EtsCity { get; init; }

    public required DateOnly? EtaDate { get; init; }

    public required string EtaCity { get; init; }

    /// <summary>«Chargeable weight(lbs)» (Vertrag 2.9).</summary>
    public required string ChargeableWeightText { get; init; }

    /// <summary>«Motor-Fahrzeug» (Vertrag 2.9).</summary>
    public required string MotorVehicleText { get; init; }

    public required int LiftvanCount { get; init; }

    public required int SkyboxCount { get; init; }

    public required bool IsPrint { get; init; }

    public required bool IsActive { get; init; }

    public required bool IsApproved { get; init; }

    /// <summary>
    /// Σ Betrag FW der inkludierten Kostenzeilen; leer bei verschiedenen Währungen (im Auftrag
    /// <c>AmountForeign</c>). Ergänzung zu Vertrag 2.6.
    /// </summary>
    public required decimal? CostAmountForeign { get; init; }

    /// <summary>Σ Kosten (im Auftrag <c>Amount</c>).</summary>
    public required decimal CostAmount { get; init; }

    /// <summary>Marge in Prozent (im Auftrag <c>ProfitPercent</c>).</summary>
    public required decimal MarginPercent { get; init; }

    /// <summary>Marge als Betrag (im Auftrag <c>ProfitAmount</c>).</summary>
    public required decimal MarginAmount { get; init; }

    /// <summary>Verkauf ohne MwSt. (im Auftrag <c>SellAmount</c>).</summary>
    public required decimal SalesAmount { get; init; }

    /// <summary>Σ Gesamt der nicht inkludierten Zeilen; der Auftrag speichert ihn nicht (Vertrag 2.7).</summary>
    public required decimal ExtrasSalesAmount { get; init; }

    /// <summary>MwSt.; der Auftrag speichert sie nicht (Vertrag 2.7).</summary>
    public required decimal VatAmount { get; init; }

    /// <summary>Zeilen in der Reihenfolge der Kalkulation.</summary>
    public required IReadOnlyList<OfferSnapshotCalculationLine> Lines { get; init; }
}

/// <summary>
/// Kalkulationszeile des Snapshots: alle Felder nach Entwurf Offerte 3.5 ohne Verkehrsträger; die
/// Zuordnung zu Etappen wird nicht übergeben (Vertrag 2.6). Arten als Zahl, damit der Auftrag keine
/// Typen der Offerte braucht (Vertrag M-1).
/// </summary>
public sealed record OfferSnapshotCalculationLine
{
    /// <summary>0 Kostenzeile, 1 «Profit», 2 «Total» (alt <c>intProfitOrTotal</c>).</summary>
    public required int Kind { get; init; }

    /// <summary>Zeile des Kalkulationsschemas, aus der die Zeile entstand.</summary>
    public required Guid? TemplateLineId { get; init; }

    public required int SortOrder { get; init; }

    public required string Description { get; init; }

    public required Guid? AgentCustomerId { get; init; }

    public required Guid? CurrencyId { get; init; }

    public required decimal ExchangeRate { get; init; }

    public required string CalcCode { get; init; }

    public required decimal Quantity { get; init; }

    public required decimal PriceForeign { get; init; }

    public required decimal AmountForeign { get; init; }

    public required decimal Price { get; init; }

    public required decimal Amount { get; init; }

    public required decimal MarginPercent { get; init; }

    public required decimal MarginAmount { get; init; }

    public required bool IsMarginPercentManual { get; init; }

    public required bool IsMarginAmountManual { get; init; }

    public required decimal SalesPrice { get; init; }

    public required decimal SalesAmount { get; init; }

    public required Guid? VatCodeId { get; init; }

    public required decimal? VatRatePercent { get; init; }

    public required decimal VatAmount { get; init; }

    public required decimal ActualQuantity { get; init; }

    public required decimal ActualAmount { get; init; }

    /// <summary>Zählt zur Summe (alt <c>IsOption</c>, Entwurf 3.5).</summary>
    public required bool IsIncluded { get; init; }

    /// <summary>0 von Hand, 1 Positionen «Dienstleistung», 2 Positionen «Verkauf».</summary>
    public required int CostSource { get; init; }
}

internal static class OfferHandoverMapping
{
    public static OfferSummaryDto ToSummary(this Offer offer) =>
        new(
            offer.Id.Value,
            offer.Number,
            offer.EditionNumber,
            offer.Title,
            offer.OfferDate,
            offer.StatusNumber,
            offer.DepartmentId,
            offer.BranchId,
            offer.CustomerId,
            offer.AddressId,
            offer.IsOrdered,
            offer.IsDeleted);

    public static OfferOptionDto ToOption(this Offer offer, string addresseeName) =>
        new(
            offer.Id.Value,
            offer.Number,
            offer.EditionNumber,
            offer.Title,
            offer.OfferDate,
            offer.StatusNumber,
            offer.DepartmentId,
            offer.BranchId,
            offer.CustomerId,
            offer.AddressId,
            addresseeName);

    public static BusinessResponsibles Responsibles(this Offer offer) =>
        new(offer.ClerkUserId, offer.ConsultantUserId, offer.SalesUserId);

    public static OfferDossierProposalDto ToDossierProposal(this Offer offer) =>
        new(
            offer.Id.Value,
            offer.Number,
            offer.Title,
            offer.DepartmentId,
            offer.BranchId,
            offer.CustomerId,
            offer.InvoiceAddressId,
            offer.AddressId,
            offer.Responsibles(),
            offer.Stages.OrderBy(stage => stage.Number).Select(stage => stage.DateFrom).FirstOrDefault());

    /// <summary>
    /// Bildet den Snapshot. Positionen, deren Etappe es nicht (mehr) gibt, gehen nicht mit: Sie sind
    /// in der Maske nicht sichtbar und zählen nicht zur Offerte.
    /// </summary>
    public static OfferSnapshotDto ToSnapshot(
        this Offer offer,
        IReadOnlyList<OfferPositionDto> positions,
        IReadOnlyList<OfferCarrierDto> carriers,
        bool isLegacySnapshot)
    {
        var positionsByStage = positions.ToLookup(position => position.StageId);
        return new OfferSnapshotDto
        {
            OfferId = offer.Id.Value,
            Number = offer.Number,
            EditionNumber = offer.EditionNumber,
            Language = offer.Language,
            OfferDate = offer.OfferDate,
            StatusNumber = offer.StatusNumber,
            DepartmentId = offer.DepartmentId,
            BranchId = offer.BranchId,
            Title = offer.Title,
            Reference = offer.Reference,
            CustomerId = offer.CustomerId,
            AddressId = offer.AddressId,
            ContactId = offer.ContactId,
            InvoiceAddressId = offer.InvoiceAddressId,
            InvoiceContactId = offer.InvoiceContactId,
            BookingAgentAddressId = offer.BookingAgentAddressId,
            BookingAgentContactId = offer.BookingAgentContactId,
            OriginAgentAddressId = offer.OriginAgentAddressId,
            OriginAgentContactId = offer.OriginAgentContactId,
            DestinationAgentAddressId = offer.DestinationAgentAddressId,
            DestinationAgentContactId = offer.DestinationAgentContactId,
            Responsibles = offer.Responsibles(),
            FirstContactDate = offer.FirstContactDate,
            IsSurveyRequired = offer.IsSurveyRequired,
            SurveyDate = offer.SurveyDate,
            ContactPerson1 = offer.ContactPerson1,
            ContactPerson2 = offer.ContactPerson2,
            ContactPhone1 = offer.ContactPhone1,
            ContactPhone2 = offer.ContactPhone2,
            ContactMobile = offer.ContactMobile,
            ContactFax = offer.ContactFax,
            ContactEmail = offer.ContactEmail,
            ReachableFrom = offer.ReachableFrom,
            ReachableTo = offer.ReachableTo,
            ContactTypeNumber = offer.ContactTypeNumber,
            DeliveryTypeNumber = offer.DeliveryTypeNumber,
            PaymentTermNumber = offer.PaymentTermNumber,
            PriceListId = offer.PriceListId,
            CurrencyId = offer.CurrencyId,
            ExchangeRate = offer.CurrencyId is null ? 1m : offer.ExchangeRate,
            IsFlatRate = offer.IsFlatRate,
            FlatTotal = offer.FlatTotal,
            FlatTotalForeign = offer.FlatTotalForeign,
            DiscountPercent = offer.DiscountPercent,
            IntroText = offer.IntroText,
            OurServicesText = offer.OurServicesText,
            YourServicesText = offer.YourServicesText,
            SpecialText = offer.SpecialText,
            RemarksText = offer.RemarksText,
            ClosingText = offer.ClosingText,
            FreightText = offer.FreightText,
            InternalNotes = offer.InternalNotes,
            VolumeText = offer.VolumeText,
            ObjectText = offer.ObjectText,
            CleaningCompanyAddressId = offer.CleaningCompanyAddressId,
            CleaningStatusNumber = offer.CleaningStatusNumber,
            IsLegacySnapshot = isLegacySnapshot,
            Stages = offer.Stages
                .OrderBy(stage => stage.Number)
                .Select(stage => ToSnapshot(stage, positionsByStage[stage.Id.Value]))
                .ToList(),
            Carriers = carriers.OrderBy(carrier => carrier.SortOrder).Select(ToSnapshot).ToList(),
        };
    }

    private static OfferSnapshotStage ToSnapshot(OfferStage stage, IEnumerable<OfferPositionDto> positions) =>
        new(
            stage.Id.Value,
            stage.Number,
            stage.Name,
            stage.DescriptionText,
            stage.IsOption,
            stage.DateFrom,
            stage.DateTo,
            stage.TimeFrom,
            stage.TimeTo,
            stage.DateTimeText,
            stage.Addresses.OrderBy(address => address.SortOrder).Select(ToSnapshot).ToList(),
            positions.Select(ToSnapshot).ToList());

    private static OfferSnapshotAddress ToSnapshot(OfferStageAddress address) =>
        new(
            address.SortOrder,
            address.TypeNumber,
            address.CompanyName,
            address.Name,
            address.FirstName,
            address.Street1,
            address.Street2,
            address.Zip,
            address.City,
            address.CountryId,
            address.Phone1,
            address.Phone2,
            address.Mobile,
            address.Floor,
            address.Distance,
            address.Elevator,
            address.Remarks);

    private static OfferSnapshotPosition ToSnapshot(OfferPositionDto position) =>
        new(
            position.SortOrder,
            position.Kind,
            position.ItemId,
            position.ItemNumber,
            position.ItemName,
            position.UnitNumber,
            position.IsDiscountAllowed,
            position.IsFlatPrice,
            position.VatCodeId,
            position.Quantity,
            position.Period,
            position.UnitPrice,
            position.UnitPriceForeign,
            position.DiscountPercent,
            new PriceAmounts(position.NetAmount, position.DiscountAmount, 0m, 0m, 0m, position.TotalAmount),
            new PriceAmounts(position.NetAmountForeign, position.DiscountAmountForeign, 0m, 0m, 0m, position.TotalAmountForeign));

    private static OfferSnapshotCarrier ToSnapshot(OfferCarrierDto carrier) =>
        new()
        {
            CarrierId = carrier.Id,
            SortOrder = carrier.SortOrder,
            CarrierTypeNumber = carrier.CarrierTypeNumber,
            Description = carrier.Description,
            ShippingAddressId = carrier.ShippingAddressId,
            ShippingContactId = carrier.ShippingContactId,
            Duration = carrier.Duration,
            VolumeM3 = carrier.VolumeM3,
            VolumeCuft = carrier.VolumeCuft,
            WeightCuft = carrier.WeightCuft,
            WeightKg = carrier.WeightKg,
            WeightLbs = carrier.WeightLbs,
            CollisCount = carrier.CollisCount,
            PickupDate = carrier.PickupDate,
            DeliveryDate = carrier.DeliveryDate,
            PackingDate = carrier.PackingDate,
            Airline = carrier.Airline,
            ShipName = carrier.ShipName,
            Awb = carrier.Awb,
            BillOfLadingNo = carrier.BillOfLadingNo,
            SealNo = carrier.SealNo,
            ContainerNo = carrier.ContainerNo,
            EtsDate = carrier.EtsDate,
            EtsCity = carrier.EtsCity,
            EtaDate = carrier.EtaDate,
            EtaCity = carrier.EtaCity,
            ChargeableWeightText = carrier.ChargeableWeightText,
            MotorVehicleText = carrier.MotorVehicleText,
            LiftvanCount = carrier.LiftvanCount,
            SkyboxCount = carrier.SkyboxCount,
            IsPrint = carrier.IsPrint,
            IsActive = carrier.IsActive,
            IsApproved = carrier.IsApproved,
            CostAmountForeign = carrier.CostAmountForeign,
            CostAmount = carrier.CostAmount,
            MarginPercent = carrier.MarginPercent,
            MarginAmount = carrier.MarginAmount,
            SalesAmount = carrier.SalesAmount,
            ExtrasSalesAmount = carrier.ExtrasSalesAmount,
            VatAmount = carrier.VatAmount,
            Lines = carrier.Lines.OrderBy(line => line.SortOrder).Select(ToSnapshot).ToList(),
        };

    private static OfferSnapshotCalculationLine ToSnapshot(OfferCalculationLineDto line) =>
        new()
        {
            Kind = (int)line.Kind,
            TemplateLineId = line.TemplateLineId,
            SortOrder = line.SortOrder,
            Description = line.Description,
            AgentCustomerId = line.AgentCustomerId,
            CurrencyId = line.CurrencyId,
            ExchangeRate = line.ExchangeRate,
            CalcCode = line.CalcCode,
            Quantity = line.Quantity,
            PriceForeign = line.PriceForeign,
            AmountForeign = line.AmountForeign,
            Price = line.Price,
            Amount = line.Amount,
            MarginPercent = line.MarginPercent,
            MarginAmount = line.MarginAmount,
            IsMarginPercentManual = line.IsMarginPercentManual,
            IsMarginAmountManual = line.IsMarginAmountManual,
            SalesPrice = line.SalesPrice,
            SalesAmount = line.SalesAmount,
            VatCodeId = line.VatCodeId,
            VatRatePercent = line.VatRatePercent,
            VatAmount = line.VatAmount,
            ActualQuantity = line.ActualQuantity,
            ActualAmount = line.ActualAmount,
            IsIncluded = line.IsIncluded,
            CostSource = (int)line.CostSource,
        };
}
