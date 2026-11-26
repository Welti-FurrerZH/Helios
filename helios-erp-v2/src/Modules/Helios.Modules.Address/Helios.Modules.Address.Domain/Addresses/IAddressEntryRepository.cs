using Helios.Modules.Address.Domain.Countries;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Address.Domain.Addresses;

/// <summary>
/// Einschränkungen der Adresssuche. Alle Angaben gelten gemeinsam (UND); was fehlt, schränkt
/// nicht ein. Texte werden ohne Rücksicht auf Gross- und Kleinschreibung als Teil des Felds gesucht.
/// </summary>
public sealed record AddressSearchCriteria
{
    /// <summary>
    /// Freie Suche: Jedes Wort muss in Name, Vorname, Kurzname, Ort oder Postleitzahl vorkommen
    /// oder der Adressnummer entsprechen.
    /// </summary>
    public string? Text { get; init; }

    public int? Number { get; init; }

    public string? Name { get; init; }

    public string? FirstName { get; init; }

    /// <summary>Sucht in Strasse und in der früheren Schreibweise der Strasse.</summary>
    public string? Street { get; init; }

    public string? Zip { get; init; }

    public string? City { get; init; }

    /// <summary>Sucht in Telefon P, Telefon G und Mobil.</summary>
    public string? Phone { get; init; }

    public string? Email { get; init; }

    public Guid? DepartmentId { get; init; }

    public Guid? ResponsibleUserId { get; init; }

    public CountryId? CountryId { get; init; }

    /// <summary>Die Adresse trägt mindestens einen dieser Begriffe der Gruppe «Kategorie».</summary>
    public IReadOnlyList<Guid> AnyCategoryTermIds { get; init; } = [];

    /// <summary>Die Adresse trägt keinen dieser Begriffe der Gruppe «Kategorie».</summary>
    public IReadOnlyList<Guid> NoCategoryTermIds { get; init; } = [];

    /// <summary>Die Adresse trägt mindestens einen dieser Begriffe der Gruppe «Branche».</summary>
    public IReadOnlyList<Guid> AnyLineOfBusinessTermIds { get; init; } = [];

    /// <summary>Die Adresse trägt keinen dieser Begriffe der Gruppe «Branche».</summary>
    public IReadOnlyList<Guid> NoLineOfBusinessTermIds { get; init; } = [];

    public bool? IsActive { get; init; }

    public bool? IsBusiness { get; init; }

    public bool? IsCreditor { get; init; }

    public bool? IsAgent { get; init; }

    public bool? IsCleaningCompany { get; init; }

    public bool? IsShippingCompany { get; init; }

    public bool? IsAirline { get; init; }
}

/// <summary>Eine Seite der Adresssuche und die Anzahl aller Treffer.</summary>
public sealed record AddressSearchResult(IReadOnlyList<AddressEntry> Items, int TotalCount);

/// <summary>
/// Zugriff auf Adressen. Implementierungen liefern nur Adressen des aktuellen Mandanten;
/// gelöschte nur dort, wo es ausdrücklich verlangt ist.
/// </summary>
public interface IAddressEntryRepository : IRepository<AddressEntry, AddressEntryId>
{
    /// <summary>
    /// Sucht nicht gelöschte Adressen, sortiert nach Name, Vorname und Adressnummer, und liefert
    /// die verlangte Seite. Die Adressen kommen ohne ihre Kontaktpersonen und nur zum Lesen.
    /// </summary>
    Task<AddressSearchResult> SearchAsync(
        AddressSearchCriteria criteria,
        int skip,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Eine Adresse des Mandanten mit ihren Kontaktpersonen, auch wenn sie gelöscht ist; nur zum
    /// Lesen. Dokumente verweisen weiterhin auf gelöschte Adressen.
    /// </summary>
    Task<AddressEntry?> FindIncludingDeletedAsync(AddressEntryId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die Adressen des Mandanten mit diesen Ids in einer einzigen Abfrage, auch gelöschte; ohne
    /// ihre Kontaktpersonen und nur zum Lesen. Unbekannte Ids fehlen im Ergebnis, die Reihenfolge
    /// ist nicht bestimmt.
    /// </summary>
    Task<IReadOnlyList<AddressEntry>> ListByIdsIncludingDeletedAsync(
        IReadOnlyCollection<AddressEntryId> ids,
        CancellationToken cancellationToken = default);

    /// <summary>Die nächste freie Adressnummer: eins mehr als die höchste, auch unter den gelöschten.</summary>
    Task<int> NextNumberAsync(CancellationToken cancellationToken = default);
}
