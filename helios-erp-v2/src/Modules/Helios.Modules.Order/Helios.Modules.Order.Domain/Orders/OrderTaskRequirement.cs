using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Die Angaben eines Bedarfs an einer Fähigkeit oder Bewilligung (Entwurf Auftrag 3.5; Altsystem
/// <c>tblOrderTaskFunctionLicense</c>).
/// </summary>
public sealed record OrderTaskRequirementData
{
    /// <summary>Funktion (<c>intFunctionID</c>) → Modul Mitarbeiter; im Original nur aktive Funktionen der Art 2 (<c>X:1278</c>).</summary>
    public Guid? FunctionId { get; init; }

    /// <summary>Bewilligung (<c>intLicenseType</c>), Typgruppe <see cref="OrderTypeGroups.LicenseType"/>; 0 = keine.</summary>
    public int LicenseTypeNumber { get; init; }

    /// <summary>Anzahl (<c>decQty</c>).</summary>
    public decimal Quantity { get; init; } = 1m;
}

/// <summary>
/// Bedarf einer Etappe an einer Fähigkeit (Funktion) oder Bewilligung (Tabelle
/// <c>orders.order_task_requirements</c>; Entwurf Auftrag 3.5). Mindestens eines von beiden ist
/// gesetzt (Annahme). Die Spalte <c>intStatus</c> des Altsystems entfällt (W-06).
/// </summary>
public sealed class OrderTaskRequirement : AuditableEntity<OrderTaskRequirementId>
{
    private OrderTaskRequirement(OrderTaskRequirementId id)
        : base(id)
    {
    }

    private OrderTaskRequirement()
    {
    }

    /// <summary>Die Etappe (<c>intOrderTaskID</c>).</summary>
    public OrderTaskId TaskId { get; private set; }

    public Guid? FunctionId { get; private set; }
    public int LicenseTypeNumber { get; private set; }
    public decimal Quantity { get; private set; } = 1m;

    /// <summary>Bedarf des Referenzauftrags, aus dem dieser entstand (<c>intReferenceOrderTaskFuncLicID</c>).</summary>
    public OrderTaskRequirementId? SourceRequirementId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblOrderTaskFunctionLicense.intOrderTaskFuncLicID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Legt einen Bedarf an.</summary>
    public static OrderTaskRequirement Create(
        OrderTaskRequirementId id,
        OrderTaskId taskId,
        OrderTaskRequirementData data,
        OrderTaskRequirementId? sourceRequirementId = null,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Bedarfs darf nicht leer sein.", nameof(id));
        }

        if (taskId.IsEmpty)
        {
            throw new ArgumentException("Der Bedarf braucht eine Etappe.", nameof(taskId));
        }

        ArgumentNullException.ThrowIfNull(data);

        if (sourceRequirementId is { } source && (source.IsEmpty || source == id))
        {
            throw new BusinessRuleViolationException("order.requirement.source_invalid", "Der Bedarf kann nicht auf sich selbst verweisen.");
        }

        var requirement = new OrderTaskRequirement(id)
        {
            TaskId = taskId,
            SourceRequirementId = sourceRequirementId,
            LegacyId = legacyId,
        };
        requirement.Apply(data);
        return requirement;
    }

    /// <summary>Ändert Funktion, Bewilligung und Anzahl.</summary>
    public void Update(OrderTaskRequirementData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Apply(data);
    }

    /// <summary>Die Angaben als Wert, z. B. um den Bedarf zu kopieren.</summary>
    public OrderTaskRequirementData ToData() => new()
    {
        FunctionId = FunctionId,
        LicenseTypeNumber = LicenseTypeNumber,
        Quantity = Quantity,
    };

    private void Apply(OrderTaskRequirementData data)
    {
        var functionId = OrderValues.OptionalId(data.FunctionId);
        var license = OrderValues.NotNegative(data.LicenseTypeNumber, "order.requirement.license_invalid", "Die Bewilligung");
        if (functionId is null && license == 0)
        {
            throw new BusinessRuleViolationException(
                "order.requirement.function_or_license_required",
                "Ein Bedarf braucht eine Fähigkeit oder eine Bewilligung.");
        }

        var quantity = OrderValues.Quantity(data.Quantity, "order.requirement.quantity_invalid", "Die Anzahl");
        if (quantity < 0m)
        {
            throw new BusinessRuleViolationException("order.requirement.quantity_invalid", "Die Anzahl darf nicht negativ sein.");
        }

        FunctionId = functionId;
        LicenseTypeNumber = license;
        Quantity = quantity;
    }
}
