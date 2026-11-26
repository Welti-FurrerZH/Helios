using FluentResults;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Application.Dossiers;

/// <summary>Gemeinsame Prüfungen und Meldungen der Befehle und Abfragen des Dossiers.</summary>
internal static class DossierSupport
{
    /// <summary>Kurznamen der Ports für <see cref="IntegrationErrors.Unavailable"/> (Port ohne «I» in snake_case).</summary>
    public const string CustomerReaderPort = "dossier_customer_reader";
    public const string BranchReaderPort = "dossier_branch_reader";
    public const string UserReaderPort = "dossier_user_reader";

    public const string BranchNotInDepartmentRule = "project.dossier.branch_not_in_department";
    public const string BranchDeletedRule = "project.dossier.branch_deleted";
    public const string CustomerUnknownRule = "project.dossier.customer_unknown";
    public const string CustomerInactiveRule = "project.dossier.customer_inactive";
    public const string CustomerBlockedRule = "project.dossier.customer_blocked";
    public const string QuotationUnknownRule = "project.dossier.quotation_unknown";
    public const string QuotationOtherDepartmentRule = "project.dossier.quotation_other_department";

    /// <summary>Höchstzahl der Dossiers, auf die die Suche über Auftrag und Rechnung treffen darf.</summary>
    public const int RelatedSearchLimit = 1_000;

    /// <summary>Grösste Seite der Suche und der Auswahl.</summary>
    public const int MaxPageSize = 100;

    /// <summary>Vorgabe der Seitengrösse.</summary>
    public const int DefaultPageSize = 25;

    /// <summary>Name für Änderungen ohne angemeldeten Benutzer (wie beim Speichern durch die Infrastruktur).</summary>
    private const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>Abfragen für andere Masken verlangen nur eine Anmeldung.</summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated ? Result.Ok() : Result.Fail(new UnauthorizedError());

    /// <summary>
    /// Das Recht der Maske und das Kennzeichen «Administrator» (R-08, R-09). <paramref name="action"/>
    /// nennt die Aktion in der Meldung.
    /// </summary>
    public static Result EnsureAdministrator(ICurrentUser currentUser, string action)
    {
        var permission = EnsurePermission(currentUser, DossierPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (IsAdministrator(currentUser))
        {
            return Result.Ok();
        }

        var error = new ForbiddenError($"«{action}» darf nur ein Administrator.");
        error.WithMetadata("permission", DossierPermissions.Administrator);
        return Result.Fail(error);
    }

    public static bool IsAdministrator(ICurrentUser currentUser) => currentUser.HasPermission(DossierPermissions.Administrator);

    public static ConflictError ChangedByAnotherUser() =>
        new("Das Dossier wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError DossierNotFound(Guid id) => new("Dossier", id);

    public static BusinessRuleError Rule(string rule, string message) =>
        BusinessRuleError.FromException(new BusinessRuleViolationException(rule, message));

    public static BusinessRuleError Unavailable(string port) => IntegrationErrors.Unavailable(port);

    public static string Actor(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    /// <summary>Begrenzt Seite und Seitengrösse auf gültige Werte.</summary>
    public static (int Page, int PageSize) Paging(int page, int pageSize) =>
        (Math.Max(1, page), pageSize < 1 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize));

    /// <summary>
    /// Der Bereich des angemeldeten Benutzers in der Firma der Sitzung; <c>null</c>, wenn er keinen
    /// hat oder der Benutzer unbekannt ist.
    /// </summary>
    public static Guid? OwnDepartment(ICurrentUser currentUser, IReadOnlyDictionary<Guid, DossierUserInfo> users) =>
        currentUser.Id is { IsEmpty: false } id && users.TryGetValue(id.Value, out var user) && user.IsCompanyMember
            ? user.DepartmentId
            : null;

    /// <summary>Holt die genannten Benutzer mit einem Aufruf (K-2) und legt sie nach Id ab.</summary>
    public static async Task<IReadOnlyDictionary<Guid, DossierUserInfo>> LoadUsersAsync(
        IDossierUserReader users,
        IEnumerable<Guid> ids,
        CancellationToken cancellationToken)
    {
        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        var result = new Dictionary<Guid, DossierUserInfo>(wanted.Count);
        if (wanted.Count == 0)
        {
            return result;
        }

        foreach (var user in await users.FindManyAsync(wanted, cancellationToken))
        {
            result.TryAdd(user.Id, user);
        }

        return result;
    }

    /// <summary>
    /// Prüft die Zuständigen nach R-03. Ein Wert, der dem bisherigen gleicht, wird nicht geprüft:
    /// Altdaten und inzwischen gesperrte Benutzer bleiben stehen (A-Dos-13).
    /// </summary>
    /// <returns>Der erste Verstoss als Fehler; <c>null</c>, wenn alles passt.</returns>
    public static IError? CheckResponsibles(
        IReadOnlyDictionary<Guid, DossierUserInfo> users,
        Guid responsibleUserId,
        Guid consultantUserId,
        Guid salesUserId,
        Dossier? current = null)
    {
        foreach (var (role, userId, currentUserId) in new[]
        {
            (DossierResponsibleRole.Responsible, responsibleUserId, current?.ResponsibleUserId),
            (DossierResponsibleRole.Consultant, consultantUserId, current?.ConsultantUserId),
            (DossierResponsibleRole.Sales, salesUserId, current?.SalesUserId),
        })
        {
            if (currentUserId == userId)
            {
                continue;
            }

            var candidate = users.TryGetValue(userId, out var user)
                ? new DossierResponsibleCandidate(user.Id, user.IsFieldStaff, user.IsMiddleman, user.IsSelectable)
                : null;
            if (DossierResponsibilityRules.CheckRole(role, candidate) is { } problem)
            {
                return Rule(problem.Rule, problem.Message);
            }
        }

        return null;
    }

    /// <summary>Die Sparte gehört zum Bereich und ist nicht gelöscht; <c>null</c>, wenn alles passt.</summary>
    public static IError? CheckBranch(DossierBranchInfo? branch)
    {
        if (branch is null)
        {
            return Rule(BranchNotInDepartmentRule, "Die gewählte Sparte gehört nicht zum Bereich des Dossiers.");
        }

        return branch.IsDeleted ? Rule(BranchDeletedRule, "Die gewählte Sparte oder ihr Bereich ist gelöscht.") : null;
    }

    /// <summary>R-04: Der Kunde ist aktiv, nicht gesperrt und nicht gelöscht.</summary>
    public static IError? CheckCustomer(DossierCustomerInfo? customer)
    {
        if (customer is null || customer.IsDeleted)
        {
            return Rule(CustomerUnknownRule, "Den gewählten Kunden gibt es nicht (mehr).");
        }

        if (!customer.IsActive)
        {
            return Rule(CustomerInactiveRule, "Der gewählte Kunde ist nicht aktiv.");
        }

        return customer.IsBlocked ? Rule(CustomerBlockedRule, "Der gewählte Kunde ist gesperrt.") : null;
    }

    /// <summary>Die Offerte gibt es, sie ist nicht gelöscht und gehört zum Bereich des Dossiers.</summary>
    public static IError? CheckQuotation(DossierQuotationInfo? quotation, Guid departmentId)
    {
        if (quotation is null || quotation.IsDeleted)
        {
            return Rule(QuotationUnknownRule, "Die gewählte Offerte gibt es nicht (mehr).");
        }

        return quotation.DepartmentId != departmentId
            ? Rule(QuotationOtherDepartmentRule, "Die gewählte Offerte gehört zu einem anderen Bereich als das Dossier.")
            : null;
    }
}
