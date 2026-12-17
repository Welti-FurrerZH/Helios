namespace Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;

/// <summary>Ein Typ einer Gruppe in der Sprache des Kontos (für <c>GET types/{group}</c>, WR-P29).</summary>
/// <param name="Number">Nummer des Typs in der Gruppe.</param>
/// <param name="Name">Bezeichnung.</param>
/// <param name="Abbreviation">Kürzel.</param>
public sealed record PortalTypeValue(int Number, string Name, string Abbreviation);

/// <summary>
/// Port P-WP1 (Entwurf «Kundenportal» 6.3): Typen aus dem Modul Stammdaten. Adapter
/// <c>Integration/Warehouse/Wms/Portal/PortalTypeDirectoryAdapter.cs</c> (WP2) → <c>ListTypeValues</c>.
/// </summary>
public interface IPortalTypeDirectory
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Die Typen der Gruppe in der Sprache, ersatzweise Deutsch.</summary>
    Task<IReadOnlyList<PortalTypeValue>> ListAsync(int groupKey, string language, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: leere Liste (<c>portal_type_directory</c>).</summary>
public sealed class UnavailablePortalTypeDirectory : IPortalTypeDirectory
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = PortalErrors.TypeDirectoryPort;

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<PortalTypeValue>> ListAsync(int groupKey, string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PortalTypeValue>>([]);
}
