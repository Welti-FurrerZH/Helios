using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Identity.Devices;

/// <summary>
/// Handgerät einer Firma, an dem sich Benutzer mit Personal-Nr. und PIN anmelden (Maske «Handgeräte»).
/// </summary>
/// <remarks>
/// <para>
/// Altsystem: keines. Die Scanner-App kannte nur Benutzername und Passwort und lief auf jedem Gerät
/// (Entscheid C-095: Personal-Nr. und sechsstellige PIN, nur auf eingerichteten Geräten).
/// </para>
/// <para>
/// Eingerichtet wird ein Gerät mit einem Einmalcode, den die Verwaltung erzeugt (WR-S04). Das Gerät
/// erhält dabei ein Geheimnis, das nur als Cookie im Browser des Geräts liegt; gespeichert wird hier
/// allein dessen Hash, ebenso vom Einmalcode. Wer die Tabelle lesen kann, kann damit kein Gerät
/// nachbilden.
/// </para>
/// </remarks>
public sealed class SignInDevice : AuditableEntity<SignInDeviceId>
{
    public const int NameMaxLength = 100;
    public const int ModelMaxLength = 100;
    public const int SerialNumberMaxLength = 100;
    public const int NoteMaxLength = 200;

    /// <summary>Länge eines Hashes (SHA-256, hexadezimal) von Geheimnis und Einmalcode.</summary>
    public const int HashLength = 64;

    private SignInDevice(SignInDeviceId id)
        : base(id)
    {
        Name = string.Empty;
        Model = string.Empty;
        SerialNumber = string.Empty;
        Note = string.Empty;
    }

    private SignInDevice()
    {
        Name = string.Empty;
        Model = string.Empty;
        SerialNumber = string.Empty;
        Note = string.Empty;
    }

    /// <summary>Bezeichnung, z. B. «Scanner Lager Bern 1».</summary>
    public string Name { get; private set; }

    /// <summary>Gerätetyp, z. B. «Zebra TC52».</summary>
    public string Model { get; private set; }

    /// <summary>Geräte-Nr. (Seriennummer oder Inventarnummer).</summary>
    public string SerialNumber { get; private set; }

    public string Note { get; private set; }

    /// <summary>Hash des Geräte-Geheimnisses; <c>null</c>, solange das Gerät nicht eingerichtet ist.</summary>
    public string? SecretHash { get; private set; }

    /// <summary>Hash des offenen Einmalcodes; <c>null</c>, wenn keiner offen ist.</summary>
    public string? EnrollmentCodeHash { get; private set; }

    /// <summary>Ende der Gültigkeit des offenen Einmalcodes.</summary>
    public DateTimeOffset? EnrollmentExpiresAt { get; private set; }

    /// <summary>Zeitpunkt der letzten Einrichtung; <c>null</c>, solange das Gerät nicht eingerichtet ist.</summary>
    public DateTimeOffset? EnrolledAt { get; private set; }

    /// <summary>Gesperrt (verloren, defekt, ausser Betrieb): keine Anmeldung, keine Einrichtung.</summary>
    public bool IsBlocked { get; private set; }

    public DateTimeOffset? BlockedAt { get; private set; }

    /// <summary>Zeitpunkt der letzten Anmeldung am Gerät.</summary>
    public DateTimeOffset? LastSeenAt { get; private set; }

    /// <summary>Benutzer, der sich zuletzt am Gerät angemeldet hat.</summary>
    public UserId? LastUserId { get; private set; }

    public bool IsEnrolled => SecretHash is not null;

