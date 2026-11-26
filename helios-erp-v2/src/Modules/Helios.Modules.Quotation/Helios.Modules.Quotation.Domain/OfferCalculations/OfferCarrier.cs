using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.OfferCalculations;

/// <summary>
/// Verkehrsträger einer Offerte (Möbelwagen, LCL, FCL, Luftfracht) mit seiner Kalkulation
/// (Altsystem <c>tblQuotationCarrier</c> und <c>tblQuotationCalculation</c>; Offerte-Entwurf 3.5,
/// 4.7). Eigene Wurzel neben der Offerte; verweist auf sie über <see cref="OfferId"/>.
/// </summary>
/// <remarks>
/// <para>
/// Die Angaben des Verkehrsträgers (Reiter «International») tragen die Versionsmarke der Zeile
/// <c>offer_carriers</c>. Die Summen der Kalkulation und der Handwert am Total liegen in
/// <see cref="Totals"/> (Tabelle <c>offer_carrier_totals</c>): Eine Änderung an der Kalkulation
/// lässt so ein offenes Formular des Verkehrsträgers nicht veralten (Entwurf 3.1). Jede Zeile der
/// Kalkulation trägt ihre eigene Versionsmarke.
/// </para>
/// <para>
/// Ein genehmigter oder nicht aktiver Verkehrsträger ist für Änderungen an der Kalkulation gesperrt
/// (<c>CM:200-255</c>). Die Rechnung selbst (<see cref="Recalculate"/>) läuft immer: Zeilen, die
/// ihren Betrag aus den Positionen holen, folgen den Positionen auch nach der Freigabe.
/// </para>
/// </remarks>
public sealed class OfferCarrier : AuditableEntity<OfferCarrierId>
{
    private readonly List<OfferCalculationLine> _lines = [];

    private OfferCarrier(OfferCarrierId id)
        : base(id)
    {
    }

    private OfferCarrier()
    {
    }

    /// <summary>Gruppenschlüssel des Typs «Verkehrsträger».</summary>
    public const int CarrierTypeGroupKey = CalculationTemplate.CarrierTypeGroupKey;

    public OfferId OfferId { get; private set; }

    public int SortOrder { get; private set; }

    public int CarrierTypeNumber { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public Guid? ShippingAddressId { get; private set; }

    public Guid? ShippingContactId { get; private set; }

    public string Duration { get; private set; } = string.Empty;

    public decimal VolumeM3 { get; private set; }

    public decimal VolumeCuft { get; private set; }

    public decimal WeightCuft { get; private set; }

    public decimal WeightKg { get; private set; }

    public decimal WeightLbs { get; private set; }

    public int CollisCount { get; private set; }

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

    /// <summary>«Chargeable weight(lbs)» (Altsystem <c>strPortOfDeparture</c>; Vertrag 2.9).</summary>
    public string ChargeableWeightText { get; private set; } = string.Empty;

    /// <summary>«Motor-Fahrzeug» (Altsystem <c>strPortOfArrival</c>; Vertrag 2.9).</summary>
    public string MotorVehicleText { get; private set; } = string.Empty;

    public int LiftvanCount { get; private set; }

    public int SkyboxCount { get; private set; }

    public bool IsPrint { get; private set; }

    public bool IsActive { get; private set; }

    public bool IsApproved { get; private set; }

    public Guid? ApprovedByUserId { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    /// <summary>Summen der Kalkulation und Handwert am Total.</summary>
    public OfferCarrierTotals Totals { get; private set; } = new();

    /// <summary>Schlüssel im Altsystem (<c>intQuotCarrierID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Alle geladenen Zeilen, auch jene, die in dieser Sitzung gelöscht wurden.</summary>
    public IReadOnlyCollection<OfferCalculationLine> AllLines => _lines.AsReadOnly();

    /// <summary>Die Zeilen der Kalkulation in ihrer Reihenfolge (nach Platz, dann Id).</summary>
    public IReadOnlyList<OfferCalculationLine> Lines => _lines
        .Where(line => !line.IsDeleted)
        .OrderBy(line => line.SortOrder)
        .ThenBy(line => line.Id.Value)
        .ToList();

    /// <summary>Σ Kosten der inkludierten Kostenzeilen.</summary>
    public decimal CostAmount => Totals.CostAmount;

    public decimal MarginPercent => Totals.MarginPercent;

    public decimal MarginAmount => Totals.MarginAmount;

    /// <summary>Verkauf: Kosten + Gesamtmarge, ohne MwSt.</summary>
    public decimal SalesAmount => Totals.SalesAmount;

    /// <summary>Σ Gesamt der nicht inkludierten Kostenzeilen.</summary>
    public decimal ExtrasSalesAmount => Totals.ExtrasSalesAmount;

    public decimal VatAmount => Totals.VatAmount;

    /// <summary>Die Kalkulation lässt sich nicht ändern: genehmigt oder nicht aktiv.</summary>
    public bool IsCalculationLocked => IsApproved || !IsActive;

    /// <summary>Betrag, gegen den die Freigabegrenze geprüft wird: Verkauf + Zusätze (F-13).</summary>
    public decimal ApprovalAmount => SalesAmount + ExtrasSalesAmount;

    /// <summary>Legt einen Verkehrsträger an.</summary>
    public static OfferCarrier Create(OfferCarrierId id, OfferId offerId, OfferCarrierData data)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Verkehrsträgers darf nicht leer sein.", nameof(id));
        }

        if (offerId.IsEmpty)
        {
            throw new ArgumentException("Der Verkehrsträger braucht eine Offerte.", nameof(offerId));
        }

        var carrier = new OfferCarrier(id) { OfferId = offerId };
        carrier.Apply(data);
        return carrier;
    }

