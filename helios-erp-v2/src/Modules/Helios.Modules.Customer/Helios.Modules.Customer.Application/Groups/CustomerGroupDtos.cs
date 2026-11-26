using Helios.Modules.Customer.Domain.Groups;

namespace Helios.Modules.Customer.Application.Groups;

/// <summary>Kundengruppe, wie die Maske «Kundengruppe» sie zeigt.</summary>
/// <param name="Name">Name der Gruppe.</param>
/// <param name="TypeNumber">Typ als Nummer, unverändert wie im Altsystem (<c>intType</c>); 0 = kein Typ.</param>
/// <param name="Grade">Priorität (kurzer Text; Listen und Planung ordnen nach ihm als Text).</param>
/// <param name="DepartmentId">Id des Bereichs der Systemverwaltung; leer = kein Bereich.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record CustomerGroupDto(
    Guid Id,
    string Name,
    int TypeNumber,
    string Grade,
    Guid? DepartmentId,
    uint Version);

/// <summary>Kundengruppe für die Auswahllisten anderer Masken (Kunde, Mitarbeiter-Team).</summary>
/// <param name="LegacyId">Schlüssel im Altsystem; damit ordnen Übernahmen anderer Masken ihre Verweise zu.</param>
public sealed record CustomerGroupOptionDto(
    Guid Id,
    string Name,
    int TypeNumber,
    string Grade,
    Guid? DepartmentId,
    int? LegacyId);

internal static class CustomerGroupMapping
{
    public static CustomerGroupDto ToDto(this CustomerGroup group) =>
        new(group.Id.Value, group.Name, group.TypeNumber, group.Grade, group.DepartmentId, group.Version);

    public static CustomerGroupOptionDto ToOption(this CustomerGroup group) =>
        new(group.Id.Value, group.Name, group.TypeNumber, group.Grade, group.DepartmentId, group.LegacyId);

    /// <summary>
    /// Reihenfolge wie im Altsystem: Priorität (als Text), dann Name (<c>usp_CUST_GetCustomerGroup</c>).
    /// </summary>
    public static IOrderedEnumerable<CustomerGroup> InListOrder(this IEnumerable<CustomerGroup> groups) =>
        groups
            .OrderBy(group => group.Grade, StringComparer.OrdinalIgnoreCase)
            .ThenBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(group => group.Id.Value);
}
