using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Identity;

/// <summary>
/// Benutzer mit Anmeldename und Passwort.
/// </summary>
/// <remarks>
/// <para>
/// Altsystem: <c>tblUser</c>. Dort liegt das Passwort umkehrbar verschleiert in der Tabelle
/// und wird in Benutzerlisten mitgeliefert. Hier wird nur ein Einweg-Hash gespeichert, der
/// das Modul nie verlässt.
/// </para>
/// <para>
/// Der Anmeldename ist unter den nicht gelöschten Benutzern eindeutig (ohne Beachtung der
/// Gross- und Kleinschreibung). Das Altsystem liess gleiche Namen zu und unterschied die
/// Konten über das Passwort.
/// </para>
/// <para>
/// Die Angaben der Maske «Benutzer» (Kürzel, Mitarbeiter-Nummer, Erreichbarkeit, Adresse,
/// Funktion, Kaderstufe und die Kennzeichen) erscheinen im Altsystem auf Dokumenten oder
/// schalten in anderen Masken Funktionen frei. Anrede, zweite Adresszeile, Land und
/// Unterschriftsbild sind hier (noch) nicht geführt.
/// </para>
/// </remarks>
public sealed class User : GlobalEntity<UserId>
{
    public const int UserNameMaxLength = 100;
    public const int NameMaxLength = 100;
    public const int EmailMaxLength = 200;
    public const int LanguageCodeMaxLength = 10;
    public const string DefaultLanguageCode = "de-CH";
    public const int InitialsMaxLength = 50;
    public const int PhoneMaxLength = 50;
    public const int WebsiteMaxLength = 200;
    public const int StreetMaxLength = 200;
    public const int PostalCodeMaxLength = 20;
    public const int CityMaxLength = 100;
    public const int JobFunctionMaxLength = 200;
    public const int ManagementLevelMaxLength = 200;

    private User(UserId id)
        : base(id)
    {
        UserName = string.Empty;
        NormalizedUserName = string.Empty;
        FirstName = string.Empty;
        LastName = string.Empty;
        Email = string.Empty;
        LanguageCode = DefaultLanguageCode;
        WorkLanguageCode = DefaultLanguageCode;
        Initials = string.Empty;
        Phone = string.Empty;
        Fax = string.Empty;
        Website = string.Empty;
        Street = string.Empty;
        PostalCode = string.Empty;
        City = string.Empty;
        JobFunction = string.Empty;
        ManagementLevel = string.Empty;
    }

    private User()
    {
        UserName = string.Empty;
        NormalizedUserName = string.Empty;
        FirstName = string.Empty;
        LastName = string.Empty;
        Email = string.Empty;
        LanguageCode = DefaultLanguageCode;
        WorkLanguageCode = DefaultLanguageCode;
        Initials = string.Empty;
        Phone = string.Empty;
        Fax = string.Empty;
        Website = string.Empty;
        Street = string.Empty;
        PostalCode = string.Empty;
        City = string.Empty;
        JobFunction = string.Empty;
        ManagementLevel = string.Empty;
    }

    /// <summary>Anmeldename in der Schreibweise des Benutzers.</summary>
    public string UserName { get; private set; }

    /// <summary>Anmeldename in Kleinbuchstaben; Grundlage für Suche und Eindeutigkeit.</summary>
    public string NormalizedUserName { get; private set; }

    public string FirstName { get; private set; }

    public string LastName { get; private set; }

    public string Email { get; private set; }

    /// <summary>Von einem Administrator gesperrt (Feld «Gesperrt» der Maske «Benutzer»).</summary>
    public bool IsLocked { get; private set; }

    /// <summary>Einweg-Hash des Passworts; <c>null</c>, solange noch kein Passwort gesetzt ist.</summary>
    public string? PasswordHash { get; private set; }

    public DateTimeOffset? PasswordChangedAt { get; private set; }

    /// <summary>Der Benutzer muss nach der Anmeldung zuerst ein eigenes Passwort setzen.</summary>
    public bool MustChangePassword { get; private set; }

