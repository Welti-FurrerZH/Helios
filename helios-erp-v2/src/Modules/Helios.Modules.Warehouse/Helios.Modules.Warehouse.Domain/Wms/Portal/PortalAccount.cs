using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

/// <summary>Kontodaten eines Portalkontos (3.2; WR-P10, WR-P11: Mobile im eigenen Feld statt im Fax).</summary>
public sealed record PortalContactData(
    string FirstName,
    string LastName,
    string Street,
    string Zip,
    string City,
    string State,
    string Phone,
    string Mobile,
    string Language)
{
    /// <summary>Leere Kontodaten in Deutsch.</summary>
    public static PortalContactData Empty { get; } = new(
        string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, WmsValues.DefaultLanguage);
}

/// <summary>
/// Portalkonto eines Lagerkunden (Tabelle <c>wms_portal_accounts</c>; Original <c>AspNetUsers</c> + <c>tblUser</c> +
/// <c>tblUserCompany</c>). Genau ein Lagerkunde und eine Portalrolle (WR-P01); Anmeldename ist die E-Mail, eindeutig über
/// alle Mandanten. Das Konto entsteht «eingeladen» ohne Passwort; niemand ausser dem Inhaber kennt es (WR-P02). Konten
/// werden nie gelöscht, nur deaktiviert (WR-P13).
/// </summary>
public sealed class PortalAccount : AuditableEntity<PortalAccountId>
{
    private PortalAccount(PortalAccountId id)
        : base(id)
    {
    }

    private PortalAccount()
    {
    }

    public Guid WmsClientId { get; private set; }

    public PortalRoleId RoleId { get; private set; }

    /// <summary>Anmeldename und Mailadresse, wie erfasst (getrimmt).</summary>
    public string Email { get; private set; } = string.Empty;

    /// <summary>E-Mail in Kleinbuchstaben; eindeutig über alle Mandanten unter nicht gelöschten Konten.</summary>
    public string NormalizedEmail { get; private set; } = string.Empty;

    public string FirstName { get; private set; } = string.Empty;

    public string LastName { get; private set; } = string.Empty;

    public string Street { get; private set; } = string.Empty;

    public string Zip { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    /// <summary>Kanton bzw. Bundesland (<c>strState</c>).</summary>
    public string State { get; private set; } = string.Empty;

    public string Phone { get; private set; } = string.Empty;

    /// <summary>Mobile; im Original im Feld Fax (WR-P11).</summary>
    public string Mobile { get; private set; } = string.Empty;

    /// <summary>Sprache der Oberfläche und der Mails (<c>de</c>, <c>fr</c>, <c>it</c>, <c>en</c>).</summary>
    public string Language { get; private set; } = WmsValues.DefaultLanguage;

    /// <summary>Die Kontodaten zusammen.</summary>
    public PortalContactData Contact => new(FirstName, LastName, Street, Zip, City, State, Phone, Mobile, Language);

    public PortalAccountStatus Status { get; private set; }

    /// <summary>PBKDF2-Hash (Reg. A-010) über <c>IPasswordHasher</c>; leer bis zum ersten Setzen, nie übernommen.</summary>
    public string? PasswordHash { get; private set; }

    public DateTimeOffset? PasswordChangedAt { get; private set; }

    /// <summary>Fehlversuche in Folge (WR-P06).</summary>
    public int FailedSignIns { get; private set; }

    /// <summary>Zeitliche Sperre nach Fehlversuchen (WR-P06); kein Zustand.</summary>
    public DateTimeOffset? LockedOutUntil { get; private set; }

    public DateTimeOffset? LastSignInAt { get; private set; }

    public DateTimeOffset? InvitedAt { get; private set; }

    public string? InvitedBy { get; private set; }

    /// <summary>Hauptkonto des Lagerkunden: im Portal nicht sperrbar, nicht in der Benutzerliste (WR-P12).</summary>
    public bool IsMainAccount { get; private set; }

    /// <summary>Altsystem <c>AspNetUsers.Id</c>; eindeutig, wenn gesetzt.</summary>
    public string? LegacyIdentityId { get; private set; }

    /// <summary>Altsystem <c>tblUser.intUserID</c>; für «erfasst von» der übernommenen Aufträge (B-6).</summary>
    public int? LegacyUserId { get; private set; }

    /// <summary>Form der E-Mail für Suche und Eindeutigkeit: getrimmt, Kleinbuchstaben (wie die internen Anmeldenamen).</summary>
    public static string Normalize(string? email) => PortalText.Clean(email).ToLowerInvariant();

    /// <summary>Legt ein Konto «eingeladen» ohne Passwort an (WR-P02); die Mail mit dem Link entsteht beim Senden (WP4).</summary>
    public static PortalAccount Invite(
        Guid wmsClientId,
        PortalRoleId roleId,
        string email,
        PortalContactData contact,
        bool isMainAccount,
        DateTimeOffset now,
        string invitedBy)
    {
        var account = New(wmsClientId, roleId, email, contact, isMainAccount);
        account.Status = PortalAccountStatus.Invited;
        account.InvitedAt = now;
        account.InvitedBy = PortalText.Required(invitedBy, PortalLimits.ActorMaxLength, "Eingeladen von");
        return account;
    }

    /// <summary>
    /// Übernahme (7.3): «eingeladen», «gesperrt» oder (Hauptkonten) «deaktiviert», immer ohne Passwort. «Aktiv» gibt es ohne
    /// Passwort nicht.
    /// </summary>
    public static PortalAccount Import(
        Guid wmsClientId,
        PortalRoleId roleId,
        string email,
        PortalContactData contact,
        PortalAccountStatus status,
        bool isMainAccount,
        string legacyIdentityId,
        int? legacyUserId)
    {
        if (status is not (PortalAccountStatus.Invited or PortalAccountStatus.Locked or PortalAccountStatus.Deactivated))
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "Übernommene Konten sind eingeladen, gesperrt oder deaktiviert.");
        }

