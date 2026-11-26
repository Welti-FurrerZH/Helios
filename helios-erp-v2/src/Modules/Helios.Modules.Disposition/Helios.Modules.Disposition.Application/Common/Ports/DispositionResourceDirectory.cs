namespace Helios.Modules.Disposition.Application.Common.Ports;

// Port Disposition → Mitarbeiter (Entwurf Disposition 8.2, 6.3): Ressourcen, Ausfälle, Funktionen
// und Agenturen. Nur Lesen; die Ersatz-Umsetzung liefert leere Listen bzw. null.

/// <summary>Art einer Ressource (wie <c>OrderResourceKinds</c> des Auftrags, AE 3.5).</summary>
public static class DispoResourceKinds
{
    /// <summary>Mitarbeiter.</summary>
    public const int Employee = 1;

    /// <summary>Fahrzeug.</summary>
    public const int Vehicle = 2;

    /// <summary>Agenturmitarbeiter.</summary>
    public const int AgencyEmployee = 3;

    /// <summary>Agenturfahrzeug.</summary>
    public const int AgencyVehicle = 4;

    /// <summary>Fahrzeug oder Agenturfahrzeug (Bedarfsart 2), sonst Person.</summary>
    public static bool IsVehicle(int resourceKind) => resourceKind is Vehicle or AgencyVehicle;

    /// <summary>Mitarbeiter oder Agenturmitarbeiter.</summary>
    public static bool IsPerson(int resourceKind) => resourceKind is Employee or AgencyEmployee;

    /// <summary>Ressource einer Agentur (Arten 3 und 4).</summary>
    public static bool IsAgency(int resourceKind) => resourceKind is AgencyEmployee or AgencyVehicle;
}

/// <summary>Mitarbeiter in der Sicht der Tafel (Zulieferung <c>ListBoardStaff</c>).</summary>
/// <param name="Id">Der Mitarbeiter.</param>
/// <param name="DisplayName">Name und Vorname.</param>
/// <param name="PersonnelNumber">Personalnummer; 0 ohne.</param>
/// <param name="DepartmentId">Bereich des Mitarbeiters.</param>
/// <param name="EmployeeType">Art (Typ 1012): 1 fix, 2 tmp, 3 Partner.</param>
/// <param name="MainFunctionId">Funktion der höchsten Punktzahl (Art 1); leer ohne solche Funktion (R-05).</param>
/// <param name="MainFunctionPoints">Punkte der Hauptfunktion; 0 ohne.</param>
/// <param name="PointsTotal">Summe der Punkte aller Funktionen, Fähigkeiten und Beurteilungen.</param>
/// <param name="Mobile">Mobilnummer; leer ohne.</param>
/// <param name="IsActive">Nicht aktive kommen mit, um bestehende Zuteilungen zu beschriften.</param>
public sealed record DispoStaff(
    Guid Id,
    string DisplayName,
    int PersonnelNumber,
    Guid? DepartmentId,
    int? EmployeeType,
    Guid? MainFunctionId,
    int MainFunctionPoints,
    int PointsTotal,
    string Mobile,
    bool IsActive);

/// <summary>Fahrzeug in der Sicht der Tafel.</summary>
/// <param name="Id">Das Fahrzeug.</param>
/// <param name="VehicleNumber">Fahrzeugnummer (Reihenfolge).</param>
/// <param name="DisplayName">«Nummer Beschreibung».</param>
/// <param name="DepartmentId">Bereich des Fahrzeugs.</param>
/// <param name="FunctionId">Fahrzeugtyp (Funktion der Art 4); leer ohne.</param>
/// <param name="DriverEmployeeId">Stammfahrer; leer ohne.</param>
/// <param name="IsActive">Nicht aktive kommen mit, um bestehende Zuteilungen zu beschriften.</param>
public sealed record DispoVehicle(
    Guid Id,
    int VehicleNumber,
    string DisplayName,
    Guid? DepartmentId,
    Guid? FunctionId,
    Guid? DriverEmployeeId,
    bool IsActive);

/// <summary>Gültigkeitszeitraum einer Agentur-Ressource; beide Tage eingeschlossen.</summary>
public sealed record DispoPeriod(DateOnly DateFrom, DateOnly DateTo)
{
    /// <summary><c>true</c>, wenn der Zeitraum den Tag enthält.</summary>
    public bool Contains(DateOnly day) => DateFrom <= day && day <= DateTo;
}

