namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Die änderbaren Angaben einer Etappe (Entwurf Auftrag 3.3; Altsystem <c>tblOrderTask</c>; in der
/// Maske «Bestellung»). Dient zum Anlegen und Ändern und als Abbild für die Anzeige.
/// </summary>
/// <remarks>
/// Nicht hier stehen Nummer, Status und die Kennzeichen der Disposition (gesperrt, vorläufig
/// disponiert, Übertragungsstatus, Opportunity-Slip): Sie setzen die Methoden der Etappe
/// (<see cref="OrderTask.MarkScheduled"/>, <see cref="OrderTask.ResetToCaptured"/> usw.) oder bei
/// der Datenübernahme <see cref="OrderTaskState"/>.
/// </remarks>
public sealed record OrderTaskData
{
    /// <summary>Bezeichnung der Etappe (Text 1), höchstens 255 Zeichen.</summary>
    public string? Name { get; init; }

    /// <summary>«Optionen» (<c>IsOption</c>): die Etappe ist ein Angebot, ihre Positionen werden getrennt ausgewiesen.</summary>
    public bool IsOption { get; init; }

    /// <summary>Datum von (<c>dtmDateFrom</c>). Pflicht; neue Etappe: heute (R-32).</summary>
    public DateOnly DateFrom { get; init; }

    /// <summary>Datum bis (<c>dtmDateTo</c>); nie vor <see cref="DateFrom"/>.</summary>
    public DateOnly? DateTo { get; init; }

    /// <summary>Datum/Zeit als Text (<c>strDateTimeDesc</c>).</summary>
    public string? DateTimeText { get; init; }

    /// <summary>Depot von (<c>dtmGrossTimeFrom</c>).</summary>
    public TimeOnly? DepotTimeFrom { get; init; }

    /// <summary>Depot bis (<c>dtmGrossTimeTo</c>).</summary>
    public TimeOnly? DepotTimeTo { get; init; }

    /// <summary>Kunde von (<c>dtmTimeFrom</c>).</summary>
    public TimeOnly? CustomerTimeFrom { get; init; }

    /// <summary>Kunde bis (<c>dtmTimeTo</c>).</summary>
    public TimeOnly? CustomerTimeTo { get; init; }

    /// <summary>Pause in Stunden (<c>decBreak</c>, fünf Nachkommastellen).</summary>
    public decimal BreakHours { get; init; }

    /// <summary>Versicherung, Typgruppe <see cref="OrderTypeGroups.TaskInsurance"/>.</summary>
    public int InsuranceNumber { get; init; }

    /// <summary>«In Disposition anzeigen» (<c>IsShowInScheduling</c>); Vorgabe ja.</summary>
    public bool ShowInScheduling { get; init; } = true;

    /// <summary>Dispositionsbereich (<c>intSchedulingCompDepID</c>): Id eines Bereichs mit Kennzeichen Dispositionsbereich.</summary>
    public Guid? SchedulingDepartmentId { get; init; }

    /// <summary>«Rücknahme» (alt <c>IsReadyForScheduling</c>); ohne Oberfläche, gelesen von Material- und Auftragsscheinen.</summary>
    public bool IsReturn { get; init; }

    /// <summary>Standort des Bereichs (<c>intCompDepLocID</c>).</summary>
    public Guid? LocationId { get; init; }

    /// <summary>Standort der Disposition (<c>intDispoCompDepLocID</c>).</summary>
    public Guid? DispoLocationId { get; init; }

    /// <summary>Planungsdatum (<c>dtmPlannedDate</c>); ohne Oberfläche, gelesen von Papieren und Lager.</summary>
    public DateOnly? PlannedDate { get; init; }

    /// <summary>Beschreibung (Text 2), formatiert.</summary>
    public string? Description { get; init; }

    /// <summary>Transportgut (Text 3), formatiert.</summary>
    public string? Freight { get; init; }

    /// <summary>Volumen (<c>strVolume</c>).</summary>
    public string? Volume { get; init; }

    /// <summary>Bemerkungen für die Disposition (<c>strRemarks</c>).</summary>
    public string? DispoRemarks { get; init; }

    /// <summary>Schwere Gegenstände (<c>strColis</c>).</summary>
    public string? HeavyItems { get; init; }

    /// <summary>Hilfsmaterial (<c>strAuxMaterial</c>).</summary>
    public string? AuxiliaryMaterial { get; init; }

    /// <summary>Montage (<c>strAssemble</c>).</summary>
    public string? Assembly { get; init; }

    /// <summary>Verpackung (<c>strPacking</c>).</summary>
    public string? Packing { get; init; }

    /// <summary>Anweisungen (<c>strInstruction</c>).</summary>
    public string? Instructions { get; init; }
}

/// <summary>
/// Zustand einer Etappe, den die Disposition führt. Neue Etappen beginnen mit
/// <see cref="Captured"/>; nur die Datenübernahme gibt den Zustand des Altsystems mit.
/// </summary>
/// <param name="Status">Status (<c>intStatus</c>, Liste 1092).</param>
/// <param name="IsLocked">Gesperrt (<c>IsLocked</c>).</param>
/// <param name="IsTemporarilyScheduled">Vorläufig disponiert (<c>IsTemporaryScheduled</c>).</param>
/// <param name="TransferStatus">Übertragungsstatus an Mobile (<c>intStatusTransfer</c>).</param>
/// <param name="IsOpportunitySlip">Opportunity-Slip (<c>IsOpportunitySlip</c>).</param>
public sealed record OrderTaskState(
    int Status,
    bool IsLocked = false,
    bool IsTemporarilyScheduled = false,
    int TransferStatus = 0,
    bool IsOpportunitySlip = false)
{
    /// <summary>Zustand einer neuen Etappe: Status 15, nicht gesperrt (R-32).</summary>
    public static OrderTaskState Captured { get; } = new(OrderEntry.CapturedStatus);
}
