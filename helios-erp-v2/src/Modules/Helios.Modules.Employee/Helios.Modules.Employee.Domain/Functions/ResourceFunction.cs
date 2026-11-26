using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.Functions;

/// <summary>
/// Funktion einer Ressource (Altsystem: <c>tblEmpVehFunction</c>, Maske «Funktion»): Funktion,
/// Fähigkeit oder Beurteilung eines Mitarbeiters oder Typ eines Fahrzeugs.
/// </summary>
/// <remarks>
/// <para>
/// Mitarbeiter und Fahrzeuge tragen Funktionen; Auftragspositionen verlangen eine Anzahl je
/// Funktion, die Einsatzplanung teilt dazu passende Ressourcen ein und die Abrechnung findet über
/// die Funktion den Dienstleistungsartikel.
/// </para>
/// <para>
/// Im Altsystem liegt der Name als mehrsprachiger Text in <c>tblTextDetail</c>
/// (<c>intText1_tx_key</c>). Kein Dokument druckt ihn in der Sprache des Empfängers: Die
/// Auftragspapiere lesen ihn fest in Deutsch (<c>usp_ORDE_LL_InitOrderTask</c>,
/// <c>@intWorkLangID = 2</c>), Rechnungen drucken ihn nicht. Hier ist er ein einsprachiges Feld.
/// </para>
/// <para>
/// Art und Spezifikation sind Nummern von Werten der Typenverwaltung (Typen 1051 und 1056). Das
/// Modul kennt die Typenverwaltung nicht; es speichert nur die Nummer.
/// </para>
/// </remarks>
public sealed class ResourceFunction : AuditableEntity<ResourceFunctionId>
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 100;

    private ResourceFunction(ResourceFunctionId id)
        : base(id)
    {
        Name = string.Empty;
        NameKey = string.Empty;
        Description = string.Empty;
    }

    private ResourceFunction()
    {
        Name = string.Empty;
        NameKey = string.Empty;
        Description = string.Empty;
    }

    /// <summary>Name der Funktion (Feld «Funktion»), einzeilig. Nur bei migrierten Altdaten leer.</summary>
    public string Name { get; private set; }

    /// <summary>
    /// Name in Grossbuchstaben. Über ihn ist der Name innerhalb einer Art ohne Rücksicht auf
    /// Gross- und Kleinschreibung eindeutig (siehe <see cref="NormalizeNameKey"/>).
    /// </summary>
    public string NameKey { get; private set; }

    /// <summary>Beschreibung (Feld «Beschreibung»); darf leer sein.</summary>
    public string Description { get; private set; }

    /// <summary>
    /// Art der Funktion (Feld «Auswahl»): Nummer eines Werts des Typs 1051, siehe
    /// <see cref="ResourceFunctionKinds"/>. 0 (keine Art) gibt es nur bei migrierten Altdaten.
    /// </summary>
    public int Kind { get; private set; }

    /// <summary>
    /// Spezifikation (Feld «Spezifikation»): Nummer eines Werts des Typs 1056, siehe
    /// <see cref="ResourceFunctionSpecifications"/>; <c>null</c> ohne Spezifikation.
    /// </summary>
    public int? Specification { get; private set; }

    /// <summary>Reihenfolge innerhalb der Art (Feld «Sortierung»), aufsteigend.</summary>
    public int SortOrder { get; private set; }

    /// <summary>
    /// Nur aktive Funktionen werden für neue Zuordnungen angeboten und in der Verfügbarkeit
    /// gezählt. Bestehende Zuordnungen bleiben gültig.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Ersatzfunktion: die Funktion, als die diese Fähigkeit abgerechnet wird (Altsystem
    /// <c>intAltFunctionID</c>, gelesen von <c>usp_INVOv2_InitInvoiceMakeServiceItem</c>).
    /// </summary>
    public ResourceFunctionId? SubstituteFunctionId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblEmpVehFunction.intFunctionID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die Funktion gehört zu Fahrzeugen (Fahrzeugtyp), sonst zu Mitarbeitern.</summary>
    public bool IsForVehicles => ResourceFunctionKinds.IsForVehicles(Kind);

    public static ResourceFunction Create(
        ResourceFunctionId id,
        string? name,
        string? description,
        int kind,
        int? specification,
        int sortOrder,
        bool isActive,
        ResourceFunctionId? substituteFunctionId = null,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Funktion darf nicht leer sein.", nameof(id));
        }

        var function = new ResourceFunction(id) { LegacyId = legacyId };
        function.Change(name, description, kind, specification, sortOrder, isActive, substituteFunctionId);
        return function;
    }

    /// <summary>Ändert alle Angaben der Funktion.</summary>
    public void Change(
        string? name,
        string? description,
        int kind,
        int? specification,
        int sortOrder,
        bool isActive,
        ResourceFunctionId? substituteFunctionId)
    {
        // Erst alle Werte prüfen, dann zuweisen: Bei einem Fehler bleibt die Funktion unverändert.
        var newName = Limit(NormalizeName(name), NameMaxLength, "employee.function.name_too_long", "Der Name");
        var newDescription = Limit(
            NormalizeName(description), DescriptionMaxLength, "employee.function.description_too_long", "Die Beschreibung");

        if (kind < 0)
        {
            throw new BusinessRuleViolationException(
                "employee.function.kind_invalid", "Die Art der Funktion ist ungültig.");
        }

        if (specification is < 0)
        {
            throw new BusinessRuleViolationException(
                "employee.function.specification_invalid", "Die Spezifikation der Funktion ist ungültig.");
        }

        ResourceFunctionId? newSubstitute = substituteFunctionId is { IsEmpty: false } given ? given : null;
        if (newSubstitute is { } substitute && substitute == Id)
        {
            throw new BusinessRuleViolationException(
                "employee.function.substitute_is_self", "Eine Funktion kann nicht ihre eigene Ersatzfunktion sein.");
        }

        Name = newName;
        NameKey = NormalizeNameKey(newName);
        Description = newDescription;
        Kind = kind;

        // 0 heisst im Altsystem «keine Spezifikation».
        Specification = specification is 0 ? null : specification;
        SortOrder = sortOrder;
        IsActive = isActive;
        SubstituteFunctionId = newSubstitute;
    }

    /// <summary>
    /// Setzt die Ersatzfunktion allein. Die Datenübernahme braucht das, weil die Ersatzfunktion
    /// erst bekannt ist, wenn alle Funktionen angelegt sind.
    /// </summary>
    public void ChangeSubstitute(ResourceFunctionId? substituteFunctionId) =>
        Change(Name, Description, Kind, Specification, SortOrder, IsActive, substituteFunctionId);

    /// <summary>
    /// Bringt einen Text in die gespeicherte Form: ohne Leerraum am Rand, Zeilenumbrüche und
    /// mehrfacher Leerraum werden zu einem Leerzeichen.
    /// </summary>
    public static string NormalizeName(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Vergleichsschlüssel eines Namens: normalisiert und in Grossbuchstaben.</summary>
    public static string NormalizeNameKey(string? name) => NormalizeName(name).ToUpperInvariant();

    private static string Limit(string value, int maxLength, string rule, string fieldName)
    {
        if (value.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return value;
    }
}
