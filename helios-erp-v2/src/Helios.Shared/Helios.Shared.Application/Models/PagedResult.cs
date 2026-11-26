namespace Helios.Shared.Application.Models;

/// <summary>
/// Ergebnis einer paginierten Abfrage.
/// </summary>
/// <typeparam name="T">Typ der Listenelemente.</typeparam>
public sealed record PagedResult<T>
{
    private PagedResult(IReadOnlyList<T> items, int page, int pageSize, int totalCount)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }

    /// <summary>Die Elemente der aktuellen Seite.</summary>
    public IReadOnlyList<T> Items { get; }

    /// <summary>Die aktuelle Seitennummer (1-basiert).</summary>
    public int Page { get; }

    /// <summary>Die Seitengrösse.</summary>
    public int PageSize { get; }

    /// <summary>Gesamtzahl aller Treffer über alle Seiten.</summary>
    public int TotalCount { get; }

    /// <summary>Gesamtzahl der Seiten (mindestens 0).</summary>
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    /// <summary>Gibt an, ob eine weitere Seite existiert.</summary>
    public bool HasNextPage => Page < TotalPages;

    /// <summary>Gibt an, ob eine vorherige Seite existiert.</summary>
    public bool HasPreviousPage => Page > 1 && TotalPages > 0;

    /// <summary>Gibt an, ob die Seite keine Elemente enthält.</summary>
    public bool IsEmpty => Items.Count == 0;

    /// <summary>Erzeugt ein paginiertes Ergebnis.</summary>
    /// <param name="items">Die Elemente der Seite.</param>
    /// <param name="page">Die Seitennummer (1-basiert, wird auf mindestens 1 angehoben).</param>
    /// <param name="pageSize">Die Seitengrösse (wird auf mindestens 1 angehoben).</param>
    /// <param name="totalCount">Gesamtzahl aller Treffer (wird auf mindestens 0 angehoben).</param>
    /// <returns>Das paginierte Ergebnis.</returns>
    public static PagedResult<T> Create(IReadOnlyList<T> items, int page, int pageSize, int totalCount)
    {
        ArgumentNullException.ThrowIfNull(items);

        return new PagedResult<T>(
            items,
            Math.Max(1, page),
            Math.Max(1, pageSize),
            Math.Max(0, totalCount));
    }

    /// <summary>Erzeugt ein leeres Ergebnis.</summary>
    /// <param name="page">Die Seitennummer.</param>
    /// <param name="pageSize">Die Seitengrösse.</param>
    /// <returns>Das leere Ergebnis.</returns>
    public static PagedResult<T> Empty(int page = 1, int pageSize = PagedQuery.DefaultPageSize) =>
        new([], Math.Max(1, page), Math.Max(1, pageSize), 0);

    /// <summary>Projiziert die Elemente auf einen anderen Typ.</summary>
    /// <typeparam name="TTarget">Zieltyp der Projektion.</typeparam>
    /// <param name="selector">Die Projektionsfunktion.</param>
    /// <returns>Das projizierte Ergebnis mit identischen Paginierungsdaten.</returns>
    public PagedResult<TTarget> Map<TTarget>(Func<T, TTarget> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        return PagedResult<TTarget>.Create(
            [.. Items.Select(selector)],
            Page,
            PageSize,
            TotalCount);
    }
}
