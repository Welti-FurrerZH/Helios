namespace Helios.Shared.Application.Models;

/// <summary>
/// Basis für paginierte Abfragen. Seiten- und Sortierparameter werden bei der
/// Zuweisung automatisch auf gültige Werte begrenzt, damit ungeprüfte
/// Client-Eingaben keine Vollscans auslösen können.
/// </summary>
public record PagedQuery
{
    /// <summary>Standard-Seitengrösse.</summary>
    public const int DefaultPageSize = 25;

    /// <summary>Maximal zulässige Seitengrösse.</summary>
    public const int MaxPageSize = 200;

    private readonly int _page = 1;
    private readonly int _pageSize = DefaultPageSize;

    /// <summary>Die angeforderte Seite (1-basiert, mindestens 1).</summary>
    public int Page
    {
        get => _page;
        init => _page = value < 1 ? 1 : value;
    }

    /// <summary>Die Seitengrösse (1 bis <see cref="MaxPageSize"/>).</summary>
    public int PageSize
    {
        get => _pageSize;
        init => _pageSize = value < 1 ? DefaultPageSize : Math.Min(value, MaxPageSize);
    }

    /// <summary>Optionales Sortierfeld.</summary>
    public string? SortBy { get; init; }

    /// <summary>Sortierrichtung (Standard: aufsteigend).</summary>
    public SortDirection SortDirection { get; init; } = SortDirection.Asc;

    /// <summary>Optionaler Freitext-Suchbegriff.</summary>
    public string? SearchTerm { get; init; }

    /// <summary>Anzahl der zu überspringenden Datensätze.</summary>
    public int Skip => (Page - 1) * PageSize;

    /// <summary>Anzahl der zu lesenden Datensätze.</summary>
    public int Take => PageSize;

    /// <summary>Gibt an, ob ein Suchbegriff gesetzt ist.</summary>
    public bool HasSearchTerm => !string.IsNullOrWhiteSpace(SearchTerm);

    /// <summary>Gibt an, ob absteigend sortiert werden soll.</summary>
    public bool IsDescending => SortDirection == SortDirection.Desc;

    /// <summary>Der getrimmte Suchbegriff oder <c>null</c>.</summary>
    public string? NormalizedSearchTerm =>
        string.IsNullOrWhiteSpace(SearchTerm) ? null : SearchTerm.Trim();
}
