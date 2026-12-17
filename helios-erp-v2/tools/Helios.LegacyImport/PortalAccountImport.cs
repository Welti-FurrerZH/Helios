using System.Globalization;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Konten des Portals (Befehl <c>portal-accounts</c>; Entwurf «Kundenportal» 7.1, 7.3). Vorher:
/// <c>wms-clients</c>, <c>portal-access</c> (Portalrollen).
/// </summary>
/// <remarks>
/// Jedes Konto entsteht ohne Passwort: «eingeladen», «gesperrt» oder (Master-Konten) «deaktiviert». Passwörter, deren
/// Hashes und Sicherheitsstempel werden nie gelesen; die Einladungen sendet Helios nach dem Stichtag (7.4 W-P2), die
/// Übernahme sendet keine Mails. Ein späterer Lauf führt Lagerkunde, Rolle und Kontodaten nach, setzt aber nie Passwort,
/// Zustand «aktiv» oder Sitzungen zurück. Der Bericht nennt nur Schlüssel, keine Namen und E-Mail-Adressen.
/// </remarks>
public static class PortalAccountImport
{
    public const string Command = "portal-accounts";

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var accountPath = OrderImportRunner.RequireFile(exportDirectory, PortalImportFiles.Accounts);
        var identityRolePath = OrderImportRunner.RequireFile(exportDirectory, PortalImportFiles.IdentityRoles);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "AspNetUsers, AspNetUserRoles, AspNetRoles, tblUser, tblUserCompany des WMS (ohne Zugangsdaten)",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var clients = await PortalImportLookups.ClientsAsync(warehouse, tenantId, cancellationToken);

        // Rollen über den Index (tenant_id, legacy_id); Konten über (tenant_id, status) bzw. die eindeutigen Indizes
        // legacy_identity_id und normalized_email.
        var roles = await warehouse.Set<PortalRole>().IgnoreQueryFilters().AsNoTracking()
            .Where(role => role.TenantId == tenantId && role.LegacyId != null && !role.IsDeleted)
            .Take(WmsImportLookups.MaxMasterRows + 1)
            .Select(role => new { role.Id, role.LegacyId, role.IsActive })
            .ToListAsync(cancellationToken);
        PortalImportLookups.Limit(roles.Count, "Portalrollen");
        var accounts = await warehouse.Set<PortalAccount>().IgnoreQueryFilters()
            .Where(account => account.TenantId == tenantId && account.LegacyIdentityId != null)
            .Take(WmsImportLookups.MaxMasterRows + 1)
            .ToListAsync(cancellationToken);
        PortalImportLookups.Limit(accounts.Count, "Portalkonten");

        var flow = new PortalAccountImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Clients = clients,
            Roles = roles.GroupBy(role => role.LegacyId!.Value).ToDictionary(group => group.Key, group => (group.First().Id, group.First().IsActive)),
            Accounts = accounts.GroupBy(account => account.LegacyIdentityId!, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal),
            EmailOwnersAsync = async (emails, token) =>
            {
                var owners = new Dictionary<string, PortalEmailOwner>(StringComparer.Ordinal);
                foreach (var block in emails.Chunk(WmsImportLookups.KeyBlock))
                {
                    var rows = await warehouse.Set<PortalAccount>().IgnoreQueryFilters().AsNoTracking()
                        .Where(account => !account.IsDeleted && block.Contains(account.NormalizedEmail))
                        .Select(account => new { account.NormalizedEmail, account.TenantId, account.LegacyIdentityId })
                        .ToListAsync(token);
                    foreach (var row in rows)
                    {
                        owners.TryAdd(row.NormalizedEmail, new PortalEmailOwner(row.TenantId, row.LegacyIdentityId));
                    }
                }

                return owners;
            },
            Persist = async (added, token) =>
            {
                warehouse.AddRange(added);
                await warehouse.SaveChangesAsync(token);
            },
        };

        await flow.RunAsync(accountPath, identityRolePath, cancellationToken);
        return report;
    }
}

