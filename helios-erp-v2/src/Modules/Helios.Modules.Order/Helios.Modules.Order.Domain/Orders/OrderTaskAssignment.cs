using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Art einer zugeteilten Ressource (Entwurf Auftrag 3.5). Das Altsystem führt Agentur-Ressourcen in
/// derselben Spalte wie eigene, mit <c>intResourceID = intTempResourceID + 100000</c>; die
/// Zuordnung der alten Schlüssel leistet <c>LegacyResourceKey</c> (Paket 2).
/// </summary>
public static class OrderResourceKinds
{
    /// <summary>Mitarbeiter (Modul Mitarbeiter).</summary>
    public const int Employee = 1;

    /// <summary>Fahrzeug (Modul Mitarbeiter).</summary>
    public const int Vehicle = 2;

    /// <summary>Agenturmitarbeiter (Modul Mitarbeiter).</summary>
    public const int AgencyEmployee = 3;

    /// <summary>Agenturfahrzeug (Modul Mitarbeiter).</summary>
    public const int AgencyVehicle = 4;

    /// <summary>Eine der vier Arten.</summary>
    public static bool IsValid(int kind) => kind is >= Employee and <= AgencyVehicle;

    /// <summary>Mitarbeiter oder Agenturmitarbeiter.</summary>
    public static bool IsPerson(int kind) => kind is Employee or AgencyEmployee;
}

/// <summary>
/// Die Angaben einer Zuteilung (Entwurf Auftrag 3.5; Altsystem <c>tblOrderTaskResource</c>).
/// </summary>
public sealed record OrderTaskAssignmentData
{
    /// <summary>Art der Ressource: <see cref="OrderResourceKinds"/>.</summary>
    public int ResourceKind { get; init; }

    /// <summary>Die Ressource → Modul Mitarbeiter (Mitarbeiter, Fahrzeug oder Agentur-Ressource, je nach Art).</summary>
    public Guid ResourceId { get; init; }

    /// <summary>Fähigkeit, in der die Ressource eingesetzt wird (<c>intFunctionID</c>).</summary>
    public Guid? FunctionId { get; init; }

    /// <summary>Datum von (<c>dtmDateFrom</c>). Pflicht.</summary>
    public DateOnly DateFrom { get; init; }

    /// <summary>Datum bis (<c>dtmDateTo</c>); liegt es vor «Datum von», gilt «Datum von» (R-41).</summary>
    public DateOnly DateTo { get; init; }

    public TimeOnly? DepotTimeFrom { get; init; }
    public TimeOnly? DepotTimeTo { get; init; }
    public TimeOnly? CustomerTimeFrom { get; init; }
    public TimeOnly? CustomerTimeTo { get; init; }

    /// <summary>Wunsch-Zuteilung (<c>IsWish</c>); der Dialog der Maske legt nur solche an (<c>X:818-847</c>).</summary>
    public bool IsWish { get; init; } = true;

    /// <summary>Leiter (<c>IsLeader</c>).</summary>
    public bool IsLeader { get; init; }

    /// <summary><c>IsBroken</c>; laut A11 2.3 als «benachrichtigt» zweckentfremdet.</summary>
    public bool IsBroken { get; init; }

    /// <summary>Stand der Disposition (<c>IsScheduled</c>): 0 nein, 1 disponiert, ab 2 vor Löschen geschützt.</summary>
    public int ScheduleState { get; init; }

    /// <summary>Status der SMS (<c>intStatusSMS</c>).</summary>
    public int SmsStatus { get; init; }

    /// <summary>Bemerkung zur SMS (<c>strSMSremarks</c>).</summary>
    public string? SmsRemarks { get; init; }

    /// <summary>Mobile, an das die SMS ging (<c>strMobile</c>).</summary>
    public string? Mobile { get; init; }

    /// <summary>Standort des Bereichs (<c>intCompDepLocID</c>).</summary>
    public Guid? LocationId { get; init; }

    /// <summary>Ersatz-Zuteilung (<c>intTaskResourceAltID</c>).</summary>
    public OrderTaskAssignmentId? AlternateAssignmentId { get; init; }

    /// <summary>Agentur-Bestellung (<c>intOrderTaskResourceGroupID</c>) → Maske «Agentur Bestellung».</summary>
    public Guid? AgencyOrderId { get; init; }
}

