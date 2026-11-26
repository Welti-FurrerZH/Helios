using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.Employees;

/// <summary>
/// Mitarbeiter (Altsystem: <c>tblEmployee</c> mit den Angaben zur Person aus
/// <c>tblEmployeeAddress</c>, Maske «Mitarbeiter», Context <c>Employee</c>) mit seinen
/// Führerscheinen und Bewilligungen (<c>tblEmployeeLicense</c>) und seinen Qualifikationen
/// (<c>tblEmployeeDetail</c>).
/// </summary>
/// <remarks>
/// <para>
/// Die Entität heisst <c>StaffMember</c>, weil <c>Employee</c> der Namensraum des Moduls ist.
/// </para>
/// <para>
/// Mitarbeiter sind neben den Fahrzeugen die Ressourcen der Einsatzplanung: Aufträge verlangen
/// Mitarbeiter mit einer Funktion, die Planung teilt sie ein und prüft Absenzen
/// (<see cref="StaffLeave"/>) und Führerscheine.
/// </para>
/// <para>
/// Das Altsystem führte die Person in einer eigenen Tabelle (<c>tblEmployeeAddress</c>), die aus
/// der Lohnbuchhaltung gefüllt wurde, und verknüpfte sie über <c>intEmpAddrID</c>. Hier gehören
/// die Angaben zur Person zum Mitarbeiter selbst.
/// </para>
/// <para>
/// Nicht geführt wird das Bild (<c>picEmployee</c>; Dateien führt die Dokumentenablage).
/// </para>
/// <para>
/// Heikle Angaben (Führungszeugnis <c>IsGoodConductCertificate</c>, Lohnart <c>intSaleryTyp</c>,
/// Feriensaldo <c>decHolidayBalance</c>) sehen und ändern nur Administratoren
/// (<see cref="StaffSensitiveData"/>). Ebenso ändert nur ein Administrator das Kennzeichen «Aktiv»
/// und die Personalnummer (Altsystem: Aktion <c>Init</c>, <c>SetIsActivEnabled</c> und
/// <c>SetAbacusIDReadonly</c>).
/// </para>
/// <para>
/// Die Personalien führt die Lohnbuchhaltung (Abacus). Sie sind hier nur bei Mitarbeitern des Typs
/// <see cref="StaffPersonRules.LocallyManagedEmployeeType"/> änderbar, sonst schreibgeschützt
/// (<see cref="ChangeByUser"/>). Immer änderbar bleiben wie im Altsystem Mobilnummer, Bezeichnung
/// und Bemerkungen.
/// </para>
/// </remarks>
public sealed class StaffMember : AuditableEntity<StaffMemberId>
{
    /// <summary>Länge der einzeiligen Texte (Altsystem: <c>nvarchar(255)</c>).</summary>
    public const int TextMaxLength = 255;

    public const int ZipCodeMaxLength = 20;
    public const int PhoneMaxLength = 50;
    public const int DesignationMaxLength = 500;
    public const int RemarksMaxLength = 20000;
    public const int LanguageMaxLength = 2;

    /// <summary>Grösster Betrag des Feriensaldos (Altsystem: <c>decimal(14,4)</c>).</summary>
    public const decimal HolidayBalanceMax = 9_999_999_999.9999m;

    /// <summary>Nachkommastellen des Feriensaldos.</summary>
    public const int HolidayBalanceScale = 4;

    /// <summary>«Aktiv» bei einem neuen Mitarbeiter, wenn ihn kein Administrator anlegt.</summary>
    public const bool IsActiveDefault = true;

    public const string ActiveAdministratorOnlyRule = "employee.staff_member.active_administrator_only";
    public const string PersonnelNumberAdministratorOnlyRule = "employee.staff_member.personnel_number_administrator_only";
    public const string PersonManagedInAbacusRule = "employee.staff_member.person_managed_in_abacus";

