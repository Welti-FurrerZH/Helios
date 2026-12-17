using Helios.Modules.Warehouse.Domain.Wms.Portal;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;

/// <summary>
/// Zugriff auf Konten, Sitzungen, Einmal-Links und Protokoll des Portals mit ausdrücklich genanntem Mandanten.
/// </summary>
/// <remarks>
/// <para>
/// Vor der Anmeldung (Anmelden, «Passwort vergessen», Einmal-Links) und bei der Prüfung der Sitzung gibt es weder einen
/// angemeldeten Benutzer noch einen Mandanten; die Repositories des Portal-Kerns sähen dann keine Zeile. Darum nennt
/// jede Methode den Mandanten selbst: aus der Sitzung, dem Link oder dem Konto, nie aus der Anfrage (WR-P01). Nur die
/// Suche nach der E-Mail und nach dem Hash eines Tokens laufen über alle Mandanten; beide Werte sind eindeutig.
/// </para>
/// <para>
/// Gelöschte Zeilen sind nie sichtbar. Alle Listen sind begrenzt und laufen über die Indizes des Entwurfs (3.7).
/// Geladene Einträge werden in derselben Speicherung wie der Befehl geschrieben; <see cref="SaveChangesAsync"/> braucht
/// es nur, wo ein scheiternder Befehl trotzdem etwas festhalten muss (Fehlversuche).
/// </para>
/// </remarks>
public interface IPortalAccountStore
{
    /// <summary>Konto nach der normalisierten E-Mail, über alle Mandanten; <c>null</c> ohne Treffer.</summary>
    Task<PortalAccount?> FindAccountByEmailAsync(string normalizedEmail, CancellationToken ct);

    /// <summary>Ist die E-Mail schon vergeben (über alle Mandanten, ohne gelöschte; WR-P01)?</summary>
    /// <param name="normalizedEmail">Die normalisierte E-Mail.</param>
    /// <param name="exceptAccountId">Dieses Konto zählt nicht (Ändern).</param>
    /// <param name="ct">Abbruchsignal.</param>
    Task<bool> IsEmailTakenAsync(string normalizedEmail, PortalAccountId? exceptAccountId, CancellationToken ct);

    /// <summary>Ein Konto des Mandanten.</summary>
    Task<PortalAccount?> GetAccountAsync(Guid tenantId, PortalAccountId accountId, CancellationToken ct);

    /// <summary>Konten eines Lagerkunden (höchstens <see cref="PortalAccountLimits.MaxAccountsPerClient"/>).</summary>
    Task<IReadOnlyList<PortalAccount>> ListAccountsAsync(Guid tenantId, Guid wmsClientId, bool includeDeactivated, CancellationToken ct);

    /// <summary>Legt ein Konto im Mandanten an (Einladung im Portal).</summary>
    void AddAccount(Guid tenantId, PortalAccount account);

    /// <summary>Eine Portalrolle des Mandanten.</summary>
    Task<PortalRole?> GetRoleAsync(Guid tenantId, PortalRoleId roleId, CancellationToken ct);

    /// <summary>Portalrollen des Mandanten nach Nummer.</summary>
    Task<IReadOnlyList<PortalRole>> ListRolesAsync(Guid tenantId, bool includeInactive, CancellationToken ct);

    /// <summary>Die freigegebenen Funktionen einer Rolle beim Lagerkunden (WR-P14); leer ohne Rechte-Kopf.</summary>
    Task<IReadOnlySet<string>> GetFunctionsAsync(Guid tenantId, Guid wmsClientId, PortalRoleId roleId, CancellationToken ct);

    /// <summary>Lagerkunde und Freigabe des Portals (WR-P06); <c>null</c>, wenn der Lagerkunde fehlt.</summary>
    Task<PortalClientGate?> GetClientGateAsync(Guid tenantId, Guid wmsClientId, CancellationToken ct);

    /// <summary>Sitzung nach dem Hash ihres Tokens, über alle Mandanten.</summary>
    Task<PortalSession?> FindSessionAsync(string tokenHash, CancellationToken ct);