    /// <summary>
    /// Einweg-Hash der PIN für die Anmeldung an Handgeräten (Personal-Nr. und PIN, C-095);
    /// <c>null</c>, solange keine PIN gesetzt ist.
    /// </summary>
    public string? DevicePinHash { get; private set; }

    /// <summary>Zeitpunkt, zu dem die PIN zuletzt gesetzt wurde.</summary>
    public DateTimeOffset? DevicePinSetAt { get; private set; }

    /// <summary>Die PIN ist eine Start-PIN: der Benutzer muss sie bei der ersten Anmeldung am Gerät ersetzen.</summary>
    public bool DevicePinMustChange { get; private set; }

    /// <summary>Fehlversuche in Folge seit der letzten erfolgreichen Anmeldung.</summary>
    public int FailedSignInCount { get; private set; }

    /// <summary>Bis zu diesem Zeitpunkt ist die Anmeldung nach zu vielen Fehlversuchen gesperrt.</summary>
    public DateTimeOffset? LockoutEnd { get; private set; }

    public DateTimeOffset? LastSignInAt { get; private set; }

    /// <summary>Sprache der Oberfläche, z. B. «de-CH».</summary>
    public string LanguageCode { get; private set; }

    /// <summary>Arbeits-Sprache für Texte auf Dokumenten.</summary>
    public string WorkLanguageCode { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblUser.intUserID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>
    /// Kürzel des Benutzers (Feld «Initiale» der Maske, <c>strState</c>). Erscheint im Altsystem
    /// als Sachbearbeiter-Kürzel auf Listen und Dokumenten.
    /// </summary>
    public string Initials { get; private set; }

    /// <summary>Mitarbeiter-Nummer in Abacus (<c>intAbacusID</c>); <c>null</c>, wenn keine erfasst ist.</summary>
    public int? AbacusNumber { get; private set; }

    public string Phone { get; private set; }

    public string Fax { get; private set; }

    /// <summary>Internet-Adresse (Feld «URL»).</summary>
    public string Website { get; private set; }

    /// <summary>Strasse und Hausnummer (<c>strAddress1</c>).</summary>
    public string Street { get; private set; }

    public string PostalCode { get; private set; }

    public string City { get; private set; }

    /// <summary>Feld «Funktion» (<c>strFunction</c>); erscheint auf Offerten und Aufträgen.</summary>
    public string JobFunction { get; private set; }

    /// <summary>Feld «Kaderstufe» (<c>strOccupation</c>); erscheint auf Offerten und Aufträgen.</summary>
    public string ManagementLevel { get; private set; }

    /// <summary>«Aussendienst» (<c>IsUserAway</c>): der Benutzer steht in der Auswahl der Aussendienst-Mitarbeiter.</summary>
    public bool IsFieldStaff { get; private set; }

    /// <summary>«Auftragstransfer» (<c>IsUserOnline</c>): der Benutzer darf im Projekt Aufträge übertragen.</summary>
    public bool CanTransferOrders { get; private set; }

    /// <summary>«Vermittler» (<c>IsMiddleman</c>): der Benutzer steht in der Auswahl der Vermittler.</summary>
    public bool IsMiddleman { get; private set; }

    /// <summary>«Kann Kunde sperren» (<c>IsCanLockCustomer</c>).</summary>
    public bool CanLockCustomers { get; private set; }

    /// <summary>«Valutadatum (Rechnung) mutierbar» (<c>intEditToolbar</c>).</summary>
    public bool CanEditInvoiceValueDate { get; private set; }

    /// <summary>Die Kennzeichen des Benutzers ausser «Gesperrt».</summary>
    public UserFlags Flags => new(IsFieldStaff, CanTransferOrders, IsMiddleman, CanLockCustomers, CanEditInvoiceValueDate);

    public bool HasPassword => !string.IsNullOrEmpty(PasswordHash);

    public bool HasDevicePin => !string.IsNullOrEmpty(DevicePinHash);

    /// <summary>Vor- und Nachname, ersatzweise der Anmeldename.</summary>
    public string DisplayName
    {
        get
        {
            var name = $"{FirstName} {LastName}".Trim();
            return name.Length > 0 ? name : UserName;
        }
    }

    public static User Create(
        UserId id,
        string? userName,
        string? firstName,
        string? lastName,
        string? email,
        string? languageCode = null,
        string? workLanguageCode = null,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Benutzers darf nicht leer sein.", nameof(id));
        }

        var user = new User(id) { LegacyId = legacyId };
        user.Rename(userName);
        user.ChangeProfile(firstName, lastName, email, languageCode, workLanguageCode);
        return user;
    }

