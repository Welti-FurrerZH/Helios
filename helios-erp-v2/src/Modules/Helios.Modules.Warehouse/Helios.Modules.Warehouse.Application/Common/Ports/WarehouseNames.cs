namespace Helios.Modules.Warehouse.Application.Common.Ports;

/// <summary>Kunde zur Anzeige (Modul Kunde).</summary>
/// <param name="Id">Der Kunde.</param>
/// <param name="Number">Kundennummer.</param>
/// <param name="Name">Name.</param>
/// <param name="AddressId">Hauptadresse.</param>
/// <param name="IsActive">Aktiv.</param>
/// <param name="IsDeleted">Gelöscht.</param>
public sealed record WarehouseCustomer(Guid Id, int Number, string Name, Guid? AddressId, bool IsActive, bool IsDeleted);

/// <summary>Adresse als eine Zeile «Name Vorname Strasse Nr PLZ Ort» (Entwurf «Kundenlager» 8.3).</summary>
/// <param name="Id">Die Adresse.</param>
/// <param name="Line">Die Zeile.</param>
/// <param name="Language">Sprache der Adresse.</param>
public sealed record WarehouseAddress(Guid Id, string Line, string Language);

/// <summary>
/// Dossier zur Anzeige und Prüfung (Modul Projekt). <c>ClosingDate</c>: Abschlussdatum des Dossiers (Portal: Status 99
/// «erledigt», wenn es vor heute liegt); <c>null</c> ohne Abschlussdatum.
/// </summary>
public sealed record WarehouseDossier(
    Guid Id,
    long? Number,
    string Name1,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    Guid? ResponsibleUserId,
    bool IsActive,
    bool IsOpen,
    bool IsLocked,
    bool IsDeleted,
    DateOnly? ClosingDate = null);

/// <summary>Benutzer zur Anzeige (Systemverwaltung).</summary>
/// <param name="Id">Der Benutzer.</param>
/// <param name="DisplayName">Anzeigename.</param>
/// <param name="Initials">Kürzel.</param>
/// <param name="DepartmentId">Bereich.</param>
/// <param name="AbacusNumber">Abacus-Nummer.</param>
public sealed record WarehouseUserName(Guid Id, string DisplayName, string Initials, Guid? DepartmentId, int? AbacusNumber);

/// <summary>Bereich mit Sparten (Systemverwaltung), auch gelöschte.</summary>
public sealed record WarehouseDepartment(Guid Id, int? LegacyId, int Number, string Name, bool IsDeleted, IReadOnlyList<WarehouseBranch> Branches);

/// <summary>Sparte eines Bereichs.</summary>
public sealed record WarehouseBranch(Guid Id, int? LegacyId, int Number, string Name);

/// <summary>
/// Modulweiter Port (Gesamtplan 3.1): Namen von Kunden, Adressen, Dossiers, Benutzern und Bereichen.
/// Ersetzt Entwurf «Lager» P-L3, Mietkonto <c>IRentCustomerDirectory</c> und <c>IRentOrganisation</c>,
/// Kundenlager P-W2 (ohne Artikel) und P-W3. Adapter: <c>Integration/Warehouse/Core/WarehouseNamesAdapter.cs</c>.
/// </summary>
public interface IWarehouseNames
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Die Kunden (unbekannte fehlen in der Liste).</summary>
    Task<IReadOnlyList<WarehouseCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken);

    /// <summary>Die Adressen als Zeile.</summary>
    Task<IReadOnlyList<WarehouseAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken);

    /// <summary>Die Dossiers.</summary>
    Task<IReadOnlyList<WarehouseDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken);

    /// <summary>Bereich des Benutzers; <c>null</c> ohne Bereich, für Systembenutzer und unbekannte Benutzer.</summary>
    Task<Guid?> GetUserDepartmentIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Die Benutzer.</summary>
    Task<IReadOnlyList<WarehouseUserName>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>Alle Bereiche, auch gelöschte, mit Sparten.</summary>
    Task<IReadOnlyList<WarehouseDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung: leer, <c>null</c>. Folge: Namen leer; der Bereich des Benutzers ist unbekannt,
/// dann entscheidet nur das Recht über den Sichtbereich (Entwurf «Lager» R-L05).
/// </summary>
public sealed class UnavailableWarehouseNames : IWarehouseNames
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<WarehouseCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseCustomer>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<WarehouseAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseAddress>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<WarehouseDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseDossier>>([]);

    /// <inheritdoc />
    public Task<Guid?> GetUserDepartmentIdAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<Guid?>(null);

    /// <inheritdoc />
    public Task<IReadOnlyList<WarehouseUserName>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseUserName>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<WarehouseDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WarehouseDepartment>>([]);
}
