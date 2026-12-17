namespace Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;

/// <summary>Ein Land der Länderliste (Land der Adressen, WR-P25).</summary>
/// <param name="Id">Id im Modul Adresse.</param>
/// <param name="LegacyId">Altsystem <c>intCountryID</c> (Übernahme 7.3).</param>
/// <param name="IsoAlpha2">ISO-Code, z. B. <c>CH</c>.</param>
/// <param name="Name">Name in der Sprache.</param>
public sealed record PortalCountry(Guid Id, int? LegacyId, string IsoAlpha2, string Name);

/// <summary>
/// Port P-WP3 (Entwurf «Kundenportal» 6.3): Länder aus dem Modul Adresse. Adapter
/// <c>Integration/Warehouse/Wms/Portal/PortalCountryDirectoryAdapter.cs</c> (WP2) → <c>ListCountryOptions</c>.
/// </summary>
public interface IPortalCountryDirectory
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Alle Länder in der Sprache.</summary>
    Task<IReadOnlyList<PortalCountry>> ListAsync(string language, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: leere Liste, das Land bleibt leer (<c>portal_country_directory</c>).</summary>
public sealed class UnavailablePortalCountryDirectory : IPortalCountryDirectory
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = PortalErrors.CountryDirectoryPort;

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<PortalCountry>> ListAsync(string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PortalCountry>>([]);
}
