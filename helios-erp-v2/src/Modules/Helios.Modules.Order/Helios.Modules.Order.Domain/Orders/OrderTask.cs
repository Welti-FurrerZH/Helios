using Helios.Modules.Order.Domain.Calculation;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Etappe eines Auftrags (Tabelle <c>orders.order_tasks</c>; Altsystem <c>tblOrderTask</c>;
/// Entwurf Auftrag 3.3). Die Maske beschriftet sie wie das Original «Bestellung».
/// </summary>
/// <remarks>
/// <para>
/// Eigenes Aggregat mit eigener Versionsmarke: Die Disposition ändert Etappen (Status, Sperre,
/// Ressourcen), während jemand den Kopf bearbeitet (Entwurf 3.1).
/// </para>
/// <para>
/// Bearbeitbar ist eine Etappe bei 15 ≤ Status ≤ 24 (<c>X:1193-1198</c>); das gilt auch für ihre
/// Positionen, Adressen, Bedarfe und Zuteilungen. Diese Zeilen kennen die Etappe nicht: Der Befehl
/// ruft vor jeder Änderung an ihnen <see cref="EnsureEditable"/> (R-36). Ab Status 25 ist die
/// Etappe nicht löschbar (R-37).
/// </para>
/// <para>
/// Bereich und Sparte je Etappe führt der Nachbau nicht; es sind die des Auftrags (W-05).
/// </para>
/// </remarks>
public sealed class OrderTask : AuditableEntity<OrderTaskId>
{
    public const int NameMaxLength = OrderValues.NameMaxLength;
    public const int DateTimeTextMaxLength = 500;
    public const int TextMaxLength = OrderValues.LongTextMaxLength;

    /// <summary>Nachkommastellen der Pause (<c>decBreak decimal(10,5)</c>).</summary>
    public const int BreakScale = 5;

    /// <summary>Gesamtstellen der Pause.</summary>
    public const int BreakPrecision = 10;

    /// <summary>Grösste Pause in Stunden (<c>decimal(10,5)</c>).</summary>
    public const decimal BreakMax = 99_999.99999m;

    /// <summary>Übertragungsstatus nach «Disponieren» (<c>P/usp_ORDE_SaveOrderScheduling.sql:157-166</c>).</summary>
    public const int TransferStatusScheduled = 1;

    private OrderTask(OrderTaskId id)
        : base(id)
    {
    }

    private OrderTask()
    {
    }

    /// <summary>Der Auftrag (<c>intOrderID</c>).</summary>
    public OrderEntryId OrderId { get; private set; }

    /// <summary>Nummer der Etappe im Auftrag (<c>intTaskNumber</c>); höchste des Auftrags + 1.</summary>
    public int Number { get; private set; }

    /// <summary>Status (<c>intStatus</c>, Liste 1092); Vorgabe 15.</summary>
    public int Status { get; private set; } = OrderEntry.CapturedStatus;

    public string Name { get; private set; } = string.Empty;
    public bool IsOption { get; private set; }
    public DateOnly DateFrom { get; private set; }
    public DateOnly? DateTo { get; private set; }
    public string DateTimeText { get; private set; } = string.Empty;
    public TimeOnly? DepotTimeFrom { get; private set; }
    public TimeOnly? DepotTimeTo { get; private set; }
    public TimeOnly? CustomerTimeFrom { get; private set; }
    public TimeOnly? CustomerTimeTo { get; private set; }
    public decimal BreakHours { get; private set; }
    public int InsuranceNumber { get; private set; }
    public bool ShowInScheduling { get; private set; } = true;
    public Guid? SchedulingDepartmentId { get; private set; }

    /// <summary>Gesperrt (<c>IsLocked</c>); setzt nur die Disposition.</summary>
    public bool IsLocked { get; private set; }

    /// <summary>Vorläufig disponiert (<c>IsTemporaryScheduled</c>); setzt nur die Disposition.</summary>
    public bool IsTemporarilyScheduled { get; private set; }

    public bool IsReturn { get; private set; }

    /// <summary>Übertragungsstatus an Mobile (<c>intStatusTransfer</c>; laut A06 11.2).</summary>
    public int TransferStatus { get; private set; }

    public Guid? LocationId { get; private set; }
    public Guid? DispoLocationId { get; private set; }

    /// <summary>Opportunity-Slip (<c>IsOpportunitySlip</c>); setzt die Disposition.</summary>
    public bool IsOpportunitySlip { get; private set; }

    public DateOnly? PlannedDate { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public string Freight { get; private set; } = string.Empty;
    public string Volume { get; private set; } = string.Empty;
    public string DispoRemarks { get; private set; } = string.Empty;
    public string HeavyItems { get; private set; } = string.Empty;
    public string AuxiliaryMaterial { get; private set; } = string.Empty;
    public string Assembly { get; private set; } = string.Empty;
    public string Packing { get; private set; } = string.Empty;
    public string Instructions { get; private set; } = string.Empty;

    /// <summary>Etappe des Referenzauftrags, aus der diese entstand (<c>intReferenceOrderTaskID</c>).</summary>
    public OrderTaskId? SourceTaskId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblOrderTask.intOrderTaskID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Bearbeitbar bei 15 ≤ Status ≤ 24 (<c>X:1193-1198</c>).</summary>
    public bool IsEditable => OrderStatusRules.IsTaskEditable(Status);

    /// <summary>Löschbar unter Status 25 (<c>M:574-584</c>).</summary>
    public bool IsDeletable => OrderStatusRules.IsTaskDeletable(Status);

    /// <summary>Legt eine Etappe an (R-32: Status 15; die Nummer bestimmt der Befehl).</summary>
    /// <param name="id">Id der Etappe.</param>
    /// <param name="orderId">Der Auftrag.</param>
    /// <param name="number">Nummer der Etappe im Auftrag, grösser als 0.</param>
    /// <param name="data">Angaben der Etappe.</param>
    /// <param name="state">Zustand der Disposition; ohne Angabe <see cref="OrderTaskState.Captured"/>.</param>
    /// <param name="sourceTaskId">Etappe des Referenzauftrags.</param>
    /// <param name="legacyId">Schlüssel im Altsystem, nur bei der Datenübernahme.</param>
    public static OrderTask Create(
        OrderTaskId id,
        OrderEntryId orderId,
        int number,
        OrderTaskData data,
        OrderTaskState? state = null,
        OrderTaskId? sourceTaskId = null,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Etappe darf nicht leer sein.", nameof(id));
        }

        if (orderId.IsEmpty)
        {
            throw new ArgumentException("Die Etappe braucht einen Auftrag.", nameof(orderId));
        }

        ArgumentNullException.ThrowIfNull(data);
        var initial = state ?? OrderTaskState.Captured;

        if (number <= 0)
        {
            throw new BusinessRuleViolationException("order.task.number_invalid", "Die Nummer der Etappe muss grösser als 0 sein.");
        }

        if (sourceTaskId is { } source && (source.IsEmpty || source == id))
        {
            throw new BusinessRuleViolationException("order.task.source_invalid", "Die Etappe kann nicht auf sich selbst verweisen.");
        }

        var task = new OrderTask(id)
        {
            OrderId = orderId,
            Number = number,
            Status = OrderValues.NotNegative(initial.Status, "order.task.status_invalid", "Der Status"),
            IsLocked = initial.IsLocked,
            IsTemporarilyScheduled = initial.IsTemporarilyScheduled,
            TransferStatus = OrderValues.NotNegative(initial.TransferStatus, "order.task.transfer_status_invalid", "Der Übertragungsstatus"),
            IsOpportunitySlip = initial.IsOpportunitySlip,
            SourceTaskId = sourceTaskId,
            LegacyId = legacyId,
        };
        task.Apply(data);
        return task;
    }

    /// <summary>Ändert die Angaben der Etappe; nur bei bearbeitbarem Status (R-36).</summary>
    public void Update(OrderTaskData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureEditable();
        Apply(data);
    }

    /// <summary>
    /// Lehnt ab, wenn die Etappe nicht bearbeitbar ist (Status unter 15 oder über 24). Das Original
    /// verwirft solche Änderungen stillschweigend (<c>M:1060-1070</c>, F-08); der Nachbau meldet sie.
    /// Gilt auch für Positionen, Adressen, Bedarfe und Zuteilungen der Etappe.
    /// </summary>
    public void EnsureEditable()
    {
        if (!IsEditable)
        {
            throw new BusinessRuleViolationException(
                "order.task.not_editable",
                $"Die Etappe {Number} hat den Status {Status} und lässt sich nicht mehr ändern.");
        }
    }

    /// <summary>Lehnt ab, wenn die Etappe disponiert oder weiter ist (Status ab 25; R-37).</summary>
    public void EnsureDeletable()
    {
        if (!IsDeletable)
        {
            throw new BusinessRuleViolationException(
                "order.task.not_deletable",
                $"Die Etappe {Number} hat den Status {Status} und lässt sich nicht löschen.");
        }
    }

    /// <summary>Hebt den Status an; er sinkt dabei nie (Entwurf 3.9).</summary>
    public void RaiseStatus(int status) => Status = OrderStatusRules.Raise(Status, status);

    /// <summary>
    /// Die Disposition hebt die Sperre auf: Status 15, nicht gesperrt, nicht vorläufig disponiert
    /// (Entwurf 3.9; <c>P/usp_ORDE_SaveScheduling.sql:556</c>).
    /// </summary>
    public void ResetToCaptured()
    {
        Status = OrderEntry.CapturedStatus;
        IsLocked = false;
        IsTemporarilyScheduled = false;
    }

    /// <summary>
    /// «Disponieren» (Entwurf 5.6): Status mindestens 25, gesperrt, Übertragungsstatus 1
    /// (<c>P/usp_ORDE_SaveOrderScheduling.sql:157-166</c>). Die Vorbedingungen (Bedarf,
    /// Dispositionsbereich, Depot-Zeit, Zuteilungen, Recht) prüft der Befehl.
    /// </summary>
    public void MarkScheduled()
    {
        Status = OrderStatusRules.Raise(Status, OrderStatusRules.Dispatched);
        IsLocked = true;
        TransferStatus = TransferStatusScheduled;
    }

    /// <summary>Kennzeichen «vorläufig disponiert» der Disposition.</summary>
    public void SetTemporarilyScheduled(bool isTemporarilyScheduled) => IsTemporarilyScheduled = isTemporarilyScheduled;

    /// <summary>Kennzeichen «Opportunity-Slip» der Disposition.</summary>
    public void SetOpportunitySlip(bool isOpportunitySlip) => IsOpportunitySlip = isOpportunitySlip;

    /// <summary>Übertragungsstatus an Mobile.</summary>
    public void SetTransferStatus(int transferStatus) =>
        TransferStatus = OrderValues.NotNegative(transferStatus, "order.task.transfer_status_invalid", "Der Übertragungsstatus");

    /// <summary>Standort der Disposition.</summary>
    public void SetDispoLocation(Guid? dispoLocationId) => DispoLocationId = OrderValues.OptionalId(dispoLocationId);

    /// <summary>
    /// Standort des Bereichs; unabhängig vom Status (Entwurf Materialschein L-05: die Ansicht Standort
    /// der Maske «Materialschein bearbeiten» setzt ihn auch an disponierten Etappen). Leer = kein Standort.
    /// </summary>
    public void SetLocation(Guid? locationId) => LocationId = OrderValues.OptionalId(locationId);

    /// <summary>
    /// Setzt die vier Zeiten. Gesetzte Zeiten müssen in der Folge Depot von ≤ Kunde von ≤ Kunde bis ≤
    /// Depot bis stehen (R-30); das Raster von 15 Minuten und das Setzen auf die nächste Grenze
    /// übernimmt vorher <c>TaskTimeWindow.Normalize</c>. Prüft nicht die Bearbeitbarkeit: Auch die
    /// Disposition setzt Zeiten disponierter Etappen.
    /// </summary>
    public void SetTimes(TimeOnly? depotFrom, TimeOnly? depotTo, TimeOnly? customerFrom, TimeOnly? customerTo)
    {
        CheckTimes(depotFrom, depotTo, customerFrom, customerTo);
        DepotTimeFrom = depotFrom;
        DepotTimeTo = depotTo;
        CustomerTimeFrom = customerFrom;
        CustomerTimeTo = customerTo;
    }

    /// <summary>Die Angaben der Etappe als Wert, z. B. um sie zu kopieren.</summary>
    public OrderTaskData ToData() => new()
    {
        Name = Name,
        IsOption = IsOption,
        DateFrom = DateFrom,
        DateTo = DateTo,
        DateTimeText = DateTimeText,
        DepotTimeFrom = DepotTimeFrom,
        DepotTimeTo = DepotTimeTo,
        CustomerTimeFrom = CustomerTimeFrom,
        CustomerTimeTo = CustomerTimeTo,
        BreakHours = BreakHours,
        InsuranceNumber = InsuranceNumber,
        ShowInScheduling = ShowInScheduling,
        SchedulingDepartmentId = SchedulingDepartmentId,
        IsReturn = IsReturn,
        LocationId = LocationId,
        DispoLocationId = DispoLocationId,
        PlannedDate = PlannedDate,
        Description = Description,
        Freight = Freight,
        Volume = Volume,
        DispoRemarks = DispoRemarks,
        HeavyItems = HeavyItems,
        AuxiliaryMaterial = AuxiliaryMaterial,
        Assembly = Assembly,
        Packing = Packing,
        Instructions = Instructions,
    };

    private static void CheckTimes(TimeOnly? depotFrom, TimeOnly? depotTo, TimeOnly? customerFrom, TimeOnly? customerTo)
    {
        TimeOnly? previous = null;
        foreach (var time in new[] { depotFrom, customerFrom, customerTo, depotTo })
        {
            if (time is not { } current)
            {
                continue;
            }

            if (previous is { } before && current < before)
            {
                throw new BusinessRuleViolationException(
                    "order.task.times_out_of_order",
                    "Die Zeiten müssen in der Folge Depot von, Kunde von, Kunde bis, Depot bis stehen.");
            }

            previous = current;
        }
    }

    private void Apply(OrderTaskData data)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Etappe unberührt.
        const string Prefix = "order.task.";
        if (data.DateFrom == default)
        {
            throw new BusinessRuleViolationException(Prefix + "date_from_required", "Das Datum der Etappe fehlt.");
        }

        if (data.DateTo is { } dateTo && dateTo < data.DateFrom)
        {
            throw new BusinessRuleViolationException(Prefix + "date_to_before_from", "«Datum bis» liegt vor «Datum von».");
        }

        CheckTimes(data.DepotTimeFrom, data.DepotTimeTo, data.CustomerTimeFrom, data.CustomerTimeTo);

        var breakHours = OrderValues.Number(data.BreakHours, BreakScale, BreakMax, Prefix + "break_invalid", "Die Pause");
        if (breakHours < 0m)
        {
            throw new BusinessRuleViolationException(Prefix + "break_invalid", "Die Pause darf nicht negativ sein.");
        }

        var insurance = OrderValues.NotNegative(data.InsuranceNumber, Prefix + "insurance_invalid", "Die Versicherung");
        var name = OrderValues.Text(data.Name, NameMaxLength, Prefix + "name_too_long", "Die Bezeichnung");
        var dateTimeText = OrderValues.Text(data.DateTimeText, DateTimeTextMaxLength, Prefix + "date_time_text_too_long", "Datum/Zeit (Text)");
        var description = OrderValues.FormattedText(data.Description, Prefix + "text_too_long", "Die Beschreibung");
        var freight = OrderValues.FormattedText(data.Freight, Prefix + "text_too_long", "Das Transportgut");
        var volume = OrderValues.PlainText(data.Volume, TextMaxLength, Prefix + "text_too_long", "Das Volumen");
        var dispoRemarks = OrderValues.PlainText(data.DispoRemarks, TextMaxLength, Prefix + "text_too_long", "Die Bemerkungen");
        var heavyItems = OrderValues.PlainText(data.HeavyItems, TextMaxLength, Prefix + "text_too_long", "Die schweren Gegenstände");
        var auxiliary = OrderValues.PlainText(data.AuxiliaryMaterial, TextMaxLength, Prefix + "text_too_long", "Das Hilfsmaterial");
        var assembly = OrderValues.PlainText(data.Assembly, TextMaxLength, Prefix + "text_too_long", "Die Montage");
        var packing = OrderValues.PlainText(data.Packing, TextMaxLength, Prefix + "text_too_long", "Die Verpackung");
        var instructions = OrderValues.PlainText(data.Instructions, TextMaxLength, Prefix + "text_too_long", "Die Anweisungen");

        Name = name;
        IsOption = data.IsOption;
        DateFrom = data.DateFrom;
        DateTo = data.DateTo;
        DateTimeText = dateTimeText;
        DepotTimeFrom = data.DepotTimeFrom;
        DepotTimeTo = data.DepotTimeTo;
        CustomerTimeFrom = data.CustomerTimeFrom;
        CustomerTimeTo = data.CustomerTimeTo;
        BreakHours = breakHours;
        InsuranceNumber = insurance;
        ShowInScheduling = data.ShowInScheduling;
        SchedulingDepartmentId = OrderValues.OptionalId(data.SchedulingDepartmentId);
        IsReturn = data.IsReturn;
        LocationId = OrderValues.OptionalId(data.LocationId);
        DispoLocationId = OrderValues.OptionalId(data.DispoLocationId);
        PlannedDate = data.PlannedDate;
        Description = description;
        Freight = freight;
        Volume = volume;
        DispoRemarks = dispoRemarks;
        HeavyItems = heavyItems;
        AuxiliaryMaterial = auxiliary;
        Assembly = assembly;
        Packing = packing;
        Instructions = instructions;
    }
}
