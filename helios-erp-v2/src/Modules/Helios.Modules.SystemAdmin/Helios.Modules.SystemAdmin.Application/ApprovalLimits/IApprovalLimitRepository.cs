using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.ApprovalLimits;

/// <summary>Ein Benutzer mit seinem Stand in dieser Firma.</summary>
/// <param name="IsDeleted">Der Benutzer ist gelöscht (Maske «Benutzer»).</param>
/// <param name="IsMember">Der Benutzer hat eine nicht gelöschte Zuordnung zu dieser Firma.</param>
public sealed record ApprovalLimitUserRow(
    UserId Id,
    string UserName,
    string FirstName,
    string LastName,
    bool IsLocked,
    bool IsDeleted,
    bool IsMember);

/// <summary>Ein Bereich dieser Firma, auch wenn er gelöscht ist.</summary>
public sealed record ApprovalLimitDepartmentRow(DepartmentId Id, int Number, string Name, bool IsDeleted);

/// <summary>Eine Freigabegrenze mit den Angaben ihres Benutzers und ihres Bereichs.</summary>
/// <param name="Department"><c>null</c>, wenn die Grenze «ohne Bereich» gilt.</param>
public sealed record ApprovalLimitRow(
    ApprovalLimitId Id,
    ApprovalModule Module,
    ApprovalLimitUserRow User,
    ApprovalLimitDepartmentRow? Department,
    decimal Amount,
    string Description,
    int? LegacyId,
    uint Version);

/// <summary>Datenzugriff der Maske «Benutzerautorisierung».</summary>
/// <remarks>
/// «Diese Firma» ist überall die Firma der laufenden Anfrage; Grenzen anderer Firmen sind
/// unsichtbar, logisch gelöschte gelten als nicht vorhanden. Benutzer stehen über den Firmen:
/// zu dieser Firma gehört, wer eine nicht gelöschte Zuordnung («Firmenbenutzer») hat.
/// </remarks>
public interface IApprovalLimitRepository
{
    /// <summary>Alle Freigabegrenzen dieser Firma, auch die gelöschter oder nicht mehr zugeordneter Benutzer.</summary>
    Task<IReadOnlyList<ApprovalLimitRow>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Eine Freigabegrenze dieser Firma im gespeicherten Stand.</summary>
    Task<ApprovalLimitRow?> FindRowAsync(ApprovalLimitId id, CancellationToken cancellationToken);

    /// <summary>Eine Freigabegrenze dieser Firma zum Ändern oder Löschen.</summary>
    Task<ApprovalLimit?> GetByIdAsync(ApprovalLimitId id, CancellationToken cancellationToken);

    /// <summary>Die Benutzer, für die sich eine Grenze anlegen lässt: nicht gelöscht und dieser Firma zugeordnet.</summary>
    Task<IReadOnlyList<ApprovalLimitUserRow>> ListUsersAsync(CancellationToken cancellationToken);

    /// <summary>Ein Benutzer mit seinem Stand in dieser Firma; <c>null</c>, wenn es die Id nicht gibt.</summary>
    Task<ApprovalLimitUserRow?> FindUserAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>Es gibt den Bereich in dieser Firma und er ist nicht gelöscht.</summary>
    Task<bool> DepartmentExistsAsync(DepartmentId departmentId, CancellationToken cancellationToken);

    /// <summary>Es gibt in dieser Firma bereits eine Grenze für Modul, Benutzer und Bereich (<c>null</c> = ohne Bereich).</summary>
    Task<bool> ExistsAsync(ApprovalModule module, UserId userId, DepartmentId? departmentId, CancellationToken cancellationToken);

    /// <summary>
    /// Betrag der Grenze für genau dieses Modul, diesen Benutzer und diesen Bereich
    /// (<c>null</c> = ohne Bereich); <c>null</c>, wenn es keine solche Grenze gibt.
    /// </summary>
    Task<decimal?> FindAmountAsync(ApprovalModule module, UserId userId, DepartmentId? departmentId, CancellationToken cancellationToken);

    /// <summary>Fügt eine Grenze hinzu; sie gehört zu dieser Firma.</summary>
    Task AddAsync(ApprovalLimit limit, CancellationToken cancellationToken);

    /// <summary>Merkt die geänderte Grenze zum Speichern vor.</summary>
    void Update(ApprovalLimit limit);

    /// <summary>Löscht die Grenze logisch: die Zeile bleibt als Historie erhalten.</summary>
    void Remove(ApprovalLimit limit);
}