    /// <summary>Vergleichsform eines Anmeldenamens.</summary>
    public static string Normalize(string? userName) => (userName ?? string.Empty).Trim().ToLowerInvariant();

    public void Rename(string? userName)
    {
        UserName = Text.Required(userName, UserNameMaxLength, "systemadmin.user.user_name_invalid", "Der Anmeldename");
        NormalizedUserName = Normalize(UserName);
    }

    public void ChangeProfile(string? firstName, string? lastName, string? email, string? languageCode, string? workLanguageCode)
    {
        FirstName = Text.Limit(firstName, NameMaxLength, "systemadmin.user.first_name_too_long", "Der Vorname");
        LastName = Text.Limit(lastName, NameMaxLength, "systemadmin.user.last_name_too_long", "Der Nachname");
        Email = Text.Limit(email, EmailMaxLength, "systemadmin.user.email_too_long", "Die E-Mail-Adresse");
        LanguageCode = LanguageOrDefault(languageCode);
        WorkLanguageCode = LanguageOrDefault(workLanguageCode);
    }

    /// <summary>
    /// Ändert Mitarbeiter-Nummer, Kürzel, Funktion und Kaderstufe. Bei einer unzulässigen
    /// Angabe bleibt alles unverändert.
    /// </summary>
    /// <param name="abacusNumber">Mitarbeiter-Nummer; <c>null</c> oder 0 bedeutet «keine».</param>
    /// <param name="initials">Kürzel (Feld «Initiale»).</param>
    /// <param name="jobFunction">Feld «Funktion».</param>
    /// <param name="managementLevel">Feld «Kaderstufe».</param>
    public void ChangeEmployment(int? abacusNumber, string? initials, string? jobFunction, string? managementLevel)
    {
        if (abacusNumber is < 0)
        {
            throw new BusinessRuleViolationException(
                "systemadmin.user.abacus_number_invalid",
                "Die Mitarbeiter-Nummer darf nicht negativ sein.");
        }

        var newInitials = Text.Limit(initials, InitialsMaxLength, "systemadmin.user.initials_too_long", "Das Kürzel");
        var newJobFunction = Text.Limit(jobFunction, JobFunctionMaxLength, "systemadmin.user.job_function_too_long", "Die Funktion");
        var newManagementLevel = Text.Limit(managementLevel, ManagementLevelMaxLength, "systemadmin.user.management_level_too_long", "Die Kaderstufe");

        // Das Altsystem speichert «keine Nummer» als 0.
        AbacusNumber = abacusNumber > 0 ? abacusNumber : null;
        Initials = newInitials;
        JobFunction = newJobFunction;
        ManagementLevel = newManagementLevel;
    }

    /// <summary>
    /// Ändert Erreichbarkeit und Adresse. Bei einer unzulässigen Angabe bleibt alles unverändert.
    /// </summary>
    public void ChangeContact(string? phone, string? fax, string? website, string? street, string? postalCode, string? city)
    {
        var newPhone = Text.Limit(phone, PhoneMaxLength, "systemadmin.user.phone_too_long", "Die Telefonnummer");
        var newFax = Text.Limit(fax, PhoneMaxLength, "systemadmin.user.fax_too_long", "Die Telefaxnummer");
        var newWebsite = Text.Limit(website, WebsiteMaxLength, "systemadmin.user.website_too_long", "Die URL");
        var newStreet = Text.Limit(street, StreetMaxLength, "systemadmin.user.street_too_long", "Die Strasse");
        var newPostalCode = Text.Limit(postalCode, PostalCodeMaxLength, "systemadmin.user.postal_code_too_long", "Die Postleitzahl");
        var newCity = Text.Limit(city, CityMaxLength, "systemadmin.user.city_too_long", "Der Ort");

        Phone = newPhone;
        Fax = newFax;
        Website = newWebsite;
        Street = newStreet;
        PostalCode = newPostalCode;
        City = newCity;
    }

