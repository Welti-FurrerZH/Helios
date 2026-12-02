using FluentResults;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Api.Integration.Warehouse.Core;

/// <summary>Unerwartetes Scheitern einer Abfrage eines anderen Moduls (kein «nicht gefunden»).</summary>
internal static class WarehouseIntegrationFailure
{
    public static InvalidOperationException Of(string query, IResultBase result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var codes = result.Errors.Select(error => (error as Error)?.Code ?? error.GetType().Name);
        return new InvalidOperationException($"Die Abfrage {query} ist unerwartet gescheitert ({string.Join(", ", codes)}).");
    }
}

/// <summary>Ids für die Abfragen der anderen Module: ohne leere und doppelte, in Abschnitten zu 200 (V K-6).</summary>
internal static class WarehouseIntegrationIds
{
    public const int MaxIds = 200;

    public static List<Guid> Clean(IReadOnlyCollection<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return ids.Where(id => id != Guid.Empty).Distinct().ToList();
    }

    public static IEnumerable<Guid[]> Chunks(IReadOnlyCollection<Guid> ids) => Clean(ids).Chunk(MaxIds);
}
