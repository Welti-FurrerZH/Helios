using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Identity;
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
/// </remarks>
public sealed class SessionAuthenticator(IIdentityStore store, IDateTimeProvider clock, AuthOptions options)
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
        if (!session.IsActive(now, options.SessionIdleTimeout))
        {
            return await EndAsync(session, now, SessionEndReason.Expired, cancellationToken).ConfigureAwait(false);
        }

        var principal = await BuildPrincipalAsync(session, now, cancellationToken).ConfigureAwait(false);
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

        var companyId = TenantId.From(session.TenantId);

        var user = await store.GetUserAsync(session.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null || user.IsLocked)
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

        // Solange das Passwort ersetzt werden muss, gibt es keine Rechte: die Oberfläche
        // lässt dann nur den Passwortwechsel zu, und der Server setzt das durch.
        var mustChange = user.MustChangePassword;
        IReadOnlySet<string> permissions = mustChange
            ? new HashSet<string>(StringComparer.Ordinal)
            : MenuCatalog.Default.PermissionsFor(role, membership.IsAdministrator);
        IReadOnlyDictionary<string, AccessRights> access = mustChange
            ? new Dictionary<string, AccessRights>(StringComparer.Ordinal)
            : role.Access.ToDictionary(entry => entry.ScreenKey, entry => entry.Rights, StringComparer.Ordinal);

        return new SessionPrincipal(
            session.Id,
            user.Id,
            user.UserName,
            user.DisplayName,
            companyId,
            company.Name,
            role.Id,
            role.Name,
            membership.IsAdministrator,
            mustChange,
            user.LanguageCode,
            user.WorkLanguageCode,
            Earliest(session.ExpiresAt, now.Add(options.SessionIdleTimeout)),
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
        };
    }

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
