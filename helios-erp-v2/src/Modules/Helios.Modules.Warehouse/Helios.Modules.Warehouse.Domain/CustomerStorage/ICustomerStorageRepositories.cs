using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Domain.CustomerStorage;

/// <summary>
/// Repository der Güter (Entwurf Kundenlager 8.2). Liefert verfolgte Aggregate; gespeichert wird über die
/// Arbeitseinheit des Befehls. Jede Abfrage ist durch Ids begrenzt (gelesen in Blöcken zu höchstens 200) und
/// läuft über einen Index (3.7). Neue und geänderte Güter derselben Arbeitseinheit werden berücksichtigt:
/// Abfragen, die nach Zustand filtern, prüfen die verfolgten Güter nach ihrem aktuellen Stand.
/// </summary>
public interface ICustomerGoodRepository : IRepository<CustomerGood, CustomerGoodId>
{
    /// <summary>Güter nach Id (nicht gelöschte; unbekannte fehlen).</summary>
    Task<IReadOnlyList<CustomerGood>> FindManyAsync(IReadOnlyCollection<CustomerGoodId> ids, CancellationToken ct = default);

    /// <summary>Güter an Lager, die diesen Lagermiete-Zeilen zugeordnet sind (R-KL-16).</summary>
    Task<IReadOnlyList<CustomerGood>> ListStoredByLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken ct = default);

    /// <summary>Güter an diesen Lagerorten (R-KL-19).</summary>
    Task<IReadOnlyList<CustomerGood>> ListStoredAtAsync(IReadOnlyCollection<StorageLocationId> locationIds, CancellationToken ct = default);

    /// <summary>
    /// Die Etiketten-Nr. ist beim Kunden unter den nicht gelöschten Gütern schon vergeben (A-KL-16; ausser dem Gut
    /// <paramref name="except"/>).
    /// </summary>
    Task<bool> LabelInUseAsync(Guid customerId, int labelNumber, CustomerGoodId? except, CancellationToken ct = default);
}

/// <summary>
/// Repository des Güterjournals (Entwurf Kundenlager 8.2). Nur anhängen: <see cref="IRepository{TEntity,TId}.Remove"/>
/// ist nicht erlaubt.
/// </summary>
public interface IGoodsJournalRepository : IRepository<GoodsJournalEntry, GoodsJournalEntryId>
{
    /// <summary>Journalzeilen nach Id (gelesen in Blöcken zu höchstens 200).</summary>
    Task<IReadOnlyList<GoodsJournalEntry>> FindManyAsync(IReadOnlyCollection<GoodsJournalEntryId> ids, CancellationToken ct = default);
}

/// <summary>Repository der Zuordnungen Lagermiete-Position → Mietkonto-Zeile (Entwurf Kundenlager 8.2).</summary>
public interface ICustomerStoragePositionRepository : IRepository<CustomerStoragePosition, CustomerStoragePositionId>
{
    /// <summary>Nicht gelöschte Zuordnungen dieser Aufträge (in Blöcken zu höchstens 200).</summary>
    Task<IReadOnlyList<CustomerStoragePosition>> ListByOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct = default);

    /// <summary>Nicht gelöschte Zuordnungen dieser Mietkonto-Zeilen (in Blöcken zu höchstens 200).</summary>
    Task<IReadOnlyList<CustomerStoragePosition>> ListByLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken ct = default);
}

/// <summary>
/// Nummern der Güter (Entwurf Kundenlager 3.8): «Nr.» über den Zähler <c>goods-unique</c>, Etiketten-Nr. je Kunde
/// und Bereich über <c>goods-label:‹Kunde›:object|crate</c> (Tabelle <c>warehouse_counters</c>). Vergebene Nummern
/// sind verbraucht, auch wenn der Befehl danach scheitert (berichtigt F-KL-14).
/// </summary>
public interface IGoodsNumberAllocator
{
    /// <summary>
    /// <paramref name="count"/> fortlaufende neue Nr. (1 bis 1000, R-KL-30); die erste ist grösser als der Zähler
    /// und als die höchste vorhandene Nr. (auch gelöschter Güter).
    /// </summary>
    Task<IReadOnlyList<int>> NextUniqueNumbersAsync(int count, CancellationToken ct = default);

    /// <summary>
    /// <paramref name="count"/> fortlaufende Etiketten-Nr. des Kunden im Bereich Objekt bzw. Kiste; die erste ist
    /// grösser als der Zähler und als die höchste vorhandene im Bereich (auch gelöschter Güter). Reicht der Bereich
    /// nicht, scheitert der Aufruf mit <see cref="CustomerStorageRuleNames.LabelRangeExhausted"/>.
    /// </summary>
    Task<IReadOnlyList<int>> NextLabelNumbersAsync(Guid customerId, bool isCrate, int count, CancellationToken ct = default);
}