/// <summary>Ein Konto in Helios, das eine E-Mail schon belegt (eindeutig über alle Mandanten).</summary>
internal sealed record PortalEmailOwner(Guid TenantId, string? LegacyIdentityId);

/// <summary>Ein Konto, das übernommen werden kann (nach Lagerkunde, Rolle und Anmeldename).</summary>
internal sealed record PortalAccountPlan(
    string IdentityId,
    PortalAccountRow User,
    PortalClientRef Client,
    PortalRoleId RoleId,
    bool IsRoleActive,
    string Email,
    string NormalizedEmail,
    bool IsMainCandidate,
    bool MatchesClientEmail)
{
    public int UserId => User.UserId ?? 0;

    /// <summary>Wird als Master-Konto übernommen (höchstens eines je Lagerkunde).</summary>
    public bool IsMainAccount { get; set; }
}

/// <summary>Ablauf von <c>portal-accounts</c> ohne Datenbank (Nachschlagen und Speichern kommen von aussen).</summary>
internal sealed class PortalAccountImportFlow
{
    public const string NoUser = "Identity-Konto ohne WMS-Benutzer (tblUser.strUserId); nicht übernommen";

    public const string SeveralUsers = "mehrere WMS-Benutzer zum selben Identity-Konto; der erste nicht gelöschte gilt";

    public const string RoleNotPortal = "übernommene Portalrolle (IsWebAPI = 1)";

    public const string ClientNotTaken = "übernommenen Lagerkunden (wms-clients)";

    public const string LoginInvalid = "Anmeldename (UserName) ist keine gültige E-Mail-Adresse; nicht übernommen";

    public const string EmailDiffers = "tblUser.strEMail weicht vom Anmeldenamen ab; der Anmeldename gilt (WF-P13)";

    public const string DuplicateEmail = "Anmeldename doppelt (ohne Rücksicht auf Gross- und Kleinschreibung); das zuerst erfasste Konto gilt, dieses nicht übernommen";

    public const string EmailTaken = "Anmeldename in Helios schon von einem anderen Konto belegt; nicht übernommen";

    public const string LoginChangedActive = "Anmeldename im Altsystem geändert; Konto in Helios aktiv oder deaktiviert, nicht nachgeführt";

    public const string SecondMain = "weiteres Merkmal eines Master-Kontos beim selben Lagerkunden; als gewöhnliches Konto übernommen";

    public const string Rejected = "von der Regel abgelehnt; nicht übernommen";

    public required OrderImportRun Run { get; init; }

    /// <summary>Übernommene Lagerkunden nach altem Schlüssel.</summary>
    public required IReadOnlyDictionary<int, PortalClientRef> Clients { get; init; }

    /// <summary>Portalrollen nach altem Schlüssel (<c>intRoleID</c>).</summary>
    public required IReadOnlyDictionary<int, (PortalRoleId Id, bool IsActive)> Roles { get; init; }

    /// <summary>Vorhandene Konten nach altem Schlüssel (<c>AspNetUsers.Id</c>; verfolgt).</summary>
    public required Dictionary<string, PortalAccount> Accounts { get; init; }