    /// <summary>
    /// Übernahme der Altdaten: setzt alle Werte unverändert und rechnet nichts neu (Entwurf 7). Der
    /// Aufrufer sorgt dafür, dass die Texte in die Spalten passen.
    /// </summary>
    public static OfferCarrier FromLegacy(
        OfferCarrierId id,
        OfferId offerId,
        int legacyId,
        OfferCarrierData data,
        bool isApproved,
        CostTotals totals,
        MarginOverrideKind marginOverrideKind,
        decimal marginOverrideValue,
        IEnumerable<OfferCalculationLineLegacyData> lines)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(lines);

        var carrier = new OfferCarrier(id) { OfferId = offerId, LegacyId = legacyId, IsApproved = isApproved };
        carrier.AssignUnchecked(data);
        carrier.Totals.SetOverride(marginOverrideKind, marginOverrideValue);
        carrier.Totals.Apply(totals);
        foreach (var line in lines)
        {
            carrier._lines.Add(OfferCalculationLine.FromLegacy(OfferCalculationLineId.New(), line));
        }

        return carrier;
    }

    /// <summary>Ändert die Angaben des Verkehrsträgers (nicht die Kalkulation).</summary>
    public void Change(OfferCarrierData data) => Apply(data);

    /// <summary>Die Zeile mit dieser Id, wenn sie nicht gelöscht ist.</summary>
    public OfferCalculationLine? FindLine(OfferCalculationLineId lineId) =>
        _lines.FirstOrDefault(line => line.Id == lineId && !line.IsDeleted);

    /// <summary>
    /// Legt die Kalkulation aus einem Schema an (<see cref="QuotationCalculationPlan.FromTemplate"/>);
    /// nur möglich, solange der Verkehrsträger keine Zeilen hat (<c>CM:339-360</c>).
    /// </summary>
    public void AddCalculation(IReadOnlyList<PlannedCalculationLine> plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        EnsureCalculationEditable();
        if (_lines.Any(line => !line.IsDeleted))
        {
            throw new BusinessRuleViolationException(
                "quotation.offer_calculation.already_present",
                "Der Verkehrsträger hat bereits Zeilen. Ein Kalkulationsschema lässt sich nur einem Verkehrsträger ohne Zeilen hinzufügen.");
        }

        foreach (var planned in plan)
        {
            _lines.Add(OfferCalculationLine.FromPlan(OfferCalculationLineId.New(), planned));
        }

        Totals.Touch();
    }

    /// <summary>«neue Zeile»: hängt eine Kostenzeile von Hand an, hinter allen Zeilen (<c>CTX:220-234</c>).</summary>
    public OfferCalculationLine AddLine(OfferCalculationLineData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureCalculationEditable();

        var active = _lines.Where(line => !line.IsDeleted).ToList();
        var sortOrder = active.Count == 0 ? 1 : active.Max(line => line.SortOrder) + 1;
        if (data.IsIncluded)
        {
            sortOrder = QuotationCalculationPlan.SortOrderAfterToggle(sortOrder, isIncluded: true);
        }

        var line = OfferCalculationLine.Manual(OfferCalculationLineId.New(), sortOrder, data);
        _lines.Add(line);
        Totals.Touch();
        return line;
    }

    /// <summary>Ändert die Eingaben einer Zeile.</summary>
    public void ChangeLine(OfferCalculationLineId lineId, OfferCalculationLineData data)
    {
        EnsureCalculationEditable();
        FindActiveLine(lineId).Change(data);
        Totals.Touch();
    }

    /// <summary>Löscht eine Zeile; sie bleibt als Historie erhalten.</summary>
    public void RemoveLine(OfferCalculationLineId lineId, DateTimeOffset removedAt, string removedBy)
    {
        EnsureCalculationEditable();
        FindActiveLine(lineId).MarkDeleted(removedAt, removedBy);
        Totals.Touch();
    }

    /// <summary>Wählt die Etappen, deren Positionen den Betrag einer Zeile füllen (Dialog «Etappen», <c>CM:408-449</c>).</summary>
    public void SetLineStages(OfferCalculationLineId lineId, IReadOnlyCollection<OfferStageId> stageIds)
    {
        ArgumentNullException.ThrowIfNull(stageIds);
        EnsureCalculationEditable();
        FindActiveLine(lineId).SetStages(stageIds);
        Totals.Touch();
    }

    /// <summary>
    /// Entfernt die Zuordnung aller Zeilen zu einer Etappe, die gelöscht wird. Gilt auch für einen
    /// gesperrten Verkehrsträger: Die Etappe gibt es danach nicht mehr.
    /// </summary>
    /// <returns><c>true</c>, wenn eine Zeile der Etappe zugeordnet war.</returns>
    public bool RemoveStage(OfferStageId stageId)
    {
        var changed = false;
        foreach (var line in _lines.Where(line => !line.IsDeleted))
        {
            changed |= line.RemoveStage(stageId);
        }

        if (changed)
        {
            Totals.Touch();
        }

        return changed;
    }

    /// <summary>
    /// Setzt den Handwert am Total («Marge %», «Marge CHF» oder «Gesamt CHF»). Ein Wert 0 hebt den
    /// Handwert auf (Altsystem: <c>CM:986-1014</c>).
    /// </summary>
    public void SetMarginOverride(MarginOverrideKind kind, decimal value)
    {
        EnsureCalculationEditable();
        if (!Enum.IsDefined(kind))
        {
            throw new BusinessRuleViolationException("quotation.offer_calculation.margin_kind_invalid", "Die Art der Gesamtmarge ist ungültig.");
        }

        var checkedValue = kind == MarginOverrideKind.Percent
            ? OfferCalculationLimits.CheckPercent(value, "Die Marge in Prozent")
            : OfferCalculationLimits.CheckAmount(value, kind == MarginOverrideKind.Amount ? "Die Marge" : "Das Gesamt");

        Totals.SetOverride(checkedValue == 0m ? MarginOverrideKind.None : kind, checkedValue);
        Totals.Touch();
    }

    /// <summary>
    /// Setzt oder hebt «genehmigt» auf. Ob der Benutzer das darf (Freigabegrenze), prüft der Aufrufer
    /// mit <see cref="OfferCostCalculator.MayApprove"/> gegen <see cref="ApprovalAmount"/>.
    /// </summary>
    public void SetApproval(bool isApproved, Guid? userId, DateTimeOffset at)
    {
        if (isApproved == IsApproved)
        {
            return;
        }

        IsApproved = isApproved;
        ApprovedByUserId = isApproved ? userId : null;
        ApprovedAt = isApproved ? at : null;
    }

    /// <summary>
    /// Rechnet alle Kostenzeilen, die Zeilen «Total» und «Profit» und die Summen des Verkehrsträgers
    /// neu (Entwurf 4.7).
    /// </summary>
    public void Recalculate(OfferCalculationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var active = _lines.Where(line => !line.IsDeleted).ToList();
        var calculated = new List<(CostLineInput Input, CostLineResult Result, Guid? CurrencyId)>(active.Count);
        foreach (var line in active.Where(line => line.Kind == CalculationLineKind.Cost))
        {
            decimal? vatRate = line.VatCodeId is { } vatCodeId && context.VatRatePercentByCode.TryGetValue(vatCodeId, out var rate)
                ? rate
                : null;
            var input = line.ToInput(vatRate, line.AmountFromPositions(context.PositionTotalsByStage));
            var result = OfferCostCalculator.CalculateLine(input);
            line.ApplyResult(result, vatRate);
            calculated.Add((input, result, line.CurrencyId));
        }

        var totals = OfferCostCalculator.CalculateTotals(calculated, Totals.MarginOverrideKind, Totals.MarginOverrideValue);
        foreach (var line in active)
        {
            if (line.Kind == CalculationLineKind.Total)
            {
                line.ApplyTotal(totals, Totals.MarginOverrideKind);
            }
            else if (line.Kind == CalculationLineKind.Profit)
            {
                line.ApplyProfit(totals, Totals.MarginOverrideKind);
            }
        }

        Totals.Apply(totals);
    }

    /// <summary>
    /// Abschrift für eine kopierte Offerte: Angaben ohne Kalkulationszeilen, Summen 0, «Drucken» aus,
    /// nicht genehmigt (<c>usp_QUOT_CopyQuotation.sql:461-472</c>; die Freigabe kopiert das Original mit).
    /// </summary>
    public OfferCarrier CopyForOffer(OfferCarrierId id, OfferId offerId)
    {
        var copy = new OfferCarrier(id) { OfferId = offerId };
        copy.AssignUnchecked(ToData() with { IsPrint = false });
        return copy;
    }

    /// <summary>
    /// «Kopieren Verkehrsträger mit Kalkulation» (<c>CTX:1414</c>): Abschrift in derselben Offerte
    /// mit allen Zeilen und dem Handwert am Total, nicht genehmigt.
    /// </summary>
    public OfferCarrier CopyWithCalculation(OfferCarrierId id, int sortOrder)
    {
        var copy = new OfferCarrier(id) { OfferId = OfferId };
        copy.AssignUnchecked(ToData() with { SortOrder = sortOrder });
        copy.Totals.SetOverride(Totals.MarginOverrideKind, Totals.MarginOverrideValue);
        copy.Totals.Apply(Totals.ToCostTotals());
        foreach (var line in _lines.Where(line => !line.IsDeleted))
        {
            copy._lines.Add(OfferCalculationLine.CopyOf(OfferCalculationLineId.New(), line));
        }

        return copy;
    }

    /// <summary>Die Angaben des Verkehrsträgers als Wert.</summary>
    public OfferCarrierData ToData() =>
        new(SortOrder, CarrierTypeNumber, Description, ShippingAddressId, ShippingContactId, Duration,
            VolumeM3, VolumeCuft, WeightCuft, WeightKg, WeightLbs, CollisCount, PickupDate, DeliveryDate, PackingDate,
            Airline, ShipName, Awb, BillOfLadingNo, SealNo, ContainerNo, EtsDate, EtsCity, EtaDate, EtaCity,
            ChargeableWeightText, MotorVehicleText, LiftvanCount, SkyboxCount, IsPrint, IsActive);

    private void EnsureCalculationEditable()
    {
        if (IsApproved)
        {
            throw new BusinessRuleViolationException(
                "quotation.offer_calculation.approved",
                "Der Verkehrsträger ist genehmigt; seine Kalkulation lässt sich nicht ändern.");
        }

        if (!IsActive)
        {
            throw new BusinessRuleViolationException(
                "quotation.offer_calculation.inactive",
                "Der Verkehrsträger ist nicht aktiv; seine Kalkulation lässt sich erst ändern, wenn «Aktiv» gesetzt ist.");
        }
    }

    private OfferCalculationLine FindActiveLine(OfferCalculationLineId lineId) =>
        FindLine(lineId)
        ?? throw new BusinessRuleViolationException(
            "quotation.offer_calculation.line_not_found",
            "Die Zeile der Kalkulation wurde nicht gefunden oder ist bereits gelöscht.");

    private void Apply(OfferCarrierData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt den Verkehrsträger unberührt.
        if (data.SortOrder < 0)
        {
            throw new BusinessRuleViolationException("quotation.offer_carrier.sort_order_invalid", "Die Sortierung ist nicht negativ.");
        }

        if (data.CarrierTypeNumber < 0)
        {
            throw new BusinessRuleViolationException("quotation.offer_carrier.carrier_type_invalid", "Der Verkehrsträger ist ungültig.");
        }

        OfferCalculationLine.Limit(data.Description, OfferCalculationLimits.CarrierDescriptionMaxLength, "quotation.offer_carrier.description_too_long", "Die Beschreibung");
        foreach (var (value, name) in Texts(data))
        {
            OfferCalculationLine.Limit(value, OfferCalculationLimits.TextMaxLength, "quotation.offer_carrier.text_too_long", name);
        }

        OfferCalculationLimits.CheckMeasure(data.VolumeM3, "Das Volumen (m³)");
        OfferCalculationLimits.CheckMeasure(data.VolumeCuft, "Das Volumen (cu.ft.)");
        OfferCalculationLimits.CheckMeasure(data.WeightCuft, "Das Gewicht (cu.ft.)");
        OfferCalculationLimits.CheckMeasure(data.WeightKg, "Das Gewicht (kg)");
        OfferCalculationLimits.CheckMeasure(data.WeightLbs, "Das Gewicht (lbs)");
        OfferCalculationLimits.CheckCount(data.CollisCount, "Die Anzahl Collis");
        OfferCalculationLimits.CheckCount(data.LiftvanCount, "Die Anzahl Liftvans");
        OfferCalculationLimits.CheckCount(data.SkyboxCount, "Die Anzahl Skyboxen");

        AssignUnchecked(data);
    }

    private void AssignUnchecked(OfferCarrierData data)
    {
        SortOrder = data.SortOrder;
        CarrierTypeNumber = data.CarrierTypeNumber;
        Description = (data.Description ?? string.Empty).Trim();
        ShippingAddressId = data.ShippingAddressId;
        ShippingContactId = data.ShippingAddressId is null ? null : data.ShippingContactId;
        Duration = Clean(data.Duration);
        VolumeM3 = data.VolumeM3;
        VolumeCuft = data.VolumeCuft;
        WeightCuft = data.WeightCuft;
        WeightKg = data.WeightKg;
        WeightLbs = data.WeightLbs;
        CollisCount = data.CollisCount;
        PickupDate = data.PickupDate;
        DeliveryDate = data.DeliveryDate;
        PackingDate = data.PackingDate;
        Airline = Clean(data.Airline);
        ShipName = Clean(data.ShipName);
        Awb = Clean(data.Awb);
        BillOfLadingNo = Clean(data.BillOfLadingNo);
        SealNo = Clean(data.SealNo);
        ContainerNo = Clean(data.ContainerNo);
        EtsDate = data.EtsDate;
        EtsCity = Clean(data.EtsCity);
        EtaDate = data.EtaDate;
        EtaCity = Clean(data.EtaCity);
        ChargeableWeightText = Clean(data.ChargeableWeightText);
        MotorVehicleText = Clean(data.MotorVehicleText);
        LiftvanCount = data.LiftvanCount;
        SkyboxCount = data.SkyboxCount;
        IsPrint = data.IsPrint;
        IsActive = data.IsActive;
    }

    private static string Clean(string? value) => (value ?? string.Empty).Trim();

    private static IEnumerable<(string? Value, string Name)> Texts(OfferCarrierData data) =>
    [
        (data.Duration, "Die Laufzeit"),
        (data.Airline, "Die Fluglinie"),
        (data.ShipName, "Das Schiff"),
        (data.Awb, "Die AWB-Nummer"),
        (data.BillOfLadingNo, "Die B/L-Nummer"),
        (data.SealNo, "Die Plombe"),
        (data.ContainerNo, "Der Container"),
        (data.EtsCity, "Der ETS-Ort"),
        (data.EtaCity, "Der ETA-Ort"),
        (data.ChargeableWeightText, "«Chargeable weight(lbs)»"),
        (data.MotorVehicleText, "«Motor-Fahrzeug»"),
    ];
}

