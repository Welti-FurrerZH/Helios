using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Application.Carriers;

/// <summary>
/// Ein Verkehrsträger des Auftrags (Reiter «International» und «International Kalkulation»;
/// Entwurf Auftrag 2.2, 3.6; Altsystem <c>tblOrderCarrier</c>). Die Werte aus der Offerte
/// (Beschreibung bis «genehmigt») sind in der Maske gesperrt (<c>X:2795-2812</c>).
/// </summary>
public sealed record OrderCarrierDto
{
    public required Guid Id { get; init; }

    public required Guid OrderId { get; init; }

    public required int? LegacyId { get; init; }

    /// <summary>Versionsmarke: beim Ändern und Löschen mitgeben.</summary>
    public required uint Version { get; init; }

    public required int SortOrder { get; init; }

    /// <summary>Nummer eines Werts des Typs 1240; 0 = keiner.</summary>
    public required int CarrierTypeNumber { get; init; }

    /// <summary>Reederei (Adresse mit Kennzeichen Reederei).</summary>
    public required Guid? ShippingAddressId { get; init; }

    public required Guid? ShippingContactId { get; init; }

    /// <summary>«Laufzeit».</summary>
    public required string Duration { get; init; }

    public required decimal VolumeM3 { get; init; }

    public required decimal VolumeCuft { get; init; }

    /// <summary>«Bruttogewicht» in kg.</summary>
    public required decimal WeightKg { get; init; }

    public required decimal WeightLbs { get; init; }

    public required decimal WeightCuft { get; init; }

    /// <summary>«Anzahl Collis».</summary>
    public required int PieceCount { get; init; }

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

    /// <summary>Beschreibung aus der Offerte (gesperrt).</summary>
    public required string Description { get; init; }

    public required Guid? CurrencyId { get; init; }

    /// <summary>«Betrag FW».</summary>
    public required decimal AmountForeign { get; init; }

    /// <summary>«Betrag CHF» (Kosten).</summary>
    public required decimal Amount { get; init; }

    /// <summary>«Marge %».</summary>
    public required decimal ProfitPercent { get; init; }

    /// <summary>«Marge CHF».</summary>
    public required decimal ProfitAmount { get; init; }

    /// <summary>«Preis VK CHF».</summary>
    public required decimal SellPrice { get; init; }

    /// <summary>«Gesamt CHF».</summary>
    public required decimal SellAmount { get; init; }

    /// <summary>«MwSt.» (MwSt.-Code).</summary>
    public required Guid? VatCodeId { get; init; }

    /// <summary>«ef. Menge».</summary>
    public required decimal ActualQuantity { get; init; }

    /// <summary>«ef. Betrag».</summary>
    public required decimal ActualAmount { get; init; }

    public required bool IsPrint { get; init; }

    public required bool IsActive { get; init; }

    public required bool IsApproved { get; init; }

    /// <summary>Verkehrsträger des Referenzauftrags, aus dem dieser entstand.</summary>
    public required Guid? SourceCarrierId { get; init; }

    /// <summary>Anzahl der mitgenommenen Kalkulationszeilen.</summary>
    public required int CalculationLineCount { get; init; }
}

/// <summary>Die Verkehrsträger eines Auftrags.</summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="OrderDate">Auftragsdatum (Stichtag für die Anzeige der MwSt.-Sätze).</param>
/// <param name="IsEditable">Der Benutzer darf ändern: Recht, Dossier und Kunde nicht gesperrt (R-33, R-34).</param>
/// <param name="Carriers">Die Verkehrsträger nach Reihenfolge.</param>
public sealed record OrderCarrierListDto(Guid OrderId, DateOnly OrderDate, bool IsEditable, IReadOnlyList<OrderCarrierDto> Carriers);

/// <summary>
/// Eine Kalkulationszeile eines Verkehrsträgers, nur lesbar (aus der Offerte mitgenommen; W-07;
/// Spalten des Rasters <c>dgrCalculationGrid</c> im Reiter «International Kalkulation»).
/// </summary>
public sealed record OrderCarrierCalculationLineDto
{
    public required Guid Id { get; init; }

    public required int? LegacyId { get; init; }

    /// <summary>0 Kostenzeile, 1 «Profit», 2 «Total».</summary>
    public required int Kind { get; init; }

    public required Guid? TemplateLineId { get; init; }

    public required int SortOrder { get; init; }

    public required string Description { get; init; }

    /// <summary>«Agent» (Kunde).</summary>
    public required Guid? AgentCustomerId { get; init; }

    public required Guid? CurrencyId { get; init; }

