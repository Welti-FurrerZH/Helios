using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Customer.Domain.Groups;

/// <summary>
/// Zugriff auf Kundengruppen. Implementierungen liefern nur Gruppen des aktuellen
/// Mandanten, die nicht gelöscht sind.
/// </summary>
public interface ICustomerGroupRepository : IRepository<CustomerGroup, CustomerGroupId>
{
    /// <summary>Alle nicht gelöschten Kundengruppen des Mandanten.</summary>
    Task<IReadOnlyList<CustomerGroup>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Anzahl der nicht gelöschten Einträge der Maske «Kunde», die auf diesen Eintrag verweisen.</summary>
    Task<int> CountCustomersAsync(CustomerGroupId id, CancellationToken cancellationToken = default);
}