/// <summary>
/// Summen der Kalkulation eines Verkehrsträgers und der Handwert am Total (Tabelle
/// <c>offer_carrier_totals</c>). Teil des Verkehrsträgers.
/// </summary>
public sealed class OfferCarrierTotals
{
    internal OfferCarrierTotals()
    {
    }

    /// <summary>Art des Handwerts am Total.</summary>
    public MarginOverrideKind MarginOverrideKind { get; private set; }

    /// <summary>Handwert am Total; 0 ohne Handwert.</summary>
    public decimal MarginOverrideValue { get; private set; }

    /// <summary>Σ Betrag FW der inkludierten Kostenzeilen; leer bei verschiedenen Währungen.</summary>
    public decimal? CostAmountForeign { get; private set; }

    public decimal CostAmount { get; private set; }

    public decimal MarginPercent { get; private set; }

    public decimal MarginAmount { get; private set; }

    public decimal SalesAmount { get; private set; }

    public decimal ExtrasSalesAmount { get; private set; }

    public decimal VatAmount { get; private set; }

    /// <summary>
    /// Zähler der Änderungen an der Kalkulation. Er erkennt zwei gleichzeitige Änderungen an
    /// derselben Kalkulation (Sperrmerkmal beim Speichern).
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>Die Summen als Ergebnis der Rechnung.</summary>
    public CostTotals ToCostTotals() =>
        new(CostAmountForeign, CostAmount, MarginPercent, MarginAmount, SalesAmount, VatAmount, ExtrasSalesAmount);

