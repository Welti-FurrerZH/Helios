using Helios.Modules.SystemAdmin.Domain.Identity.Devices;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Identity;

/// <summary>Gründe, aus denen eine Sitzung endet.</summary>
public static class SessionEndReason
{
    public const string SignedOut = "signed_out";
    public const string Expired = "expired";
    public const string PasswordChanged = "password_changed";
    public const string AccessRevoked = "access_revoked";

    /// <summary>Das Handgerät der Sitzung wurde gesperrt oder neu eingerichtet.</summary>
    public const string DeviceBlocked = "device_blocked";

    /// <summary>Die PIN des Benutzers wurde gesetzt, geändert oder gelöscht.</summary>
    public const string PinChanged = "pin_changed";
}

/// <summary>
/// Sitzung eines angemeldeten Benutzers in einer Firma.
/// </summary>
/// <remarks>
/// <para>
/// Ersetzt das Sitzungsregister des Altsystems (<c>xst_NamespaceRecover</c>): wer hat sich
/// wann von wo angemeldet, wann war die letzte Aktivität, wann und warum endete die Sitzung.
/// </para>
/// <para>
/// Gespeichert wird nur der Hash des Sitzungs-Tokens. Wer die Tabelle lesen kann, kann
/// damit keine Sitzung übernehmen.
/// </para>
/// </remarks>
public sealed class Session : Entity<SessionId>
{
    public const int TokenHashLength = 64;
    public const int ClientAddressMaxLength = 64;
    public const int UserAgentMaxLength = 300;
    public const int EndReasonMaxLength = 50;

    private Session(SessionId id)
        : base(id)
    {
        TokenHash = string.Empty;
        ClientAddress = string.Empty;
        UserAgent = string.Empty;
    }

    private Session()
    {
        TokenHash = string.Empty;
        ClientAddress = string.Empty;
        UserAgent = string.Empty;
    }

    public UserId UserId { get; private set; }

    /// <summary>Firma, in der die Sitzung arbeitet.</summary>
    public Guid TenantId { get; private set; }

    /// <summary>SHA-256 des Sitzungs-Tokens in Hexadezimalschreibweise.</summary>
    public string TokenHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastSeenAt { get; private set; }

    /// <summary>Spätestes Ende, unabhängig von der Aktivität.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public string? EndReason { get; private set; }

    public string ClientAddress { get; private set; }

    public string UserAgent { get; private set; }

    /// <summary>
    /// Handgerät, an dem die Sitzung mit Personal-Nr. und PIN begann; <c>null</c> für eine Sitzung am
    /// Arbeitsplatz. Für eine Gerätesitzung gelten eigene Grenzen und nur die Rechte des Handscanners.
    /// </summary>
    public SignInDeviceId? DeviceId { get; private set; }

    public bool IsDeviceSession => DeviceId is not null;

    /// <summary>Beginnt eine Sitzung an einem eingerichteten Handgerät (Anmeldung mit Personal-Nr. und PIN).</summary>
    public static Session StartOnDevice(
        SessionId id,
        UserId userId,
        TenantId tenantId,
        string tokenHash,
        DateTimeOffset now,
        TimeSpan absoluteLifetime,
        SignInDeviceId deviceId,
        string? clientAddress,
        string? userAgent)
    {
        if (deviceId.IsEmpty)
        {
            throw new ArgumentException("Das Gerät muss angegeben sein.", nameof(deviceId));
        }

        var session = Start(id, userId, tenantId, tokenHash, now, absoluteLifetime, clientAddress, userAgent);
        session.DeviceId = deviceId;
        return session;
    }

    public static Session Start(
        SessionId id,
        UserId userId,
        TenantId tenantId,
        string tokenHash,
        DateTimeOffset now,
        TimeSpan absoluteLifetime,
        string? clientAddress,
        string? userAgent)
    {
        if (id.IsEmpty || userId.IsEmpty || tenantId.IsEmpty)
        {
            throw new ArgumentException("Sitzung, Benutzer und Firma müssen angegeben sein.");
        }

        if (tokenHash is not { Length: TokenHashLength })
        {
            throw new ArgumentException("Der Token-Hash hat nicht die erwartete Länge.", nameof(tokenHash));
        }

        return new Session(id)
        {
            UserId = userId,
            TenantId = tenantId.Value,
            TokenHash = tokenHash,
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = now.Add(absoluteLifetime),
            ClientAddress = Shorten(clientAddress, ClientAddressMaxLength),
            UserAgent = Shorten(userAgent, UserAgentMaxLength),
        };
    }

    /// <summary>Die Sitzung ist weder beendet noch abgelaufen noch zu lange untätig.</summary>
    public bool IsActive(DateTimeOffset now, TimeSpan idleTimeout) =>
        EndedAt is null && now < ExpiresAt && now - LastSeenAt < idleTimeout;

    /// <summary>
    /// Vermerkt Aktivität. Um nicht bei jeder Anfrage zu schreiben, wird der Zeitpunkt nur
    /// nachgeführt, wenn der letzte Vermerk älter als <paramref name="minimumInterval"/> ist.
    /// </summary>
    /// <returns><c>true</c>, wenn der Zeitpunkt nachgeführt wurde.</returns>
    public bool Touch(DateTimeOffset now, TimeSpan minimumInterval)
    {
        if (EndedAt is not null || now - LastSeenAt < minimumInterval)
        {
            return false;
        }

        LastSeenAt = now;
        return true;
    }

    public void End(DateTimeOffset now, string reason)
    {
        if (EndedAt is not null)
        {
            return;
        }

        EndedAt = now;
        EndReason = Shorten(reason, EndReasonMaxLength);
    }

    private static string Shorten(string? value, int maxLength)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }
}