        var account = New(wmsClientId, roleId, email, contact, isMainAccount);
        account.Status = status;
        account.LegacyIdentityId = PortalText.Required(legacyIdentityId, PortalLimits.LegacyIdentityIdMaxLength, "Alter Schlüssel");
        account.LegacyUserId = legacyUserId;
        return account;
    }

    /// <summary>
    /// Zweiter Lauf der Übernahme (7.3 «Wiederholbarkeit»): ändert Lagerkunde, Rolle, Kontodaten und Kennzeichen, nie
    /// Passwort, Zustand oder Sitzungen.
    /// </summary>
    public void ApplyImport(Guid wmsClientId, PortalRoleId roleId, PortalContactData contact, bool isMainAccount, int? legacyUserId)
    {
        RequireIds(wmsClientId, roleId);
        WmsClientId = wmsClientId;
        RoleId = roleId;
        ApplyContact(contact);
        IsMainAccount = isMainAccount;
        LegacyUserId = legacyUserId;
    }

    /// <summary>
    /// Setzt das Passwort (Einladung annehmen, zurücksetzen, ändern): aus «eingeladen» oder «aktiv» wird «aktiv»;
    /// Fehlversuche und zeitliche Sperre entfallen. Der Hash kommt fertig, das Passwort erreicht die Domäne nie.
    /// </summary>
    public PortalResult SetPassword(string passwordHash, DateTimeOffset now)
    {
        if (Status is not (PortalAccountStatus.Invited or PortalAccountStatus.Active))
        {
            return StatusInvalid("WR-P06", "Für ein gesperrtes oder deaktiviertes Konto lässt sich kein Passwort setzen.");
        }

        PasswordHash = PortalText.Required(passwordHash, PortalLimits.PasswordHashMaxLength, "Passwort-Hash");
        PasswordChangedAt = now;
        Status = PortalAccountStatus.Active;
        FailedSignIns = 0;
        LockedOutUntil = null;
        return PortalResult.Ok();
    }

    /// <summary>Die zeitliche Sperre nach Fehlversuchen läuft (WR-P06).</summary>
    public bool IsLockedOut(DateTimeOffset now) => PortalSignInRules.IsLockedOut(LockedOutUntil, now);

    /// <summary>
    /// Das Konto darf sich anmelden (das Passwort ist damit noch nicht geprüft): «aktiv», mit Passwort, nicht zeitlich
    /// gesperrt. Freigabe des Portals und Zustand des Lagerkunden prüft die Anmeldung (WP2).
    /// </summary>
    public bool CanSignIn(DateTimeOffset now) =>
        Status == PortalAccountStatus.Active && PasswordHash is not null && !IsLockedOut(now);

    /// <summary>Erfolgreiche Anmeldung.</summary>
    public void RecordSignIn(DateTimeOffset now)
    {
        LastSignInAt = now;
        FailedSignIns = 0;
        LockedOutUntil = null;
    }

    /// <summary>
    /// Zählt einen Fehlversuch (WR-P06). Während einer laufenden Sperre ändert sich nichts.
    /// </summary>
    /// <returns><c>true</c>, wenn mit diesem Versuch eine Sperre beginnt (Protokoll <c>locked_out</c>).</returns>
    public bool RecordFailedSignIn(DateTimeOffset now, int maxFailed, TimeSpan lockout)
    {
        if (IsLockedOut(now))
        {
            return false;
        }

        (FailedSignIns, LockedOutUntil) = PortalSignInRules.AfterFailure(FailedSignIns, now, maxFailed, lockout);
        return LockedOutUntil is not null;
    }

    /// <summary>Ändert die Kontodaten (WR-P10); nicht für deaktivierte Konten.</summary>
    public PortalResult ChangeContact(PortalContactData contact)
    {
        if (Status == PortalAccountStatus.Deactivated)
        {
            return StatusInvalid("WR-P13", "Ein deaktiviertes Konto lässt sich nicht ändern.");
        }

        ApplyContact(contact);
        return PortalResult.Ok();
    }

    /// <summary>Wechselt die Portalrolle; die Prüfung nach WR-P03 macht der Befehl. Der Befehl beendet die Sitzungen (WR-P07).</summary>
    public PortalResult ChangeRole(PortalRoleId roleId)
    {
        if (roleId.IsEmpty)
        {
            throw new ArgumentException("Die Rolle muss angegeben sein.", nameof(roleId));
        }

        if (Status == PortalAccountStatus.Deactivated)
        {
            return StatusInvalid("WR-P13", "Ein deaktiviertes Konto lässt sich nicht ändern.");
        }

        RoleId = roleId;
        return PortalResult.Ok();
    }

    /// <summary>
    /// Wechsel der E-Mail = Wechsel des Anmeldenamens (WR-P10; WF-P13: im Original blieb der Anmeldename): das Passwort
    /// entfällt, das Konto ist wieder «eingeladen» (ein gesperrtes bleibt gesperrt) und braucht eine neue Einladung. Die
    /// Eindeutigkeit prüft der Befehl (<c>email_taken</c>). Dieselbe Adresse (ohne Rücksicht auf Gross- und
    /// Kleinschreibung) ändert nur die Schreibweise.
    /// </summary>
    public PortalResult ChangeEmail(string email, DateTimeOffset now)
    {
        if (Status == PortalAccountStatus.Deactivated)
        {
            return StatusInvalid("WR-P13", "Ein deaktiviertes Konto lässt sich nicht ändern.");
        }

        var text = PortalText.Email(email, "E-Mail");
        var normalized = Normalize(text);
        Email = text;
        if (normalized == NormalizedEmail)
        {
            return PortalResult.Ok();
        }

        NormalizedEmail = normalized;
        PasswordHash = null;
        PasswordChangedAt = null;
        FailedSignIns = 0;
        LockedOutUntil = null;
        InvitedAt = now;
        if (Status == PortalAccountStatus.Active)
        {
            Status = PortalAccountStatus.Invited;
        }

        return PortalResult.Ok();
    }

    /// <summary>Sperrt das Konto von Hand (WR-P09); der Befehl beendet Sitzungen und widerruft offene Links.</summary>
    public PortalResult Lock()
    {
        if (Status == PortalAccountStatus.Deactivated)
        {
            return StatusInvalid("WR-P09", "Ein deaktiviertes Konto lässt sich nicht sperren.");
        }

        Status = PortalAccountStatus.Locked;
        return PortalResult.Ok();
    }

    /// <summary>
    /// Hebt die Sperre auf, auch die zeitliche: mit Passwort «aktiv», sonst «eingeladen».
    /// </summary>
    public PortalResult Unlock()
    {
        if (Status == PortalAccountStatus.Deactivated)
        {
            return StatusInvalid("WR-P09", "Ein deaktiviertes Konto lässt sich nur intern wieder aktivieren.");
        }

        if (Status == PortalAccountStatus.Locked)
        {
            Status = PasswordHash is null ? PortalAccountStatus.Invited : PortalAccountStatus.Active;
        }

        FailedSignIns = 0;
        LockedOutUntil = null;
        return PortalResult.Ok();
    }

    /// <summary>Deaktiviert das Konto endgültig (WR-P09, WR-P13); ein zweiter Aufruf ändert nichts.</summary>
    public PortalResult Deactivate()
    {
        Status = PortalAccountStatus.Deactivated;
        return PortalResult.Ok();
    }

    /// <summary>
    /// Aktiviert ein deaktiviertes Konto wieder (nur intern, 3.6): «eingeladen» ohne Passwort, neue Einladung nötig.
    /// </summary>
    public PortalResult Reactivate(DateTimeOffset now)
    {
        if (Status != PortalAccountStatus.Deactivated)
        {
            return StatusInvalid("WR-P13", "Nur ein deaktiviertes Konto lässt sich wieder aktivieren.");
        }

        Status = PortalAccountStatus.Invited;
        PasswordHash = null;
        PasswordChangedAt = null;
        FailedSignIns = 0;
        LockedOutUntil = null;
        InvitedAt = now;
        return PortalResult.Ok();
    }

    /// <summary>Lädt erneut ein (neuer Link beim Senden); nur für «eingeladen».</summary>
    public PortalResult ResetInvitation(DateTimeOffset now, string invitedBy)
    {
        if (Status != PortalAccountStatus.Invited)
        {
            return StatusInvalid("WR-P02", "Nur ein eingeladenes Konto lässt sich erneut einladen.");
        }

        InvitedAt = now;
        InvitedBy = PortalText.Required(invitedBy, PortalLimits.ActorMaxLength, "Eingeladen von");
        return PortalResult.Ok();
    }

    private static PortalAccount New(Guid wmsClientId, PortalRoleId roleId, string email, PortalContactData contact, bool isMainAccount)
    {
        RequireIds(wmsClientId, roleId);
        var text = PortalText.Email(email, "E-Mail");
        var account = new PortalAccount(PortalAccountId.New())
        {
            WmsClientId = wmsClientId,
            RoleId = roleId,
            Email = text,
            NormalizedEmail = Normalize(text),
            IsMainAccount = isMainAccount,
        };
        account.ApplyContact(contact);
        return account;
    }

    private static void RequireIds(Guid wmsClientId, PortalRoleId roleId)
    {
        if (wmsClientId == Guid.Empty || roleId.IsEmpty)
        {
            throw new ArgumentException("Lagerkunde und Rolle müssen angegeben sein.");
        }
    }

    private static PortalResult StatusInvalid(string rule, string message) =>
        PortalResult.Fail(PortalResultCodes.StatusInvalid, rule, message);

    private void ApplyContact(PortalContactData contact)
    {
        ArgumentNullException.ThrowIfNull(contact);
        var firstName = PortalText.Limit(contact.FirstName, PortalLimits.PersonNameMaxLength, "Vorname");
        var lastName = PortalText.Limit(contact.LastName, PortalLimits.PersonNameMaxLength, "Nachname");
        var street = PortalText.Limit(contact.Street, PortalLimits.StreetMaxLength, "Strasse");
        var zip = PortalText.Limit(contact.Zip, PortalLimits.ZipMaxLength, "PLZ");
        var city = PortalText.Limit(contact.City, PortalLimits.CityMaxLength, "Ort");
        var state = PortalText.Limit(contact.State, PortalLimits.StateMaxLength, "Kanton");
        var phone = PortalText.Limit(contact.Phone, PortalLimits.PhoneMaxLength, "Telefon");
        var mobile = PortalText.Limit(contact.Mobile, PortalLimits.PhoneMaxLength, "Mobile");
        var language = PortalText.Language(contact.Language);

        FirstName = firstName;
        LastName = lastName;
        Street = street;
        Zip = zip;
        City = city;
        State = state;
        Phone = phone;
        Mobile = mobile;
        Language = language;
    }
}
