using Helios.Modules.Employee.Domain.Functions;

namespace Helios.Modules.Employee.Application.Functions;

/// <summary>Funktion einer Ressource, wie die Maske «Funktion» sie zeigt.</summary>
/// <param name="Name">Name der Funktion.</param>
/// <param name="Description">Beschreibung; darf leer sein.</param>
/// <param name="Kind">Art: Nummer eines Werts des Typs 1051 (1 Funktion, 2 Fähigkeit, 3 Beurteilung, 4 Fahrzeugtyp).</param>
/// <param name="Specification">Spezifikation: Nummer eines Werts des Typs 1056; <c>null</c> ohne.</param>
/// <param name="SortOrder">Reihenfolge innerhalb der Art.</param>
/// <param name="IsActive">Nur aktive Funktionen werden für neue Zuordnungen angeboten.</param>
/// <param name="SubstituteFunctionId">Ersatzfunktion für die Abrechnung; <c>null</c> ohne.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record ResourceFunctionDto(
    Guid Id,
    string Name,
    string Description,
    int Kind,
    int? Specification,
    int SortOrder,
    bool IsActive,
    Guid? SubstituteFunctionId,
    uint Version);

/// <summary>Eintrag der Auswahlliste «Funktion» für andere Masken (Mitarbeiter, Fahrzeug, Auftrag, Einsatzplanung).</summary>
/// <param name="Kind">Art: 1 Funktion, 2 Fähigkeit, 3 Beurteilung, 4 Fahrzeugtyp.</param>
/// <param name="Specification">Spezifikation (Typ 1056), z. B. 2 Chauffeur, 3 Zugfahrzeug, 4 Anhänger; <c>null</c> ohne.</param>
/// <param name="IsForVehicles">Die Funktion gehört zu Fahrzeugen, sonst zu Mitarbeitern.</param>
/// <param name="IsActive">Nicht aktive Funktionen erscheinen nur, wenn sie verlangt sind.</param>
/// <param name="SubstituteFunctionId">Funktion, als die diese Fähigkeit abgerechnet wird; <c>null</c> ohne.</param>
public sealed record ResourceFunctionOptionDto(
    Guid Id,
    string Name,
    int Kind,
    int? Specification,
    int SortOrder,
    bool IsForVehicles,
    bool IsActive,
    Guid? SubstituteFunctionId);

internal static class ResourceFunctionMapping
{
    public static ResourceFunctionDto ToDto(this ResourceFunction function) =>
        new(
            function.Id.Value,
            function.Name,
            function.Description,
            function.Kind,
            function.Specification,
            function.SortOrder,
            function.IsActive,
            function.SubstituteFunctionId?.Value,
            function.Version);

    public static ResourceFunctionOptionDto ToOption(this ResourceFunction function) =>
        new(
            function.Id.Value,
            function.Name,
            function.Kind,
            function.Specification,
            function.SortOrder,
            function.IsForVehicles,
            function.IsActive,
            function.SubstituteFunctionId?.Value);

    /// <summary>Reihenfolge wie im Altsystem: nach Art, dann nach Sortierung; bei Gleichstand nach Name.</summary>
    public static IEnumerable<ResourceFunction> InDisplayOrder(this IEnumerable<ResourceFunction> functions) =>
        functions
            .OrderBy(function => function.Kind)
            .ThenBy(function => function.SortOrder)
            .ThenBy(function => function.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(function => function.Id.Value);
}
