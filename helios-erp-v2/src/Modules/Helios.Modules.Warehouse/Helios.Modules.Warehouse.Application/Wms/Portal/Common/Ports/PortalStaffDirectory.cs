namespace Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;

/// <summary>Kontakt eines Mitarbeitenden (Kopie der Auftragsmails an den Sachbearbeiter, WR-P50).</summary>
/// <param name="UserId">Benutzer.</param>
/// <param name="DisplayName">Name.</param>
/// <param name="Email">E-Mail; leer, wenn keine erfasst ist.</param>
public sealed record PortalStaffContact(Guid UserId, string DisplayName, string Email);

/// <summary>
/// Port P-WP2 (Entwurf «Kundenportal» 6.3): Kontakte der Mitarbeitenden aus dem Modul Stammdaten. Adapter
/// <c>Integration/Warehouse/Wms/Portal/PortalStaffDirectoryAdapter.cs</c> (WP2) → <c>ListUserContactsByIds</c>, über 200 Ids
/// aufgeteilt.
/// </summary>
public interface IPortalStaffDirectory
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Kontakte zu den Ids; unbekannte fehlen.</summary>
    Task<IReadOnlyList<PortalStaffContact>> GetContactsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: leere Liste, die Mails gehen ohne Kopie (<c>portal_staff_directory</c>).</summary>
public sealed class UnavailablePortalStaffDirectory : IPortalStaffDirectory
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = PortalErrors.StaffDirectoryPort;

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<PortalStaffContact>> GetContactsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PortalStaffContact>>([]);
}