    /// <summary>«Kurs».</summary>
    public required decimal ExchangeRate { get; init; }

    /// <summary>«Calc».</summary>
    public required string CalcCode { get; init; }

    public required decimal Quantity { get; init; }

    public required decimal PriceForeign { get; init; }

    public required decimal AmountForeign { get; init; }

    public required decimal Price { get; init; }

    public required decimal Amount { get; init; }

    public required decimal MarginPercent { get; init; }

    public required decimal MarginAmount { get; init; }

    public required decimal SalesPrice { get; init; }

    public required decimal SalesAmount { get; init; }

    public required Guid? VatCodeId { get; init; }

    public required decimal VatRatePercent { get; init; }

    public required decimal VatAmount { get; init; }

    public required decimal ActualQuantity { get; init; }

    public required decimal ActualAmount { get; init; }

    /// <summary>«inkludiert» (alt <c>IsOption</c>).</summary>
    public required bool IsIncluded { get; init; }

    /// <summary>0 von Hand, 1 Dienstleistung, 2 Verkauf.</summary>
    public required int CostSource { get; init; }
}

/// <summary>Die Kalkulation eines Verkehrsträgers (nur lesbar).</summary>
/// <param name="CarrierId">Der Verkehrsträger.</param>
/// <param name="Lines">Die Zeilen in der Reihenfolge der Kalkulation.</param>
public sealed record OrderCarrierCalculationDto(Guid CarrierId, IReadOnlyList<OrderCarrierCalculationLineDto> Lines);

/// <summary>
/// Die drei Agenten des Auftrags (Bereich «Adressen» des Reiters «International»): Buchungs-,
/// Absender- und Empfänger-Agent, je mit Kontaktperson. Sie gehören zum Kopf
/// (<c>tblOrder.intAgentAddrID</c> usw.), werden aber mit einem eigenen Befehl gespeichert.
/// </summary>
public sealed record OrderAgentsData
{
    public Guid? BookingAgentAddressId { get; init; }

    public Guid? BookingAgentContactId { get; init; }

    public Guid? OriginAgentAddressId { get; init; }

    public Guid? OriginAgentContactId { get; init; }

    public Guid? DestinationAgentAddressId { get; init; }

    public Guid? DestinationAgentContactId { get; init; }
}

internal static class OrderCarrierMapping
{
    public static OrderCarrierDto ToDto(this OrderCarrier carrier) =>
        new()
        {
            Id = carrier.Id.Value,
            OrderId = carrier.OrderId.Value,
            LegacyId = carrier.LegacyId,
            Version = carrier.Version,
            SortOrder = carrier.SortOrder,
            CarrierTypeNumber = carrier.CarrierTypeNumber,
            ShippingAddressId = carrier.ShippingAddressId,
            ShippingContactId = carrier.ShippingContactId,
            Duration = carrier.Duration,
            VolumeM3 = carrier.VolumeM3,
            VolumeCuft = carrier.VolumeCuft,
            WeightKg = carrier.WeightKg,
            WeightLbs = carrier.WeightLbs,
            WeightCuft = carrier.WeightCuft,
            PieceCount = carrier.PieceCount,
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
            Description = carrier.Description,
            CurrencyId = carrier.CurrencyId,
            AmountForeign = carrier.AmountForeign,
            Amount = carrier.Amount,
            ProfitPercent = carrier.ProfitPercent,
            ProfitAmount = carrier.ProfitAmount,
            SellPrice = carrier.SellPrice,
            SellAmount = carrier.SellAmount,
            VatCodeId = carrier.VatCodeId,
            ActualQuantity = carrier.ActualQuantity,
            ActualAmount = carrier.ActualAmount,
            IsPrint = carrier.IsPrint,
            IsActive = carrier.IsActive,
            IsApproved = carrier.IsApproved,
            SourceCarrierId = carrier.SourceCarrierId?.Value,
            CalculationLineCount = carrier.CalculationLines.Count,
        };

    public static OrderCarrierCalculationLineDto ToDto(this OrderCarrierCalculationLine line) =>
        new()
        {
            Id = line.Id.Value,
            LegacyId = line.LegacyId,
            Kind = line.Kind,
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
            SalesPrice = line.SalesPrice,
            SalesAmount = line.SalesAmount,
            VatCodeId = line.VatCodeId,
            VatRatePercent = line.VatRatePercent,
            VatAmount = line.VatAmount,
            ActualQuantity = line.ActualQuantity,
            ActualAmount = line.ActualAmount,
            IsIncluded = line.IsIncluded,
            CostSource = line.CostSource,
        };
}
