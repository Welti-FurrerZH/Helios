using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.OfferCalculations;

/// <summary>
/// Zeile der Kalkulation eines Verkehrsträgers (Altsystem <c>tblQuotationCalculation</c>;
/// Offerte-Entwurf 3.5): eine Kostenzeile, die Zeile «Profit» oder die Zeile «Total». Teil des
/// Aggregats <see cref="OfferCarrier"/>; geändert wird sie nur über den Verkehrsträger.
/// </summary>
/// <remarks>
/// <para>
/// Die Zeile trägt ihre eigene Versionsmarke: Jede Zeile wird für sich und sofort gespeichert
/// (Entwurf 3.1), und zwei Benutzer, die dieselbe Zeile ändern, werden erkannt.
/// </para>
/// <para>
/// <see cref="IsIncluded"/> heisst im Altsystem <c>IsOption</c> und ist mit «inkludiert»
/// beschriftet; <see cref="CostSource"/> ersetzt <c>IsServiceItem</c> und <c>IsSellItem</c>, die
/// Zuordnung zu Etappen (<see cref="Stages"/>) den Filtertext in <c>strSupplier</c>.
/// </para>
/// </remarks>
public sealed class OfferCalculationLine : Entity<OfferCalculationLineId>, IAuditable, IAuditStamp
{
    public const int DescriptionMaxLength = 500;

    public const int CalcCodeMaxLength = CalculationTemplateLine.CalcCodeMaxLength;

    private readonly List<OfferCalculationLineStage> _stages = [];

    private OfferCalculationLine(OfferCalculationLineId id)
        : base(id)
    {
    }

    private OfferCalculationLine()
    {
    }

    /// <summary>Kostenzeile, «Profit» oder «Total» (Altsystem <c>intProfitOrTotal</c>).</summary>
    public CalculationLineKind Kind { get; private set; }

    /// <summary>Zeile des Kalkulationsschemas, aus der die Kostenzeile stammt (Register A-039).</summary>
    public CalculationTemplateLineId? TemplateLineId { get; private set; }

    /// <summary>Platz in der Kalkulation (<see cref="QuotationCalculationPlan"/>).</summary>
    public int SortOrder { get; private set; }

    public string Description { get; private set; } = string.Empty;

    /// <summary>«Agent»: Kunde mit Agent-Kennzeichen (Modul Kunden; nur als Id).</summary>
    public Guid? AgentCustomerId { get; private set; }

    /// <summary>Währung der Kosten (Modul Finanzen; nur als Id); leer = Hauswährung.</summary>
    public Guid? CurrencyId { get; private set; }

    /// <summary>Voller Kurs (Register A-047, F-14; Altsystem <c>decimal(10,2)</c>).</summary>
    public decimal ExchangeRate { get; private set; } = 1m;

    /// <summary>Kennzeichen «Calc»; ist es gesetzt, sind Preis FW, Preis CHF und Preis VK gesperrt.</summary>
    public string CalcCode { get; private set; } = string.Empty;

    public decimal Quantity { get; private set; }

    public decimal PriceForeign { get; private set; }

    public decimal AmountForeign { get; private set; }

    public decimal Price { get; private set; }

    /// <summary>Kosten in Hauswährung.</summary>
    public decimal Amount { get; private set; }

    public decimal MarginPercent { get; private set; }

    public decimal MarginAmount { get; private set; }

    /// <summary>Die Marge in Prozent ist von Hand gesetzt (Altsystem <c>IsProfitPercentEdited</c>).</summary>
    public bool IsMarginPercentManual { get; private set; }

    /// <summary>
    /// Die Marge als Betrag ist von Hand gesetzt (Altsystem <c>IsProfitAmountEdited</c>). Wirkt nur
    /// an der Zeile «Total»; an Kostenzeilen bleibt der Wert der Übernahme stehen.
    /// </summary>
    public bool IsMarginAmountManual { get; private set; }

    /// <summary>«Preis VK».</summary>
    public decimal SalesPrice { get; private set; }

    /// <summary>«Gesamt»: Verkauf ohne MwSt.</summary>
    public decimal SalesAmount { get; private set; }

    /// <summary>MwSt.-Code der Zeile (Modul Finanzen; nur als Id).</summary>
    public Guid? VatCodeId { get; private set; }

    /// <summary>Satz des MwSt.-Codes am Offertdatum, mit dem zuletzt gerechnet wurde; leer ohne Satz.</summary>
    public decimal? VatRatePercent { get; private set; }

    public decimal VatAmount { get; private set; }

    /// <summary>«ef. Menge»: reine Eingabe, geht in den Auftrag.</summary>
    public decimal ActualQuantity { get; private set; }