/// <summary>Agenturmitarbeiter oder Agenturfahrzeug mit den Gültigkeitszeiträumen, die den angefragten Zeitraum schneiden.</summary>
/// <param name="ResourceKind">3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="Id">Die Ressource.</param>
/// <param name="Number">Mitarbeiter- bzw. Fahrzeugnummer.</param>
/// <param name="Name">Name (Fahrzeug: «Nummer Name»).</param>
/// <param name="AgencyId">Agentur, über die bestellt wird; leer ohne.</param>
/// <param name="AgencyName">Name der Agentur, sonst der freie Text.</param>
/// <param name="FunctionId">Fähigkeit bzw. Fahrzeugtyp; leer ohne.</param>
/// <param name="IsInternal">«Agentur intern».</param>
/// <param name="IsActive">Nicht aktive kommen mit, um bestehende Zuteilungen zu beschriften.</param>
/// <param name="DepartmentId">Bereich, in dem die Ressource eingeplant werden kann.</param>
/// <param name="Periods">Zeiträume im angefragten Zeitraum; leer = im Zeitraum nicht gültig (R-22 d).</param>
public sealed record DispoAgencyResource(
    int ResourceKind,
    Guid Id,
    int Number,
    string Name,
    Guid? AgencyId,
    string AgencyName,
    Guid? FunctionId,
    bool IsInternal,
    bool IsActive,
    Guid? DepartmentId,
    IReadOnlyList<DispoPeriod> Periods)
{
    /// <summary><c>true</c>, wenn ein Gültigkeitszeitraum den Tag enthält.</summary>
    public bool IsValidOn(DateOnly day) => Periods.Any(period => period.Contains(day));
}

/// <summary>Ausfall einer Ressource an einem Tag (Absenz eines Mitarbeiters, Ausfall eines Fahrzeugs).</summary>
/// <param name="ResourceKind">1 Mitarbeiter, 2 Fahrzeug.</param>
/// <param name="ResourceId">Die Ressource.</param>
/// <param name="Date">Der Tag.</param>
/// <param name="TimeFrom">Beginn; leer = ganzer Tag.</param>
/// <param name="TimeTo">Ende; leer = ganzer Tag.</param>
/// <param name="LeaveType">
/// Art des Ausfalls: bei Mitarbeitern die Nummer des Typs 1024, bei Fahrzeugen des Typs 1155. Bei
/// Mitarbeitern nur gefüllt, wenn der Benutzer die Art sehen darf (R-31, Entscheid C-053: Recht
/// <c>disposition.board.view</c> oder Administrator); sonst leer = «Ausfall» ohne Art.
/// </param>
public sealed record DispoAbsence(int ResourceKind, Guid ResourceId, DateOnly Date, TimeOnly? TimeFrom, TimeOnly? TimeTo, int? LeaveType)
{
    /// <summary>Der Ausfall gilt den ganzen Tag.</summary>
    public bool IsWholeDay => TimeFrom is null && TimeTo is null;
}

/// <summary>Funktion einer Ressource (Maske «Funktion»).</summary>
/// <param name="Id">Die Funktion.</param>
/// <param name="Name">Name.</param>
/// <param name="Kind">Art (Typ 1051): 1 Funktion, 2 Fähigkeit, 3 Beurteilung, 4 Fahrzeugtyp.</param>
/// <param name="Specification">Spezifikation (Typ 1056); leer ohne.</param>
/// <param name="SortOrder">Reihenfolge innerhalb der Art.</param>
/// <param name="IsForVehicles">Die Funktion gehört zu Fahrzeugen.</param>
/// <param name="IsActive">Nicht aktive kommen mit, um bestehende Zuteilungen zu beschriften.</param>
public sealed record DispoFunction(Guid Id, string Name, int Kind, int? Specification, int SortOrder, bool IsForVehicles, bool IsActive);

/// <summary>Agentur in der Liste der Maske «Agentur Bestellung».</summary>
/// <param name="Id">Die Agentur.</param>
/// <param name="Name">Name.</param>
/// <param name="DepartmentId">Bereich, dem die Agentur gehört.</param>
/// <param name="IsActive">Nicht aktive kommen mit, um gespeicherte Bestellungen zu beschriften.</param>
/// <param name="SendTime">Versandzeit als <c>HH:mm</c>; leer ohne (nur Anzeige, R-45).</param>
/// <param name="CanReceiveOrders">Die Agentur hat einen Empfänger für Bestellungen (R-44).</param>
public sealed record DispoAgency(Guid Id, string Name, Guid? DepartmentId, bool IsActive, string? SendTime, bool CanReceiveOrders);

