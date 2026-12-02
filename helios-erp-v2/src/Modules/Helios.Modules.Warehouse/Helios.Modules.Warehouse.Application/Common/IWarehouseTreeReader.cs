using Helios.Modules.Warehouse.Domain.Locations;

namespace Helios.Modules.Warehouse.Application.Common;

/// <summary>
/// Lädt den Baum der Lagerorte mit einer Abfrage je Aufruf (Arten 1 bis 6 ohne gelöschte, mit
/// Freigaben; Entwurf «Lager» 8.3). Umsetzung in <c>…Infrastructure/Persistence/Stock/</c>.
/// </summary>
public interface IWarehouseTreeReader
{
    /// <summary>Der Baum des Mandanten.</summary>
    Task<LocationTree> LoadAsync(CancellationToken ct = default);
}
