using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Kalkulationszeile eines Verkehrsträgers (Tabelle <c>orders.order_carrier_calculation_lines</c>;
/// Altsystem <c>tblOrderCalculation</c>): nur lesbare Abschrift aus der Offerte (Entwurf Auftrag 3.6,
/// W-07). Teil des Aggregats <see cref="OrderCarrier"/>.
/// </summary>
/// <remarks>
/// Die Zeile trägt den Mandanten selbst, damit der Schlüssel des Altsystems je Mandant eindeutig
/// bleibt (Entwurf 3.8); sichtbar ist sie nur über ihren Verkehrsträger. Gelöscht wird sie nie
/// einzeln, sondern mit dem Verkehrsträger. Die Spalten <c>strSupplier</c> (Filter auf Etappen) und
/// <c>strCurrency</c> entfallen: Die Zuordnung zu Etappen wird nicht übergeben (Vertrag 2.6).
/// </remarks>
public sealed class OrderCarrierCalculationLine : Entity<OrderCarrierCalculationLineId>, IAuditable, IAuditStamp, ITenantStamp
{
    public const int DescriptionMaxLength = 500;
    public const int CalcCodeMaxLength = 50;

    /// <summary>Nachkommastellen der Preise (<c>decimal(18,4)</c>).</summary>
    public const int PriceScale = 4;

    /// <summary>Grösster Preis (<c>decimal(18,4)</c>).</summary>
    public const decimal PriceMax = 99_999_999_999_999.9999m;

    internal OrderCarrierCalculationLine(
        OrderCarrierCalculationLineId id,
        OrderCarrierId carrierId,
        OrderCarrierCalculationLineData data,
        int? legacyId)
        : base(id)
    {
        ArgumentNullException.ThrowIfNull(data);
        CarrierId = carrierId;
        LegacyId = legacyId;

        const string Rule = "order.carrier.calculation_line_invalid";
        Kind = OrderValues.NotNegative(data.Kind, Rule, "Die Art der Kalkulationszeile");
        TemplateLineId = OrderValues.OptionalId(data.TemplateLineId);
        SortOrder = OrderValues.NotNegative(data.SortOrder, Rule, "Die Reihenfolge der Kalkulationszeile");
        Description = OrderValues.Text(data.Description, DescriptionMaxLength, Rule, "Die Bezeichnung der Kalkulationszeile");
        AgentCustomerId = OrderValues.OptionalId(data.AgentCustomerId);
        CurrencyId = OrderValues.OptionalId(data.CurrencyId);
        ExchangeRate = OrderValues.Number(data.ExchangeRate, OrderValues.RateScale, OrderValues.RateMax, Rule, "Der Kurs der Kalkulationszeile");
        CalcCode = OrderValues.Text(data.CalcCode, CalcCodeMaxLength, Rule, "Das Kennzeichen «Calc»");
        Quantity = OrderValues.Quantity(data.Quantity, Rule, "Die Menge der Kalkulationszeile");
        PriceForeign = OrderValues.Number(data.PriceForeign, PriceScale, PriceMax, Rule, "Der Preis in Fremdwährung");
        AmountForeign = OrderValues.Money(data.AmountForeign, Rule, "Der Betrag in Fremdwährung");
        Price = OrderValues.Number(data.Price, PriceScale, PriceMax, Rule, "Der Preis");
        Amount = OrderValues.Money(data.Amount, Rule, "Der Betrag");
        MarginPercent = OrderValues.Quantity(data.MarginPercent, Rule, "Die Marge in Prozent");
        MarginAmount = OrderValues.Money(data.MarginAmount, Rule, "Die Marge");
        IsMarginPercentManual = data.IsMarginPercentManual;
        IsMarginAmountManual = data.IsMarginAmountManual;
        SalesPrice = OrderValues.Number(data.SalesPrice, PriceScale, PriceMax, Rule, "Der Verkaufspreis");
        SalesAmount = OrderValues.Money(data.SalesAmount, Rule, "Der Verkaufsbetrag");
        VatCodeId = OrderValues.OptionalId(data.VatCodeId);
        VatRatePercent = OrderValues.Quantity(data.VatRatePercent, Rule, "Der MwSt.-Satz");
        VatAmount = OrderValues.Money(data.VatAmount, Rule, "Der MwSt.-Betrag");
        ActualQuantity = OrderValues.Quantity(data.ActualQuantity, Rule, "Die effektive Menge");
        ActualAmount = OrderValues.Money(data.ActualAmount, Rule, "Der effektive Betrag");
        IsIncluded = data.IsIncluded;
        CostSource = OrderValues.NotNegative(data.CostSource, Rule, "Die Herkunft der Kosten");
    }

    private OrderCarrierCalculationLine()
    {
    }

    /// <summary>Der Verkehrsträger (<c>intOrderCarrierID</c>).</summary>
    public OrderCarrierId CarrierId { get; private set; }

    public int Kind { get; private set; }
    public Guid? TemplateLineId { get; private set; }
    public int SortOrder { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public Guid? AgentCustomerId { get; private set; }
    public Guid? CurrencyId { get; private set; }
    public decimal ExchangeRate { get; private set; }
    public string CalcCode { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal PriceForeign { get; private set; }
    public decimal AmountForeign { get; private set; }
    public decimal Price { get; private set; }
    public decimal Amount { get; private set; }
    public decimal MarginPercent { get; private set; }
    public decimal MarginAmount { get; private set; }
    public bool IsMarginPercentManual { get; private set; }
    public bool IsMarginAmountManual { get; private set; }
    public decimal SalesPrice { get; private set; }
    public decimal SalesAmount { get; private set; }
    public Guid? VatCodeId { get; private set; }
    public decimal VatRatePercent { get; private set; }
    public decimal VatAmount { get; private set; }
    public decimal ActualQuantity { get; private set; }
    public decimal ActualAmount { get; private set; }
    public bool IsIncluded { get; private set; }
    public int CostSource { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblOrderCalculation.intOrderCalculationID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <inheritdoc />
    public Guid TenantId { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; private set; }

    /// <inheritdoc />
    public string CreatedBy { get; private set; } = string.Empty;

    /// <inheritdoc />
    public DateTimeOffset? ModifiedAt { get; private set; }

    /// <inheritdoc />
    public string? ModifiedBy { get; private set; }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetTenant(Guid tenantId) => TenantId = tenantId;

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    /// <summary>Die Angaben als Wert, z. B. um die Zeile zu kopieren.</summary>
    public OrderCarrierCalculationLineData ToData() => new()
    {
        Kind = Kind,
        TemplateLineId = TemplateLineId,
        SortOrder = SortOrder,
        Description = Description,
        AgentCustomerId = AgentCustomerId,
        CurrencyId = CurrencyId,
        ExchangeRate = ExchangeRate,
        CalcCode = CalcCode,
        Quantity = Quantity,
        PriceForeign = PriceForeign,
        AmountForeign = AmountForeign,
        Price = Price,
        Amount = Amount,
        MarginPercent = MarginPercent,
        MarginAmount = MarginAmount,
        IsMarginPercentManual = IsMarginPercentManual,
        IsMarginAmountManual = IsMarginAmountManual,
        SalesPrice = SalesPrice,
        SalesAmount = SalesAmount,
        VatCodeId = VatCodeId,
        VatRatePercent = VatRatePercent,
        VatAmount = VatAmount,
        ActualQuantity = ActualQuantity,
        ActualAmount = ActualAmount,
        IsIncluded = IsIncluded,
        CostSource = CostSource,
    };
}
