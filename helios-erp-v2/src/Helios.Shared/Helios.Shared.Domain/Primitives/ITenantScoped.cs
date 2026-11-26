namespace Helios.Shared.Domain.Primitives;

/// <summary>
/// Marker für mandantengebundene Entitäten. Grundlage für Row-Level Security
/// bzw. den globalen Tenant-Query-Filter in EF Core.
/// </summary>
public interface ITenantScoped
{
    /// <summary>Mandant, dem der Datensatz zugeordnet ist.</summary>
    Guid TenantId { get; }
}