    /// <summary>Legt ein Gerät an. Die Firma setzt die Infrastruktur beim Speichern (Firma der Sitzung).</summary>
    public static SignInDevice Create(
        SignInDeviceId id,
        string? name,
        string? model,
        string? serialNumber,
        string? note)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Geräts darf nicht leer sein.", nameof(id));
        }

        var device = new SignInDevice(id);
        device.Change(name, model, serialNumber, note);
        return device;
    }

    /// <summary>Ändert die Angaben des Geräts. Nach einem Fehler ist es unverändert.</summary>
    public void Change(string? name, string? model, string? serialNumber, string? note)
    {
        var newName = Text.Required(name, NameMaxLength, "systemadmin.device.name_invalid", "Der Name");
        var newModel = Text.Limit(model, ModelMaxLength, "systemadmin.device.model_too_long", "Das Modell");
        var newSerialNumber = Text.Limit(serialNumber, SerialNumberMaxLength, "systemadmin.device.serial_number_too_long", "Die Geräte-Nr.");
        var newNote = Text.Limit(note, NoteMaxLength, "systemadmin.device.note_too_long", "Die Bemerkung");

        Name = newName;
        Model = newModel;
        SerialNumber = newSerialNumber;
        Note = newNote;
    }

    /// <summary>
    /// Legt einen neuen Einmalcode fest; ein früher erzeugter verfällt. Das bisherige Geheimnis gilt,
    /// bis das Gerät mit dem neuen Code eingerichtet ist.
    /// </summary>
    public void IssueEnrollmentCode(string codeHash, DateTimeOffset expiresAt)
    {
        RequireHash(codeHash, nameof(codeHash));
        if (IsBlocked)
        {
            throw new BusinessRuleViolationException(
                "systemadmin.device.blocked",
                "Das Gerät ist gesperrt. Zuerst die Sperre aufheben.");
        }

        EnrollmentCodeHash = codeHash;
        EnrollmentExpiresAt = expiresAt;
    }

    /// <summary>Der Code passt zum offenen Einmalcode, ist noch gültig, und das Gerät ist nicht gesperrt.</summary>
    public bool CanEnroll(string codeHash, DateTimeOffset now) =>
        !IsDeleted
        && !IsBlocked
        && EnrollmentCodeHash is not null
        && string.Equals(EnrollmentCodeHash, codeHash, StringComparison.Ordinal)
        && EnrollmentExpiresAt is { } expiresAt
        && now < expiresAt;

    /// <summary>
    /// Richtet das Gerät mit einem neuen Geheimnis ein. Der Einmalcode ist damit verbraucht; ein früheres
    /// Geheimnis gilt nicht mehr.
    /// </summary>
    public void Enroll(string secretHash, DateTimeOffset now)
    {
        RequireHash(secretHash, nameof(secretHash));
        if (IsDeleted || IsBlocked || EnrollmentCodeHash is null || EnrollmentExpiresAt is not { } expiresAt || now >= expiresAt)
        {
            throw new BusinessRuleViolationException(
                "systemadmin.device.enrollment_invalid",
                "Der Code ist ungültig oder abgelaufen.");
        }

        SecretHash = secretHash;
        EnrolledAt = now;
        EnrollmentCodeHash = null;
        EnrollmentExpiresAt = null;
    }

    /// <summary>Sperrt das Gerät. Ein offener Einmalcode verfällt.</summary>
    public void Block(DateTimeOffset now)
    {
        if (IsBlocked)
        {
            return;
        }

        IsBlocked = true;
        BlockedAt = now;
        EnrollmentCodeHash = null;
        EnrollmentExpiresAt = null;
    }

    public void Unblock()
    {
        IsBlocked = false;
        BlockedAt = null;
    }

    /// <summary>Vermerkt eine erfolgreiche Anmeldung am Gerät.</summary>
    public void RecordSignIn(UserId userId, DateTimeOffset now)
    {
        if (userId.IsEmpty)
        {
            throw new ArgumentException("Der Benutzer muss angegeben sein.", nameof(userId));
        }

        LastUserId = userId;
        LastSeenAt = now;
    }

    private static void RequireHash(string hash, string parameterName)
    {
        if (hash is not { Length: HashLength })
        {
            throw new ArgumentException("Der Hash hat nicht die erwartete Länge.", parameterName);
        }
    }
}
