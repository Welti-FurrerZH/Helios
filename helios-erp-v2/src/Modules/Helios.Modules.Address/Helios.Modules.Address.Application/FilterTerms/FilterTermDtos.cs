using Helios.Modules.Address.Domain.FilterTerms;

namespace Helios.Modules.Address.Application.FilterTerms;

/// <summary>Filterbegriff, wie die Maske «Adressen Filterbegriffe» ihn zeigt.</summary>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record FilterTermDto(Guid Id, string Name, uint Version);

/// <summary>Gruppe mit ihren nicht gelöschten Begriffen, sortiert nach dem Text.</summary>
/// <param name="Number">Feste Nummer der Gruppe: 1 = «Kategorie», 2 = «Branche» der Adresse.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record FilterTermGroupDto(
    Guid Id,
    int Number,
    string Name,
    uint Version,
    IReadOnlyList<FilterTermDto> Terms);

/// <summary>Filterbegriff für die Auswahl in anderen Masken.</summary>
/// <param name="Id">Diese Id speichert die Adresse, die den Begriff trägt.</param>
/// <param name="LegacyId">
/// Schlüssel im Altsystem; damit ordnet die Übernahme der Adressen die alten Verweise zu
/// (<c>tblAddress.strCategory</c> und <c>strLineOfBusiness</c> in der Form <c>;12;34;</c>).
/// </param>
/// <param name="IsDeleted">
/// Der Begriff ist gelöscht. Er erscheint nur, wenn gelöschte Begriffe ausdrücklich verlangt
/// sind, und dient dann dazu, ihn an einer Adresse noch anzuzeigen.
/// </param>
public sealed record FilterTermOptionDto(Guid Id, int? LegacyId, string Name, bool IsDeleted);

/// <summary>Gruppe mit ihren Begriffen für die Auswahl in anderen Masken.</summary>
/// <param name="Number">
/// Feste Nummer der Gruppe (<see cref="FilterTermGroup.CategoryNumber"/>,
/// <see cref="FilterTermGroup.LineOfBusinessNumber"/>).
/// </param>
/// <param name="IsDeleted">Die Gruppe ist gelöscht; erscheint nur, wenn Gelöschtes verlangt ist.</param>
/// <param name="Terms">Die Begriffe, sortiert nach dem Text.</param>
public sealed record FilterTermGroupOptionDto(
    Guid Id,
    int Number,
    string Name,
    bool IsDeleted,
    IReadOnlyList<FilterTermOptionDto> Terms);

internal static class FilterTermMapping
{
    public static FilterTermGroupDto ToDto(this FilterTermGroup group) =>
        new(
            group.Id.Value,
            group.Number,
            group.Name,
            group.Version,
            Sorted(group.ActiveTerms)
                .Select(term => new FilterTermDto(term.Id.Value, term.Name, term.Version))
                .ToList());

    public static FilterTermGroupOptionDto ToOptionDto(this FilterTermGroup group, bool includeDeleted) =>
        new(
            group.Id.Value,
            group.Number,
            group.Name,
            group.IsDeleted,
            Sorted(includeDeleted ? group.Terms : group.ActiveTerms)
                // In einer gelöschten Gruppe steht kein Begriff mehr zur Auswahl.
                .Select(term => new FilterTermOptionDto(term.Id.Value, term.LegacyId, term.Name, term.IsDeleted || group.IsDeleted))
                .ToList());

    /// <summary>Nach dem Text wie im Altsystem (<c>usp_SYST_GetTextFilter</c>: <c>ORDER BY strText</c>).</summary>
    private static IOrderedEnumerable<FilterTerm> Sorted(IEnumerable<FilterTerm> terms) =>
        terms
            .OrderBy(term => term.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(term => term.CreatedAt)
            .ThenBy(term => term.Id.Value);
}