    /// <summary>«ef. Betrag»: reine Eingabe, geht in den Auftrag.</summary>
    public decimal ActualAmount { get; private set; }

    /// <summary>«inkludiert»: Die Zeile zählt zum Total; sonst ist sie ein Zusatz.</summary>
    public bool IsIncluded { get; private set; }

    /// <summary>Woher der Betrag kommt: von Hand oder aus den Positionen der zugeordneten Etappen.</summary>
    public CalculationCostSource CostSource { get; private set; }

    /// <summary>Etappen, deren Positionen den Betrag füllen (nur bei <see cref="CostSource"/> ≠ von Hand).</summary>
    public IReadOnlyCollection<OfferCalculationLineStage> Stages => _stages.AsReadOnly();

    /// <summary>Versionsmarke der Zeile (PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intQuotCalculationID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    /// <summary>Die Preise sind gesperrt, weil das Kennzeichen «Calc» gesetzt ist (<c>CM:319-327</c>).</summary>
    public bool IsPriceLocked => CalcCode.Length > 0;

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

    /// <summary>Eingabe der Rechnung aus dem gespeicherten Stand der Zeile.</summary>
    /// <param name="vatRatePercent">Satz des MwSt.-Codes am Offertdatum.</param>
    /// <param name="amountFromPositions">Summe der Positionen der zugeordneten Etappen, falls bekannt.</param>
    public CostLineInput ToInput(decimal? vatRatePercent, decimal? amountFromPositions) =>
        new(
            Kind,
            IsIncluded,
            CostSource,
            Quantity,
            PriceForeign,
            AmountForeign,
            ExchangeRate,
            Price,
            Amount,
            IsMarginPercentManual ? MarginPercent : 0m,
            SalesPrice,
            vatRatePercent,
            amountFromPositions);

    internal static OfferCalculationLine FromPlan(OfferCalculationLineId id, PlannedCalculationLine plan)
    {
        var line = new OfferCalculationLine(id)
        {
            Kind = plan.Kind,
            TemplateLineId = plan.TemplateLineId,
            SortOrder = plan.SortOrder,
            Description = Limit(plan.Description, DescriptionMaxLength, "quotation.offer_calculation.description_too_long", "Die Beschreibung"),
            CalcCode = Limit(plan.CalcCode, CalcCodeMaxLength, "quotation.offer_calculation.calc_code_too_long", "Das Kennzeichen «Calc»"),
            Price = plan.Price,
            SalesPrice = plan.SalesPrice,
            IsIncluded = plan.IsIncluded,
            CostSource = plan.CostSource,
        };
        return line;
    }

    internal static OfferCalculationLine Manual(OfferCalculationLineId id, int sortOrder, OfferCalculationLineData data)
    {
        var line = new OfferCalculationLine(id)
        {
            Kind = CalculationLineKind.Cost,
            SortOrder = sortOrder,
            CostSource = CalculationCostSource.Manual,
            IsIncluded = data.IsIncluded,
        };
        line.Apply(data, enforcePriceLock: false);
        return line;
    }

    internal static OfferCalculationLine FromLegacy(OfferCalculationLineId id, OfferCalculationLineLegacyData legacy)
    {
        var data = legacy.Data;
        var line = new OfferCalculationLine(id)
        {
            LegacyId = legacy.LegacyId,
            Kind = legacy.Kind,
            SortOrder = legacy.SortOrder,
            Description = (data.Description ?? string.Empty).Trim(),
            AgentCustomerId = data.AgentCustomerId,
            CurrencyId = data.CurrencyId,
            ExchangeRate = data.ExchangeRate,
            CalcCode = (data.CalcCode ?? string.Empty).Trim(),
            Quantity = data.Quantity,
            PriceForeign = data.PriceForeign,
            AmountForeign = data.AmountForeign,
            Price = data.Price,
            Amount = data.Amount,
            MarginPercent = data.MarginPercent,
            MarginAmount = legacy.MarginAmount,
            IsMarginPercentManual = data.IsMarginPercentManual,
            IsMarginAmountManual = legacy.IsMarginAmountManual,
            SalesPrice = data.SalesPrice,
            SalesAmount = legacy.SalesAmount,
            VatCodeId = data.VatCodeId,
            VatAmount = legacy.VatAmount,
            ActualQuantity = data.ActualQuantity,
            ActualAmount = data.ActualAmount,
            IsIncluded = data.IsIncluded,
            CostSource = legacy.CostSource,
        };
        line._stages.AddRange(legacy.StageIds.Distinct().Select(stageId => new OfferCalculationLineStage(stageId)));
        return line;
    }