/// <summary>
/// Zuteilung einer Ressource an eine Etappe (Tabelle <c>orders.order_task_assignments</c>;
/// Altsystem <c>tblOrderTaskResource</c>; Entwurf Auftrag 3.5). Eigene Zeile mit eigener
/// Versionsmarke; ob die Etappe bearbeitbar ist, prüft der Befehl an der Etappe.
/// </summary>
/// <remarks>
/// Doppelbelegungen prüft der Befehl über <c>IOrderTaskAssignmentRepository.ListBusyAsync</c>; sie
/// warnen, sperren aber nicht (Entwurf 5.5, Annahme).
/// </remarks>
public sealed class OrderTaskAssignment : AuditableEntity<OrderTaskAssignmentId>
{
    public const int SmsRemarksMaxLength = OrderValues.LongTextMaxLength;
    public const int MobileMaxLength = OrderValues.PhoneMaxLength;

    /// <summary>Stand «disponiert» (<c>IsScheduled = 1</c>).</summary>
    public const int ScheduledState = 1;

    /// <summary>Ab diesem Stand ist die Zuteilung vor Löschen geschützt (laut A06 11.2).</summary>
    public const int ProtectedState = 2;

    private OrderTaskAssignment(OrderTaskAssignmentId id)
        : base(id)
    {
    }

    private OrderTaskAssignment()
    {
    }

    /// <summary>Die Etappe (<c>intOrderTaskID</c>).</summary>
    public OrderTaskId TaskId { get; private set; }

    public int ResourceKind { get; private set; }
    public Guid ResourceId { get; private set; }
    public Guid? FunctionId { get; private set; }
    public DateOnly DateFrom { get; private set; }
    public DateOnly DateTo { get; private set; }
    public TimeOnly? DepotTimeFrom { get; private set; }
    public TimeOnly? DepotTimeTo { get; private set; }
    public TimeOnly? CustomerTimeFrom { get; private set; }
    public TimeOnly? CustomerTimeTo { get; private set; }
    public bool IsWish { get; private set; }
    public bool IsLeader { get; private set; }
    public bool IsBroken { get; private set; }
    public int ScheduleState { get; private set; }
    public int SmsStatus { get; private set; }
    public string SmsRemarks { get; private set; } = string.Empty;
    public string Mobile { get; private set; } = string.Empty;
    public Guid? LocationId { get; private set; }
    public OrderTaskAssignmentId? AlternateAssignmentId { get; private set; }
    public Guid? AgencyOrderId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblOrderTaskResource.intTaskResourceID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Disponiert (Stand 1 oder höher).</summary>
    public bool IsScheduled => ScheduleState >= ScheduledState;

    /// <summary>Vor Löschen geschützt (Stand 2 oder höher).</summary>
    public bool IsProtected => ScheduleState >= ProtectedState;

    /// <summary>Legt eine Zuteilung an.</summary>
    public static OrderTaskAssignment Create(
        OrderTaskAssignmentId id,
        OrderTaskId taskId,
        OrderTaskAssignmentData data,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Zuteilung darf nicht leer sein.", nameof(id));
        }

        if (taskId.IsEmpty)
        {
            throw new ArgumentException("Die Zuteilung braucht eine Etappe.", nameof(taskId));
        }

        ArgumentNullException.ThrowIfNull(data);

