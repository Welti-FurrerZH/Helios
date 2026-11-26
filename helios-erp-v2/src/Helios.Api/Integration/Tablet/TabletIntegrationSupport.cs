using FluentResults;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Application.Types;
using MediatR;

namespace Helios.Api.Integration.Tablet;

/// <summary>
/// Hilfen der Adapter der Schnittstelle zum Tablet: Ids und Schlüssel in Pakete zu höchstens 200
/// teilen (Vertrag K-6), Texte der Typen und Nummern der Bereiche gebündelt lesen. Keine Fachregel.
/// </summary>
internal static class TabletIntegrationSupport
{
    /// <summary>Obergrenze der Ids je Aufruf einer Zulieferung (Vertrag 2.1, K-6).</summary>
    public const int MaxIds = 200;

    /// <summary>Typ «Mengeneinheit» der Systemverwaltung.</summary>
    public const int UnitTypeGroup = 1072;

    /// <summary>Typ «Art des Mitarbeiters» der Systemverwaltung.</summary>
    public const int EmployeeTypeGroup = 1012;

    /// <summary>Sprache der Texte in den Dateien (Deutsch, wie das Original mit Sprache 2).</summary>
    public const string FileLanguage = "de";

    /// <summary>Jede nicht leere Id einmal, in der Reihenfolge der Anfrage, in Paketen zu höchstens 200.</summary>
    public static IEnumerable<Guid[]> Chunks(IEnumerable<Guid> ids) =>
        ids.Where(id => id != Guid.Empty).Distinct().Chunk(MaxIds);

    /// <summary>Jeder Wert einmal, in Paketen zu höchstens 200.</summary>
    public static List<T[]> Chunks<T>(IEnumerable<T>? values) => (values ?? []).Distinct().Chunk(MaxIds).ToList();

    /// <summary>
    /// Die Texte eines Typs nach Nummer, mit gelöschten Werten (alte Nummern bleiben beschriftet); ein
    /// nicht gelöschter Wert geht einem gelöschten mit derselben Nummer vor.
    /// </summary>
    public static async Task<Result<IReadOnlyDictionary<int, string>>> TypeTextsAsync(ISender sender, int groupKey, CancellationToken cancellationToken)
    {
        var values = await sender.Send(new ListTypeValues(groupKey, FileLanguage, TypeValueOrder.Number, IncludeDeleted: true), cancellationToken);
        if (values.IsFailed)
        {
            return Result.Fail<IReadOnlyDictionary<int, string>>(values.Errors);
        }

        var texts = new Dictionary<int, string>();
        foreach (var value in values.Value.OrderBy(value => value.IsDeleted))
        {
            texts.TryAdd(value.Number, value.Name);
        }

        return Result.Ok<IReadOnlyDictionary<int, string>>(texts);
    }

    /// <summary>Die Nummern aller Bereiche nach Id, auch gelöschter.</summary>
    public static async Task<Result<IReadOnlyDictionary<Guid, int>>> DepartmentNumbersAsync(ISender sender, CancellationToken cancellationToken)
    {
        var departments = await sender.Send(new ListDepartmentOptions(IncludeDeleted: true), cancellationToken);
        if (departments.IsFailed)
        {
            return Result.Fail<IReadOnlyDictionary<Guid, int>>(departments.Errors);
        }

        var numbers = new Dictionary<Guid, int>();
        foreach (var department in departments.Value.OrderBy(department => department.IsDeleted))
        {
            numbers.TryAdd(department.Id, department.Number);
        }

        return Result.Ok<IReadOnlyDictionary<Guid, int>>(numbers);
    }

    /// <summary>Die Nummer des Bereichs; leer ohne Bereich oder für einen unbekannten.</summary>
    public static int? NumberOf(IReadOnlyDictionary<Guid, int> numbers, Guid? departmentId) =>
        departmentId is { } id && numbers.TryGetValue(id, out var number) ? number : null;

    /// <summary>Der Text zu einer Nummer; leer für 0 oder eine unbekannte.</summary>
    public static string TextOf(IReadOnlyDictionary<int, string> texts, int? number) =>
        number is { } value && value != 0 && texts.TryGetValue(value, out var text) ? text : string.Empty;
}
