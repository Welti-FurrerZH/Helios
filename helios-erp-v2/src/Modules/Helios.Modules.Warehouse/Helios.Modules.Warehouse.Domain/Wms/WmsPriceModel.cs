using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms;

/// <summary>
/// Preismodell eines Lagerkunden (Tabellen <c>wms_price_models</c>, <c>wms_price_steps</c>, <c>wms_price_step_groups</c>,
/// <c>wms_prices</c>; Entwurf «WMS-Kern» 3.10, WR-70). Die Distanzen (<see cref="WmsPriceDistance"/>) gehören dem
/// Lagerkunden.
/// </summary>
public sealed class WmsPriceModel : AuditableEntity<WmsPriceModelId>
{
    private readonly List<WmsPriceStep> _steps = [];
    private readonly List<WmsPriceStepGroup> _stepGroups = [];
    private readonly List<WmsPrice> _prices = [];

    private WmsPriceModel(WmsPriceModelId id)
        : base(id)
    {
    }

    private WmsPriceModel()
    {
    }

    public WmsClientId ClientId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public int? LegacyId { get; private set; }

    /// <summary>Zähler der Änderungen (wechselt die Versionsmarke auch bei Änderungen nur an Teilen).</summary>
    public int Revision { get; private set; }

    public IReadOnlyList<WmsPriceStep> Steps => _steps.OrderBy(step => step.LineTypeNumber).ThenBy(step => step.SortOrder).ToList();

    public IReadOnlyList<WmsPriceStepGroup> StepGroups => _stepGroups.AsReadOnly();

    public IReadOnlyList<WmsPrice> Prices => _prices.AsReadOnly();

    /// <summary>Legt das Preismodell eines Lagerkunden an (eines je Lagerkunde, prüft die Anwendung).</summary>
    public static WmsPriceModel Create(WmsPriceModelId id, WmsClientId clientId, string description, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Ein Preismodell braucht eine Id.", nameof(id));
        }

        return new WmsPriceModel(id)
        {
            ClientId = WmsMasterData.RequiredClient(clientId),
            Description = WmsValues.Text(description, WmsValues.GroupNameMaxLength, "Beschreibung"),
            LegacyId = legacyId,
        };
    }

    /// <summary>Ändert die Beschreibung.</summary>
    public void Describe(string description)
    {
        Description = WmsValues.Text(description, WmsValues.GroupNameMaxLength, "Beschreibung");
        Revision++;
    }

    /// <summary>Legt eine Stufe an.</summary>
    public WmsPriceStep AddStep(WmsPriceStepId id, int lineTypeNumber, string description, int sortOrder, int? legacyId = null)
    {
        if (id.IsEmpty || _steps.Exists(step => step.Id == id))
        {
            throw new ArgumentException("Eine Stufe braucht eine neue Id.", nameof(id));
        }

        var step = new WmsPriceStep(id, Id, legacyId);
        step.Update(lineTypeNumber, description, sortOrder);
        _steps.Add(step);
        Revision++;
        return step;
    }

    /// <summary>Ändert eine Stufe.</summary>
    public void UpdateStep(WmsPriceStepId id, int lineTypeNumber, string description, int sortOrder)
    {
        Step(id).Update(lineTypeNumber, description, sortOrder);
        Revision++;
    }

    /// <summary>Entfernt eine Stufe mit ihren Stufengruppen und Preisen (weich).</summary>
    public void RemoveStep(WmsPriceStepId id)
    {
        var step = Step(id);
        _stepGroups.RemoveAll(group => group.StepId == id);
        _prices.RemoveAll(price => price.StepId == id);
        _steps.Remove(step);
        Revision++;
    }

    /// <summary>Ordnet einer Auftragsart eine Stufe zu (Stufengruppe).</summary>
    public WmsPriceStepGroup AddStepGroup(int lineTypeNumber, WmsPriceStepId stepId, WmsPriceStepId? parentStepId, string description, int? legacyId = null)
    {
        Step(stepId);
        var group = new WmsPriceStepGroup(Guid.CreateVersion7(), Id, legacyId);
        group.Update(lineTypeNumber, stepId, parentStepId, description);
        _stepGroups.Add(group);
        Revision++;
        return group;
    }

    /// <summary>Entfernt eine Stufengruppe (weich).</summary>
    public void RemoveStepGroup(Guid id)
    {
        var group = _stepGroups.Find(entry => entry.Id == id)
            ?? throw new BusinessRuleViolationException(WmsRuleNames.PriceStepUnknown, "Die Stufengruppe gehört nicht zu diesem Preismodell.");
        _stepGroups.Remove(group);
        Revision++;
    }

    /// <summary>Setzt den Preis je Kategorie, Distanz und Stufe (WR-70: ≥ 0; einer je Schlüssel).</summary>
    public WmsPrice SetPrice(WmsItemCategoryId categoryId, WmsPriceDistanceId distanceId, WmsPriceStepId stepId, decimal price, int? legacyId = null)
    {
        Step(stepId);
        if (categoryId.IsEmpty || distanceId.IsEmpty)
        {
            throw new ArgumentException("Ein Preis braucht Kategorie und Distanz.");
        }

        if (price < 0m)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.PriceNegative, "Ein Preis ist nie negativ.");
        }

        var amount = WmsValues.Money(price, "Preis");
        var existing = _prices.Find(entry => entry.CategoryId == categoryId && entry.DistanceId == distanceId && entry.StepId == stepId);
        if (existing is not null)
        {
            existing.Set(amount);
            Revision++;
            return existing;
        }

        var created = new WmsPrice(Guid.CreateVersion7(), Id, categoryId, distanceId, stepId, amount, legacyId);
        _prices.Add(created);
        Revision++;
        return created;
    }

    /// <summary>Entfernt einen Preis (weich); fehlt er, ändert sich nichts.</summary>
    public void RemovePrice(WmsItemCategoryId categoryId, WmsPriceDistanceId distanceId, WmsPriceStepId stepId)
    {
        if (_prices.RemoveAll(entry => entry.CategoryId == categoryId && entry.DistanceId == distanceId && entry.StepId == stepId) > 0)
        {
            Revision++;
        }
    }

    private WmsPriceStep Step(WmsPriceStepId id) =>
        _steps.Find(step => step.Id == id)
        ?? throw new BusinessRuleViolationException(WmsRuleNames.PriceStepUnknown, "Die Stufe gehört nicht zu diesem Preismodell.");
}

