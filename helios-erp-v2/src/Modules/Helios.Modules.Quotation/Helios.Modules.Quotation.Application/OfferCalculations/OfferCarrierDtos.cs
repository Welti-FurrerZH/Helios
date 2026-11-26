using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;

namespace Helios.Modules.Quotation.Application.OfferCalculations;

/// <summary>Zeile der Kalkulation eines Verkehrsträgers (Offerte-Entwurf 3.5).</summary>
public sealed record OfferCalculationLineDto
{
    public required Guid Id { get; init; }

    /// <summary>Versionsmarke der Zeile: beim Ändern, Löschen und Zuordnen von Etappen mitgeben.</summary>
    public required uint Version { get; init; }

    public required int? LegacyId { get; init; }

    /// <summary>0 Kostenzeile, 1 «Profit», 2 «Total».</summary>
    public required CalculationLineKind Kind { get; init; }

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

    /// <summary>Satz des MwSt.-Codes am Offertdatum, mit dem gerechnet wurde; leer ohne Code oder Satz.</summary>
    public required decimal? VatRatePercent { get; init; }

    public required decimal VatAmount { get; init; }

    public required decimal ActualQuantity { get; init; }

    public required decimal ActualAmount { get; init; }

    public required bool IsIncluded { get; init; }

    /// <summary>0 von Hand, 1 Positionen «Dienstleistung», 2 Positionen «Verkauf».</summary>
    public required CalculationCostSource CostSource { get; init; }

    /// <summary>Preis FW, Preis CHF und Preis VK sind gesperrt («Calc» gesetzt).</summary>
    public required bool IsPriceLocked { get; init; }

    /// <summary>Etappen, deren Positionen den Betrag füllen.</summary>
    public required IReadOnlyList<Guid> StageIds { get; init; }
}

/// <summary>
/// Verkehrsträger einer Offerte mit seiner Kalkulation (Offerte-Entwurf 3.5). Liefert auch
/// <see cref="IOfferCarrierReader"/> an die Pakete 4 (Druck) und 7 (Übergabe).
/// </summary>
public sealed record OfferCarrierDto
{
    public required Guid Id { get; init; }

    public required Guid OfferId { get; init; }

    public required int? LegacyId { get; init; }

    /// <summary>Versionsmarke der Angaben des Verkehrsträgers (ändert sich nicht mit der Kalkulation).</summary>
    public required uint Version { get; init; }

    public required int SortOrder { get; init; }

    /// <summary>Nummer eines Werts des Typs 1240; 0 = keiner.</summary>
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

    /// <summary>«Chargeable weight(lbs)».</summary>
    public required string ChargeableWeightText { get; init; }

    /// <summary>«Motor-Fahrzeug».</summary>
    public required string MotorVehicleText { get; init; }

    public required int LiftvanCount { get; init; }

    public required int SkyboxCount { get; init; }

    public required bool IsPrint { get; init; }

    public required bool IsActive { get; init; }

    public required bool IsApproved { get; init; }

    public required Guid? ApprovedByUserId { get; init; }

    public required DateTimeOffset? ApprovedAt { get; init; }

    /// <summary>Σ Betrag FW der inkludierten Kostenzeilen; leer bei verschiedenen Währungen.</summary>
    public required decimal? CostAmountForeign { get; init; }

    public required decimal CostAmount { get; init; }

    public required decimal MarginPercent { get; init; }

    public required decimal MarginAmount { get; init; }

    /// <summary>Verkauf ohne MwSt.</summary>
    public required decimal SalesAmount { get; init; }

    /// <summary>Σ Gesamt der nicht inkludierten Zeilen (Zusätze).</summary>
    public required decimal ExtrasSalesAmount { get; init; }

    public required decimal VatAmount { get; init; }

    public required MarginOverrideKind MarginOverrideKind { get; init; }

    public required decimal MarginOverrideValue { get; init; }

    /// <summary>Die Kalkulation ist gesperrt: genehmigt oder nicht aktiv.</summary>
    public required bool IsCalculationLocked { get; init; }

    /// <summary>Zeilen in der Reihenfolge der Kalkulation.</summary>
    public required IReadOnlyList<OfferCalculationLineDto> Lines { get; init; }
}

/// <summary>Etappe der Offerte, die einer Kalkulationszeile zugeordnet werden kann.</summary>
public sealed record OfferCalculationStageDto(Guid Id, int Number, string Name);

/// <summary>Alles, was die Reiter «International» und «International Kalkulation» zeigen.</summary>
/// <param name="OfferId">Die Offerte.</param>
/// <param name="OfferDate">Stichtag für Kurse und MwSt.-Sätze.</param>
/// <param name="IsOfferEditable">Die Offerte darf geändert werden (nicht umgewandelt, nicht gelöscht).</param>
/// <param name="Carriers">Die Verkehrsträger nach Sortierung, frisch gerechnet.</param>
/// <param name="Stages">Die Etappen der Offerte für die Zuordnung der Zeilen.</param>
/// <param name="ApprovalAvailable">Die Freigabegrenzen der Systemverwaltung sind erreichbar.</param>
/// <param name="ApprovalLimit">Grenze des angemeldeten Benutzers im Bereich der Offerte; leer = keine.</param>
/// <param name="PositionsAvailable">Die Summen der Positionen sind bekannt.</param>
/// <param name="Warnings">Hinweise zur Rechnung, z. B. MwSt.-Codes ohne Satz am Offertdatum.</param>
public sealed record OfferCarrierListDto(
    Guid OfferId,
    DateOnly OfferDate,
    bool IsOfferEditable,
    IReadOnlyList<OfferCarrierDto> Carriers,
    IReadOnlyList<OfferCalculationStageDto> Stages,
    bool ApprovalAvailable,
    decimal? ApprovalLimit,
    bool PositionsAvailable,
    IReadOnlyList<string> Warnings);

internal static class OfferCarrierMapping
{
    public static OfferCarrierDto ToDto(this OfferCarrier carrier) =>
        new()
        {
            Id = carrier.Id.Value,
            OfferId = carrier.OfferId.Value,
            LegacyId = carrier.LegacyId,
            Version = carrier.Version,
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
            ApprovedByUserId = carrier.ApprovedByUserId,
            ApprovedAt = carrier.ApprovedAt,
            CostAmountForeign = carrier.Totals.CostAmountForeign,
            CostAmount = carrier.CostAmount,
            MarginPercent = carrier.MarginPercent,
            MarginAmount = carrier.MarginAmount,
            SalesAmount = carrier.SalesAmount,
            ExtrasSalesAmount = carrier.ExtrasSalesAmount,
            VatAmount = carrier.VatAmount,
            MarginOverrideKind = carrier.Totals.MarginOverrideKind,
            MarginOverrideValue = carrier.Totals.MarginOverrideValue,
            IsCalculationLocked = carrier.IsCalculationLocked,
            Lines = carrier.Lines.Select(ToDto).ToList(),
        };

    public static OfferCalculationLineDto ToDto(this OfferCalculationLine line) =>
        new()
        {
            Id = line.Id.Value,
            Version = line.Version,
            LegacyId = line.LegacyId,
            Kind = line.Kind,
            TemplateLineId = line.TemplateLineId?.Value,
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
            CostSource = line.CostSource,
            IsPriceLocked = line.IsPriceLocked,
            StageIds = line.Stages.Select(stage => stage.StageId.Value).ToList(),
        };
}
