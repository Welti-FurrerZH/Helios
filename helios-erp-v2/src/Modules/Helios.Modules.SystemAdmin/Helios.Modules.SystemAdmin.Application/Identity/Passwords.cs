using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.SystemAdmin.Application.Identity;

/// <summary>
/// Regeln für neue Passwörter. Das Altsystem kannte keine Regeln und konnte Passwörter mit
/// mehr als acht Zeichen nicht verarbeiten.
/// </summary>
public static class PasswordPolicy
{
    public const int MaxLength = 128;

    /// <summary>Liefert die Beanstandung oder <c>null</c>, wenn das Passwort zulässig ist.</summary>
    public static string? Check(string? password, User user, AuthOptions options)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(password) || password.Length < options.PasswordMinLength)
        {
            return $"Das Passwort muss mindestens {options.PasswordMinLength} Zeichen lang sein.";
        }

        if (password.Length > MaxLength)
        {
            return $"Das Passwort darf höchstens {MaxLength} Zeichen lang sein.";
        }

        if (user.NormalizedUserName.Length >= 3
            && password.Contains(user.NormalizedUserName, StringComparison.OrdinalIgnoreCase))
        {
            return "Das Passwort darf den Benutzernamen nicht enthalten.";
        }

        return null;
    }
}

// ---------------------------------------------------------------------------
// Eigenes Passwort ändern (Altsystem: Maske «Anpassen», xsp_ChangePW)
// ---------------------------------------------------------------------------

public sealed record ChangeOwnPassword(string CurrentPassword, string NewPassword) : ICommand;

public sealed class ChangeOwnPasswordValidator : AbstractValidator<ChangeOwnPassword>
{
    public ChangeOwnPasswordValidator()
    {
        RuleFor(command => command.CurrentPassword).NotEmpty().WithMessage("Das bisherige Passwort ist erforderlich.").MaximumLength(PasswordPolicy.MaxLength);
        RuleFor(command => command.NewPassword).NotEmpty().WithMessage("Das neue Passwort ist erforderlich.").MaximumLength(PasswordPolicy.MaxLength);
    }
}

