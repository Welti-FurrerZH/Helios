using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Verkehrsträger eines Auftrags (Tabelle <c>orders.order_carriers</c>; Altsystem
/// <c>tblOrderCarrier</c>; Entwurf Auftrag 3.6) mit seinen nur lesbaren Kalkulationszeilen aus der
/// Offerte (<c>orders.order_carrier_calculation_lines</c>).
/// </summary>
/// <remarks>
/// Eigenes Aggregat mit eigener Versionsmarke. Die Kalkulationszeilen gehören zum Aggregat und
/// werden immer mitgeladen; sie entstehen nur bei der Umwandlung einer Offerte und bei der
/// Datenübernahme (<see cref="AddCalculationLine"/>) und werden im Auftrag nie bearbeitet (W-07).
/// </remarks>
public sealed class OrderCarrier : AuditableEntity<OrderCarrierId>
{
    public const int TextMaxLength = OrderValues.NameMaxLength;
    public const int DescriptionMaxLength = OrderValues.LongTextMaxLength;

    private readonly List<OrderCarrierCalculationLine> _calculationLines = [];

    private OrderCarrier(OrderCarrierId id)
        : base(id)
    {
    }

    private OrderCarrier()
    {
    }

    /// <summary>Der Auftrag (<c>intOrderID</c>).</summary>
    public OrderEntryId OrderId { get; private set; }

    public int SortOrder { get; private set; }
    public int CarrierTypeNumber { get; private set; }
    public Guid? ShippingAddressId { get; private set; }
    public Guid? ShippingContactId { get; private set; }
    public string Duration { get; private set; } = string.Empty;
    public decimal VolumeM3 { get; private set; }
    public decimal VolumeCuft { get; private set; }
    public decimal WeightKg { get; private set; }
    public decimal WeightLbs { get; private set; }
    public decimal WeightCuft { get; private set; }
    public int PieceCount { get; private set; }
    public DateOnly? PickupDate { get; private set; }
    public DateOnly? DeliveryDate { get; private set; }
    public DateOnly? PackingDate { get; private set; }
    public string Airline { get; private set; } = string.Empty;
    public string ShipName { get; private set; } = string.Empty;
    public string Awb { get; private set; } = string.Empty;
    public string BillOfLadingNo { get; private set; } = string.Empty;
    public string SealNo { get; private set; } = string.Empty;
    public string ContainerNo { get; private set; } = string.Empty;
    public DateOnly? EtsDate { get; private set; }
    public string EtsCity { get; private set; } = string.Empty;
    public DateOnly? EtaDate { get; private set; }
    public string EtaCity { get; private set; } = string.Empty;
    public string ChargeableWeightText { get; private set; } = string.Empty;
    public string MotorVehicleText { get; private set; } = string.Empty;
    public int LiftvanCount { get; private set; }
    public int SkyboxCount { get; private set; }

    // Aus der Offerte mitgenommen, in der Maske gesperrt (X:2795-2812).
    public string Description { get; private set; } = string.Empty;
    public Guid? CurrencyId { get; private set; }
    public decimal AmountForeign { get; private set; }
    public decimal Amount { get; private set; }
    public decimal ProfitPercent { get; private set; }
    public decimal ProfitAmount { get; private set; }
    public decimal SellPrice { get; private set; }
    public decimal SellAmount { get; private set; }
    public Guid? VatCodeId { get; private set; }
    public decimal ActualQuantity { get; private set; }
    public decimal ActualAmount { get; private set; }
    public bool IsPrint { get; private set; }
    public bool IsActive { get; private set; }
    public bool IsApproved { get; private set; }

    /// <summary>Verkehrsträger des Referenzauftrags, aus dem dieser entstand (<c>intReferenceOrderCarrierID</c>).</summary>
    public OrderCarrierId? SourceCarrierId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblOrderCarrier.intOrderCarrierID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die Kalkulationszeilen (immer mitgeladen).</summary>
    public IReadOnlyCollection<OrderCarrierCalculationLine> CalculationLines => _calculationLines.AsReadOnly();

    /// <summary>
    /// Die Kalkulationszeilen in der Reihenfolge der Kalkulation: nach Sortierung, bei gleicher
    /// Sortierung nach alter Nummer, dann nach Id.
    /// </summary>
    public IReadOnlyList<OrderCarrierCalculationLine> OrderedCalculationLines => _calculationLines
        .OrderBy(line => line.SortOrder)
        .ThenBy(line => line.LegacyId ?? int.MaxValue)
        .ThenBy(line => line.Id.Value)
        .ToList();

    /// <summary>Legt einen Verkehrsträger an.</summary>
    /// <param name="id">Id des Verkehrsträgers.</param>
    /// <param name="orderId">Der Auftrag.</param>
    /// <param name="data">Änderbare Angaben.</param>
    /// <param name="quotationValues">Aus der Offerte mitgenommene Werte; ohne Angabe leer.</param>
    /// <param name="sourceCarrierId">Verkehrsträger des Referenzauftrags.</param>
    /// <param name="legacyId">Schlüssel im Altsystem, nur bei der Datenübernahme.</param>
    public static OrderCarrier Create(
        OrderCarrierId id,
        OrderEntryId orderId,
        OrderCarrierData data,
        OrderCarrierQuotationValues? quotationValues = null,
        OrderCarrierId? sourceCarrierId = null,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Verkehrsträgers darf nicht leer sein.", nameof(id));
        }

        if (orderId.IsEmpty)
        {
            throw new ArgumentException("Der Verkehrsträger braucht einen Auftrag.", nameof(orderId));
        }

        ArgumentNullException.ThrowIfNull(data);

        if (sourceCarrierId is { } source && (source.IsEmpty || source == id))
        {
            throw new BusinessRuleViolationException("order.carrier.source_invalid", "Der Verkehrsträger kann nicht auf sich selbst verweisen.");
        }

        var carrier = new OrderCarrier(id) { OrderId = orderId, SourceCarrierId = sourceCarrierId, LegacyId = legacyId };
        carrier.Apply(data);
        carrier.ApplyQuotationValues(quotationValues ?? new OrderCarrierQuotationValues());
        return carrier;
    }

    /// <summary>Ändert die Angaben, die die Maske freigibt; die Werte aus der Offerte bleiben.</summary>
    public void Update(OrderCarrierData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Apply(data);
    }

    /// <summary>
    /// Fügt eine Kalkulationszeile als nur lesbare Abschrift hinzu (Umwandlung, Datenübernahme).
    /// </summary>
    public OrderCarrierCalculationLine AddCalculationLine(
        OrderCarrierCalculationLineId id,
        OrderCarrierCalculationLineData data,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Kalkulationszeile darf nicht leer sein.", nameof(id));
        }

        if (_calculationLines.Any(existing => existing.Id == id))
        {
            throw new BusinessRuleViolationException("order.carrier.calculation_line_duplicate", "Diese Kalkulationszeile ist bereits vorhanden.");
        }

        var line = new OrderCarrierCalculationLine(id, Id, data, legacyId);
        _calculationLines.Add(line);
        return line;
    }

    /// <summary>Die änderbaren Angaben als Wert, z. B. um den Verkehrsträger zu kopieren.</summary>
    public OrderCarrierData ToData() => new()
    {
        SortOrder = SortOrder,
        CarrierTypeNumber = CarrierTypeNumber,
        ShippingAddressId = ShippingAddressId,
        ShippingContactId = ShippingContactId,
        Duration = Duration,
        VolumeM3 = VolumeM3,
        VolumeCuft = VolumeCuft,
        WeightKg = WeightKg,
        WeightLbs = WeightLbs,
        WeightCuft = WeightCuft,
        PieceCount = PieceCount,
        PickupDate = PickupDate,
        DeliveryDate = DeliveryDate,
        PackingDate = PackingDate,
        Airline = Airline,
        ShipName = ShipName,
        Awb = Awb,
        BillOfLadingNo = BillOfLadingNo,
        SealNo = SealNo,
        ContainerNo = ContainerNo,
        EtsDate = EtsDate,
        EtsCity = EtsCity,
        EtaDate = EtaDate,
        EtaCity = EtaCity,
        ChargeableWeightText = ChargeableWeightText,
        MotorVehicleText = MotorVehicleText,
        LiftvanCount = LiftvanCount,
        SkyboxCount = SkyboxCount,
    };

    /// <summary>Die Werte aus der Offerte als Wert, z. B. um den Verkehrsträger zu kopieren.</summary>
    public OrderCarrierQuotationValues ToQuotationValues() => new()
    {
        Description = Description,
        CurrencyId = CurrencyId,
        AmountForeign = AmountForeign,
        Amount = Amount,
        ProfitPercent = ProfitPercent,
        ProfitAmount = ProfitAmount,
        SellPrice = SellPrice,
        SellAmount = SellAmount,
        VatCodeId = VatCodeId,
        ActualQuantity = ActualQuantity,
        ActualAmount = ActualAmount,
        IsPrint = IsPrint,
        IsActive = IsActive,
        IsApproved = IsApproved,
    };

    private void Apply(OrderCarrierData data)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt den Verkehrsträger unberührt.
        const string Prefix = "order.carrier.";
        const string TextRule = Prefix + "text_too_long";
        const string MeasureRule = Prefix + "measure_invalid";
        var sortOrder = OrderValues.NotNegative(data.SortOrder, Prefix + "sort_order_invalid", "Die Reihenfolge");
        var carrierType = OrderValues.NotNegative(data.CarrierTypeNumber, Prefix + "carrier_type_invalid", "Der Verkehrsträger");
        var pieces = OrderValues.NotNegative(data.PieceCount, Prefix + "count_invalid", "Die Anzahl Colli");
        var liftvans = OrderValues.NotNegative(data.LiftvanCount, Prefix + "count_invalid", "Die Anzahl Liftvans");
        var skyboxes = OrderValues.NotNegative(data.SkyboxCount, Prefix + "count_invalid", "Die Anzahl Skyboxen");
        var volumeM3 = OrderValues.Quantity(data.VolumeM3, MeasureRule, "Das Volumen (m³)");
        var volumeCuft = OrderValues.Quantity(data.VolumeCuft, MeasureRule, "Das Volumen (cu.ft.)");
        var weightKg = OrderValues.Quantity(data.WeightKg, MeasureRule, "Das Gewicht (kg)");
        var weightLbs = OrderValues.Quantity(data.WeightLbs, MeasureRule, "Das Gewicht (lbs)");
        var weightCuft = OrderValues.Quantity(data.WeightCuft, MeasureRule, "Das Gewicht (cu.ft.)");
        var duration = OrderValues.Text(data.Duration, TextMaxLength, TextRule, "Die Dauer");
        var airline = OrderValues.Text(data.Airline, TextMaxLength, TextRule, "Die Fluggesellschaft");
        var shipName = OrderValues.Text(data.ShipName, TextMaxLength, TextRule, "Der Schiffsname");
        var awb = OrderValues.Text(data.Awb, TextMaxLength, TextRule, "Die AWB-Nummer");
        var billOfLading = OrderValues.Text(data.BillOfLadingNo, TextMaxLength, TextRule, "Die B/L-Nummer");
        var sealNo = OrderValues.Text(data.SealNo, TextMaxLength, TextRule, "Die Plombennummer");
        var containerNo = OrderValues.Text(data.ContainerNo, TextMaxLength, TextRule, "Die Containernummer");
        var etsCity = OrderValues.Text(data.EtsCity, TextMaxLength, TextRule, "Der Abgangsort");
        var etaCity = OrderValues.Text(data.EtaCity, TextMaxLength, TextRule, "Der Ankunftsort");
        var chargeableWeight = OrderValues.Text(data.ChargeableWeightText, TextMaxLength, TextRule, "«Chargeable weight(lbs)»");
        var motorVehicle = OrderValues.Text(data.MotorVehicleText, TextMaxLength, TextRule, "«Motor-Fahrzeug»");

        SortOrder = sortOrder;
        CarrierTypeNumber = carrierType;
        ShippingAddressId = OrderValues.OptionalId(data.ShippingAddressId);
        ShippingContactId = OrderValues.OptionalId(data.ShippingContactId);
        Duration = duration;
        VolumeM3 = volumeM3;
        VolumeCuft = volumeCuft;
        WeightKg = weightKg;
        WeightLbs = weightLbs;
        WeightCuft = weightCuft;
        PieceCount = pieces;
        PickupDate = data.PickupDate;
        DeliveryDate = data.DeliveryDate;
        PackingDate = data.PackingDate;
        Airline = airline;
        ShipName = shipName;
        Awb = awb;
        BillOfLadingNo = billOfLading;
        SealNo = sealNo;
        ContainerNo = containerNo;
        EtsDate = data.EtsDate;
        EtsCity = etsCity;
        EtaDate = data.EtaDate;
        EtaCity = etaCity;
        ChargeableWeightText = chargeableWeight;
        MotorVehicleText = motorVehicle;
        LiftvanCount = liftvans;
        SkyboxCount = skyboxes;
    }

    private void ApplyQuotationValues(OrderCarrierQuotationValues values)
    {
        const string Rule = "order.carrier.amount_invalid";
        Description = OrderValues.PlainText(values.Description, DescriptionMaxLength, "order.carrier.text_too_long", "Die Beschreibung");
        CurrencyId = OrderValues.OptionalId(values.CurrencyId);
        AmountForeign = OrderValues.Money(values.AmountForeign, Rule, "Der Betrag in Fremdwährung");
        Amount = OrderValues.Money(values.Amount, Rule, "Der Betrag");
        ProfitPercent = OrderValues.Quantity(values.ProfitPercent, Rule, "Die Marge in Prozent");
        ProfitAmount = OrderValues.Money(values.ProfitAmount, Rule, "Die Marge");
        SellPrice = OrderValues.Money(values.SellPrice, Rule, "Der Verkaufspreis");
        SellAmount = OrderValues.Money(values.SellAmount, Rule, "Der Verkaufsbetrag");
        VatCodeId = OrderValues.OptionalId(values.VatCodeId);
        ActualQuantity = OrderValues.Quantity(values.ActualQuantity, Rule, "Die effektive Menge");
        ActualAmount = OrderValues.Money(values.ActualAmount, Rule, "Der effektive Betrag");
        IsPrint = values.IsPrint;
        IsActive = values.IsActive;
        IsApproved = values.IsApproved;
    }
}
