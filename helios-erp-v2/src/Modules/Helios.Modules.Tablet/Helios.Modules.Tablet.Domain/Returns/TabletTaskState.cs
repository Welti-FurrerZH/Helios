namespace Helios.Modules.Tablet.Domain.Returns;

/// <summary>Art einer Ressource (wie <c>OrderResourceKinds</c> des Auftrags).</summary>
public static class TabletResourceKinds
{
    /// <summary>Mitarbeiter.</summary>
    public const int Employee = 1;

    /// <summary>Fahrzeug.</summary>
    public const int Vehicle = 2;

    /// <summary>Agenturmitarbeiter.</summary>
    public const int AgencyEmployee = 3;

    /// <summary>Agenturfahrzeug.</summary>
    public const int AgencyVehicle = 4;

    /// <summary>Mitarbeiter oder Agenturmitarbeiter.</summary>
    public static bool IsPerson(int kind) => kind is Employee or AgencyEmployee;

    /// <summary>Fahrzeug oder Agenturfahrzeug.</summary>
    public static bool IsVehicle(int kind) => kind is Vehicle or AgencyVehicle;

    /// <summary>Ressource einer Agentur.</summary>
    public static bool IsAgency(int kind) => kind is AgencyEmployee or AgencyVehicle;
}

/// <summary>Herkunft einer Ist-Zeile (wie <c>FeedbackOrigins</c> des Auftrags).</summary>
public static class TabletReportOrigins
{
    /// <summary>Übernahme aus dem Altsystem.</summary>
    public const int Import = 0;

    /// <summary>Maske (von Hand).</summary>
    public const int Screen = 1;

    /// <summary>Schnittstelle (Tablet).</summary>
    public const int Interface = 2;
}

/// <summary>
/// Stand einer Etappe für die Verbuchung einer Rückdatei (Port <c>ITabletOrderSource.FindTaskAsync</c>,
/// Zulieferung <c>FindTabletTask</c> des Auftrags, Entwurf 6.2).
/// </summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="TaskNumber">Etappennummer.</param>
/// <param name="DateFrom">Datum von der Etappe.</param>
/// <param name="DateTo">Datum bis der Etappe; leer bei eintägigen.</param>
/// <param name="TransferStatus">Übertragungsstatus heute.</param>
/// <param name="CustomerName">Name des Kunden (für den Namen eines Anhangs, XR-30).</param>
/// <param name="Assignments">Nicht gelöschte Zuteilungen.</param>
/// <param name="Positions">Positionen mit Artikel und Liefermenge.</param>
/// <param name="ReportRows">Bestehende Ist-Zeilen der Rückmeldung.</param>
public sealed record TabletTaskState(
    Guid TaskId,
    int OrderNumber,
    int TaskNumber,
    DateOnly DateFrom,
    DateOnly? DateTo,
    int TransferStatus,
    string CustomerName,
    IReadOnlyList<TabletStateAssignment> Assignments,
    IReadOnlyList<TabletStatePosition> Positions,
    IReadOnlyList<TabletStateReportRow> ReportRows);

/// <summary>Eine Zuteilung der Etappe.</summary>
/// <param name="AssignmentId">Die Zuteilung.</param>
/// <param name="LegacyId">Alter Schlüssel <c>intTaskResourceID</c> (XR-17); leer bei neuen.</param>
/// <param name="ResourceKind">Art (<see cref="TabletResourceKinds"/>).</param>
/// <param name="ResourceId">Die Ressource.</param>
/// <param name="FunctionId">Funktion; leer ohne.</param>
/// <param name="DateFrom">Datum von.</param>
/// <param name="DateTo">Datum bis.</param>
public sealed record TabletStateAssignment(Guid AssignmentId, int? LegacyId, int ResourceKind, Guid ResourceId, Guid? FunctionId, DateOnly DateFrom, DateOnly DateTo);

/// <summary>Eine Position der Etappe.</summary>
public sealed record TabletStatePosition(Guid PositionId, Guid ItemId, decimal DeliveredQuantity);

