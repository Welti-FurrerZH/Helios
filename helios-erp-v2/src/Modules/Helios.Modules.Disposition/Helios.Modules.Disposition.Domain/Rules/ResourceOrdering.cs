using System.Globalization;

namespace Helios.Modules.Disposition.Domain.Rules;

/// <summary>Was die Reihenfolge einer Ressource in der Tafel bestimmt (Entwurf Disposition 2.2).</summary>
/// <param name="Group">Gruppe 101 bis 106 (<see cref="BoardColors.ForResource"/>).</param>
/// <param name="IsPartnerDepartment">Ressource eines Partnerbereichs: steht nach den eigenen.</param>
/// <param name="Specification">Spezifikation der Funktion (Typ 1056); bei Fahrzeugen das erste Kriterium. Leer ohne.</param>
/// <param name="FunctionSortOrder">Reihenfolge der Hauptfunktion bzw. des Fahrzeugtyps; leer ohne Funktion.</param>
/// <param name="Points">Punkte der Hauptfunktion (Mitarbeiter); höhere zuerst.</param>
/// <param name="Number">Fahrzeug- bzw. Mitarbeiternummer.</param>
/// <param name="Name">Angezeigter Name.</param>
public sealed record ResourceSortKey(
    int Group,
    bool IsPartnerDepartment,
    int? Specification,
    int? FunctionSortOrder,
    int Points,
    int Number,
    string Name);

/// <summary>
/// Reihenfolge der Ressourcen (R-05; Original <c>usp_ORDE_Scheduling.sql:6640-6760</c>): nach Gruppe,
/// eigener Bereich vor Partnerbereich; Mitarbeiter nach Reihenfolge der Funktion, Punkten absteigend,
/// Name; Fahrzeuge nach Spezifikation, Reihenfolge der Funktion, Fahrzeugnummer. Wer keine Funktion
/// hat, fehlt im Original (innerer Verbund) und steht hier am Ende seiner Gruppe.
/// </summary>
public static class ResourceOrdering
{
    private static readonly CompareInfo Names = CultureInfo.GetCultureInfo("de-CH").CompareInfo;

    /// <summary>Vergleicher für <c>OrderBy</c> und <c>Sort</c>.</summary>
    public static IComparer<ResourceSortKey> Comparer { get; } = Comparer<ResourceSortKey>.Create(Compare);

    /// <summary>Vergleicht zwei Ressourcen: negativ, wenn <paramref name="first"/> vor <paramref name="second"/> steht.</summary>
    public static int Compare(ResourceSortKey? first, ResourceSortKey? second)
    {
        if (ReferenceEquals(first, second))
        {
            return 0;
        }

        if (first is null)
        {
            return -1;
        }

        if (second is null)
        {
            return 1;
        }

        var result = first.Group.CompareTo(second.Group);
        if (result != 0)
        {
            return result;
        }

        result = first.IsPartnerDepartment.CompareTo(second.IsPartnerDepartment);
        if (result != 0)
        {
            return result;
        }

        // Ohne Funktion ans Ende der Gruppe.
        result = (first.FunctionSortOrder is null).CompareTo(second.FunctionSortOrder is null);
        if (result != 0)
        {
            return result;
        }

        if (IsVehicleGroup(first.Group))
        {
            result = NullsLast(first.Specification, second.Specification);
            if (result != 0)
            {
                return result;
            }
        }

        result = NullsLast(first.FunctionSortOrder, second.FunctionSortOrder);
        if (result != 0)
        {
            return result;
        }

        if (IsVehicleGroup(first.Group))
        {
            result = first.Number.CompareTo(second.Number);
            if (result != 0)
            {
                return result;
            }
        }
        else
        {
            result = second.Points.CompareTo(first.Points);
            if (result != 0)
            {
                return result;
            }
        }

        result = Names.Compare(first.Name ?? string.Empty, second.Name ?? string.Empty, CompareOptions.IgnoreCase);
        return result != 0 ? result : first.Number.CompareTo(second.Number);
    }

    private static bool IsVehicleGroup(int group) => group is BoardColors.Vehicle or BoardColors.AgencyVehicle;

    private static int NullsLast(int? first, int? second) => (first, second) switch
    {
        (null, null) => 0,
        (null, _) => 1,
        (_, null) => -1,
        _ => first.GetValueOrDefault().CompareTo(second.GetValueOrDefault()),
    };
}