        var assignment = new OrderTaskAssignment(id) { TaskId = taskId, LegacyId = legacyId };
        assignment.Apply(data);
        return assignment;
    }

    /// <summary>Ersetzt alle Angaben (Disposition: «Zuteilungen ersetzen», Entwurf 6.3).</summary>
    public void Update(OrderTaskAssignmentData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Apply(data);
    }

    /// <summary>Ändert die Fähigkeit; in der Maske ist nur sie änderbar (<c>X:2289</c>).</summary>
    public void ChangeFunction(Guid? functionId) => FunctionId = OrderValues.OptionalId(functionId);

    /// <summary>
    /// «Disponieren» (Entwurf 5.6): disponiert, Leiter nach Angabe, SMS-Status nach Angabe
    /// (Mitarbeiter 1, Fahrzeuge 0; <c>M:446-465</c>). Ein höherer Stand bleibt.
    /// </summary>
    public void MarkScheduled(bool isLeader, int smsStatus)
    {
        SmsStatus = OrderValues.NotNegative(smsStatus, "order.assignment.sms_status_invalid", "Der Status der SMS");
        ScheduleState = Math.Max(ScheduleState, ScheduledState);
        IsLeader = isLeader;
    }

    /// <summary>
    /// Verschiebt den Zeitraum, z. B. wenn das Datum der Etappe ändert (R-42, Annahme). Liegt
    /// «Datum bis» vor «Datum von», gilt «Datum von» (R-41).
    /// </summary>
    public void MoveTo(DateOnly dateFrom, DateOnly dateTo)
    {
        if (dateFrom == default)
        {
            throw new BusinessRuleViolationException("order.assignment.date_from_required", "Das Datum der Zuteilung fehlt.");
        }

        DateFrom = dateFrom;
        DateTo = dateTo < dateFrom ? dateFrom : dateTo;
    }

    /// <summary>Verknüpft die Zuteilung mit einer Agentur-Bestellung oder löst sie (leer).</summary>
    public void LinkAgencyOrder(Guid? agencyOrderId) => AgencyOrderId = OrderValues.OptionalId(agencyOrderId);

    /// <summary>Die Angaben als Wert, z. B. um die Zuteilung zu kopieren.</summary>
    public OrderTaskAssignmentData ToData() => new()
    {
        ResourceKind = ResourceKind,
        ResourceId = ResourceId,
        FunctionId = FunctionId,
        DateFrom = DateFrom,
        DateTo = DateTo,
        DepotTimeFrom = DepotTimeFrom,
        DepotTimeTo = DepotTimeTo,
        CustomerTimeFrom = CustomerTimeFrom,
        CustomerTimeTo = CustomerTimeTo,
        IsWish = IsWish,
        IsLeader = IsLeader,
        IsBroken = IsBroken,
        ScheduleState = ScheduleState,
        SmsStatus = SmsStatus,
        SmsRemarks = SmsRemarks,
        Mobile = Mobile,
        LocationId = LocationId,
        AlternateAssignmentId = AlternateAssignmentId,
        AgencyOrderId = AgencyOrderId,
    };

    private void Apply(OrderTaskAssignmentData data)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Zuteilung unberührt.
        const string Prefix = "order.assignment.";
        if (!OrderResourceKinds.IsValid(data.ResourceKind))
        {
            throw new BusinessRuleViolationException(Prefix + "resource_kind_invalid", "Die Art der Ressource ist ungültig.");
        }

        if (data.ResourceId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(Prefix + "resource_required", "Die Zuteilung braucht eine Ressource.");
        }

        if (data.DateFrom == default)
        {
            throw new BusinessRuleViolationException(Prefix + "date_from_required", "Das Datum der Zuteilung fehlt.");
        }

        if (data.AlternateAssignmentId is { } alternate && (alternate.IsEmpty || alternate == Id))
        {
            throw new BusinessRuleViolationException(Prefix + "alternate_invalid", "Die Zuteilung kann nicht ihr eigener Ersatz sein.");
        }

        var scheduleState = OrderValues.NotNegative(data.ScheduleState, Prefix + "schedule_state_invalid", "Der Stand der Disposition");
        var smsStatus = OrderValues.NotNegative(data.SmsStatus, Prefix + "sms_status_invalid", "Der Status der SMS");
        var smsRemarks = OrderValues.PlainText(data.SmsRemarks, SmsRemarksMaxLength, Prefix + "text_too_long", "Die Bemerkung zur SMS");
        var mobile = OrderValues.Text(data.Mobile, MobileMaxLength, Prefix + "text_too_long", "Das Mobile");

        ResourceKind = data.ResourceKind;
        ResourceId = data.ResourceId;
        FunctionId = OrderValues.OptionalId(data.FunctionId);
        DateFrom = data.DateFrom;

        // R-41: «Datum bis» nie vor «Datum von» (TR/utr_ORDE_UpdOrderTaskResource.sql:18-28).
        DateTo = data.DateTo < data.DateFrom ? data.DateFrom : data.DateTo;
        DepotTimeFrom = data.DepotTimeFrom;
        DepotTimeTo = data.DepotTimeTo;
        CustomerTimeFrom = data.CustomerTimeFrom;
        CustomerTimeTo = data.CustomerTimeTo;
        IsWish = data.IsWish;
        IsLeader = data.IsLeader;
        IsBroken = data.IsBroken;
        ScheduleState = scheduleState;
        SmsStatus = smsStatus;
        SmsRemarks = smsRemarks;
        Mobile = mobile;
        LocationId = OrderValues.OptionalId(data.LocationId);
        AlternateAssignmentId = data.AlternateAssignmentId;
        AgencyOrderId = OrderValues.OptionalId(data.AgencyOrderId);
    }
}
