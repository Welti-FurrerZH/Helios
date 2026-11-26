using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Customer.Domain.Groups;

/// <summary>
/// Kundengruppe der Stammdaten (Altsystem: <c>tblCustomerGroup</c>, Maske «Kundengruppe»).
/// </summary>
/// <remarks>
/// <para>
/// Ein Kunde verweist auf höchstens eine Gruppe (<c>tblCustomer.intCustomerGroupID</c>), ebenso
/// ein Mitarbeiter-Team (<c>tblEmployeeTeam.intCustomerGroupID</c>). Disposition und Planung des
/// Altsystems ordnen Aufträge zuerst nach der Priorität der Gruppe des Kunden
/// (<c>usp_ORDE_Planning</c>: <c>ORDER BY strGroupGrade, intPriority, intOrderNo</c>) und zeigen
/// sie in ihren Listen (<c>usp_ORDE_Scheduling</c>, <c>usp_DASH_InitDashboard</c>).
/// </para>
/// <para>
/// Im Altsystem liegt der Name als mehrsprachiger Text in <c>tblTextDetail</c>
/// (<c>intText1_tx_Key</c>). Hier ist er ein einsprachiges Feld der Gruppe.
/// </para>
/// </remarks>
public sealed class CustomerGroup : AuditableEntity<CustomerGroupId>
{
    public const int NameMaxLength = 200;

    /// <summary>Länge der Priorität wie im Altsystem (<c>strGroupGrade varchar(5)</c>).</summary>
    public const int GradeMaxLength = 5;

    /// <summary>Typnummer einer Gruppe ohne Typ (das Altsystem liest ein leeres <c>intType</c> als 0).</summary>
    public const int NoType = 0;

    private CustomerGroup(CustomerGroupId id)
        : base(id)
    {
        Name = string.Empty;
        NameKey = string.Empty;
        Grade = string.Empty;
    }

    private CustomerGroup()
    {
        Name = string.Empty;
        NameKey = string.Empty;
        Grade = string.Empty;
    }

    /// <summary>Name der Gruppe, einzeilig. Nur bei migrierten Altdaten leer.</summary>
    public string Name { get; private set; }

    /// <summary>
    /// Name in Grossbuchstaben. Über ihn ist der Name ohne Rücksicht auf Gross- und
    /// Kleinschreibung eindeutig (siehe <see cref="NormalizeNameKey"/>).
    /// </summary>
    public string NameKey { get; private set; }

    /// <summary>
    /// Typ der Gruppe als Nummer, unverändert wie im Altsystem (<c>intType</c>);
    /// <see cref="NoType"/> bedeutet «kein Typ».
    /// </summary>
    /// <remarks>
    /// Zu welchem Typ der Maske «Typen» die Nummer gehört, ist offen: Die Maske des Altsystems
    /// lädt eine Typ-Gruppe 1, die es nicht gibt, das Feld ist dort gesperrt, und keine Prozedur
    /// liest die Spalte. Die Nummer wird deshalb nur aufbewahrt.
    /// </remarks>
    public int TypeNumber { get; private set; }

    /// <summary>
    /// Priorität der Gruppe (Feld «Priorität», Altsystem: <c>strGroupGrade</c>). Ein kurzer Text;
    /// Listen und die Planung ordnen nach ihm als Text, nicht als Zahl. Darf leer sein.
    /// </summary>
    public string Grade { get; private set; }

    /// <summary>
    /// Bereich, dem die Gruppe zugeordnet ist (Feld «Abteilung», Altsystem: <c>intCompDepID</c>):
    /// die Id eines Bereichs der Systemverwaltung. Ohne Angabe gehört die Gruppe zu keinem Bereich.
    /// </summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblCustomerGroup.intCustomerGroupID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static CustomerGroup Create(
        CustomerGroupId id,
        string? name,
        int typeNumber,
        string? grade,
        Guid? departmentId,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Kundengruppe darf nicht leer sein.", nameof(id));
        }

        var group = new CustomerGroup(id) { LegacyId = legacyId };
        group.Change(name, typeNumber, grade, departmentId);
        return group;
    }

    /// <summary>Ändert alle Angaben der Gruppe.</summary>
    public void Change(string? name, int typeNumber, string? grade, Guid? departmentId)
    {
        // Erst alle Werte prüfen, dann zuweisen: Bei einem Fehler bleibt die Gruppe unverändert.
        if (typeNumber < 0)
        {
            throw new BusinessRuleViolationException(
                "customer.group.type_negative",
                "Der Typ der Kundengruppe darf nicht negativ sein.");
        }

        if (departmentId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                "customer.group.department_empty",
                "Der Bereich der Kundengruppe ist keine gültige Id.");
        }

        var newName = Limit(NormalizeName(name), NameMaxLength, "customer.group.name_too_long", "Der Name");
        var newGrade = Limit((grade ?? string.Empty).Trim(), GradeMaxLength, "customer.group.grade_too_long", "Die Priorität");

        Name = newName;
        NameKey = NormalizeNameKey(newName);
        TypeNumber = typeNumber;
        Grade = newGrade;
        DepartmentId = departmentId;
    }

    /// <summary>
    /// Bringt einen Namen in die gespeicherte Form: ohne Leerraum am Rand, Zeilenumbrüche und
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
