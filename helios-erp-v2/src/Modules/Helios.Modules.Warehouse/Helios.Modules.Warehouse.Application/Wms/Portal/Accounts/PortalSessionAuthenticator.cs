using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;

/// <summary>
/// Prüft das Sitzungs-Token einer Portalanfrage (WR-P07, WR-P19; Original: Bearer-Token ohne Ablauf und ohne Prüfung des
/// Kontos, S5). Reihenfolge: Form des Tokens, Sitzung über den Hash, nicht beendet und nicht abgelaufen, Konto «aktiv»,
/// Lagerkunde vorhanden und Portal freigegeben, Rolle aktiv. Eine abgelaufene Sitzung oder ein entzogener Zugang beendet
/// die Sitzung sofort; Aktivität wird höchstens einmal je Minute geschrieben.
/// </summary>
public sealed class PortalSessionAuthenticator(
    IPortalAccountStore store,
    IDateTimeProvider clock,
    PortalSettings settings,
    ILogger<PortalSessionAuthenticator>? logger = null) : IPortalSessionAuthenticator
{
    public async Task<PortalPrincipal?> AuthenticateAsync(string token, bool countAsActivity, CancellationToken ct)
    {
        if (!SessionTokens.HasValidFormat(token))
        {
            return null;
        }

        var session = await store.FindSessionAsync(SessionTokens.Hash(token), ct).ConfigureAwait(false);
        if (session is null || session.EndedAt is not null)
        {
            return null;
        }

        var now = clock.UtcNow;
        if (!session.IsActive(now, PortalAccountSupport.IdleTimeout(settings)))
        {
            session.End(now, PortalSessionEndReasons.Expired);
            await SaveQuietlyAsync(ct).ConfigureAwait(false);
            return null;
        }

        // Der Mandant kommt aus der Sitzung, nie aus der Anfrage (WR-P01).
        var account = await store.GetAccountAsync(session.TenantId, session.AccountId, ct).ConfigureAwait(false);
        PortalPrincipal? principal = null;
        var reason = "account";
        if (account is not null)
        {
            (principal, _, reason) = await PortalPrincipalBuilder.BuildAsync(store, account, session.Id, ct).ConfigureAwait(false);
        }

        if (principal is null)
        {
            // Konto gesperrt oder deaktiviert, Portal geschlossen, Rolle deaktiviert: Zugang entzogen (WR-P07).
            session.End(now, PortalSessionEndReasons.AccessRevoked);
            await SaveQuietlyAsync(ct).ConfigureAwait(false);
            logger?.LogInformation("Portal: Sitzung {SessionId} beendet, Zugang entzogen ({Reason}).", session.Id.Value, reason);
            return null;
        }

        if (countAsActivity && session.Touch(now, PortalAccountSupport.TouchInterval))
        {
            await SaveQuietlyAsync(ct).ConfigureAwait(false);
        }

        return principal;
    }

    /// <summary>Ein gleichzeitiger Schreibzugriff auf dieselbe Sitzung ist kein Fehler der Anfrage.</summary>
    private async Task SaveQuietlyAsync(CancellationToken ct)
    {
        try
        {
            await store.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (ConcurrencyConflictException)
        {
            // Eine andere Anfrage hat die Sitzung eben geändert; ihr Stand gilt.
        }
    }
}