    /// <summary>Setzt die Kennzeichen des Benutzers ausser «Gesperrt» (dafür <see cref="Lock"/> und <see cref="Unlock"/>).</summary>
    public void ChangeFlags(UserFlags flags)
    {
        IsFieldStaff = flags.IsFieldStaff;
        CanTransferOrders = flags.CanTransferOrders;
        IsMiddleman = flags.IsMiddleman;
        CanLockCustomers = flags.CanLockCustomers;
        CanEditInvoiceValueDate = flags.CanEditInvoiceValueDate;
    }

    public void Lock() => IsLocked = true;

    /// <summary>Hebt die Sperre auf, auch die zeitweilige nach Fehlversuchen.</summary>
    public void Unlock()
    {
        IsLocked = false;
        FailedSignInCount = 0;
        LockoutEnd = null;
    }

    /// <summary>Setzt den Hash eines neuen Passworts.</summary>
    /// <param name="passwordHash">Der fertige Hash; das Klartext-Passwort erreicht die Domäne nie.</param>
    /// <param name="mustChange">Der Benutzer muss das Passwort nach der nächsten Anmeldung ersetzen.</param>
    /// <param name="now">Zeitpunkt der Änderung.</param>
    public void SetPassword(string passwordHash, bool mustChange, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new ArgumentException("Der Passwort-Hash darf nicht leer sein.", nameof(passwordHash));
        }