    /// <summary>Sprachen, in denen ein Mitarbeiter angeschrieben wird.</summary>
    public static readonly IReadOnlyList<string> Languages = ["de", "fr", "it", "en"];

    private static readonly IReadOnlyList<int> NoTypes = [];
    private static readonly IReadOnlyList<StaffQualificationData> NoQualifications = [];

    private readonly List<StaffLicense> _licenses = [];
    private readonly List<StaffQualification> _qualifications = [];

    private StaffMember(StaffMemberId id)
        : base(id)
    {
    }

    private StaffMember()
    {
    }

    // ---- Mitarbeiter -------------------------------------------------------------

    /// <summary>Bereich (Id eines Bereichs der Systemverwaltung); <c>null</c> ohne.</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Nummer eines Werts des Typs <see cref="StaffTypeGroups.EmployeeType"/>; <c>null</c> ohne.</summary>
    public int? EmployeeType { get; private set; }

    public bool IsActive { get; private set; }

    // ---- Person ------------------------------------------------------------------

    /// <summary>
    /// Personalnummer (Altsystem <c>intAbacusID</c>). Unter den nicht gelöschten Mitarbeitern
    /// eindeutig, ausser 0 (keine Nummer, nur bei migrierten Altdaten).
    /// </summary>
    public int PersonnelNumber { get; private set; }

    public string BatchId { get; private set; } = string.Empty;

    /// <summary>Anrede (Id einer Anrede des Moduls Adressen); <c>null</c> ohne.</summary>
    public Guid? SalutationId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>Nachname. Nur bei migrierten Altdaten leer.</summary>
    public string LastName { get; private set; } = string.Empty;

    public string FirstName { get; private set; } = string.Empty;

    public string ShortName { get; private set; } = string.Empty;

    /// <summary>Sprache: einer der Codes in <see cref="Languages"/> oder leer.</summary>
    public string Language { get; private set; } = string.Empty;

    public string AddressSupplement { get; private set; } = string.Empty;

    public string Street1 { get; private set; } = string.Empty;

    public string Street2 { get; private set; } = string.Empty;

    public string Street3 { get; private set; } = string.Empty;

    public string Street4 { get; private set; } = string.Empty;