    /// <summary>Eine Sitzung des Mandanten.</summary>
    Task<PortalSession?> GetSessionAsync(Guid tenantId, PortalSessionId sessionId, CancellationToken ct);

    /// <summary>Die nicht beendeten Sitzungen eines Kontos.</summary>
    Task<IReadOnlyList<PortalSession>> ListOpenSessionsAsync(Guid tenantId, PortalAccountId accountId, CancellationToken ct);

    /// <summary>Die nicht beendeten Sitzungen aller Konten eines Lagerkunden (Sperre des Portals, WR-P07).</summary>
    Task<IReadOnlyList<PortalSession>> ListOpenSessionsOfClientAsync(Guid tenantId, Guid wmsClientId, CancellationToken ct);

    /// <summary>Legt eine Sitzung an.</summary>
    void AddSession(PortalSession session);

    /// <summary>Einmal-Link nach dem Hash seines Tokens, über alle Mandanten.</summary>
    Task<PortalCredentialToken?> FindTokenAsync(string tokenHash, CancellationToken ct);

    /// <summary>Die weder benutzten noch widerrufenen Links eines Kontos; ohne Zweck alle.</summary>
    Task<IReadOnlyList<PortalCredentialToken>> ListOpenTokensAsync(
        Guid tenantId,
        PortalAccountId accountId,
        PortalTokenPurpose? purpose,
        CancellationToken ct);

    /// <summary>Legt einen Einmal-Link an.</summary>
    void AddToken(PortalCredentialToken token);

    /// <summary>
    /// Konten mit offener Einladung: ein noch gültiger Einladungslink oder eine noch nicht gesendete Mail «Einladung».
    /// </summary>
    Task<IReadOnlySet<PortalAccountId>> ListAccountsWithOpenInvitationAsync(
        Guid tenantId,
        IReadOnlyCollection<PortalAccountId> accountIds,
        DateTimeOffset now,
        CancellationToken ct);

    /// <summary>Noch nicht gesendete Mails der Arten 4 bis 6 (Einladung, Passwort) eines Kontos oder Lagerkunden.</summary>
    Task<IReadOnlyList<PortalNotification>> ListOpenAccountNotificationsAsync(
        Guid tenantId,
        Guid wmsClientId,
        PortalAccountId? accountId,
        CancellationToken ct);

    /// <summary>Legt eine Benachrichtigung in die Ausgangsliste (E-P5).</summary>
    void AddNotification(PortalNotification notification);

    /// <summary>Wie viele Ereignisse dieser Art hat das Konto seit dem Zeitpunkt?</summary>
    Task<int> CountEventsSinceAsync(Guid tenantId, PortalAccountId accountId, string kind, DateTimeOffset since, CancellationToken ct);

    /// <summary>Die letzten Ereignisse eines Kontos, neueste zuerst.</summary>
    Task<IReadOnlyList<PortalEvent>> ListEventsAsync(Guid tenantId, PortalAccountId accountId, int take, CancellationToken ct);

    /// <summary>Hängt ein Ereignis an das Protokoll (WR-P61).</summary>
    void AddEvent(PortalEvent portalEvent);

    /// <summary>Speichert sofort (nur für Fehlversuche und Links, die vor dem Versand bestehen müssen).</summary>
    Task SaveChangesAsync(CancellationToken ct);

    /// <summary>Liest das Konto nach einem Versionskonflikt neu.</summary>
    Task ReloadAsync(PortalAccount account, CancellationToken ct);
}

/// <summary>Lagerkunde eines Kontos mit der Freigabe des Portals.</summary>
/// <param name="ClientId">Der Lagerkunde.</param>
/// <param name="Number">Nummer (= Kundennummer).</param>
/// <param name="Name">Name.</param>
/// <param name="IsDeleted">Der Lagerkunde ist gelöscht.</param>
/// <param name="IsPortalEnabled">«Portal freigegeben» der Portal-Einstellungen (ohne Einstellungen: nein).</param>
public sealed record PortalClientGate(Guid ClientId, int Number, string Name, bool IsDeleted, bool IsPortalEnabled)
{
    /// <summary>Anmelden ist möglich (WR-P06).</summary>
    public bool AllowsSignIn => !IsDeleted && IsPortalEnabled;
}
