namespace Helios.Modules.Disposition.Domain.AgencyOrders;

/// <summary>
/// Datenzugriff auf die Agentur-Bestellungen (Entwurf Disposition 8.5). Gelöschte Zeilen und Zeilen
/// anderer Mandanten sieht kein Aufruf.
/// </summary>
public interface IAgencyOrderRepository
{
    /// <summary>Die Bestellung der Agentur für Tag und Bereich, verfolgt (zum Ändern); <c>null</c>, wenn keine besteht.</summary>
    Task<AgencyOrder?> FindAsync(Guid agencyId, DateOnly date, Guid departmentId, CancellationToken cancellationToken);

    /// <summary>Die Bestellungen eines Tages und Bereichs, nur lesend (Liste der Maske).</summary>
    Task<IReadOnlyList<AgencyOrder>> ListByDayAsync(DateOnly date, Guid departmentId, CancellationToken cancellationToken);

    /// <summary>Nimmt eine neue Bestellung auf.</summary>
    Task AddAsync(AgencyOrder order, CancellationToken cancellationToken);

    /// <summary>Markiert eine Bestellung als geändert (geladene Bestellungen verfolgt der Kontext selbst).</summary>
    void Update(AgencyOrder order);
}