    public string ZipCode { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    /// <summary>Land (Id eines Landes des Moduls Adressen); <c>null</c> ohne.</summary>
    public Guid? CountryId { get; private set; }

    public string PhonePrivate { get; private set; } = string.Empty;

    public string PhoneBusiness { get; private set; } = string.Empty;

    public string Fax { get; private set; } = string.Empty;

    public string Mobile { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string Designation { get; private set; } = string.Empty;

    public DateOnly? DateOfBirth { get; private set; }

    public DateOnly? DateOfJoining { get; private set; }

    public DateOnly? DateOfLeaving { get; private set; }

    /// <summary>Bemerkungen als reiner Text (im Altsystem formatierter Text, RTF).</summary>
    public string Remarks { get; private set; } = string.Empty;

    // ---- Heikle Angaben: nur für Administratoren ---------------------------------

    /// <summary>Ein Führungszeugnis liegt vor.</summary>
    public bool HasGoodConductCertificate { get; private set; }

    /// <summary>Lohnart, siehe <see cref="StaffSalaryTypes"/>; <c>null</c> ohne.</summary>
    public int? SalaryType { get; private set; }

    /// <summary>Feriensaldo in Tagen; <c>null</c> ohne.</summary>
    public decimal? HolidayBalance { get; private set; }

    /// <summary>
    /// Zähler der Änderungen am Mitarbeiter und an seinen Führerscheinen, Bewilligungen und
    /// Qualifikationen. Er sorgt dafür, dass auch eine Änderung nur an einer dieser Unterzeilen die
    /// Zeile des Mitarbeiters und damit dessen Versionsmarke ändert. Eine Anfrage, die nichts
    /// ändert, erhöht ihn nicht.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblEmployee.intEmployeeID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Schlüssel der Person im Altsystem (<c>tblEmployeeAddress.intEmpAddrID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyAddressId { get; private set; }

    /// <summary>Führerscheine und Bewilligungen.</summary>
    public IReadOnlyCollection<StaffLicense> Licenses => _licenses.AsReadOnly();

    /// <summary>Funktionen, Fähigkeiten und Beurteilungen.</summary>
    public IReadOnlyCollection<StaffQualification> Qualifications => _qualifications.AsReadOnly();

    /// <summary>Nummern der Führerschein-Kategorien, aufsteigend.</summary>
    public IReadOnlyList<int> LicenseTypes => TypesOf(StaffLicenseKinds.DriverLicense);

    /// <summary>Nummern der Bewilligungen, aufsteigend.</summary>
    public IReadOnlyList<int> AllowanceTypes => TypesOf(StaffLicenseKinds.Allowance);

    /// <summary>
    /// Anzeige in Auswahllisten: Name und Vorname, wie <c>udf_EMPL_Name</c> und <c>strFullName</c>
    /// im Altsystem.
    /// </summary>
    public string DisplayName => $"{LastName} {FirstName}".Trim();

    public static StaffMember Create(StaffMemberId id, StaffMemberData data, int? legacyId = null, int? legacyAddressId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Mitarbeiters darf nicht leer sein.", nameof(id));
        }

        ArgumentNullException.ThrowIfNull(data);

        var member = new StaffMember(id) { LegacyId = legacyId, LegacyAddressId = legacyAddressId };
        var clean = Normalize(data);
        member.Apply(clean with { Sensitive = clean.Sensitive ?? new StaffSensitiveData() });
        return member;
    }

    /// <summary>
    /// Ändert alle Angaben des Mitarbeiters samt Führerscheinen, Bewilligungen und Qualifikationen,
    /// ohne Rücksicht darauf, wer ändert (Datenübernahme und Dienste der Anwendung). Eine Änderung
    /// im Namen eines Benutzers geht über <see cref="ChangeByUser"/>.
    /// Ändert sich dabei etwas, auch nur eine Unterzeile, steigt <see cref="Revision"/> um eins.
    /// Ohne heikle Angaben (<see cref="StaffMemberData.Sensitive"/> ist <c>null</c>) bleiben diese
    /// unverändert.
    /// </summary>
    public void Change(StaffMemberData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        // Erst alle Werte prüfen, dann zuweisen: Bei einem Fehler bleibt der Mitarbeiter unverändert.
        var clean = Normalize(data);
        ApplyIfChanged(clean with { Sensitive = clean.Sensitive ?? CurrentSensitive() });
    }

    /// <summary>
    /// Ändert die Angaben des Mitarbeiters im Namen eines Benutzers und setzt dabei durch, was nur
    /// ein Administrator darf und was Abacus führt.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>
    /// Heikle Angaben übernimmt nur ein Administrator; bei allen anderen bleiben sie unverändert,
    /// was immer die Anfrage enthält.
    /// </item>
    /// <item>«Aktiv» und die Personalnummer ändert nur ein Administrator; sonst wird die Änderung abgelehnt.</item>
    /// <item>
    /// Die Personalien sind nur änderbar, wenn der Mitarbeiter (nach der Änderung) vom Typ
    /// <see cref="StaffPersonRules.LocallyManagedEmployeeType"/> ist; sonst wird eine Änderung an
    /// ihnen abgelehnt, auch die eines Administrators. Das Altsystem entschied ebenso nach dem
    /// gerade gewählten Typ.
    /// </item>
    /// </list>
    /// </remarks>
    public void ChangeByUser(StaffMemberData data, bool isAdministrator)
    {
        ArgumentNullException.ThrowIfNull(data);

        var clean = Normalize(data);

        if (isAdministrator)
        {
            clean = clean with { Sensitive = clean.Sensitive ?? CurrentSensitive() };
        }
        else
        {
            if (clean.IsActive != IsActive)
            {
                throw new BusinessRuleViolationException(
                    ActiveAdministratorOnlyRule, "Das Kennzeichen «Aktiv» ändert nur ein Administrator.");
            }

            if (clean.PersonnelNumber != PersonnelNumber)
            {
                throw new BusinessRuleViolationException(
                    PersonnelNumberAdministratorOnlyRule,
                    "Die Personalnummer vergibt Abacus; in dieser Maske ändert sie nur ein Administrator.");
            }

            clean = clean with { Sensitive = CurrentSensitive() };
        }

        if (StaffPersonRules.IsManagedInAbacus(clean.EmployeeType) && PersonOf(clean) != PersonOf(ToData()))
        {
            throw new BusinessRuleViolationException(
                PersonManagedInAbacusRule,
                "Die Personalien dieses Mitarbeiters werden in Abacus gepflegt und lassen sich hier nicht ändern.");
        }

        ApplyIfChanged(clean);
    }

    /// <summary>
    /// Trägt die heiklen Angaben aus dem Altsystem nach. Nur für die Datenübernahme. Gesetzt wird
    /// nur, solange der Mitarbeiter noch keine heikle Angabe führt; gibt <c>false</c> zurück, wenn
    /// nichts zu setzen war.
    /// </summary>
    public bool AdoptLegacySensitive(StaffSensitiveData legacy)
    {
        ArgumentNullException.ThrowIfNull(legacy);

        var clean = NormalizeSensitive(legacy)!;
        var empty = new StaffSensitiveData();
        if (CurrentSensitive() != empty || clean == empty)
        {
            return false;
        }

        ApplySensitive(clean);
        return true;
    }

    /// <summary>Weist geprüfte Angaben zu, wenn sie vom geführten Stand abweichen.</summary>
    private void ApplyIfChanged(StaffMemberData clean)
    {
        if (IsSameAs(clean))
        {
            return;
        }

        Apply(clean);
        Revision++;
    }

    private StaffSensitiveData CurrentSensitive() => new()
    {
        HasGoodConductCertificate = HasGoodConductCertificate,
        SalaryType = SalaryType,
        HolidayBalance = HolidayBalance,
    };

    private void ApplySensitive(StaffSensitiveData clean)
    {
        HasGoodConductCertificate = clean.HasGoodConductCertificate;
        SalaryType = clean.SalaryType;
        HolidayBalance = clean.HolidayBalance;
    }

    /// <summary>
    /// Die Personalien, die Abacus führt, für sich allein (Altsystem: die Felder der Bedingungen
    /// <c>Address.Readonly</c> und <c>Address.Enabled</c> sowie die immer gesperrte «Batch ID»).
    /// Mobilnummer, Bezeichnung und Bemerkungen gehören nicht dazu.
    /// </summary>
    private static StaffMemberData PersonOf(StaffMemberData data) => new()
    {
        BatchId = data.BatchId,
        SalutationId = data.SalutationId,
        Title = data.Title,
        LastName = data.LastName,
        FirstName = data.FirstName,
        ShortName = data.ShortName,
        Language = data.Language,
        AddressSupplement = data.AddressSupplement,
        Street1 = data.Street1,
        Street2 = data.Street2,
        Street3 = data.Street3,
        Street4 = data.Street4,
        ZipCode = data.ZipCode,
        City = data.City,
        CountryId = data.CountryId,
        PhonePrivate = data.PhonePrivate,
        PhoneBusiness = data.PhoneBusiness,
        Fax = data.Fax,
        Email = data.Email,
        DateOfBirth = data.DateOfBirth,
        DateOfJoining = data.DateOfJoining,
        DateOfLeaving = data.DateOfLeaving,
        LicenseTypes = NoTypes,
        AllowanceTypes = NoTypes,
        Qualifications = NoQualifications,
    };

    /// <summary>Die geprüften Angaben entsprechen genau dem, was der Mitarbeiter schon führt.</summary>
    private bool IsSameAs(StaffMemberData clean)
    {
        var current = ToData();

        // Die Listen vergleicht ein Record nur als Verweis; sie werden deshalb für sich verglichen.
        // Die Reihenfolge der Qualifikationen in der Anfrage ist ohne Bedeutung.
        return clean.LicenseTypes.SequenceEqual(current.LicenseTypes)
            && clean.AllowanceTypes.SequenceEqual(current.AllowanceTypes)
            && clean.Qualifications.OrderBy(entry => entry.FunctionId).SequenceEqual(current.Qualifications)
            && (clean with { LicenseTypes = NoTypes, AllowanceTypes = NoTypes, Qualifications = NoQualifications })
                == (current with { LicenseTypes = NoTypes, AllowanceTypes = NoTypes, Qualifications = NoQualifications });
    }

    /// <summary>Weist geprüfte Angaben zu.</summary>
    private void Apply(StaffMemberData clean)
    {
        DepartmentId = clean.DepartmentId;
        EmployeeType = clean.EmployeeType;
        IsActive = clean.IsActive;
        PersonnelNumber = clean.PersonnelNumber;
        BatchId = clean.BatchId!;
        SalutationId = clean.SalutationId;
        Title = clean.Title!;
        LastName = clean.LastName!;
        FirstName = clean.FirstName!;
        ShortName = clean.ShortName!;
        Language = clean.Language!;
        AddressSupplement = clean.AddressSupplement!;
        Street1 = clean.Street1!;
        Street2 = clean.Street2!;
        Street3 = clean.Street3!;
        Street4 = clean.Street4!;
        ZipCode = clean.ZipCode!;
        City = clean.City!;
        CountryId = clean.CountryId;
        PhonePrivate = clean.PhonePrivate!;
        PhoneBusiness = clean.PhoneBusiness!;
        Fax = clean.Fax!;
        Mobile = clean.Mobile!;
        Email = clean.Email!;
        Designation = clean.Designation!;
        DateOfBirth = clean.DateOfBirth;
        DateOfJoining = clean.DateOfJoining;
        DateOfLeaving = clean.DateOfLeaving;
        Remarks = clean.Remarks!;
        ApplySensitive(clean.Sensitive!);

        // Unterlisten: Bestehende Zeilen bleiben, nur der Unterschied wird entfernt und ergänzt.
        _licenses.RemoveAll(license =>
            (license.Kind == StaffLicenseKinds.DriverLicense && !clean.LicenseTypes.Contains(license.LicenseType))
            || (license.Kind == StaffLicenseKinds.Allowance && !clean.AllowanceTypes.Contains(license.LicenseType)));
        foreach (var licenseType in clean.LicenseTypes)
        {
            EnsureLicense(StaffLicenseKinds.DriverLicense, licenseType);
        }

        foreach (var allowanceType in clean.AllowanceTypes)
        {
            EnsureLicense(StaffLicenseKinds.Allowance, allowanceType);
        }

        _qualifications.RemoveAll(qualification =>
            clean.Qualifications.All(entry => entry.FunctionId != qualification.FunctionId.Value));
        foreach (var entry in clean.Qualifications)
        {
            var existing = _qualifications.FirstOrDefault(qualification => qualification.FunctionId.Value == entry.FunctionId);
            if (existing is null)
            {
                _qualifications.Add(new StaffQualification(
                    StaffQualificationId.New(), ResourceFunctionId.From(entry.FunctionId), entry.Points, legacyId: null));
            }
            else
            {
                existing.ChangePoints(entry.Points);
            }
        }
    }

    /// <summary>
    /// Ergänzt einen Führerschein oder eine Bewilligung. Gibt <c>false</c> zurück, wenn der
    /// Mitarbeiter den Eintrag schon hat. Die Datenübernahme gibt den Schlüssel des Altsystems mit.
    /// </summary>
    public bool AddLicense(int kind, int licenseType, int? legacyId = null)
    {
        if (!StaffLicenseKinds.IsKnown(kind))
        {
            throw new BusinessRuleViolationException(
                "employee.staff_member.license_kind_invalid", "Die Art des Eintrags (Führerschein oder Bewilligung) ist ungültig.");
        }

        EnsureLicenseType(kind, licenseType);

        if (_licenses.Any(license => license.Kind == kind && license.LicenseType == licenseType))
        {
            return false;
        }

        _licenses.Add(new StaffLicense(StaffLicenseId.New(), kind, licenseType, legacyId));
        Revision++;
        return true;
    }

    /// <summary>
    /// Ergänzt eine Qualifikation. Gibt <c>false</c> zurück, wenn der Mitarbeiter die Funktion
    /// schon hat. Nur für die Datenübernahme, die den Schlüssel des Altsystems mitgibt.
    /// </summary>
    public bool AddQualification(ResourceFunctionId functionId, int points, int? legacyId = null)
    {
        if (functionId.IsEmpty)
        {
            throw new BusinessRuleViolationException(
                "employee.staff_member.qualification_function_missing", "Die Funktion der Qualifikation fehlt.");
        }

        EnsurePoints(points);

        if (_qualifications.Any(qualification => qualification.FunctionId == functionId))
        {
            return false;
        }

        _qualifications.Add(new StaffQualification(StaffQualificationId.New(), functionId, points, legacyId));
        Revision++;
        return true;
    }

    /// <summary>Die Angaben des Mitarbeiters in der Form, in der sie angelegt und geändert werden.</summary>
    public StaffMemberData ToData() => new()
    {
        DepartmentId = DepartmentId,
        EmployeeType = EmployeeType,
        IsActive = IsActive,
        PersonnelNumber = PersonnelNumber,
        BatchId = BatchId,
        SalutationId = SalutationId,
        Title = Title,
        LastName = LastName,
        FirstName = FirstName,
        ShortName = ShortName,
        Language = Language,
        AddressSupplement = AddressSupplement,
        Street1 = Street1,
        Street2 = Street2,
        Street3 = Street3,
        Street4 = Street4,
        ZipCode = ZipCode,
        City = City,
        CountryId = CountryId,
        PhonePrivate = PhonePrivate,
        PhoneBusiness = PhoneBusiness,
        Fax = Fax,
        Mobile = Mobile,
        Email = Email,
        Designation = Designation,
        DateOfBirth = DateOfBirth,
        DateOfJoining = DateOfJoining,
        DateOfLeaving = DateOfLeaving,
        Remarks = Remarks,
        Sensitive = CurrentSensitive(),
        LicenseTypes = LicenseTypes,
        AllowanceTypes = AllowanceTypes,
        Qualifications = _qualifications
            .Select(qualification => new StaffQualificationData(qualification.FunctionId.Value, qualification.Points))
            .OrderBy(entry => entry.FunctionId)
            .ToList(),
    };

    /// <summary>
    /// Bringt einen einzeiligen Text in die gespeicherte Form: ohne Leerraum am Rand,
    /// Zeilenumbrüche und mehrfacher Leerraum werden zu einem Leerzeichen.
    /// </summary>
    public static string NormalizeLine(string? text) =>
        string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Bringt einen mehrzeiligen Text in die gespeicherte Form: Zeilenumbrüche sind <c>\n</c>,
    /// Leerraum am Zeilenende sowie am Anfang und Ende des Textes entfällt.
    /// </summary>
    public static string NormalizeText(string? text)
    {
        var lines = (text ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .Select(line => line.TrimEnd());
        return string.Join('\n', lines).Trim();
    }

    /// <summary>Ergänzt einen bereits geprüften Führerschein oder eine Bewilligung, wenn der Eintrag noch fehlt.</summary>
    private void EnsureLicense(int kind, int licenseType)
    {
        if (!_licenses.Any(license => license.Kind == kind && license.LicenseType == licenseType))
        {
            _licenses.Add(new StaffLicense(StaffLicenseId.New(), kind, licenseType, legacyId: null));
        }
    }

    private IReadOnlyList<int> TypesOf(int kind) =>
        _licenses.Where(license => license.Kind == kind).Select(license => license.LicenseType).Order().ToList();

    /// <summary>Prüft alle Angaben und liefert sie in der gespeicherten Form.</summary>
    private static StaffMemberData Normalize(StaffMemberData data)
    {
        if (data.PersonnelNumber < 0)
        {
            throw new BusinessRuleViolationException(
                "employee.staff_member.personnel_number_negative", "Die Personalnummer darf nicht negativ sein.");
        }

        if (data.EmployeeType is < 0)
        {
            throw new BusinessRuleViolationException(
                "employee.staff_member.employee_type_invalid", "Der Typ des Mitarbeiters ist ungültig.");
        }

        var languageText = (data.Language ?? string.Empty).Trim();
        var language = Languages.FirstOrDefault(code => string.Equals(code, languageText, StringComparison.OrdinalIgnoreCase));
        if (languageText.Length > 0 && language is null)
        {
            throw new BusinessRuleViolationException(
                "employee.staff_member.language_invalid", "Die Sprache muss de, fr, it oder en sein.");
        }

        language ??= string.Empty;

        // Eine Anfrage kann die Listen auch ausdrücklich leer («null») mitgeben.
        IReadOnlyList<int> givenLicenses = data.LicenseTypes ?? Array.Empty<int>();
        var licenseTypes = givenLicenses.Distinct().Order().ToList();
        foreach (var licenseType in licenseTypes)
        {
            EnsureLicenseType(StaffLicenseKinds.DriverLicense, licenseType);
        }

        IReadOnlyList<int> givenAllowances = data.AllowanceTypes ?? Array.Empty<int>();
        var allowanceTypes = givenAllowances.Distinct().Order().ToList();
        foreach (var allowanceType in allowanceTypes)
        {
            EnsureLicenseType(StaffLicenseKinds.Allowance, allowanceType);
        }

        IReadOnlyList<StaffQualificationData> givenQualifications = data.Qualifications ?? Array.Empty<StaffQualificationData>();
        var qualifications = givenQualifications.ToList();
        foreach (var qualification in qualifications)
        {
            if (qualification is null || qualification.FunctionId == Guid.Empty)
            {
                throw new BusinessRuleViolationException(
                    "employee.staff_member.qualification_function_missing", "Die Funktion der Qualifikation fehlt.");
            }

            EnsurePoints(qualification.Points);
        }

        if (qualifications.Select(qualification => qualification.FunctionId).Distinct().Count() != qualifications.Count)
        {
            throw new BusinessRuleViolationException(
                "employee.staff_member.qualification_duplicate",
                "Dieselbe Funktion, Fähigkeit oder Beurteilung kann einem Mitarbeiter nur einmal zugeordnet werden.");
        }

        return data with
        {
            DepartmentId = NoEmpty(data.DepartmentId),

            // 0 heisst im Altsystem «kein Typ».
            EmployeeType = data.EmployeeType is 0 ? null : data.EmployeeType,
            BatchId = Line(data.BatchId, TextMaxLength, "batch_id", "Die Batch ID"),
            SalutationId = NoEmpty(data.SalutationId),
            Title = Line(data.Title, TextMaxLength, "title", "Der Titel"),
            LastName = Line(data.LastName, TextMaxLength, "last_name", "Der Name"),
            FirstName = Line(data.FirstName, TextMaxLength, "first_name", "Der Vorname"),
            ShortName = Line(data.ShortName, TextMaxLength, "short_name", "Die Anrede (Abacus)"),
            Language = language,
            AddressSupplement = Line(data.AddressSupplement, TextMaxLength, "address_supplement", "Der Zusatz"),
            Street1 = Line(data.Street1, TextMaxLength, "street1", "«Strasse1»"),
            Street2 = Line(data.Street2, TextMaxLength, "street2", "«Strasse2»"),
            Street3 = Line(data.Street3, TextMaxLength, "street3", "«Strasse3»"),
            Street4 = Line(data.Street4, TextMaxLength, "street4", "«Strasse4»"),
            ZipCode = Line(data.ZipCode, ZipCodeMaxLength, "zip_code", "Die Postleitzahl"),
            City = Line(data.City, TextMaxLength, "city", "Der Ort"),
            CountryId = NoEmpty(data.CountryId),
            PhonePrivate = Line(data.PhonePrivate, PhoneMaxLength, "phone_private", "«Telefon P»"),
            PhoneBusiness = Line(data.PhoneBusiness, PhoneMaxLength, "phone_business", "«Telefon G»"),
            Fax = Line(data.Fax, PhoneMaxLength, "fax", "Das Telefax"),
            Mobile = Line(data.Mobile, PhoneMaxLength, "mobile", "Die Mobilnummer"),
            Email = Line(data.Email, TextMaxLength, "email", "Die E-Mail-Adresse"),
            Designation = Line(data.Designation, DesignationMaxLength, "designation", "Die Bezeichnung"),
            Remarks = Limit(NormalizeText(data.Remarks), RemarksMaxLength, "remarks", "Die Bemerkungen"),
            Sensitive = NormalizeSensitive(data.Sensitive),
            LicenseTypes = licenseTypes,
            AllowanceTypes = allowanceTypes,
            Qualifications = qualifications,
        };
    }

    /// <summary>Prüft die heiklen Angaben und liefert sie in der gespeicherten Form; <c>null</c> bleibt <c>null</c>.</summary>
    private static StaffSensitiveData? NormalizeSensitive(StaffSensitiveData? sensitive)
    {
        if (sensitive is null)
        {
            return null;
        }

        if (sensitive.SalaryType is < 0)
        {
            throw new BusinessRuleViolationException(
                "employee.staff_member.salary_type_invalid", "Die Lohnart ist ungültig.");
        }

        if (sensitive.HolidayBalance is { } balance && Math.Abs(balance) > HolidayBalanceMax)
        {
            throw new BusinessRuleViolationException(
                "employee.staff_member.holiday_balance_out_of_range", "Der Feriensaldo ist zu gross.");
        }

        return sensitive with
        {
            // 0 heisst im Altsystem «keine Lohnart».
            SalaryType = sensitive.SalaryType is 0 ? null : sensitive.SalaryType,
            HolidayBalance = sensitive.HolidayBalance is { } value
                ? Math.Round(value, HolidayBalanceScale, MidpointRounding.AwayFromZero)
                : null,
        };
    }

    private static void EnsureLicenseType(int kind, int licenseType)
    {
        if (licenseType > 0)
        {
            return;
        }

        if (kind == StaffLicenseKinds.Allowance)
        {
            throw new BusinessRuleViolationException(
                "employee.staff_member.allowance_type_invalid", "Die Bewilligung ist ungültig.");
        }

        throw new BusinessRuleViolationException(
            "employee.staff_member.license_type_invalid", "Die Führerschein-Kategorie ist ungültig.");
    }

    private static void EnsurePoints(int points)
    {
        if (points is < 0 or > StaffQualification.PointsMax)
        {
            throw new BusinessRuleViolationException(
                "employee.staff_member.qualification_points_out_of_range",
                $"Die Punkte müssen zwischen 0 und {StaffQualification.PointsMax} liegen.");
        }
    }

    private static Guid? NoEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    private static string Line(string? value, int maxLength, string field, string fieldName) =>
        Limit(NormalizeLine(value), maxLength, field, fieldName);

    private static string Limit(string value, int maxLength, string field, string fieldName)
    {
        if (value.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                $"employee.staff_member.{field}_too_long",
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return value;
    }
}
