namespace Helios.Modules.Employee.Domain.Employees;

/// <summary>
/// Typen der Typenverwaltung, aus denen die Maske «Mitarbeiter» wählt. Gespeichert wird die Nummer
/// des Werts; das Modul kennt die Typenverwaltung nicht.
/// </summary>
public static class StaffTypeGroups
{
    /// <summary>
    /// Grund einer Absenz (<c>@intParentID = 1024</c>, z. B. Ferien, Militär, Krankheit, Unfall). Er
    /// enthält Angaben zur Gesundheit und ist nur für Administratoren sichtbar und änderbar.
    /// </summary>
    public const int LeaveReason = 1024;

    /// <summary>Art des Mitarbeiters (Altsystem: <c>usp_COMM_GetTypeMaster</c> mit <c>@intParentID = 1012</c>).</summary>
    public const int EmployeeType = 1012;

    /// <summary>Führerschein-Kategorien (<c>@intParentID = 1031</c>), dieselben wie beim Fahrzeug.</summary>
    public const int DriverLicense = 1031;

    /// <summary>Bewilligungen (<c>@intParentID = 1047</c>).</summary>
    public const int Allowance = 1047;
}

/// <summary>Art einer Zeile in <c>tblEmployeeLicense</c> (<c>intType</c>).</summary>
public static class StaffLicenseKinds
{
    /// <summary>Führerschein-Kategorie (Typ 1031).</summary>
    public const int DriverLicense = 1;

    /// <summary>Bewilligung (Typ 1047).</summary>
    public const int Allowance = 2;

    public static bool IsKnown(int kind) => kind is DriverLicense or Allowance;
}

/// <summary>
/// Wer die Angaben zur Person führt. Die Lohnbuchhaltung (Abacus) führt die Personalien und vergibt
/// die Personalnummer; nur bei Mitarbeitern des Typs 3 (im Altsystem «nicht aus Abacus») werden sie
/// in der Maske «Mitarbeiter» gepflegt.
/// </summary>
/// <remarks>
/// Altsystem, Context <c>Employee</c>: Die Bedingungen <c>Address.Readonly</c> und
/// <c>Address.Enabled</c> geben die Felder der Person nur frei, wenn der Typ des Mitarbeiters 3 ist;
/// <c>AddNewAddress.Enable</c> erlaubt eine neue Person nur bei Typ 3. Der Trigger
/// <c>utr_EMPL_InsUpdEmployeeAddress</c> vergibt die Nummer «for non Abacus employee».
/// </remarks>
public static class StaffPersonRules
{
    /// <summary>Typ des Mitarbeiters (Wert des Typs 1012), dessen Personalien hier gepflegt werden.</summary>
    public const int LocallyManagedEmployeeType = 3;

    /// <summary>Die Personalien dieses Typs kommen aus Abacus und sind hier schreibgeschützt.</summary>
    public static bool IsManagedInAbacus(int? employeeType) => employeeType != LocallyManagedEmployeeType;
}

/// <summary>Lohnart (Altsystem <c>tblEmployeeAddress.intSaleryTyp</c>, aus dem Lohntyp der Lohnbuchhaltung).</summary>
public static class StaffSalaryTypes
{
    /// <summary>Monatslohn (Lohntyp «M»).</summary>
    public const int Monthly = 1;

    /// <summary>Stundenlohn (Lohntyp «S»).</summary>
    public const int Hourly = 2;
}

/// <summary>
/// Heikle Angaben eines Mitarbeiters. Nur Administratoren sehen und ändern sie; allen anderen
/// liefert die Anwendung sie nicht.
/// </summary>
public sealed record StaffSensitiveData
{
    /// <summary>Ein Führungszeugnis liegt vor (Altsystem <c>tblEmployee.IsGoodConductCertificate</c>).</summary>
    public bool HasGoodConductCertificate { get; init; }

    /// <summary>Lohnart, siehe <see cref="StaffSalaryTypes"/>; <c>null</c> ohne.</summary>
    public int? SalaryType { get; init; }

    /// <summary>Feriensaldo in Tagen (Altsystem <c>decHolidayBalance</c>); <c>null</c> ohne.</summary>
    public decimal? HolidayBalance { get; init; }
}

/// <summary>Qualifikation eines Mitarbeiters: eine Funktion, Fähigkeit oder Beurteilung mit Punkten.</summary>
/// <param name="FunctionId">Id einer Funktion für Mitarbeiter (Art Funktion, Fähigkeit oder Beurteilung).</param>
/// <param name="Points">Punkte von 0 bis 10.</param>
public sealed record StaffQualificationData(Guid FunctionId, int Points);

