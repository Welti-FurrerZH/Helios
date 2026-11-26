namespace Helios.Modules.Disposition.Application.Common.Ports;

// Port Disposition → Kunde, Adresse, Dossier, Systemverwaltung (Entwurf Disposition 8.2, 6.3):
// Namen und Kurzangaben, je Antwort einmal gebündelt geholt und nie gespeichert (Vertrag K-2).

/// <summary>Kunde für Zeilenkopf und Reihenfolge (R-04).</summary>
/// <param name="Id">Der Kunde.</param>
/// <param name="Name">Name.</param>
/// <param name="Priority">Kundenpriorität; 0 = keine.</param>
/// <param name="AddressId">Hauptadresse des Kunden (für den Ort); leer ohne.</param>
public sealed record DispoCustomer(Guid Id, string Name, int Priority, Guid? AddressId);

/// <summary>Adresse für Ort des Kunden und Empfänger.</summary>
/// <param name="Id">Die Adresse.</param>
/// <param name="Name">Angezeigter Name.</param>
/// <param name="City">Ort.</param>
public sealed record DispoAddress(Guid Id, string Name, string City);

/// <summary>Dossier für Dossier-Nr. und den Filter «Dossier aktiv» (R-01, G-7).</summary>
/// <param name="Id">Das Dossier.</param>
/// <param name="Number">Dossier-Nr.; leer, solange keine vergeben ist.</param>
/// <param name="IsActive">Aktiv und nicht gelöscht.</param>
public sealed record DispoDossier(Guid Id, long? Number, bool IsActive);

/// <summary>Benutzer: Bereich (R-09) und Kontakt des Sachbearbeiters im Bestell-PDF (R-41).</summary>
/// <param name="Id">Der Benutzer.</param>
/// <param name="DisplayName">Angezeigter Name.</param>
/// <param name="DepartmentId">Bereich des Benutzers; leer ohne.</param>
/// <param name="Phone">Telefon; leer ohne.</param>
/// <param name="Email">Mail-Adresse; leer ohne.</param>
public sealed record DispoUser(Guid Id, string DisplayName, Guid? DepartmentId, string Phone, string Email);

/// <summary>Bereich der Systemverwaltung.</summary>
/// <param name="Id">Der Bereich.</param>
/// <param name="Number">Bereichsnummer (Nummernkreis der Aufträge; mehrere Bereiche können dieselbe tragen).</param>
/// <param name="Name">Name.</param>
/// <param name="IsSchedulingDepartment">Dispositionsbereich (nur solche stehen in der Bereichswahl, R-09).</param>
/// <param name="IsDeleted">Gelöscht: dient nur noch dazu, alte Verweise zu beschriften.</param>
/// <param name="LegacyId">
/// Schlüssel im Altsystem (<c>intCompDepID</c>); nach ihm koppelt
/// <c>DispositionOptions.PartnerDepartments</c> (Original: fest 4 und 58). Leer bei neuen Bereichen.
/// </param>
public sealed record DispoDepartment(Guid Id, int Number, string Name, bool IsSchedulingDepartment, bool IsDeleted = false, int? LegacyId = null);

/// <summary>
/// Namen und Kurzangaben fremder Module. Die Methoden liefern Listen ohne Fehlerkanal: Scheitert
/// eine Abfrage des Anbieters, bleibt die Liste leer bzw. der Wert <c>null</c> (der Adapter
/// protokolliert es). Der Adapter teilt über 200 Ids selbst auf.
/// </summary>
public interface IDispositionNames
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Die genannten Kunden; unbekannte fehlen.</summary>
    /// <param name="ids">Die Kunden; doppelte schaden nicht.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<DispoCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Die genannten Adressen; unbekannte fehlen.</summary>
    /// <param name="ids">Die Adressen; doppelte schaden nicht.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<DispoAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// Die genannten Dossiers; unbekannte fehlen. Ohne Angabe zu einem Dossier gilt eine Etappe als
    /// «Dossier aktiv».
    /// </summary>
    /// <param name="ids">Die Dossiers; doppelte schaden nicht.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<DispoDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Ein Benutzer mit Bereich und Kontakt; <c>null</c>, wenn es ihn nicht gibt.</summary>
    /// <param name="userId">Der Benutzer.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<DispoUser?> GetUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Alle Bereiche, auch gelöschte (zum Beschriften), nach Nummer.</summary>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<DispoDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung (M-5): leere Listen bzw. <c>null</c>. Namen bleiben leer; ohne Dossier-Angabe
/// gilt jede Etappe als «Dossier aktiv».
/// </summary>
public sealed class UnavailableDispositionNames : IDispositionNames
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<DispoCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoCustomer>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<DispoAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoAddress>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<DispoDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoDossier>>([]);

    /// <inheritdoc />
    public Task<DispoUser?> GetUserAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<DispoUser?>(null);

    /// <inheritdoc />
    public Task<IReadOnlyList<DispoDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoDepartment>>([]);
}
