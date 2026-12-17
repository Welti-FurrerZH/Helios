using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;

/// <summary>
/// Protokoll <c>wms_portal_events</c> (WR-P61): hängt an den Kontext an, gespeichert mit dem Befehl. Mandant und Handelnder
/// kommen aus dem Portal-Kontext (<c>portal:&lt;Konto-Id&gt;</c>), sonst aus Mandantenkontext und angemeldetem Benutzer
/// (interne Verwaltung, Hintergrunddienst).
/// </summary>
internal sealed class PortalEventLog(
    WarehouseDbContext context,
    IPortalRequestContext portal,
    ICurrentUser currentUser,
    ITenantContext tenantContext,
    IDateTimeProvider clock) : IPortalEventLog
{
    /// <summary>Handelnder ohne Benutzer (wie <c>AuditingInterceptor.SystemUser</c>).</summary>
    public const string SystemActor = "system";

    public void Append(string kind, Guid? wmsClientId, PortalAccountId? accountId, Guid? subjectId, string? detail)
    {
        var principal = portal.Current;
        var tenantId = principal?.TenantId ?? (tenantContext.HasTenant ? tenantContext.CurrentTenant.Value : Guid.Empty);
        if (tenantId == Guid.Empty)
        {
            return;
        }

        var actor = principal is not null
            ? PortalActors.ForAccount(principal.AccountId)
            : string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemActor : currentUser.UserName;

        context.Set<PortalEvent>().Add(PortalEvent.Create(
            tenantId,
            wmsClientId ?? principal?.WmsClientId,
            accountId,
            kind,
            clock.UtcNow,
            actor,
            subjectId,
            detail));
    }
}

/// <summary>Zuordnung <c>tblUser.intUserID</c> → Portalkonto für Teil 1 (B-6); in Abschnitten zu 500 Ids.</summary>
internal sealed class PortalAccountLookup(WarehouseDbContext context) : IPortalAccountLookup
{
    public async Task<IReadOnlyDictionary<int, Guid>> MapLegacyUsersAsync(IReadOnlyCollection<int> legacyUserIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(legacyUserIds);
        var result = new Dictionary<int, Guid>();
        foreach (var chunk in WmsModelBuilding.InChunks(legacyUserIds))
        {
            var rows = await ByLegacyUsers(context.Set<PortalAccount>(), chunk).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var row in rows)
            {
                result.TryAdd(row.LegacyUserId, row.AccountId.Value);
            }
        }

        return result;
    }

    /// <summary>Konten zu alten Benutzer-Ids (Index <c>tenant_legacy_user</c>); höchstens 500 Ids je Abfrage.</summary>
    internal static IQueryable<LegacyUserRow> ByLegacyUsers(IQueryable<PortalAccount> accounts, int[] legacyUserIds) =>
        accounts
            .Where(account => account.LegacyUserId != null && legacyUserIds.Contains(account.LegacyUserId.Value))
            .OrderBy(account => account.LegacyUserId)
            .ThenBy(account => account.Id)
            .Select(account => new LegacyUserRow(account.LegacyUserId!.Value, account.Id));

    internal sealed record LegacyUserRow(int LegacyUserId, PortalAccountId AccountId);
}

/// <summary>Passwort-Hash der Portalkonten über den gemeinsamen <see cref="IPasswordHasher"/> (V-P1); keine eigene Kryptografie.</summary>
internal sealed class PortalPasswordHasher(IPasswordHasher hasher) : IPortalPasswordHasher
{
    public string Hash(string password) => hasher.Hash(password);

    /// <summary>Ohne gespeicherten Hash (eingeladenes Konto) dieselbe Rechenzeit, Ergebnis «falsch».</summary>
    public bool Verify(string hash, string password)
    {
        if (string.IsNullOrEmpty(hash))
        {
            hasher.VerifyAgainstNothing(password);
            return false;
        }

        return hasher.Verify(hash, password).Succeeded;
    }

    public void VerifyAgainstNothing(string password) => hasher.VerifyAgainstNothing(password);
}
