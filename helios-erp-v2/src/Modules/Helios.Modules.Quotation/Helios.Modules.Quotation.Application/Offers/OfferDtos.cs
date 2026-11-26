using Helios.Modules.Quotation.Domain.Offers;

namespace Helios.Modules.Quotation.Application.Offers;

/// <summary>Lade- oder Abladeadresse einer Etappe.</summary>
/// <param name="Id">Id der Adresse.</param>
/// <param name="StageId">Id der Etappe.</param>
/// <param name="SortOrder">«Nr.» innerhalb der Etappe.</param>
/// <param name="Data">Angaben der Adresse.</param>
/// <param name="LegacyId">Schlüssel im Altsystem, nur für übernommene Zeilen.</param>
/// <param name="Version">Versionsmarke der Zeile; wird beim Ändern und Löschen mitgesendet.</param>
public sealed record OfferStageAddressDto(Guid Id, Guid StageId, int SortOrder, OfferStageAddressData Data, int? LegacyId, uint Version);

/// <summary>Etappe («Bestellung») mit ihren Adressen.</summary>
/// <param name="Id">Id der Etappe.</param>
/// <param name="Number">«Nr.».</param>
/// <param name="Data">Angaben der Etappe.</param>
/// <param name="LegacyId">Schlüssel im Altsystem, nur für übernommene Zeilen.</param>
/// <param name="Version">Versionsmarke der Zeile; wird beim Ändern und Löschen mitgesendet.</param>
/// <param name="Addresses">Die nicht gelöschten Adressen nach «Nr.».</param>
public sealed record OfferStageDto(
    Guid Id,
    int Number,
    OfferStageData Data,
    int? LegacyId,
    uint Version,
    IReadOnlyList<OfferStageAddressDto> Addresses);

/// <summary>Eine Offerte mit Kopf, Texten, Etappen und Adressen (Einzelabruf).</summary>
/// <param name="Id">Id der Offerte.</param>
/// <param name="LegacyId">Schlüssel im Altsystem, nur für übernommene Offerten.</param>
/// <param name="Number">Offertnummer.</param>
/// <param name="Data">Kopf und Texte, wie «Speichern» sie schreibt.</param>
/// <param name="Pricing">Preisrechnung (Kasten «Währung und Beträge», Paket 2).</param>
/// <param name="Agents">Die drei Agenten (Reiter «International»).</param>
/// <param name="FollowUpOfOfferId">Bei einer Nachfass-Kopie die Offerte, von der sie kopiert wurde.</param>
/// <param name="FollowUpSequence">Bei einer Nachfass-Kopie ihre Folge.</param>
/// <param name="FollowedUpAt">Zeitpunkt des Nachfassens.</param>
/// <param name="OrderedAt">Zeitpunkt der ersten Umwandlung in einen Auftrag.</param>
/// <param name="IsLocked">Schreibgeschützt (umgewandelt); möglich bleiben Kopie, Druck, Statuswechsel.</param>
/// <param name="CreatedAt">Angelegt am.</param>
/// <param name="CreatedBy">Angelegt von.</param>
/// <param name="ModifiedAt">Zuletzt geändert am (nur der Kopf).</param>
/// <param name="ModifiedBy">Zuletzt geändert von.</param>
/// <param name="Version">Versionsmarke des Kopfs; sie ändert sich nicht bei Änderungen an Etappen oder Adressen.</param>
/// <param name="Stages">Die nicht gelöschten Etappen nach Nummer.</param>
public sealed record OfferDto(
    Guid Id,
    int? LegacyId,
    string Number,
    OfferData Data,
    OfferPricingData Pricing,
    OfferAgentsData Agents,
    Guid? FollowUpOfOfferId,
    int? FollowUpSequence,
    DateTimeOffset? FollowedUpAt,
    DateTimeOffset? OrderedAt,
    bool IsLocked,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    DateTimeOffset? ModifiedAt,
    string? ModifiedBy,
    uint Version,
    IReadOnlyList<OfferStageDto> Stages);