        PasswordHash = passwordHash;
        PasswordChangedAt = now;
        MustChangePassword = mustChange;
        FailedSignInCount = 0;
        LockoutEnd = null;
    }

    /// <summary>Ersetzt den Hash durch einen neu berechneten desselben Passworts (stärkere Parameter).</summary>
    public void UpgradePasswordHash(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new ArgumentException("Der Passwort-Hash darf nicht leer sein.", nameof(passwordHash));
        }

        PasswordHash = passwordHash;
    }

    /// <summary>Die Anmeldung ist nach zu vielen Fehlversuchen vorübergehend gesperrt.</summary>
    public bool IsLockedOut(DateTimeOffset now) => LockoutEnd is { } end && end > now;

    /// <summary>Der Benutzer darf sich grundsätzlich anmelden (das Passwort ist damit noch nicht geprüft).</summary>
    public bool MaySignIn(DateTimeOffset now) => !IsDeleted && !IsLocked && HasPassword && !IsLockedOut(now);

    /// <summary>Zählt einen Fehlversuch und sperrt die Anmeldung, sobald die Grenze erreicht ist.</summary>
    public void RegisterFailedSignIn(DateTimeOffset now, int maxAttempts, TimeSpan lockoutDuration)
    {
        if (maxAttempts < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxAttempts), "Mindestens ein Versuch muss erlaubt sein.");
        }

        if (lockoutDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(lockoutDuration), "Die Sperrdauer muss grösser als null sein.");
        }

        FailedSignInCount++;
        if (FailedSignInCount >= maxAttempts)
        {
            LockoutEnd = now.Add(lockoutDuration);
            FailedSignInCount = 0;
        }
    }

    public void RegisterSuccessfulSignIn(DateTimeOffset now)
    {
        if (!MaySignIn(now))
        {
            throw new BusinessRuleViolationException(
                "systemadmin.user.sign_in_not_allowed",
                "Dieser Benutzer darf sich nicht anmelden.");
        }

        FailedSignInCount = 0;
        LockoutEnd = null;
        LastSignInAt = now;
    }

    /// <summary>Setzt den Hash einer neuen PIN für die Anmeldung an Handgeräten.</summary>
    /// <param name="pinHash">Der fertige Hash; die PIN selbst erreicht die Domäne nie.</param>
    /// <param name="mustChange">Start-PIN: der Benutzer muss sie bei der ersten Anmeldung am Gerät ersetzen.</param>
    /// <param name="now">Zeitpunkt der Änderung.</param>
    public void SetDevicePin(string pinHash, bool mustChange, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(pinHash))
        {
            throw new ArgumentException("Der PIN-Hash darf nicht leer sein.", nameof(pinHash));
        }

        DevicePinHash = pinHash;
        DevicePinSetAt = now;
        DevicePinMustChange = mustChange;
    }

    /// <summary>Ersetzt den Hash durch einen neu berechneten derselben PIN (stärkere Parameter).</summary>
    public void UpgradeDevicePinHash(string pinHash)
    {
        if (string.IsNullOrWhiteSpace(pinHash))
        {
            throw new ArgumentException("Der PIN-Hash darf nicht leer sein.", nameof(pinHash));
        }

        DevicePinHash = pinHash;
    }

    /// <summary>Entfernt die PIN: der Benutzer kann sich an keinem Handgerät mehr anmelden.</summary>
    public void ClearDevicePin()
    {
        DevicePinHash = null;
        DevicePinSetAt = null;
        DevicePinMustChange = false;
    }

    /// <summary>Die Start-PIN ist älter als <paramref name="startPinValidity"/> und gilt nicht mehr (WR-S02).</summary>
    public bool IsStartPinExpired(DateTimeOffset now, TimeSpan startPinValidity) =>
        DevicePinMustChange && DevicePinSetAt is { } setAt && now - setAt > startPinValidity;

    /// <summary>
    /// Der Benutzer darf sich grundsätzlich mit PIN anmelden (die PIN ist damit noch nicht geprüft):
    /// nicht gelöscht, nicht gesperrt, PIN gesetzt, keine Sperre nach Fehlversuchen, Start-PIN nicht abgelaufen.
    /// </summary>
    public bool MaySignInWithPin(DateTimeOffset now, TimeSpan startPinValidity) =>
        !IsDeleted && !IsLocked && HasDevicePin && !IsLockedOut(now) && !IsStartPinExpired(now, startPinValidity);

    /// <summary>Vermerkt eine erfolgreiche Anmeldung mit PIN; die Fehlversuche zählen wieder von vorn.</summary>
    public void RegisterSuccessfulDeviceSignIn(DateTimeOffset now, TimeSpan startPinValidity)
    {
        if (!MaySignInWithPin(now, startPinValidity))
        {
            throw new BusinessRuleViolationException(
                "systemadmin.user.sign_in_not_allowed",
                "Dieser Benutzer darf sich nicht anmelden.");
        }

        FailedSignInCount = 0;
        LockoutEnd = null;
        LastSignInAt = now;
    }

    private static string LanguageOrDefault(string? languageCode)
    {
        var code = Text.Limit(languageCode, LanguageCodeMaxLength, "systemadmin.user.language_invalid", "Der Sprachcode");
        return code.Length > 0 ? code : DefaultLanguageCode;
    }
}

/// <summary>
/// Kennzeichen eines Benutzers, die in anderen Masken Funktionen freischalten oder ihn in
/// Auswahllisten aufnehmen. «Gesperrt» gehört nicht dazu.
/// </summary>
/// <param name="IsFieldStaff">«Aussendienst».</param>
/// <param name="CanTransferOrders">«Auftragstransfer».</param>
/// <param name="IsMiddleman">«Vermittler».</param>
/// <param name="CanLockCustomers">«Kann Kunde sperren».</param>
/// <param name="CanEditInvoiceValueDate">«Valutadatum (Rechnung) mutierbar».</param>
public readonly record struct UserFlags(
    bool IsFieldStaff,
    bool CanTransferOrders,
    bool IsMiddleman,
    bool CanLockCustomers,
    bool CanEditInvoiceValueDate);
