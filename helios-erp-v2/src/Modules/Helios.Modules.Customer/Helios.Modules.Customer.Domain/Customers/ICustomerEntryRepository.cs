using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Customer.Domain.Customers;

/// <summary>
/// Einschränkungen der Kundensuche. Alle Angaben gelten gemeinsam (UND); was fehlt, schränkt
/// nicht ein.
/// </summary>
public sealed record CustomerSearchCriteria
{
    /// <summary>
    /// Freie Suche: Jedes Wort muss im Namen vorkommen (ohne Rücksicht auf Gross- und
    /// Kleinschreibung) oder der Kundennummer oder der Adressnummer entsprechen.
    /// </summary>
    public string? Text { get; init; }

    public CustomerGroupId? GroupId { get; init; }

    /// <summary>Kundentyp als Nummer.</summary>
    public int? TypeNumber { get; init; }

    public Guid? DepartmentId { get; init; }

    /// <summary>Kunden mit dieser Kundenadresse.</summary>
    public Guid? AddressId { get; init; }

    public bool? IsActive { get; init; }

    public bool? IsBlocked { get; init; }
}

/// <summary>Eine Seite der Kundensuche und die Anzahl aller Treffer.</summary>
public sealed record CustomerSearchResult(IReadOnlyList<CustomerEntry> Items, int TotalCount);

/// <summary>
/// Zugriff auf Kunden. Implementierungen liefern nur Kunden des aktuellen Mandanten; gelöschte
/// nur dort, wo es ausdrücklich verlangt ist.
/// </summary>
public interface ICustomerEntryRepository : IRepository<CustomerEntry, CustomerEntryId>
{
    /// <summary>
    /// Sucht nicht gelöschte Kunden, sortiert nach Name, Kundennummer und Id, und liefert die
    /// verlangte Seite; nur zum Lesen.
    /// </summary>
    Task<CustomerSearchResult> SearchAsync(
        CustomerSearchCriteria criteria,
        int skip,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Ein Kunde des Mandanten, auch wenn er gelöscht ist; nur zum Lesen. Dokumente verweisen
    /// weiterhin auf gelöschte Kunden.
    /// </summary>
    Task<CustomerEntry?> FindIncludingDeletedAsync(CustomerEntryId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die Kunden des Mandanten mit diesen Ids in einer einzigen Abfrage, auch gelöschte; nur zum
    /// Lesen. Unbekannte Ids fehlen im Ergebnis, die Reihenfolge ist nicht bestimmt.
    /// </summary>
    Task<IReadOnlyList<CustomerEntry>> ListByIdsIncludingDeletedAsync(
        IReadOnlyCollection<CustomerEntryId> ids,
        CancellationToken cancellationToken = default);

    /// <summary>Die nächste freie Kundennummer: eins mehr als die höchste, auch unter den gelöschten.</summary>
    Task<int> NextNumberAsync(CancellationToken cancellationToken = default);

    /// <summary>Gibt an, ob ein nicht gelöschter Kunde zu dieser Gruppe gehört (Löschsperre der Kundengruppe).</summary>
    Task<bool> AnyInGroupAsync(CustomerGroupId groupId, CancellationToken cancellationToken = default);
}
