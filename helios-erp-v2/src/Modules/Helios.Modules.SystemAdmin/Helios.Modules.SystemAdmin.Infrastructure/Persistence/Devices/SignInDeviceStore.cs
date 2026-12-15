using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity.Devices;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Devices;

/// <summary>Datenzugriff für Handgeräte und die Anmeldung mit Personal-Nr. und PIN.</summary>
/// <remarks>
/// Wie <see cref="IdentityStore"/>: Die Anmeldung am Gerät läuft, bevor die Firma der Anfrage
/// feststeht. Abfragen auf Geräte schalten deshalb die Abfragefilter des Kontexts aus und nennen
/// Firma und Lösch-Markierung ausdrücklich. Alle gelieferten Geräte, Benutzer und Sitzungen werden von
/// EF Core verfolgt. Jede Abfrage läuft über einen Index und ist begrenzt.
/// </remarks>
internal sealed class SignInDeviceStore(SystemAdminDbContext context) : ISignInDeviceStore
{
    private IQueryable<SignInDevice> Devices =>
        context.Set<SignInDevice>()
            .IgnoreQueryFilters()
            .AsTracking()
            .Where(device => !device.IsDeleted);

    /// <summary>
    /// Über den Index <c>ix_users_abacus_number</c>. Nicht gesperrte zuerst, damit die Begrenzung nie einen
    /// aktiven Benutzer hinter gesperrten Altkonten abschneidet.
    /// </summary>
    public async Task<IReadOnlyList<User>> FindUsersByAbacusNumberAsync(int abacusNumber, CancellationToken cancellationToken) =>
        await context.Users
            .AsTracking()
            .Where(user => user.AbacusNumber == abacusNumber)
            .OrderBy(user => user.IsLocked)
            .ThenBy(user => user.Id)
            .Take(ISignInDeviceStore.MaxUsersPerPersonnelNumber)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>Über den eindeutigen Teilindex <see cref="SignInDeviceConfiguration.SecretHashIndexName"/>.</summary>
    public Task<SignInDevice?> FindDeviceBySecretHashAsync(string secretHash, CancellationToken cancellationToken) =>
        Devices.FirstOrDefaultAsync(device => device.SecretHash == secretHash, cancellationToken);

    /// <summary>Über den eindeutigen Teilindex <see cref="SignInDeviceConfiguration.EnrollmentCodeHashIndexName"/>.</summary>
    public Task<SignInDevice?> FindDeviceByEnrollmentHashAsync(string codeHash, CancellationToken cancellationToken) =>
        Devices.FirstOrDefaultAsync(device => device.EnrollmentCodeHash == codeHash, cancellationToken);

    public Task<SignInDevice?> GetDeviceAsync(SignInDeviceId deviceId, TenantId companyId, CancellationToken cancellationToken) =>
        Devices.FirstOrDefaultAsync(device => device.Id == deviceId && device.TenantId == companyId.Value, cancellationToken);

    /// <summary>Über den Index <see cref="SignInDeviceConfiguration.TenantNameIndexName"/>.</summary>
    public async Task<IReadOnlyList<SignInDevice>> ListDevicesAsync(TenantId companyId, CancellationToken cancellationToken) =>
        await Devices
            .Where(device => device.TenantId == companyId.Value)
            .OrderBy(device => device.Name)
            .ThenBy(device => device.Id)
            .Take(ISignInDeviceStore.MaxDevicesPerCompany)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task AddDeviceAsync(SignInDevice device, CancellationToken cancellationToken) =>
        await context.Set<SignInDevice>().AddAsync(device, cancellationToken).ConfigureAwait(false);

    /// <summary>Über den Index <c>ix_sessions_device_id_expires_at</c>.</summary>
    public async Task<IReadOnlyList<Session>> ListOpenSessionsOfDeviceAsync(
        SignInDeviceId deviceId,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        await context.Sessions
            .AsTracking()
            .Where(session => session.DeviceId == deviceId && session.ExpiresAt > now && session.EndedAt == null)
            .OrderByDescending(session => session.ExpiresAt)
            .Take(ISignInDeviceStore.MaxOpenSessions)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>Über den Index <c>ix_sessions_user_id</c>.</summary>
    public async Task<IReadOnlyList<Session>> ListOpenDeviceSessionsAsync(
        UserId userId,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        await context.Sessions
            .AsTracking()
            .Where(session => session.UserId == userId
                && session.DeviceId != null
                && session.ExpiresAt > now
                && session.EndedAt == null)
            .OrderByDescending(session => session.ExpiresAt)
            .Take(ISignInDeviceStore.MaxOpenSessions)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<UserId, string>> GetUserNamesAsync(
        IReadOnlyCollection<UserId> userIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return new Dictionary<UserId, string>();
        }

        var ids = userIds.Distinct().ToList();
        var users = await context.Users
            .IgnoreQueryFilters()
            .Where(user => ids.Contains(user.Id))
            .Select(user => new { user.Id, user.UserName })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return users.ToDictionary(user => user.Id, user => user.UserName);
    }
}