/// <summary>Kontakt einer Agentur für Bestell-PDF und Bestell-Mail (R-41, R-42).</summary>
/// <param name="Id">Die Agentur.</param>
/// <param name="Name">Name.</param>
/// <param name="ContactName">Ansprechperson.</param>
/// <param name="AddressLines">Anschrift, eine Zeile je Eintrag, ohne leere Zeilen.</param>
/// <param name="CountryId">Land; leer ohne.</param>
/// <param name="Phone">Telefon.</param>
/// <param name="Fax">Telefax.</param>
/// <param name="Recipients">Empfänger der Bestellung, eine Mail-Adresse je Eintrag; leer ohne Empfänger.</param>
/// <param name="MailText">Mail-Text der Agentur mit Platzhaltern.</param>
/// <param name="SendTime">Versandzeit als <c>HH:mm</c>; leer ohne.</param>
/// <param name="IsActive">Aktiv.</param>
/// <param name="DepartmentId">Bereich, dem die Agentur gehört.</param>
public sealed record DispoAgencyContact(
    Guid Id,
    string Name,
    string ContactName,
    IReadOnlyList<string> AddressLines,
    Guid? CountryId,
    string Phone,
    string Fax,
    IReadOnlyList<string> Recipients,
    string MailText,
    string? SendTime,
    bool IsActive,
    Guid? DepartmentId);

/// <summary>
/// Ressourcen der Tafel aus dem Modul Mitarbeiter. Die Methoden liefern Listen ohne Fehlerkanal:
/// Scheitert eine Abfrage des Anbieters, bleibt die Liste leer (der Adapter protokolliert es).
/// Auswahl, Gruppierung und Reihenfolge (2.2, R-05) bestimmt der Aufrufer.
/// </summary>
public interface IDispositionResourceDirectory
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Mitarbeiter der genannten Bereiche, auch nicht aktive; ohne Bereich die aller Bereiche.</summary>
    /// <param name="departmentIds">Die Bereiche (der gewählte und seine Partnerbereiche).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<DispoStaff>> ListStaffAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken);

    /// <summary>Fahrzeuge der genannten Bereiche, auch nicht aktive; ohne Bereich die aller Bereiche.</summary>
    /// <param name="departmentIds">Die Bereiche (der gewählte und seine Partnerbereiche).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<DispoVehicle>> ListVehiclesAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken);

    /// <summary>
    /// Agenturmitarbeiter und Agenturfahrzeuge des Bereichs, auch nicht aktive, je mit den
    /// Gültigkeitszeiträumen, die <paramref name="from"/> bis <paramref name="to"/> schneiden. Wer im
    /// Zeitraum keinen Gültigkeitszeitraum hat, kommt mit leerer Liste (für die Beschriftung
    /// bestehender Zuteilungen und R-22 d).
    /// </summary>
    /// <param name="departmentId">Der Bereich.</param>
    /// <param name="from">Erster Tag.</param>
    /// <param name="to">Letzter Tag (eingeschlossen).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<DispoAgencyResource>> ListAgencyResourcesAsync(Guid departmentId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// Ausfälle aller Mitarbeiter und Fahrzeuge im Zeitraum (höchstens 400 Tage), nach Tag und Beginn.
    /// Die Art der Absenz eines Mitarbeiters ist nur gefüllt, wenn der Benutzer sie sehen darf
    /// (<see cref="DispoAbsence"/>).
    /// </summary>
    /// <param name="from">Erster Tag.</param>
    /// <param name="to">Letzter Tag (eingeschlossen).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<DispoAbsence>> ListAbsencesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Alle Funktionen, auch nicht aktive, in der Reihenfolge der Maske «Funktion».</summary>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<DispoFunction>> ListFunctionsAsync(CancellationToken cancellationToken);

    /// <summary>Agenturen eines Bereichs (ohne Angabe aller Bereiche), auch nicht aktive, nach Name.</summary>
    /// <param name="departmentId">Der Bereich oder leer.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<DispoAgency>> ListAgenciesAsync(Guid? departmentId, CancellationToken cancellationToken);

    /// <summary>Kontakt einer Agentur; <c>null</c>, wenn es sie nicht gibt.</summary>
    /// <param name="agencyId">Die Agentur.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<DispoAgencyContact?> GetAgencyContactAsync(Guid agencyId, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung (M-5): leere Listen und <c>null</c>; die Tafel bleibt ohne Ressourcen benutzbar.</summary>
public sealed class UnavailableDispositionResourceDirectory : IDispositionResourceDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<DispoStaff>> ListStaffAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoStaff>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<DispoVehicle>> ListVehiclesAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoVehicle>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<DispoAgencyResource>> ListAgencyResourcesAsync(Guid departmentId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoAgencyResource>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<DispoAbsence>> ListAbsencesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoAbsence>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<DispoFunction>> ListFunctionsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoFunction>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<DispoAgency>> ListAgenciesAsync(Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoAgency>>([]);

    /// <inheritdoc />
    public Task<DispoAgencyContact?> GetAgencyContactAsync(Guid agencyId, CancellationToken cancellationToken) =>
        Task.FromResult<DispoAgencyContact?>(null);
}
