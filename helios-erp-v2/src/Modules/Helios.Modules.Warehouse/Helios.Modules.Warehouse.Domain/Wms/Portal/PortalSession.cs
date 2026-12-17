using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

/// <summary>
/// Sitzung eines Portalkontos (Tabelle <c>wms_portal_sessions</c>; Aufbau wie die interne Sitzung <c>Session</c>). Gespeichert
/// wird nur der Hash des Tokens aus dem Cookie <c>__Host-helios_portal</c>. Sie endet nach 60 Minuten ohne Aktivität,
/// spätestens nach 12 Stunden (Einstellungen), beim Abmelden und bei Änderungen am Konto (WR-P07; Original: Token
/// praktisch unbefristet, S5).
/// </summary>
public sealed class PortalSession : AggregateRoot<PortalSessionId>, ITenantScoped
{
    private PortalSession(PortalSessionId id)
        : base(id)
    {
    }

    private PortalSession()
    {
    }

    public Guid TenantId { get; private set; }

    public PortalAccountId AccountId { get; private set; }

    /// <summary>SHA-256 des Sitzungs-Tokens.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastSeenAt { get; private set; }

    /// <summary>Spätestes Ende, unabhängig von der Aktivität.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>Grund des Endes (<see cref="PortalSessionEndReasons"/>).</summary>
    public string? EndReason { get; private set; }

    public string ClientAddress { get; private set; } = string.Empty;

    public string UserAgent { get; private set; } = string.Empty;

    /// <summary>Beginnt eine Sitzung nach erfolgreicher Anmeldung.</summary>
    public static PortalSession Start(
        Guid tenantId,
        PortalAccountId accountId,
        string tokenHash,
        DateTimeOffset now,
        TimeSpan absolute,
        string clientAddress,
        string userAgent)
    {
        if (tenantId == Guid.Empty || accountId.IsEmpty)
        {
            throw new ArgumentException("Mandant und Konto müssen angegeben sein.");
        }

        if (absolute <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(absolute), "Die Höchstdauer muss grösser als null sein.");
        }

        return new PortalSession(PortalSessionId.New())
        {
            TenantId = tenantId,
            AccountId = accountId,
            TokenHash = PortalTokenHash.Require(tokenHash),
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = now.Add(absolute),
            ClientAddress = PortalText.Shorten(clientAddress, PortalLimits.ClientAddressMaxLength),
            UserAgent = PortalText.Shorten(userAgent, PortalLimits.UserAgentMaxLength),
        };
    }

    /// <summary>Weder beendet noch abgelaufen noch zu lange untätig.</summary>
    public bool IsActive(DateTimeOffset now, TimeSpan idle) =>
        EndedAt is null && !PortalSessionRules.IsExpired(CreatedAt, LastSeenAt, now, idle, ExpiresAt - CreatedAt);

    /// <summary>
    /// Vermerkt Aktivität. Um nicht bei jeder Anfrage zu schreiben, nur wenn der letzte Vermerk mindestens
    /// <paramref name="minimumInterval"/> zurückliegt (wie die interne Sitzung).
    /// </summary>
    /// <returns><c>true</c>, wenn der Zeitpunkt nachgeführt wurde.</returns>
    public bool Touch(DateTimeOffset now, TimeSpan minimumInterval = default)
    {
        if (EndedAt is not null || now < LastSeenAt || now - LastSeenAt < minimumInterval)
        {
            return false;
        }

        LastSeenAt = now;
        return true;
    }

    /// <summary>Beendet die Sitzung; ein zweiter Aufruf ändert nichts.</summary>
    public void End(DateTimeOffset now, string reason)
    {
        if (EndedAt is not null)
        {
            return;
        }

        EndedAt = now;
        EndReason = PortalText.Shorten(reason, PortalLimits.EndReasonMaxLength);
    }
}