/// <summary>Stufe des Preismodells (<c>wms_price_steps</c>).</summary>
public sealed class WmsPriceStep : AuditableEntity<WmsPriceStepId>
{
    internal WmsPriceStep(WmsPriceStepId id, WmsPriceModelId modelId, int? legacyId)
        : base(id)
    {
        ModelId = modelId;
        LegacyId = legacyId;
    }

    private WmsPriceStep()
    {
    }

    public WmsPriceModelId ModelId { get; private set; }

    public int LineTypeNumber { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public int SortOrder { get; private set; }

    public int? LegacyId { get; private set; }

    internal void Update(int lineTypeNumber, string description, int sortOrder)
    {
        LineTypeNumber = lineTypeNumber;
        Description = WmsValues.Text(description, WmsValues.GroupNameMaxLength, "Beschreibung");
        SortOrder = sortOrder;
    }
}

/// <summary>
/// Stufengruppe (<c>wms_price_step_groups</c>): welche Stufe eine Auftragsart kostet. <see cref="ParentStepId"/> ist
/// nur aufbewahrt (seit 20.03.2024 unbenutzt, W-WK-09).
/// </summary>
public sealed class WmsPriceStepGroup : AuditableEntity<Guid>
{
    internal WmsPriceStepGroup(Guid id, WmsPriceModelId modelId, int? legacyId)
        : base(id)
    {
        ModelId = modelId;
        LegacyId = legacyId;
    }

    private WmsPriceStepGroup()
    {
    }

    public WmsPriceModelId ModelId { get; private set; }

    public int LineTypeNumber { get; private set; }

    public WmsPriceStepId StepId { get; private set; }

    public WmsPriceStepId? ParentStepId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public int? LegacyId { get; private set; }

    internal void Update(int lineTypeNumber, WmsPriceStepId stepId, WmsPriceStepId? parentStepId, string description)
    {
        LineTypeNumber = lineTypeNumber;
        StepId = stepId;
        ParentStepId = parentStepId is { IsEmpty: false } parent ? parent : null;
        Description = WmsValues.Text(description, WmsValues.GroupNameMaxLength, "Beschreibung");
    }
}

/// <summary>Preis je Kategorie, Distanz und Stufe (<c>wms_prices</c>).</summary>
public sealed class WmsPrice : AuditableEntity<Guid>
{
    internal WmsPrice(Guid id, WmsPriceModelId modelId, WmsItemCategoryId categoryId, WmsPriceDistanceId distanceId, WmsPriceStepId stepId, decimal price, int? legacyId)
        : base(id)
    {
        ModelId = modelId;
        CategoryId = categoryId;
        DistanceId = distanceId;
        StepId = stepId;
        Price = price;
        LegacyId = legacyId;
    }

    private WmsPrice()
    {
    }

    public WmsPriceModelId ModelId { get; private set; }

    public WmsItemCategoryId CategoryId { get; private set; }

    public WmsPriceDistanceId DistanceId { get; private set; }

    public WmsPriceStepId StepId { get; private set; }

    public decimal Price { get; private set; }

    public int? LegacyId { get; private set; }

    internal void Set(decimal price) => Price = price;
}

/// <summary>Distanz je Lagerkunde (<c>wms_price_distances</c>; WR-70: «km von» ≤ «km bis»).</summary>
public sealed class WmsPriceDistance : AuditableEntity<WmsPriceDistanceId>
{
    private WmsPriceDistance(WmsPriceDistanceId id, WmsClientId clientId, int? legacyId)
        : base(id)
    {
        ClientId = clientId;
        LegacyId = legacyId;
    }

    private WmsPriceDistance()
    {
    }

    public WmsClientId ClientId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public decimal KmFrom { get; private set; }

    public decimal KmTo { get; private set; }

    /// <summary>Im Portal zeigen.</summary>
    public bool ShowInPortal { get; private set; }

    public int? LegacyId { get; private set; }

    /// <summary>Legt eine Distanz an.</summary>
    public static WmsPriceDistance Create(WmsPriceDistanceId id, WmsClientId clientId, string description, decimal kmFrom, decimal kmTo, bool showInPortal, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Eine Distanz braucht eine Id.", nameof(id));
        }

        var distance = new WmsPriceDistance(id, WmsMasterData.RequiredClient(clientId), legacyId);
        distance.Update(description, kmFrom, kmTo, showInPortal);
        return distance;
    }

    /// <summary>Ändert die Distanz (WR-70).</summary>
    public void Update(string description, decimal kmFrom, decimal kmTo, bool showInPortal)
    {
        var from = WmsValues.Measure(kmFrom, "km von");
        var to = WmsValues.Measure(kmTo, "km bis");
        if (from > to)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.DistanceRangeInvalid, "«km von» ist höchstens «km bis».");
        }

        Description = WmsValues.Text(description, WmsValues.GroupNameMaxLength, "Beschreibung");
        KmFrom = from;
        KmTo = to;
        ShowInPortal = showInPortal;
    }
}
