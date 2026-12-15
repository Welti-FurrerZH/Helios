using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity.Devices;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Identity;

/// <summary>
/// Prüft das Sitzungs-Token einer Anfrage und stellt zusammen, was über die Sitzung gilt.
/// </summary>
/// <remarks>
/// Benutzer, Firma, Firmenzuordnung, Rolle und Bereich werden bei jeder Anfrage frisch
/// gelesen. Eine Sperre, ein geändertes Recht oder ein anderer Bereich wirkt damit sofort und
/// nicht erst nach einer neuen Anmeldung wie im Altsystem. Der Bereich kostet genau einen
/// Lesezugriff, und nur bei Zuordnungen, die einen Bereich haben.
/// <para>
/// Eine Sitzung an einem Handgerät (<see cref="Session.DeviceId"/>) hat eigene Grenzen (WR-S05): sie
/// endet nach <see cref="AuthOptions.DeviceSessionIdleMinutes"/> ohne Aktivität und sobald das Gerät
/// gesperrt ist; sie trägt nur die Rechte der Bereiche am Gerät (<see cref="AuthOptions.DevicePermissionPrefixesOrDefault"/>,
/// Vorgabe Handscanner und Tracking) und nie das Kennzeichen «Administrator». Eine PIN mit sechs Ziffern
/// soll nicht die Rechte des Arbeitsplatzes öffnen.
/// </para>
/// </remarks>
/// <param name="devices">
/// Datenzugriff der Handgeräte. Fehlt er, gilt jede Sitzung an einem Handgerät als beendet.
/// </param>
public sealed class SessionAuthenticator(
    IIdentityStore store,
    IDateTimeProvider clock,
    AuthOptions options,
    ISignInDeviceStore? devices = null)
{
    /// <summary>Die letzte Aktivität wird höchstens einmal je Minute nachgeführt.</summary>
    private static readonly TimeSpan TouchInterval = TimeSpan.FromMinutes(1);

    /// <summary>Liefert die Sitzung zum Token oder <c>null</c>, wenn es keine gültige gibt.</summary>
    /// <param name="token">Das Sitzungs-Token aus dem Cookie.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    /// <param name="countAsActivity">
    /// <c>false</c> für Anfragen, die die Oberfläche von selbst stellt (Abfrage der Sitzung):
    /// sie dürfen eine untätige Sitzung nicht am Leben halten.
    /// </param>
    public async Task<SessionPrincipal?> AuthenticateAsync(string? token, CancellationToken cancellationToken, bool countAsActivity = true)
    {
        if (!SessionTokens.HasValidFormat(token))
        {
            return null;
        }

        var session = await store.FindSessionByTokenHashAsync(SessionTokens.Hash(token!), cancellationToken).ConfigureAwait(false);
        if (session is null || session.EndedAt is not null)
        {
            return null;
        }

        var now = clock.UtcNow;
        if (!session.IsActive(now, IdleTimeoutOf(session)))
        {
            return await EndAsync(session, now, SessionEndReason.Expired, cancellationToken).ConfigureAwait(false);
        }

        SignInDevice? device = null;
        if (session.DeviceId is { } deviceId)
        {
            device = await FindUsableDeviceAsync(deviceId, session.TenantId, cancellationToken).ConfigureAwait(false);
            if (device is null)
            {
                return await EndAsync(session, now, SessionEndReason.DeviceBlocked, cancellationToken).ConfigureAwait(false);
            }
        }

        var principal = await BuildPrincipalCoreAsync(session, device, now, cancellationToken).ConfigureAwait(false);
        if (principal is null)
        {
            return await EndAsync(session, now, SessionEndReason.AccessRevoked, cancellationToken).ConfigureAwait(false);
        }

        if (countAsActivity && session.Touch(now, TouchInterval))
        {
            await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return principal;
    }

    /// <summary>
    /// Stellt die Angaben einer Sitzung zusammen. Liefert <c>null</c>, wenn der Benutzer in
    /// der Firma nicht mehr arbeiten darf (gelöscht, gesperrt, Zuordnung oder Rolle entfernt,
    /// Anmeldung in der Firma nicht mehr erlaubt).
    /// </summary>
    public async Task<SessionPrincipal?> BuildPrincipalAsync(Session session, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);

        SignInDevice? device = null;
        if (session.DeviceId is { } deviceId)
        {
            device = await FindUsableDeviceAsync(deviceId, session.TenantId, cancellationToken).ConfigureAwait(false);
            if (device is null)
            {
                return null;
            }
        }

        return await BuildPrincipalCoreAsync(session, device, now, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Untätigkeitsgrenze der Sitzung: am Handgerät eine eigene, kürzere.</summary>
    public TimeSpan IdleTimeoutOf(Session session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.IsDeviceSession ? options.DeviceSessionIdleTimeout : options.SessionIdleTimeout;
    }

    /// <summary>Das Gerät der Sitzung, wenn es in der Firma der Sitzung besteht und nicht gesperrt ist.</summary>
    private async Task<SignInDevice?> FindUsableDeviceAsync(SignInDeviceId deviceId, Guid companyId, CancellationToken cancellationToken)
    {
        if (devices is null)
        {
            return null;
        }

        var device = await devices.GetDeviceAsync(deviceId, TenantId.From(companyId), cancellationToken).ConfigureAwait(false);
        return device is { IsBlocked: false, IsEnrolled: true } ? device : null;
    }

    private async Task<SessionPrincipal?> BuildPrincipalCoreAsync(
        Session session,
        SignInDevice? device,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var companyId = TenantId.From(session.TenantId);
        var onDevice = device is not null;

        var user = await store.GetUserAsync(session.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null || user.IsLocked || (onDevice && !user.HasDevicePin))
        {
            return null;
        }

        var company = await store.GetCompanyAsync(companyId, cancellationToken).ConfigureAwait(false);
        if (company is null || !company.IsLoginAllowed)
        {
            return null;
        }

        var membership = await store.FindMembershipAsync(user.Id, companyId, cancellationToken).ConfigureAwait(false);
        if (membership is null)
        {
            return null;
        }

        var role = await store.GetRoleAsync(membership.RoleId, companyId, cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            return null;
        }

        // Der Bereich der Zuordnung. Ist er gelöscht, arbeitet die Sitzung ohne Bereich weiter.
        var department = membership.DepartmentId is { } departmentId
            ? await store.FindSessionDepartmentAsync(departmentId, companyId, cancellationToken).ConfigureAwait(false)
            : null;

        // Solange das Passwort (am Handgerät: die Start-PIN) ersetzt werden muss, gibt es keine
        // Rechte: die Oberfläche lässt dann nur den Wechsel zu, und der Server setzt das durch.
        var mustChange = onDevice ? user.DevicePinMustChange : user.MustChangePassword;
        var isAdministrator = membership.IsAdministrator && !onDevice;
        IReadOnlySet<string> permissions = mustChange
            ? new HashSet<string>(StringComparer.Ordinal)
            : MenuCatalog.Default.PermissionsFor(role, isAdministrator);
        IReadOnlyDictionary<string, AccessRights> access = mustChange
            ? new Dictionary<string, AccessRights>(StringComparer.Ordinal)
            : role.Access.ToDictionary(entry => entry.ScreenKey, entry => entry.Rights, StringComparer.Ordinal);

        if (onDevice && !mustChange)
        {
            (permissions, access) = RestrictToDevice(permissions, access);
        }

        var idleTimeout = onDevice ? options.DeviceSessionIdleTimeout : options.SessionIdleTimeout;

        return new SessionPrincipal(
            session.Id,
            user.Id,
            user.UserName,
            user.DisplayName,
            companyId,
            company.Name,
            role.Id,
            role.Name,
            isAdministrator,
            mustChange && !onDevice,
            user.LanguageCode,
            user.WorkLanguageCode,
            Earliest(session.ExpiresAt, now.Add(idleTimeout)),
            permissions,
            access)
        {
            Department = department is null
                ? null
                : new SessionDepartment(department.Id, department.Number, department.Abbreviation, department.Name),
            CurrencyId = company.CurrencyId,
            IsInvoiceValueDateEditable = company.IsInvoiceValueDateEditable,
            PeriodClosingDate = company.PeriodClosingDate,

            // Altsystem (xsp_Authenticate): je Drucker einzeln der der Zuordnung, sonst der der Firma.
            Printer1 = FirstFilled(membership.Printer1, company.RedPaperPrinter),
            Printer2 = FirstFilled(membership.Printer2, company.BluePaperPrinter),
            Printer3 = FirstFilled(membership.Printer3, company.InvoicePrinter),

            // Altsystem: Verzeichnis des Bereichs. Hat der Bereich keines oder gibt es keinen
            // Bereich, gilt das der Firma.
            ExportPath = FirstFilled(department?.SavePath, company.SavePath),

            DeviceId = device?.Id,
            DeviceName = device?.Name ?? string.Empty,
            MustChangeDevicePin = onDevice && mustChange,
        };
    }

    /// <summary>
    /// Am Handgerät gelten nur das Anmelderecht und die Rechte und Masken, deren Schlüssel mit einem der
    /// Anfänge aus <see cref="AuthOptions.DevicePermissionPrefixesOrDefault"/> beginnt (WR-S06; Tracking
    /// am Gerät WR-T70).
    /// </summary>
    private (IReadOnlySet<string> Permissions, IReadOnlyDictionary<string, AccessRights> Access) RestrictToDevice(
        IReadOnlySet<string> permissions,
        IReadOnlyDictionary<string, AccessRights> access)
    {
        var prefixes = options.DevicePermissionPrefixesOrDefault();
        var allowed = new HashSet<string>(
            permissions.Where(permission => permission == options.DeviceSignInPermission || StartsWithAny(permission, prefixes)),
            StringComparer.Ordinal);
        var screens = access
            .Where(entry => MenuCatalog.Default.Find(entry.Key)?.PermissionPrefix is { } screenPrefix
                && StartsWithAny(screenPrefix + ".", prefixes))
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
        return (allowed, screens);
    }

    private static bool StartsWithAny(string key, IReadOnlyList<string> prefixes) =>
        prefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal));

    /// <summary>Der erste Wert, der mehr als Leerraum enthält, ohne Leerraum am Rand; sonst leer.</summary>
    private static string FirstFilled(string? preferred, string? fallback)
    {
        if (!string.IsNullOrWhiteSpace(preferred))
        {
            return preferred.Trim();
        }

        return string.IsNullOrWhiteSpace(fallback) ? string.Empty : fallback.Trim();
    }

    private async Task<SessionPrincipal?> EndAsync(Session session, DateTimeOffset now, string reason, CancellationToken cancellationToken)
    {
        session.End(now, reason);
        await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    private static DateTimeOffset Earliest(DateTimeOffset first, DateTimeOffset second) => first < second ? first : second;
}
