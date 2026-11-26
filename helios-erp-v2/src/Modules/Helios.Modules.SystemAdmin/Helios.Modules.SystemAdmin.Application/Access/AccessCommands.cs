using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.SystemAdmin.Application.Access;

// Hinweis zum Rückgabewert: Die Versionsmarke der Rolle ändert sich erst beim Speichern, das
// nach dem Handler geschieht. Der Befehl gibt deshalb nichts zurück; der Aufrufer liest die
// Rolle danach neu (GetRoleAccess) und erhält die gültige Marke.

/// <summary>
/// Setzt Rechte einer Rolle auf den angegebenen Masken in einem Speichervorgang
/// (Altsystem: Speichern der Maske «Zugriffsberechtigung»).
/// </summary>
/// <remarks>
/// Beide Sichten der Maske verwenden diesen Befehl: die Sicht «je Rolle» sendet die geänderten
/// Masken einer Rolle, die Sicht «je Maske» je geänderte Rolle einen Befehl mit einer Maske.
/// Masken, die nicht genannt sind, bleiben unverändert.
/// </remarks>
/// <param name="RoleId">Die Rolle.</param>
/// <param name="ExpectedVersion">Versionsmarke der Rolle, wie sie der Aufrufer gelesen hat.</param>
/// <param name="Entries">Die Masken mit ihren vier Schaltern.</param>
public sealed record UpdateRoleAccess(Guid RoleId, uint ExpectedVersion, IReadOnlyList<AccessEntryDto> Entries) : ICommand;

public sealed class UpdateRoleAccessValidator : AbstractValidator<UpdateRoleAccess>
{
    public UpdateRoleAccessValidator()
    {
        RuleFor(command => command.RoleId).NotEmpty();
        RuleFor(command => command.Entries).NotNull().WithMessage("Die Rechte-Einträge fehlen.");
        RuleForEach(command => command.Entries)
            .Must(entry => entry is not null && !string.IsNullOrWhiteSpace(entry.ScreenKey))
            .WithMessage("Der Schlüssel der Maske ist erforderlich.");
    }
}

public sealed class UpdateRoleAccessHandler(
    IAccessAdminRepository repository,
    ICurrentUser currentUser,
    SessionContext sessionContext)
    : ICommandHandler<UpdateRoleAccess>
{
    public async Task<Result> Handle(UpdateRoleAccess command, CancellationToken cancellationToken)
    {
        var permission = AccessSupport.EnsurePermission(currentUser, SystemAdminPermissions.Access.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        // Ohne Sitzung ist nicht bekannt, welche Rolle die eigene ist; die Schutzregeln
        // unten liessen sich dann nicht prüfen.
        if (sessionContext.Current is not { } principal)
        {
            return Result.Fail(new UnauthorizedError());
        }

        IReadOnlyList<AccessEntryDto> entries = command.Entries ?? [];
        var invalid = FindInvalidScreens(entries);
        if (invalid.Count > 0)
        {
            return Result.Fail(invalid);
        }

        var role = await repository.GetRoleForUpdateAsync(RoleId.From(command.RoleId), cancellationToken);
        if (role is null)
        {
            return Result.Fail(AccessSupport.RoleNotFound(command.RoleId));
        }

        if (role.Version != command.ExpectedVersion)
        {
            return Result.Fail(AccessSupport.ChangedByAnotherUser());
        }

        // Die Schutzregeln gelten für das, was sich ändert. Angaben, die dem gespeicherten
        // Stand entsprechen, sind keine Änderung und brauchen kein besonderes Recht.
        var changes = entries
            .Select(entry => (entry.ScreenKey, Rights: entry.ToRights()))
            .Where(entry => role.AccessFor(entry.ScreenKey) != entry.Rights)
            .ToList();
        if (changes.Count == 0)
        {
            return Result.Ok();
        }

        var isOwnRole = role.Id == principal.RoleId;
        var isAdministrator = currentUser.HasPermission(SystemAdminPermissions.Administrator);

        // Schutz vor Selbstbedienung: wer nur die Maske bearbeiten darf, gibt weder der eigenen
        // Rolle Rechte noch irgendeiner Rolle Rechte auf der Benutzer- und Rechteverwaltung.
        if (!isAdministrator)
        {
            if (isOwnRole)
            {
                return Result.Fail(AccessSupport.OwnRoleNeedsAdministrator());
            }

            var guarded = changes
                .Where(change => AccessRules.AdministratorOnlyScreens.Contains(change.ScreenKey))
                .Select(change => MenuCatalog.Default.Find(change.ScreenKey)?.Title ?? change.ScreenKey)
                .ToList();
            if (guarded.Count > 0)
            {
                return Result.Fail(AccessSupport.ScreenNeedsAdministrator(guarded));
            }
        }

        // Schutz vor dem Aussperren: wer der Rolle, mit der er angemeldet ist, die Maske
        // «Zugriffsberechtigung» nimmt, kann den Fehler nicht mehr selbst beheben, und der
        // letzte Administrator sperrte so alle aus. Das gilt auch für Administratoren.
        if (isOwnRole
            && changes.Any(change =>
                string.Equals(change.ScreenKey, AccessRules.AccessScreenKey, StringComparison.Ordinal)
                && !AccessRules.KeepsAccessUsable(change.Rights)))
        {
            return Result.Fail(AccessSupport.OwnAccessRequired());
        }

        try
        {
            role.SetAccessRange(changes);
            repository.MarkAccessChanged(role);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>Masken, die es im Katalog nicht gibt, und Masken, die mehrfach genannt sind.</summary>
    private static List<IError> FindInvalidScreens(IReadOnlyList<AccessEntryDto> entries)
    {
        var errors = new List<IError>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            // Der Validator weist leere Schlüssel schon ab; hier gilt dasselbe, falls er nicht lief.
            if (string.IsNullOrEmpty(entry.ScreenKey) || MenuCatalog.Default.Find(entry.ScreenKey) is null)
            {
                errors.Add(AccessSupport.UnknownScreen(entry.ScreenKey ?? string.Empty));
            }
            else if (!seen.Add(entry.ScreenKey))
            {
                errors.Add(AccessSupport.DuplicateScreen(entry.ScreenKey));
            }
        }

        return errors;
    }
}
