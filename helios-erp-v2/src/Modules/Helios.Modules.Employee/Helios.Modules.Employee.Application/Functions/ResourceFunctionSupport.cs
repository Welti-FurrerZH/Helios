using FluentResults;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.Functions;

internal static class ResourceFunctionSupport
{
    public const string NameRequiredMessage = "Der Name der Funktion ist erforderlich.";
    public const string KindRequiredMessage = "Die Auswahl (Art der Funktion) ist erforderlich.";
    public const string SpecificationInvalidMessage = "Die Spezifikation ist ungültig.";
    public const string SortOrderRangeMessage = "Die Sortierung muss zwischen 0 und 99999 liegen.";

    public const int SortOrderMax = 99999;

    public const string SubstituteNotFoundRule = "employee.function.substitute_not_found";
    public const string SubstituteNotAFunctionRule = "employee.function.substitute_not_a_function";
    public const string UsedAsSubstituteRule = "employee.function.used_as_substitute";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Die Auswahlliste der Funktionen gehört zu jeder Maske, die eine Funktion zeigt (Mitarbeiter,
    /// Fahrzeug, Auftrag, Einsatzplanung). Sie verlangt deshalb kein Recht auf die Maske «Funktion»,
    /// nur eine Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Funktion wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError FunctionNotFound(Guid id) => new("Funktion", id);

    public static BusinessRuleError Rule(string rule, string message) =>
        BusinessRuleError.FromException(new BusinessRuleViolationException(rule, message));

    /// <summary>
    /// Verhindert zwei Funktionen derselben Art mit demselben Namen (ohne Rücksicht auf Gross-
    /// und Kleinschreibung). Das Altsystem prüfte das nicht; in den Auswahllisten von Mitarbeiter,
    /// Fahrzeug und Auftrag wären zwei gleich benannte Funktionen aber nicht zu unterscheiden.
    /// </summary>
    public static ConflictError? FindNameConflict(
        IReadOnlyList<ResourceFunction> functions,
        string? name,
        int kind,
        ResourceFunctionId? except)
    {
        var key = ResourceFunction.NormalizeNameKey(name);
        if (key.Length == 0)
        {
            return null;
        }

        var exists = functions.Any(function =>
            function.Kind == kind && function.NameKey == key && (except is null || function.Id != except.Value));

        return exists ? ConflictError.AlreadyExists("Funktion", ResourceFunction.NormalizeName(name)) : null;
    }

    /// <summary>
    /// Die Ersatzfunktion muss es geben und sie muss eine Funktion sein (Art 1): Über sie findet
    /// die Abrechnung den Dienstleistungsartikel. Das Altsystem bot in der Auswahl ebenfalls nur
    /// Funktionen der Art 1 an, prüfte den gespeicherten Wert aber nicht.
    /// </summary>
    public static BusinessRuleError? CheckSubstitute(IReadOnlyList<ResourceFunction> functions, Guid? substituteFunctionId)
    {
        if (substituteFunctionId is not { } id || id == Guid.Empty)
        {
            return null;
        }

        var substitute = functions.FirstOrDefault(function => function.Id.Value == id);
        if (substitute is null)
        {
            return Rule(SubstituteNotFoundRule, "Die gewählte Ersatzfunktion gibt es nicht (mehr).");
        }

        return substitute.Kind == ResourceFunctionKinds.Function
            ? null
            : Rule(SubstituteNotAFunctionRule, "Als Ersatzfunktion kann nur eine Funktion (Auswahl «Funktion») gewählt werden.");
    }

    /// <summary>Andere Funktionen, die diese als Ersatzfunktion führen.</summary>
    public static int CountUsesAsSubstitute(IReadOnlyList<ResourceFunction> functions, ResourceFunctionId id) =>
        functions.Count(function => function.Id != id && function.SubstituteFunctionId == id);

    public static ResourceFunctionId? ToId(Guid? value) =>
        value is { } id && id != Guid.Empty ? ResourceFunctionId.From(id) : null;

    /// <summary>
    /// Sagt, wo eine Funktion noch verwendet wird; <c>null</c>, wenn nirgends.
    /// </summary>
    /// <param name="vehicles">Fahrzeuge mit dieser Funktion als Fahrzeugtyp.</param>
    /// <param name="agencyVehicles">Agenturfahrzeuge mit dieser Funktion als Fahrzeugtyp.</param>
    /// <param name="agencyEmployees">Agenturmitarbeiter mit dieser Funktion als Fähigkeit.</param>
    /// <param name="staffMembers">Mitarbeiter mit dieser Funktion als Qualifikation.</param>
    public static ResourceFunctionUses? DescribeUses(int vehicles, int agencyVehicles, int agencyEmployees, int staffMembers)
    {
        var users = new List<string>();
        var screens = new List<string>();

        void Add(int count, string one, string many, string screen)
        {
            if (count <= 0)
            {
                return;
            }

            users.Add(count == 1 ? one : $"{count} {many}");
            screens.Add($"«{screen}»");
        }

        Add(vehicles, "einem Fahrzeug", "Fahrzeugen", "Fahrzeug");
        Add(agencyVehicles, "einem Agenturfahrzeug", "Agenturfahrzeugen", "Agenturfahrzeug");
        Add(agencyEmployees, "einem Agenturmitarbeiter (Fähigkeit)", "Agenturmitarbeitern (Fähigkeit)", "Agenturmitarbeiter");
        Add(staffMembers, "einem Mitarbeiter (Qualifikation)", "Mitarbeitern (Qualifikation)", "Mitarbeiter");

        if (users.Count == 0)
        {
            return null;
        }

        var where = screens.Count == 1 ? $"in der Maske {screens[0]}" : $"in den Masken {JoinWithAnd(screens)}";
        return new ResourceFunctionUses(JoinWithAnd(users), $"{where} eine andere Funktion zuweisen oder die Zuordnung entfernen");
    }

    /// <summary>Aufzählung im Satz: «a», «a und b», «a, b und c».</summary>
    private static string JoinWithAnd(IReadOnlyList<string> parts) =>
        parts.Count <= 1
            ? string.Concat(parts)
            : $"{string.Join(", ", parts.Take(parts.Count - 1))} und {parts[^1]}";
}

/// <summary>Wo eine Funktion noch verwendet wird, als Satzteile für die Meldung der Löschsperre.</summary>
/// <param name="Users">Wer auf die Funktion verweist, z. B. «2 Fahrzeugen und einem Agenturmitarbeiter (Fähigkeit)».</param>
/// <param name="Remedy">Was zuerst zu tun ist, z. B. «in der Maske «Fahrzeug» eine andere Funktion zuweisen oder die Zuordnung entfernen».</param>
internal sealed record ResourceFunctionUses(string Users, string Remedy);