    /// <summary>Konten in Helios je normalisierter E-Mail (alle Mandanten, nicht gelöscht).</summary>
    public required Func<IReadOnlyCollection<string>, CancellationToken, Task<Dictionary<string, PortalEmailOwner>>> EmailOwnersAsync { get; init; }

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    public PortalKeyFindings KeyFindings { get; } = new();

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string accountPath, string identityRolePath, CancellationToken cancellationToken)
    {
        var rows = await PortalImportSource.ReadAsync(accountPath, PortalAccountRow.Parse, allowEmpty: false, cancellationToken);
        var identityRoles = await PortalImportSource.ReadAsync(identityRolePath, PortalIdentityRoleRow.Parse, allowEmpty: true, cancellationToken);
        DescribeIdentityRoles(identityRoles);

        var plans = Plan(rows);
        plans = WithoutDuplicates(plans);
        ChooseMainAccounts(plans);
        var owners = await EmailOwnersAsync([.. plans.Select(plan => plan.NormalizedEmail).Distinct(StringComparer.Ordinal)], cancellationToken);
        var added = new List<object>();
        foreach (var plan in plans)
        {
            Apply(plan, owners, added);
        }

        KeyFindings.WriteTo(Report);
        Run.Finish();
        if (!Run.DryRun)
        {
            await Persist(added, cancellationToken);
        }
    }

    private void DescribeIdentityRoles(List<PortalIdentityRoleRow> rows)
    {
        var numbers = Clients.Values.Select(client => client.Number).ToHashSet();
        foreach (var row in rows)
        {
            var known = int.TryParse(row.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && numbers.Contains(number);
            Report.Count(known
                ? "Identity-Rollen mit übernommenem Lagerkunden (Name = Lagerkunden-Nr.)"
                : "Identity-Rollen ohne übernommenen Lagerkunden (Name ist keine bekannte Lagerkunden-Nr.)");
        }
    }

    /// <summary>Lagerkunde, Rolle und Anmeldename je Identity-Konto (7.3).</summary>
    private List<PortalAccountPlan> Plan(List<PortalAccountRow> rows)
    {
        var plans = new List<PortalAccountPlan>();
        foreach (var identity in rows.Where(row => row.IdentityId.Length > 0).GroupBy(row => row.IdentityId, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            Report.SourceRows++;
            var users = identity.Where(row => row.UserId is not null).GroupBy(row => row.UserId!.Value).OrderBy(group => group.Key).ToList();
            if (users.Count == 0)
            {
                KeyFindings.Add(NoUser, PortalAccountRow.IdentityColumn, identity.Key);
                Report.NotImported++;
                continue;
            }

            if (users.Count > 1)
            {
                KeyFindings.Add(SeveralUsers, PortalAccountRow.IdentityColumn, identity.Key);
            }

            var userRows = (users.FirstOrDefault(group => !group.First().IsDeleted) ?? users[0]).ToList();
            var user = userRows[0];
            var userId = user.UserId!.Value;
            if (user.IdentityRoleCount > 1)
            {
                Report.Count("Konten mit mehreren Identity-Rollen; die erste nach Name gilt");
            }

            if (!user.EmailConfirmed)
            {
                Report.Count("Konten mit unbestätigter E-Mail im Altsystem (ohne Wirkung: die Einladung bestätigt die Adresse)");
            }

            var assignment = PortalImportRules.Assign(userRows, user.IdentityRole, Clients);
            if (assignment.Problem is { } problem)
            {
                Run.Findings.Add(problem, PortalAccountRow.UserColumn, userId);
                Report.NotImported++;
                continue;
            }

            // Die einzige Zuordnung kann auf einen Lagerkunden zeigen, den wms-clients nicht übernommen hat (gelöscht, ohne
            // Kunde oder Bereich): Zeile in den Bericht, das Konto entfällt, die übrigen werden übernommen (7.3).
            if (!Clients.TryGetValue(assignment.ClientLegacyId, out var client))
            {
                Run.Findings.Missing("intCompDepID", ClientNotTaken, OrderImportRun.NotTaken, assignment.ClientLegacyId, PortalAccountRow.UserColumn, userId);
                Report.NotImported++;
                continue;
            }

            if (!Roles.TryGetValue(assignment.RoleLegacyId, out var role))
            {
                Run.Findings.Missing("intRoleID", RoleNotPortal, OrderImportRun.NotTaken, assignment.RoleLegacyId, PortalAccountRow.UserColumn, userId);
                Report.NotImported++;
                continue;
            }

            if (assignment.ByIdentityRole)
            {
                Report.Count("Lagerkunde über die Identity-Rolle (ohne Zuordnung in tblUserCompany)");
            }

            var email = PortalText.Clean(user.UserName);
            if (!PortalText.IsEmail(email))
            {
                Run.Findings.Add(LoginInvalid, PortalAccountRow.UserColumn, userId);
                Report.NotImported++;
                continue;
            }

            var normalized = PortalAccount.Normalize(email);
            var userEmail = PortalAccount.Normalize(user.UserEmail);
            if (userEmail.Length > 0 && userEmail != normalized)
            {
                Run.Findings.Add(EmailDiffers, PortalAccountRow.UserColumn, userId);
            }

            plans.Add(new PortalAccountPlan(
                identity.Key,
                user,
                client,
                role.Id,
                role.IsActive,
                email,
                normalized,
                PortalImportRules.LooksLikeMainAccount(email, client.Email, user.LastName, assignment.RoleLegacyId),
                normalized == PortalAccount.Normalize(client.Email)));
        }

        return plans;
    }

    /// <summary>Doppelte normalisierte E-Mail: das zuerst erfasste Konto gilt (7.3).</summary>
    private List<PortalAccountPlan> WithoutDuplicates(List<PortalAccountPlan> plans)
    {
        var kept = new List<PortalAccountPlan>();
        foreach (var group in plans.GroupBy(plan => plan.NormalizedEmail, StringComparer.Ordinal))
        {
            var ordered = group
                .OrderBy(plan => plan.User.CreatedAt ?? DateTime.MaxValue)
                .ThenBy(plan => plan.UserId)
                .ToList();
            kept.Add(ordered[0]);
            foreach (var other in ordered.Skip(1))
            {
                Run.Findings.Add(DuplicateEmail, PortalAccountRow.UserColumn, other.UserId);
                Report.NotImported++;
            }
        }

        return [.. kept.OrderBy(plan => plan.IdentityId, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Höchstens ein Master-Konto je Lagerkunde: zuerst das mit der E-Mail des Lagerkunden als Anmeldename, sonst das zuerst
    /// erfasste mit Nachname «Admin» und Fachrolle 6.
    /// </summary>
    private void ChooseMainAccounts(List<PortalAccountPlan> plans)
    {
        foreach (var group in plans.Where(plan => plan.IsMainCandidate).GroupBy(plan => plan.Client.Id))
        {
            var ordered = group
                .OrderByDescending(plan => plan.MatchesClientEmail)
                .ThenBy(plan => plan.User.CreatedAt ?? DateTime.MaxValue)
                .ThenBy(plan => plan.UserId)
                .ToList();
            ordered[0].IsMainAccount = true;
            foreach (var other in ordered.Skip(1))
            {
                Run.Findings.Add(SecondMain, PortalAccountRow.UserColumn, other.UserId);
            }
        }
    }

    private void Apply(PortalAccountPlan plan, Dictionary<string, PortalEmailOwner> owners, List<object> added)
    {
        var user = plan.User;
        if (owners.TryGetValue(plan.NormalizedEmail, out var owner)
            && (owner.TenantId != Run.TenantId || !string.Equals(owner.LegacyIdentityId, plan.IdentityId, StringComparison.Ordinal)))
        {
            Run.Findings.Add(EmailTaken, PortalAccountRow.UserColumn, plan.UserId);
            Report.NotImported++;
            return;
        }

        var fitter = new PortalFieldFitter(text => Run.Findings.Add(text, PortalAccountRow.UserColumn, plan.UserId));
        var contact = new PortalContactData(
            fitter.Fit(user.FirstName, PortalLimits.PersonNameMaxLength, "Vorname"),
            fitter.Fit(user.LastName, PortalLimits.PersonNameMaxLength, "Nachname"),
            fitter.Fit(user.Street, PortalLimits.StreetMaxLength, "Strasse"),
            fitter.Fit(user.Zip, PortalLimits.ZipMaxLength, "PLZ"),
            fitter.Fit(user.City, PortalLimits.CityMaxLength, "Ort"),
            fitter.Fit(user.State, PortalLimits.StateMaxLength, "Kanton"),
            fitter.Fit(user.Phone, PortalLimits.PhoneMaxLength, "Telefon"),
            fitter.Fit(user.Fax, PortalLimits.PhoneMaxLength, "Mobile (strFax)"),
            PortalImportRules.Language(user.LanguageId));
        var status = PortalImportRules.Status(plan.IsMainAccount, user.IsUserLocked, user.IsUserOnline, user.IsDeleted);
        if (!plan.IsRoleActive)
        {
            Report.Count("Konten mit inaktiver Portalrolle (im Altsystem gelöscht)");
        }

        try
        {
            if (!Accounts.TryGetValue(plan.IdentityId, out var existing))
            {
                var account = PortalAccount.Import(plan.Client.Id, plan.RoleId, plan.Email, contact, status, plan.IsMainAccount, plan.IdentityId, user.UserId);
                Run.Stamp(account, user.Stamp);
                Accounts[plan.IdentityId] = account;
                added.Add(account);
                Report.Imported++;
                Report.Count(StatusCount(status));
                return;
            }

            if (!OrderImportRun.IsUntouchedSinceImport(existing, user.Stamp))
            {
                Report.NotUpdatedChanged++;
                return;
            }

            existing.ApplyImport(plan.Client.Id, plan.RoleId, contact, plan.IsMainAccount, user.UserId);
            if (existing.NormalizedEmail != plan.NormalizedEmail)
            {
                if (existing.Status is PortalAccountStatus.Invited or PortalAccountStatus.Locked)
                {
                    existing.ChangeEmail(plan.Email, Run.Now);
                    Report.Count("Anmeldename nachgeführt (Konto ohne Passwort)");
                }
                else
                {
                    Run.Findings.Add(LoginChangedActive, PortalAccountRow.UserColumn, plan.UserId);
                }
            }

            SyncStatus(existing, status);
            Report.Updated++;
        }
        catch (BusinessRuleViolationException exception)
        {
            Run.Findings.Add($"{Rejected} ({exception.Rule})", PortalAccountRow.UserColumn, plan.UserId);
            Report.Failed++;
        }
    }

    /// <summary>
    /// Zustand eines schon übernommenen Kontos nach dem Altsystem (bis zum Stichtag führt das alte Portal): nur zwischen
    /// «eingeladen» und «gesperrt» sowie zu «deaktiviert» für Master-Konten. «Aktiv» bleibt unberührt, «deaktiviert» wird nie
    /// zurückgenommen (nur intern, 7.3).
    /// </summary>
    private void SyncStatus(PortalAccount account, PortalAccountStatus wanted)
    {
        if (account.Status is PortalAccountStatus.Active or PortalAccountStatus.Deactivated || account.Status == wanted)
        {
            return;
        }

        switch (wanted)
        {
            case PortalAccountStatus.Deactivated:
                account.Deactivate();
                Report.Count("Master-Konten nachträglich deaktiviert");
                break;
            case PortalAccountStatus.Locked:
                account.Lock();
                Report.Count("Konten im Altsystem inzwischen gesperrt; gesperrt");
                break;
            case PortalAccountStatus.Invited:
                account.Unlock();
                Report.Count("Konten im Altsystem wieder offen; Sperre aufgehoben (eingeladen)");
                break;
        }
    }

    private static string StatusCount(PortalAccountStatus status) => status switch
    {
        PortalAccountStatus.Deactivated => "Master-Konten deaktiviert übernommen (is_main_account)",
        PortalAccountStatus.Locked => "Konten gesperrt übernommen (IsUserLocked, IsUserOnline = 0 oder gelöscht)",
        _ => "Konten eingeladen übernommen (ohne Passwort, Einladung nach dem Stichtag)",
    };
}