/// <summary>Eine bestehende Ist-Zeile.</summary>
/// <param name="RowId">Die Zeile.</param>
/// <param name="AssignmentId">Zuteilung; leer ohne.</param>
/// <param name="ResourceKind">Art der Ressource.</param>
/// <param name="ResourceId">Die Ressource.</param>
/// <param name="Origin">Herkunft (<see cref="TabletReportOrigins"/>).</param>
/// <param name="IsLocked">Verrechnet oder an den Lohn übertragen (A-093).</param>
public sealed record TabletStateReportRow(Guid RowId, Guid? AssignmentId, int ResourceKind, Guid ResourceId, int Origin, bool IsLocked);

/// <summary>
/// Aufgelöste Schlüssel für die Verbuchung (XR-17, XR-23, XR-28): zuerst <c>tablet.external_keys</c>,
/// dann <c>LegacyId</c> im Modul der Sache. Die Schlüssel einer Datei liefert
/// <see cref="ReturnPlanner.CollectKeys"/>.
/// </summary>
public sealed record TabletReturnLookups
{
    /// <summary>Keine Schlüssel bekannt.</summary>
    public static TabletReturnLookups Empty { get; } = new();

    /// <summary>Schlüssel der Art 4 (Zuteilung) zur Zuteilung.</summary>
    public IReadOnlyDictionary<int, Guid> AssignmentsByKey { get; init; } = new Dictionary<int, Guid>();

    /// <summary>Personalnummer zum Mitarbeiter.</summary>
    public IReadOnlyDictionary<int, Guid> EmployeesByNumber { get; init; } = new Dictionary<int, Guid>();

    /// <summary>Nummer des Agenturmitarbeiters zum Agenturmitarbeiter.</summary>
    public IReadOnlyDictionary<int, Guid> AgencyEmployeesByNumber { get; init; } = new Dictionary<int, Guid>();

    /// <summary>Fahrzeugschlüssel zum Fahrzeug.</summary>
    public IReadOnlyDictionary<int, Guid> VehiclesByKey { get; init; } = new Dictionary<int, Guid>();

    /// <summary>Schlüssel des Agenturfahrzeugs (ohne 100000) zum Agenturfahrzeug.</summary>
    public IReadOnlyDictionary<int, Guid> AgencyVehiclesByKey { get; init; } = new Dictionary<int, Guid>();

    /// <summary>Artikelschlüssel zum Artikel.</summary>
    public IReadOnlyDictionary<int, Guid> ItemsByKey { get; init; } = new Dictionary<int, Guid>();

    /// <summary>Artikelnummer zum Artikel (Gross-/Kleinschreibung egal).</summary>
    public IReadOnlyDictionary<string, Guid> ItemsByNumber { get; init; } = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Schlüssel einer Rückdatei, die vor der Verbuchung aufzulösen sind.</summary>
/// <param name="AssignmentKeys"><c>ITEM_ID</c> der Arten 2 und 3 (XR-19).</param>
/// <param name="PersonNumbers"><c>DESCRIPTION2</c> der Art 2 (Personalnummer oder Nummer des Agenturmitarbeiters).</param>
/// <param name="VehicleKeys"><c>DESCRIPTION2</c> der Art 3 unter 100000.</param>
/// <param name="AgencyVehicleKeys"><c>DESCRIPTION2</c> der Art 3 ab 100000, ohne 100000.</param>
/// <param name="ItemKeys">Rein numerische <c>ITEM_ID</c> der Art 1.</param>
/// <param name="ItemNumbers">Alle <c>ITEM_ID</c> der Art 1 als Artikelnummer.</param>
public sealed record TabletReturnKeys(
    IReadOnlyList<int> AssignmentKeys,
    IReadOnlyList<int> PersonNumbers,
    IReadOnlyList<int> VehicleKeys,
    IReadOnlyList<int> AgencyVehicleKeys,
    IReadOnlyList<int> ItemKeys,
    IReadOnlyList<string> ItemNumbers);
