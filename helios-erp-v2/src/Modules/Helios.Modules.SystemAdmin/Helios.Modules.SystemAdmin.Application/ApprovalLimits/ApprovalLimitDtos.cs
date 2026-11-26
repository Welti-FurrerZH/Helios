using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.ApprovalLimits;

/// <summary>Eine Freigabegrenze in der Maske «Benutzerautorisierung».</summary>
/// <param name="Module">Nummer des Moduls (78 = Offerte).</param>
/// <param name="UserName">Anmeldename des Benutzers.</param>
/// <param name="UserDisplayName">Vor- und Nachname, ersatzweise der Anmeldename.</param>
/// <param name="UserIsLocked">Der Benutzer ist gesperrt.</param>
/// <param name="UserIsDeleted">Der Benutzer ist gelöscht.</param>
/// <param name="UserIsMember">Der Benutzer ist dieser Firma zugeordnet.</param>
/// <param name="DepartmentId"><c>null</c>: die Grenze gilt für Belege ohne Bereich.</param>
/// <param name="DepartmentIsDeleted">Der Bereich ist gelöscht.</param>
/// <param name="Amount">Betrag in der Firmenwährung, bis zu dem (einschliesslich) freigegeben werden darf.</param>
/// <param name="IsOwn">Die Grenze gehört dem angemeldeten Benutzer; er kann sie nicht ändern oder löschen.</param>
/// <param name="Version">Versionsmarke: muss beim Ändern und Löschen mitgegeben werden.</param>
public sealed record ApprovalLimitDto(
    Guid Id,
    int Module,
    Guid UserId,
    string UserName,
    string UserDisplayName,
    bool UserIsLocked,
    bool UserIsDeleted,
    bool UserIsMember,
    Guid? DepartmentId,
    int? DepartmentNumber,
    string? DepartmentName,
    bool DepartmentIsDeleted,
    decimal Amount,
    string Description,
    bool IsOwn,
    int? LegacyId,
    uint Version);

/// <summary>Benutzer in der Auswahl der Maske «Benutzerautorisierung».</summary>
/// <param name="IsOwn">Der angemeldete Benutzer selbst; für ihn lässt sich keine Grenze anlegen.</param>
public sealed record ApprovalLimitUserDto(Guid Id, string UserName, string DisplayName, bool IsLocked, bool IsOwn);

/// <summary>Ein Modul, für das sich eine Freigabegrenze erfassen lässt.</summary>
/// <param name="Module">Nummer des Moduls (Schlüssel des Altsystems).</param>
public sealed record ApprovalModuleDto(int Module, string Name);

/// <summary>
/// Die wirksame Freigabegrenze eines Benutzers für ein Modul und einen Bereich.
/// </summary>
/// <param name="Amount">
/// Betrag in der Firmenwährung; <c>null</c>, wenn der Benutzer keine Grenze hat. Ohne Grenze
/// darf er nichts freigeben, auch keinen Betrag 0.
/// </param>
public sealed record EffectiveApprovalLimit(decimal? Amount)
{
    /// <summary>Der Benutzer hat eine Grenze.</summary>
    public bool HasLimit => Amount is not null;

    /// <summary>
    /// Der Benutzer darf einen Beleg mit diesem Betrag freigeben: es gibt eine Grenze und der
    /// Betrag ist kleiner oder gleich (Altsystem: <c>xsCalculationManager.cs:157-173</c>).
    /// </summary>
    public bool Allows(decimal documentAmount) =>
        Amount is { } limit && ApprovalLimit.Allows(limit, documentAmount);
}

internal static class ApprovalLimitMapping
{
    public static ApprovalLimitDto ToDto(this ApprovalLimitRow row, ICurrentUser currentUser) =>
        new(
            row.Id.Value,
            (int)row.Module,
            row.User.Id.Value,
            row.User.UserName,
            DisplayName(row.User),
            row.User.IsLocked,
            row.User.IsDeleted,
            row.User.IsMember,
            row.Department?.Id.Value,
            row.Department?.Number,
            row.Department?.Name,
            row.Department?.IsDeleted ?? false,
            row.Amount,
            row.Description,
            ApprovalLimitSupport.IsOwn(currentUser, row.User.Id),
            row.LegacyId,
            row.Version);

    public static ApprovalLimitUserDto ToDto(this ApprovalLimitUserRow row, ICurrentUser currentUser) =>
        new(row.Id.Value, row.UserName, DisplayName(row), row.IsLocked, ApprovalLimitSupport.IsOwn(currentUser, row.Id));

    /// <summary>Vor- und Nachname, ersatzweise der Anmeldename (wie <c>User.DisplayName</c>).</summary>
    private static string DisplayName(ApprovalLimitUserRow user)
    {
        var name = $"{user.FirstName} {user.LastName}".Trim();
        return name.Length > 0 ? name : user.UserName;
    }
}
