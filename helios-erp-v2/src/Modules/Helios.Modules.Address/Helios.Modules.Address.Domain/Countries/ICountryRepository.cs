namespace Helios.Modules.Address.Domain.Countries;

/// <summary>
/// Lesezugriff auf Länder. Implementierungen liefern nur Länder des aktuellen Mandanten;
/// gelöschte nur dort, wo es ausdrücklich verlangt ist. Schreibende Zugriffe gibt es nicht:
/// Länder kommen über die Datenübernahme (das Altsystem hatte keine Pflegemaske).
/// </summary>
public interface ICountryRepository
{
    /// <summary>Alle nicht gelöschten Länder des Mandanten.</summary>
    Task<IReadOnlyList<Country>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Alle Länder des Mandanten einschliesslich der gelöschten. Adressen und Dokumente
    /// verweisen weiterhin auf gelöschte Länder und müssen deren Namen lesen können.
    /// </summary>
    Task<IReadOnlyList<Country>> ListIncludingDeletedAsync(CancellationToken cancellationToken = default);

    /// <summary>Ein Land des Mandanten anhand seiner Id, auch wenn es gelöscht ist.</summary>
    Task<Country?> FindIncludingDeletedAsync(CountryId id, CancellationToken cancellationToken = default);
}