public sealed class ChangeOwnPasswordHandler(
    IIdentityStore store,
    IPasswordHasher hasher,
    SessionContext sessionContext,
    IDateTimeProvider clock,
    AuthOptions options,
    ILogger<ChangeOwnPasswordHandler>? logger = null)
    : ICommandHandler<ChangeOwnPassword>
{
    public async Task<Result> Handle(ChangeOwnPassword command, CancellationToken cancellationToken)
    {
        if (sessionContext.Current is not { } principal)
        {
            return Result.Fail(new UnauthorizedError());
        }

        var now = clock.UtcNow;
        var user = await store.GetUserAsync(principal.UserId, cancellationToken);
        if (user is null || user.IsLocked || !user.HasPassword)
        {
            return Result.Fail(new UnauthorizedError());
        }

        if (user.IsLockedOut(now))
        {
            // Die Sitzung bleibt gültig; nur das Raten des bisherigen Passworts ist gesperrt.
            return Result.Fail(new ValidationError(
                nameof(command.CurrentPassword),
                "Nach zu vielen Fehlversuchen ist die Änderung vorübergehend gesperrt. Bitte später erneut versuchen."));
        }

        if (!hasher.Verify(user.PasswordHash!, command.CurrentPassword).Succeeded)
        {
            // Zählt wie ein Fehlversuch bei der Anmeldung: wer eine fremde, offene Sitzung
            // vorfindet, kann das Passwort nicht beliebig oft raten.
            user.RegisterFailedSignIn(now, options.MaxFailedSignIns, options.LockoutDuration);
            await store.SaveChangesAsync(cancellationToken);
            return Result.Fail(new ValidationError(nameof(command.CurrentPassword), "Das bisherige Passwort stimmt nicht."));
        }

        if (string.Equals(command.CurrentPassword, command.NewPassword, StringComparison.Ordinal))
        {
            return Result.Fail(new ValidationError(nameof(command.NewPassword), "Das neue Passwort muss sich vom bisherigen unterscheiden."));
        }

        if (PasswordPolicy.Check(command.NewPassword, user, options) is { } complaint)
        {
            return Result.Fail(new ValidationError(nameof(command.NewPassword), complaint));
        }

        user.SetPassword(hasher.Hash(command.NewPassword), mustChange: false, now);
        logger?.LogInformation("Sicherheit: Benutzer {UserId} hat sein Passwort geändert.", user.Id.Value);

        // Alle anderen Sitzungen des Benutzers enden; die laufende bleibt bestehen.
        foreach (var session in await store.ListOpenSessionsAsync(user.Id, cancellationToken))
        {
            if (session.Id != principal.SessionId)
            {
                session.End(now, SessionEndReason.PasswordChanged);
            }
        }

        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Passwort eines Benutzers setzen (Altsystem: Maske «Benutzer», Schaltfläche «Passwort»)
// ---------------------------------------------------------------------------

/// <summary>
/// Setzt das Passwort für die erste Anmeldung. Der Benutzer muss es danach immer durch ein
/// eigenes ersetzen; wer es gesetzt hat, kennt das endgültige Passwort also nie.
/// </summary>
/// <param name="UserId">Der Benutzer, der ein neues Passwort erhält.</param>
/// <param name="NewPassword">Das Passwort für die erste Anmeldung.</param>
public sealed record SetUserPassword(Guid UserId, string NewPassword) : ICommand;

public sealed class SetUserPasswordValidator : AbstractValidator<SetUserPassword>
{
    public SetUserPasswordValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();
        RuleFor(command => command.NewPassword).NotEmpty().WithMessage("Das neue Passwort ist erforderlich.").MaximumLength(PasswordPolicy.MaxLength);
    }
}

public sealed class SetUserPasswordHandler(
    IIdentityStore store,
    IPasswordHasher hasher,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    AuthOptions options,
    ILogger<SetUserPasswordHandler>? logger = null)
    : ICommandHandler<SetUserPassword>
{
    public async Task<Result> Handle(SetUserPassword command, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(SystemAdminPermissions.Users.Edit) || currentUser.TenantId is not { } companyId)
        {
            return Result.Fail(ForbiddenError.MissingPermission(SystemAdminPermissions.Users.Edit));
        }

        // Ein neues Passwort gibt Zugriff auf das Konto und damit auf dessen Rolle. Das Recht,
        // Benutzer zu bearbeiten, genügt dafür nicht: nötig ist das Kennzeichen «Administrator».
        if (!currentUser.HasPermission(SystemAdminPermissions.Administrator))
        {
            return Result.Fail(ForbiddenError.MissingPermission(SystemAdminPermissions.Administrator));
        }

        var userId = UserId.From(command.UserId);
        if (currentUser.Id == userId)
        {
            // Sonst liesse sich die Prüfung des bisherigen Passworts umgehen.
            return Result.Fail(new ForbiddenError("Das eigene Passwort wird über «Passwort ändern» geändert."));
        }

        var user = await store.GetUserAsync(userId, cancellationToken);
        var memberships = await store.ListMembershipsAsync(userId, cancellationToken);
        var ownMembership = memberships.FirstOrDefault(membership => membership.TenantId == companyId.Value);

        // Benutzer stehen über den Firmen. Verwaltet werden darf nur, wer der eigenen Firma
        // angehört; alle anderen gelten als nicht vorhanden.
        if (user is null || ownMembership is null)
        {
            return Result.Fail(new NotFoundError("Benutzer", command.UserId));
        }

        // Das Passwort gilt in allen Firmen des Benutzers. Wer es setzt, könnte sich damit in
        // einer anderen Firma mit den dortigen Rechten anmelden.
        if (memberships.Any(membership => membership.TenantId != companyId.Value))
        {
            return Result.Fail(new ForbiddenError(
                "Der Benutzer gehört auch einer anderen Firma an. Sein Passwort kann er nur selbst ändern."));
        }

        if (PasswordPolicy.Check(command.NewPassword, user, options) is { } complaint)
        {
            return Result.Fail(new ValidationError(nameof(command.NewPassword), complaint));
        }

        var now = clock.UtcNow;
        user.SetPassword(hasher.Hash(command.NewPassword), mustChange: true, now);

        foreach (var session in await store.ListOpenSessionsAsync(user.Id, cancellationToken))
        {
            session.End(now, SessionEndReason.PasswordChanged);
        }

        logger?.LogWarning(
            "Sicherheit: {Actor} (Benutzer {ActorId}) hat für Benutzer {UserId} ein Startpasswort gesetzt.",
            currentUser.UserName, currentUser.Id?.Value, user.Id.Value);

        return Result.Ok();
    }
}