/// <summary>Zeile der Trefferliste der Suche («Offertennr., Offertendatum, Kunde, Betrag, Sachbearbeiter»).</summary>
/// <remarks>
/// Namen von Kunde und Sachbearbeiter stehen nicht darin: Die Oberfläche holt sie gebündelt über
/// die Auswahlabfragen der Adressen und Benutzer (Vertrag M-8, V-05).
/// </remarks>
/// <param name="Id">Id der Offerte.</param>
/// <param name="Number">Offertnummer.</param>
/// <param name="EditionNumber">Version.</param>
/// <param name="Title">Titel.</param>
/// <param name="OfferDate">Offertendatum.</param>
/// <param name="StatusNumber">Status (Typgruppe 1092).</param>
/// <param name="DepartmentId">Bereich.</param>
/// <param name="BranchId">Sparte.</param>
/// <param name="CustomerId">Kunde.</param>
/// <param name="AddressId">Kundenadresse.</param>
/// <param name="ClerkUserId">Sachbearbeiter.</param>
/// <param name="ConsultantUserId">Berater/Vermittler.</param>
/// <param name="Reference">Referenz.</param>
/// <param name="CurrencyId">Fremdwährung oder <c>null</c>.</param>
/// <param name="TotalExclVat">«Betrag»: Gesamtbetrag ohne MwSt. aus den Summen (Paket 2); <c>null</c>, solange keine vorliegen.</param>
/// <param name="IsOrdered">In einen Auftrag umgewandelt.</param>
public sealed record OfferListItemDto(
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
    Guid? ClerkUserId,
    Guid? ConsultantUserId,
    string Reference,
    Guid? CurrencyId,
    decimal? TotalExclVat,
    bool IsOrdered);

/// <summary>Eintrag im Journal der Offerte.</summary>
/// <param name="Id">Id des Eintrags.</param>
/// <param name="Kind">Art: <c>Created</c>, <c>Copied</c>, <c>StatusChanged</c>, <c>Printed</c>, <c>Mailed</c>, <c>FollowedUp</c>, <c>Ordered</c>.</param>
/// <param name="OccurredAt">Zeitpunkt.</param>
/// <param name="UserId">Benutzer; leer bei einem Hintergrunddienst.</param>
/// <param name="UserName">Anmeldename zum Zeitpunkt des Eintrags.</param>
/// <param name="Details">Kurzer Text zum Eintrag.</param>
public sealed record OfferEventDto(Guid Id, string Kind, DateTimeOffset OccurredAt, Guid? UserId, string UserName, string Details);

/// <summary>Vorgaben der Maske für den angemeldeten Benutzer.</summary>
/// <param name="IsAdministrator">Darf den Bereich frei wählen und über alle Bereiche suchen.</param>
/// <param name="DepartmentId">Eigener Bereich in der Firma der Sitzung; <c>null</c> ohne Bereich.</param>
/// <param name="ManualStatusNumbers">Von Hand wählbare Status (1, 3, 11, 14, 15).</param>
public sealed record OfferSettingsDto(bool IsAdministrator, Guid? DepartmentId, IReadOnlyList<int> ManualStatusNumbers);

internal static class OfferMapping
{
    public static OfferDto ToDto(this Offer offer) =>
        new(
            offer.Id.Value,
            offer.LegacyId,
            offer.Number,
            offer.ToData(),
            offer.ToPricingData(),
            offer.ToAgentsData(),
            offer.FollowUpOfOfferId?.Value,
            offer.FollowUpSequence,
            offer.FollowedUpAt,
            offer.OrderedAt,
            offer.IsLocked,
            offer.CreatedAt,
            offer.CreatedBy,
            offer.ModifiedAt,
            offer.ModifiedBy,
            offer.Version,
            offer.Stages.Select(ToDto).ToList());

    public static OfferStageDto ToDto(this OfferStage stage) =>
        new(
            stage.Id.Value,
            stage.Number,
            stage.ToData(),
            stage.LegacyId,
            stage.Version,
            stage.Addresses.Select(ToDto).ToList());

    public static OfferStageAddressDto ToDto(this OfferStageAddress address) =>
        new(address.Id.Value, address.StageId.Value, address.SortOrder, address.ToData(), address.LegacyId, address.Version);

    public static OfferListItemDto ToListItem(this Offer offer, OfferAmounts? amounts) =>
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
            offer.ClerkUserId,
            offer.ConsultantUserId,
            offer.Reference,
            offer.CurrencyId,
            amounts?.TotalExclVat,
            offer.IsOrdered);

    public static OfferEventDto ToDto(this OfferEvent entry) =>
        new(entry.Id.Value, entry.Kind.ToString(), entry.OccurredAt, entry.UserId, entry.UserName, entry.Details);
}