    internal static OfferCalculationLine CopyOf(OfferCalculationLineId id, OfferCalculationLine source)
    {
        var line = new OfferCalculationLine(id)
        {
            Kind = source.Kind,
            TemplateLineId = source.TemplateLineId,
            SortOrder = source.SortOrder,
            Description = source.Description,
            AgentCustomerId = source.AgentCustomerId,
            CurrencyId = source.CurrencyId,
            ExchangeRate = source.ExchangeRate,
            CalcCode = source.CalcCode,
            Quantity = source.Quantity,
            PriceForeign = source.PriceForeign,
            AmountForeign = source.AmountForeign,
            Price = source.Price,
            Amount = source.Amount,
            MarginPercent = source.MarginPercent,
            MarginAmount = source.MarginAmount,
            IsMarginPercentManual = source.IsMarginPercentManual,
            IsMarginAmountManual = source.IsMarginAmountManual,
            SalesPrice = source.SalesPrice,
            SalesAmount = source.SalesAmount,
            VatCodeId = source.VatCodeId,
            VatRatePercent = source.VatRatePercent,
            VatAmount = source.VatAmount,
            ActualQuantity = source.ActualQuantity,
            ActualAmount = source.ActualAmount,
            IsIncluded = source.IsIncluded,
            CostSource = source.CostSource,
        };
        line._stages.AddRange(source._stages.Select(stage => new OfferCalculationLineStage(stage.StageId)));
        return line;
    }

    /// <summary>
    /// Übernimmt die Eingaben. An «Profit» und «Total» gilt nur die Beschreibung; deren Werte
    /// stammen aus der Summenrechnung und dem Handwert am Total.
    /// </summary>
    internal void Change(OfferCalculationLineData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (Kind != CalculationLineKind.Cost)
        {
            Description = Limit(data.Description, DescriptionMaxLength, "quotation.offer_calculation.description_too_long", "Die Beschreibung");
            return;
        }

        var sortOrder = data.IsIncluded == IsIncluded
            ? SortOrder
            : QuotationCalculationPlan.SortOrderAfterToggle(SortOrder, data.IsIncluded);
        Apply(data, enforcePriceLock: true);
        SortOrder = sortOrder;
    }

    /// <summary>Setzt die Etappen, deren Positionen den Betrag füllen; nur an Zeilen, die ihn aus den Positionen holen.</summary>
    internal void SetStages(IReadOnlyCollection<OfferStageId> stageIds)
    {
        if (Kind != CalculationLineKind.Cost || CostSource == CalculationCostSource.Manual)
        {
            throw new BusinessRuleViolationException(
                "quotation.offer_calculation.stages_not_applicable",
                "Etappen lassen sich nur einer Zeile zuordnen, die ihren Betrag aus den Positionen «Dienstleistung» oder «Verkauf» holt.");
        }

        var wanted = stageIds.Distinct().ToHashSet();
        _stages.RemoveAll(stage => !wanted.Contains(stage.StageId));
        foreach (var stageId in wanted.Where(id => _stages.All(stage => stage.StageId != id)))
        {
            _stages.Add(new OfferCalculationLineStage(stageId));
        }
    }

    /// <summary>Entfernt die Zuordnung zu einer Etappe, z. B. wenn die Etappe gelöscht wird.</summary>
    /// <returns><c>true</c>, wenn die Zeile der Etappe zugeordnet war.</returns>
    internal bool RemoveStage(OfferStageId stageId) => _stages.RemoveAll(stage => stage.StageId == stageId) > 0;

    /// <summary>Summe der Positionen der zugeordneten Etappen; 0 ohne Zuordnung, leer ohne bekannte Summen.</summary>
    internal decimal? AmountFromPositions(IReadOnlyDictionary<OfferStageId, StagePositionTotals>? totalsByStage)
    {
        if (Kind != CalculationLineKind.Cost || CostSource == CalculationCostSource.Manual || totalsByStage is null)
        {
            return null;
        }

        return _stages.Sum(stage => totalsByStage.TryGetValue(stage.StageId, out var totals)
            ? CostSource == CalculationCostSource.ServicePositions ? totals.Service : totals.Sales
            : 0m);
    }

    /// <summary>Schreibt das Ergebnis der Rechnung einer Kostenzeile.</summary>
    internal void ApplyResult(CostLineResult result, decimal? vatRatePercent)
    {
        AmountForeign = OfferCalculationLimits.Amount(result.AmountForeign);
        Price = OfferCalculationLimits.Price(result.Price);
        Amount = OfferCalculationLimits.Amount(result.Amount);
        MarginPercent = OfferCalculationLimits.Percent(result.MarginPercent);
        MarginAmount = OfferCalculationLimits.Amount(result.MarginAmount);
        SalesAmount = OfferCalculationLimits.Amount(result.SalesAmount);
        VatAmount = OfferCalculationLimits.Amount(result.VatAmount);
        VatRatePercent = VatCodeId is null ? null : vatRatePercent;
    }

