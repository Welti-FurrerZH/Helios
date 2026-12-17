namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

// Datenzugriff des Kundenportals (Entwurf «Kundenportal» 8.2). Jede Liste ist begrenzt und läuft über einen Index (3.7);
// gespeichert wird einmal je Befehl über IUnitOfWork. Wo nicht anders vermerkt, gilt der Mandant der Anfrage.

/// <summary>Portalkonten.</summary>
public interface IPortalAccountRepository
{
    Task<PortalAccount?> GetAsync(PortalAccountId id, CancellationToken cancellationToken);

    /// <summary>Konto zur normalisierten E-Mail über alle Mandanten (Anmeldung, Eindeutigkeit; ohne gelöschte).</summary>
    Task<PortalAccount?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);

    Task<PortalAccount?> FindByLegacyIdentityIdAsync(string legacyIdentityId, CancellationToken cancellationToken);

    /// <summary>Konten eines Lagerkunden nach E-Mail; deaktivierte nur auf Wunsch (WR-P12).</summary>
    Task<IReadOnlyList<PortalAccount>> ListByClientAsync(Guid wmsClientId, bool includeDeactivated, CancellationToken cancellationToken);

    /// <summary>Konten «eingeladen», eines Lagerkunden oder aller (Stichtag, 7.4 W-P2).</summary>
    Task<IReadOnlyList<PortalAccount>> ListPendingInvitationsAsync(Guid? wmsClientId, CancellationToken cancellationToken);

    /// <summary>Gibt es ein nicht deaktiviertes Konto mit dieser Rolle (WR-P20)?</summary>
    Task<bool> AnyActiveWithRoleAsync(PortalRoleId roleId, CancellationToken cancellationToken);

    void Add(PortalAccount account);
}

/// <summary>Portalrollen.</summary>
public interface IPortalRoleRepository
{
    Task<PortalRole?> GetAsync(PortalRoleId id, CancellationToken cancellationToken);

    /// <summary>Rollen nach Nummer; inaktive nur auf Wunsch.</summary>
    Task<IReadOnlyList<PortalRole>> ListAsync(bool includeInactive, CancellationToken cancellationToken);

    Task<PortalRole?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken);

    void Add(PortalRole role);
}

/// <summary>Rechte je Lagerkunde (Kopf mit Zeilen).</summary>
public interface IPortalAccessRepository
{
    Task<PortalAccessProfile?> GetByClientAsync(Guid wmsClientId, CancellationToken cancellationToken);

    void Add(PortalAccessProfile profile);
}

/// <summary>Einmal-Links.</summary>
public interface IPortalTokenRepository
{
    /// <summary>Link zum Hash über alle Mandanten (der Link trägt keinen Mandanten).</summary>
    Task<PortalCredentialToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>Offene (weder benutzte noch widerrufene) Links eines Kontos und Zwecks.</summary>
    Task<IReadOnlyList<PortalCredentialToken>> ListOpenAsync(PortalAccountId accountId, PortalTokenPurpose purpose, CancellationToken cancellationToken);

    void Add(PortalCredentialToken token);
}

/// <summary>Portalsitzungen.</summary>
public interface IPortalSessionRepository
{
    /// <summary>Sitzung zum Hash über alle Mandanten (vor der Prüfung steht der Mandant nicht fest).</summary>
    Task<PortalSession?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>Nicht beendete Sitzungen eines Kontos (zum Beenden, WR-P07).</summary>
    Task<IReadOnlyList<PortalSession>> ListActiveAsync(PortalAccountId accountId, CancellationToken cancellationToken);

    void Add(PortalSession session);
}

/// <summary>Adressbuch.</summary>
public interface IPortalAddressRepository
{
    /// <summary>Adresse des Lagerkunden; eine fremde Id ergibt <c>null</c> wie eine unbekannte (WR-P23).</summary>
    Task<PortalAddress?> GetAsync(Guid wmsClientId, PortalAddressId id, CancellationToken cancellationToken);

    /// <summary>Nächste Nummer je Lagerkunde (höchste + 1).</summary>
    Task<int> NextNumberAsync(Guid wmsClientId, CancellationToken cancellationToken);

    Task<PortalAddress?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken);

    void Add(PortalAddress address);
}

/// <summary>Portal-Einstellungen je Lagerkunde.</summary>
public interface IPortalClientSettingsRepository
{
    Task<PortalClientSettings?> GetByClientAsync(Guid wmsClientId, CancellationToken cancellationToken);

    void Add(PortalClientSettings settings);
}

/// <summary>Ausgangsliste.</summary>
public interface IPortalNotificationRepository
{
    /// <summary>Fällige offene Benachrichtigungen des Mandanten, älteste zuerst, höchstens <paramref name="take"/>.</summary>
    Task<IReadOnlyList<PortalNotification>> ListDueAsync(DateTimeOffset now, int take, CancellationToken cancellationToken);

    Task<PortalNotification?> GetAsync(PortalNotificationId id, CancellationToken cancellationToken);

    void Add(PortalNotification notification);
}
