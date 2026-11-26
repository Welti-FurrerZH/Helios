namespace Helios.Modules.Employee.Domain.Functions;

/// <summary>
/// Nummern der Art einer Funktion (Feld «Auswahl», Altsystem <c>tblEmpVehFunction.intType</c>).
/// Die Texte dazu stehen im Typ 1051 «Ressourcen Funktionstyp» der Typenverwaltung; die Nummern
/// selbst sind fest, weil Einsatzplanung, Verfügbarkeit und Abrechnung nach ihnen unterscheiden
/// (Altsystem: <c>intType = 1</c> in <c>usp_EMPL_GetFunctionAvailable</c>, <c>intType = 4</c> in
/// <c>usp_VEHI_GetFunctionAvailable</c> und <c>usp_ORDE_Scheduling</c>).
/// </summary>
public static class ResourceFunctionKinds
{
    /// <summary>Typ der Typenverwaltung, aus dem die Maske die Art wählt.</summary>
    public const int TypeGroupKey = 1051;

    /// <summary>Funktion eines Mitarbeiters, z. B. Chauffeur oder Packer. Wird disponiert und verrechnet.</summary>
    public const int Function = 1;

    /// <summary>Fähigkeit eines Mitarbeiters. Für die Abrechnung kann sie auf eine Funktion verweisen (Ersatzfunktion).</summary>
    public const int Skill = 2;

    /// <summary>Beurteilung eines Mitarbeiters.</summary>
    public const int Assessment = 3;

    /// <summary>Fahrzeugtyp.</summary>
    public const int VehicleType = 4;

    /// <summary>Die Art gehört zu Fahrzeugen; alle anderen Arten gehören zu Mitarbeitern.</summary>
    public static bool IsForVehicles(int kind) => kind == VehicleType;
}

/// <summary>
/// Spezifikation einer Funktion (Altsystem <c>tblEmpVehFunction.intSpecification</c>), Typ 1056
/// «Ressourcen Funktionsspezifikationen» der Typenverwaltung. Die Einsatzplanung unterscheidet
/// nach diesen Nummern (z. B. <c>intSpecification = 3</c> in <c>usp_ORDE_Scheduling</c>).
/// </summary>
public static class ResourceFunctionSpecifications
{
    /// <summary>Typ der Typenverwaltung, aus dem die Maske die Spezifikation wählt.</summary>
    public const int TypeGroupKey = 1056;

    /// <summary>Allgemeine Funktion.</summary>
    public const int General = 1;

    /// <summary>Chauffeur.</summary>
    public const int Driver = 2;

    /// <summary>Zugfahrzeug.</summary>
    public const int TractorUnit = 3;

    /// <summary>Anhänger.</summary>
    public const int Trailer = 4;
}

/// <summary>Wem eine Funktion zugeordnet werden kann.</summary>
public enum ResourceFunctionTarget
{
    /// <summary>Mitarbeiter: Funktion, Fähigkeit oder Beurteilung.</summary>
    Employee = 1,

    /// <summary>Fahrzeug: Fahrzeugtyp.</summary>
    Vehicle = 2,
}