    /// <summary>Schreibt die Summen in die Zeile «Total».</summary>
    internal void ApplyTotal(CostTotals totals, MarginOverrideKind kind)
    {
        AmountForeign = OfferCalculationLimits.Amount(totals.AmountForeign ?? 0m);
        Amount = OfferCalculationLimits.Amount(totals.Amount);
        MarginPercent = OfferCalculationLimits.Percent(totals.MarginPercent);
        MarginAmount = OfferCalculationLimits.Amount(totals.MarginAmount);
        SalesAmount = OfferCalculationLimits.Amount(totals.SalesAmount);
        VatAmount = OfferCalculationLimits.Amount(totals.VatAmount);
        IsMarginPercentManual = kind == MarginOverrideKind.Percent;
        IsMarginAmountManual = kind is MarginOverrideKind.Amount or MarginOverrideKind.SalesAmount;
    }

    /// <summary>Schreibt die von Hand gesetzte Gesamtmarge in die Zeile «Profit»; ohne Handwert 0.</summary>
    internal void ApplyProfit(CostTotals totals, MarginOverrideKind kind)
    {
        var isManual = kind != MarginOverrideKind.None;
        MarginAmount = isManual ? OfferCalculationLimits.Amount(totals.MarginAmount) : 0m;
        MarginPercent = isManual ? OfferCalculationLimits.Percent(totals.MarginPercent) : 0m;
        SalesAmount = MarginAmount;
        Amount = 0m;
        AmountForeign = 0m;
        VatAmount = 0m;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }

    internal static string Limit(string? value, int maxLength, string rule, string fieldName)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length > maxLength)
        {
            throw new BusinessRuleViolationException(rule, $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return trimmed;
    }

    private void Apply(OfferCalculationLineData data, bool enforcePriceLock)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Zeile unberührt.
        var description = Limit(data.Description, DescriptionMaxLength, "quotation.offer_calculation.description_too_long", "Die Beschreibung");
        var calcCode = Limit(data.CalcCode, CalcCodeMaxLength, "quotation.offer_calculation.calc_code_too_long", "Das Kennzeichen «Calc»");
        var rate = OfferCalculationLimits.CheckRate(data.ExchangeRate);
        var quantity = OfferCalculationLimits.CheckQuantity(data.Quantity, "Die Menge");
        var actualQuantity = OfferCalculationLimits.CheckQuantity(data.ActualQuantity, "Die effektive Menge");
        var priceForeign = OfferCalculationLimits.CheckPrice(data.PriceForeign, "Der Preis FW");
        var price = OfferCalculationLimits.CheckPrice(data.Price, "Der Preis CHF");
        var salesPrice = OfferCalculationLimits.CheckPrice(data.SalesPrice, "Der Preis VK");
        var amountForeign = OfferCalculationLimits.CheckAmount(data.AmountForeign, "Der Betrag FW");
        var amount = OfferCalculationLimits.CheckAmount(data.Amount, "Der Betrag CHF");
        var actualAmount = OfferCalculationLimits.CheckAmount(data.ActualAmount, "Der effektive Betrag");
        var marginPercent = OfferCalculationLimits.CheckPercent(data.MarginPercent, "Die Marge in Prozent");

        if (enforcePriceLock
            && calcCode.Length > 0
            && (priceForeign != PriceForeign || price != Price || salesPrice != SalesPrice))
        {
            throw new BusinessRuleViolationException(
                "quotation.offer_calculation.price_locked",
                "Die Preise dieser Zeile sind gesperrt, weil das Kennzeichen «Calc» gesetzt ist.");
        }

        Description = description;
        AgentCustomerId = data.AgentCustomerId;
        CurrencyId = data.CurrencyId;
        ExchangeRate = rate;
        CalcCode = calcCode;
        Quantity = quantity;
        PriceForeign = priceForeign;
        AmountForeign = amountForeign;
        Price = price;
        Amount = amount;
        IsMarginPercentManual = data.IsMarginPercentManual && marginPercent != 0m;
        MarginPercent = marginPercent;
        SalesPrice = salesPrice;
        VatCodeId = data.VatCodeId;
        ActualQuantity = actualQuantity;
        ActualAmount = actualAmount;
        IsIncluded = data.IsIncluded;
    }
}

/// <summary>Zuordnung einer Kalkulationszeile zu einer Etappe (Tabelle <c>offer_calculation_line_stages</c>).</summary>
public sealed class OfferCalculationLineStage
{
    internal OfferCalculationLineStage(OfferStageId stageId)
    {
        StageId = stageId;
    }

    private OfferCalculationLineStage()
    {
    }

    public OfferStageId StageId { get; private set; }
}