    internal void Apply(CostTotals totals)
    {
        CostAmountForeign = totals.AmountForeign is { } foreign ? OfferCalculationLimits.Amount(foreign) : null;
        CostAmount = OfferCalculationLimits.Amount(totals.Amount);
        MarginPercent = OfferCalculationLimits.Percent(totals.MarginPercent);
        MarginAmount = OfferCalculationLimits.Amount(totals.MarginAmount);
        SalesAmount = OfferCalculationLimits.Amount(totals.SalesAmount);
        ExtrasSalesAmount = OfferCalculationLimits.Amount(totals.ExtrasSalesAmount);
        VatAmount = OfferCalculationLimits.Amount(totals.VatAmount);
    }

    internal void SetOverride(MarginOverrideKind kind, decimal value)
    {
        MarginOverrideKind = kind;
        MarginOverrideValue = kind == MarginOverrideKind.None ? 0m : value;
    }

    internal void Touch() => Revision++;
}

/// <summary>Eine Zeile der Kalkulation aus den Altdaten, unverändert (Entwurf 7, «Kalkulation»).</summary>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intQuotCalculationID</c>).</param>
/// <param name="Kind">Aus <c>intProfitOrTotal</c>.</param>
/// <param name="SortOrder">Aus <c>intSort</c>.</param>
/// <param name="Data">Die Eingaben der Zeile; Beträge, Preise und Marge in Prozent wie gespeichert.</param>
/// <param name="CostSource">Aus <c>IsServiceItem</c>/<c>IsSellItem</c> (<see cref="QuotationCalculationPlan.CostSourceOf"/>).</param>
/// <param name="MarginAmount">Aus <c>decProfitAmount</c>.</param>
/// <param name="IsMarginAmountManual">Aus <c>IsProfitAmountEdited</c>.</param>
/// <param name="SalesAmount">Aus <c>decAmountSell</c>.</param>
/// <param name="VatAmount">Aus <c>decVATAmount</c>.</param>
/// <param name="StageIds">Etappen aus <c>strSupplier</c>, soweit lesbar.</param>
public sealed record OfferCalculationLineLegacyData(
    int LegacyId,
    CalculationLineKind Kind,
    int SortOrder,
    OfferCalculationLineData Data,
    CalculationCostSource CostSource,
    decimal MarginAmount,
    bool IsMarginAmountManual,
    decimal SalesAmount,
    decimal VatAmount,
    IReadOnlyCollection<OfferStageId> StageIds);
