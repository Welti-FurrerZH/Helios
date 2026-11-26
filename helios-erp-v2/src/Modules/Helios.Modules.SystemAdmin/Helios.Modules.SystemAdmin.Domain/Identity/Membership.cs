using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Identity;

/// <summary>
/// Zuordnung eines Benutzers zu einer Firma («Firmenbenutzer»): mit welcher Rolle und in
/// welchem Bereich er dort arbeitet, ob er Administrator ist und auf welchen Druckern er druckt.
/// </summary>
/// <remarks>
/// Altsystem: <c>tblUserCompany</c>. Wie dort hat ein Benutzer je Firma genau eine Rolle.
/// Das Altsystem verhinderte eine zweite Zuordnung nicht; sie machte die Anmeldung dann
/// unmöglich. Hier ist die zweite Zuordnung ausgeschlossen. Damit gilt wie dort: eine Rolle
/// und ein Bereich je Benutzer und Firma.
/// </remarks>
public sealed class Membership : AuditableEntity<MembershipId>
{
    /// <summary>Höchstlänge eines Druckernamens (Altsystem: <c>nvarchar(100)</c>).</summary>
    public const int PrinterMaxLength = 100;

    private Membership(MembershipId id)
        : base(id)
    {
        Printer1 = string.Empty;
        Printer2 = string.Empty;
        Printer3 = string.Empty;
    }

    private Membership()
    {
        Printer1 = string.Empty;
        Printer2 = string.Empty;
        Printer3 = string.Empty;
    }

    public UserId UserId { get; private set; }

    public RoleId RoleId { get; private set; }

    /// <summary>
    /// Bereich, in dem der Benutzer in dieser Firma arbeitet (<c>tblUserCompany.intCompDepID</c>).
    /// Leer, wenn keiner eingetragen ist: Zeilen des Altsystems haben nicht immer einen oder
    /// verweisen auf einen gelöschten Bereich. Die Anmeldung bleibt dann möglich; die Sitzung
    /// hat keinen Bereich.
    /// </summary>
    public DepartmentId? DepartmentId { get; private set; }

    /// <summary>
    /// Kennzeichen «Administrator». Schaltet einzelne Funktionen frei, ersetzt aber wie im
    /// Altsystem nicht die Rechte der Rolle.
    /// </summary>
    public bool IsAdministrator { get; private set; }

    /// <summary>
    /// «1. Drucker» des Benutzers in dieser Firma (<c>strPrinter1</c>). Leer bedeutet: es gilt
    /// der Drucker der Firma. Das Altsystem ersetzte damit bei der Anmeldung den Drucker für
    /// rotes Papier der Firma (<c>xsp_Authenticate</c>); denselben Rückgriff macht hier die Sitzung.
    /// </summary>
    public string Printer1 { get; private set; }

    /// <summary>«2. Drucker» (<c>strPrinter2</c>); im Altsystem der Drucker für blaues Papier. Leer = Drucker der Firma.</summary>
    public string Printer2 { get; private set; }

    /// <summary>«3. Drucker» (<c>strPrinter3</c>); im Altsystem der Rechnungsdrucker. Leer = Drucker der Firma.</summary>
    public string Printer3 { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblUserCompany.intUserCompanyID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static Membership Create(
        MembershipId id,
        UserId userId,
        RoleId roleId,
        bool isAdministrator,
        int? legacyId = null,
        string? printer1 = null,
        string? printer2 = null,
        string? printer3 = null,
        DepartmentId? departmentId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Zuordnung darf nicht leer sein.", nameof(id));
        }

        if (userId.IsEmpty)
        {
            throw new ArgumentException("Der Benutzer der Zuordnung fehlt.", nameof(userId));
        }

        var department = CheckDepartment(departmentId);

        var membership = new Membership(id) { UserId = userId, LegacyId = legacyId };
        membership.Change(roleId, isAdministrator, printer1, printer2, printer3);
        membership.DepartmentId = department;
        return membership;
    }

    /// <summary>Ändert Rolle und Kennzeichen «Administrator»; Bereich und Drucker bleiben, wie sie sind.</summary>
    public void Change(RoleId roleId, bool isAdministrator)
    {
        if (roleId.IsEmpty)
        {
            throw new ArgumentException("Die Rolle der Zuordnung fehlt.", nameof(roleId));
        }

        RoleId = roleId;
        IsAdministrator = isAdministrator;
    }

    /// <summary>
    /// Ändert Rolle, Kennzeichen «Administrator» und Drucker; der Bereich bleibt, wie er ist
    /// (siehe <see cref="ChangeDepartment"/>). Ist eine Angabe unzulässig, bleibt die Zuordnung
    /// unverändert.
    /// </summary>
    public void Change(RoleId roleId, bool isAdministrator, string? printer1, string? printer2, string? printer3)
    {
        if (roleId.IsEmpty)
        {
            throw new ArgumentException("Die Rolle der Zuordnung fehlt.", nameof(roleId));
        }

        var printers = CheckPrinters(printer1, printer2, printer3);

        RoleId = roleId;
        IsAdministrator = isAdministrator;
        (Printer1, Printer2, Printer3) = printers;
    }

    /// <summary>
    /// Setzt den Bereich oder entfernt ihn (<c>null</c>). Ob es den Bereich in der Firma gibt,
    /// prüft der Anwendungsfall; die Datenbank sichert es mit einem Fremdschlüssel.
    /// </summary>
    public void ChangeDepartment(DepartmentId? departmentId)
    {
        DepartmentId = CheckDepartment(departmentId);
    }

    /// <summary>
    /// Setzt die drei Drucker. Leerraum am Rand entfällt; ein leerer Wert bedeutet «Drucker
    /// der Firma». Ist ein Name zu lang, bleibt keiner der drei geändert.
    /// </summary>
    public void ChangePrinters(string? printer1, string? printer2, string? printer3)
    {
        (Printer1, Printer2, Printer3) = CheckPrinters(printer1, printer2, printer3);
    }

    /// <summary>Eine leere Id ist kein Bereich; «kein Bereich» wird als <c>null</c> angegeben.</summary>
    private static DepartmentId? CheckDepartment(DepartmentId? departmentId) =>
        departmentId is { IsEmpty: true }
            ? throw new ArgumentException("Die Id des Bereichs darf nicht leer sein; ohne Bereich ist sie null.", nameof(departmentId))
            : departmentId;

    private static (string Printer1, string Printer2, string Printer3) CheckPrinters(
        string? printer1,
        string? printer2,
        string? printer3) =>
        (
            Text.Limit(printer1, PrinterMaxLength, "systemadmin.membership.printer1_too_long", "Der Name des 1. Druckers"),
            Text.Limit(printer2, PrinterMaxLength, "systemadmin.membership.printer2_too_long", "Der Name des 2. Druckers"),
            Text.Limit(printer3, PrinterMaxLength, "systemadmin.membership.printer3_too_long", "Der Name des 3. Druckers"));
}