/// <summary>
/// Alle Angaben eines Mitarbeiters, wie die Maske «Mitarbeiter» sie führt (Altsystem:
/// <c>tblEmployee</c>, <c>tblEmployeeAddress</c>, <c>tblEmployeeLicense</c>, <c>tblEmployeeDetail</c>).
/// Dient zum Anlegen und Ändern und als Abbild für die Anzeige.
/// </summary>
public sealed record StaffMemberData
{
    // ---- Mitarbeiter (tblEmployee) ---------------------------------------------

    /// <summary>Bereich, dem der Mitarbeiter gehört (Id eines Bereichs der Systemverwaltung).</summary>
    public Guid? DepartmentId { get; init; }

    /// <summary>Art des Mitarbeiters: Nummer eines Werts des Typs <see cref="StaffTypeGroups.EmployeeType"/>.</summary>
    public int? EmployeeType { get; init; }

    /// <summary>Nur aktive Mitarbeiter werden für neue Einsätze angeboten.</summary>
    public bool IsActive { get; init; } = true;

    // ---- Person (tblEmployeeAddress) -------------------------------------------

    /// <summary>
    /// Personalnummer (Feld «AbacusID»). Abacus vergibt sie; 0 heisst «noch keine». Nur bei einem
    /// Mitarbeiter, dessen Personalien hier gepflegt werden (<see cref="StaffPersonRules"/>), vergibt
    /// die Anwendung beim Anlegen mit 0 die nächste freie Nummer.
    /// </summary>
    public int PersonnelNumber { get; init; }

    /// <summary>Kennung des Stapels, mit dem die Person aus der Lohnbuchhaltung kam (Feld «Batch ID»).</summary>
    public string? BatchId { get; init; }

    /// <summary>Anrede (Id einer Anrede des Moduls Adressen).</summary>
    public Guid? SalutationId { get; init; }

    public string? Title { get; init; }

    /// <summary>Nachname (Feld «Name»).</summary>
    public string? LastName { get; init; }

    public string? FirstName { get; init; }

    /// <summary>Kurzbezeichnung der Anrede aus der Lohnbuchhaltung (Feld «Anrede» der Gruppe «Abacus»).</summary>
    public string? ShortName { get; init; }

    /// <summary>Sprache: «de», «fr», «it», «en» oder leer.</summary>
    public string? Language { get; init; }

    /// <summary>Adresszusatz (Feld «Zusatz»).</summary>
    public string? AddressSupplement { get; init; }

    public string? Street1 { get; init; }

    public string? Street2 { get; init; }

    public string? Street3 { get; init; }

    public string? Street4 { get; init; }

    public string? ZipCode { get; init; }

    public string? City { get; init; }

    /// <summary>Land (Id eines Landes des Moduls Adressen).</summary>
    public Guid? CountryId { get; init; }

    /// <summary>Telefon privat (Feld «Telefon P»).</summary>
    public string? PhonePrivate { get; init; }

    /// <summary>Telefon Geschäft (Feld «Telefon G»).</summary>
    public string? PhoneBusiness { get; init; }

    public string? Fax { get; init; }

    public string? Mobile { get; init; }

    public string? Email { get; init; }

    /// <summary>Bezeichnung der Stelle (Feld «Bezeichnung»).</summary>
    public string? Designation { get; init; }

    public DateOnly? DateOfBirth { get; init; }

    /// <summary>Eintrittsdatum.</summary>
    public DateOnly? DateOfJoining { get; init; }

    /// <summary>Austrittsdatum.</summary>
    public DateOnly? DateOfLeaving { get; init; }

    /// <summary>Bemerkungen, mehrzeilig, reiner Text.</summary>
    public string? Remarks { get; init; }

    // ---- Heikle Angaben --------------------------------------------------------

    /// <summary>
    /// Führungszeugnis, Lohnart und Feriensaldo. <c>null</c> heisst beim Lesen «nicht geliefert»
    /// (der Aufrufer ist kein Administrator) und beim Ändern «unverändert lassen».
    /// </summary>
    public StaffSensitiveData? Sensitive { get; init; }

    // ---- Unterlisten -----------------------------------------------------------

    /// <summary>Führerschein-Kategorien: Nummern von Werten des Typs <see cref="StaffTypeGroups.DriverLicense"/>.</summary>
    public IReadOnlyList<int> LicenseTypes { get; init; } = [];

    /// <summary>Bewilligungen: Nummern von Werten des Typs <see cref="StaffTypeGroups.Allowance"/>.</summary>
    public IReadOnlyList<int> AllowanceTypes { get; init; } = [];

    /// <summary>Funktionen, Fähigkeiten und Beurteilungen mit Punkten (Registerkarte «Qualifikation»).</summary>
    public IReadOnlyList<StaffQualificationData> Qualifications { get; init; } = [];
}
