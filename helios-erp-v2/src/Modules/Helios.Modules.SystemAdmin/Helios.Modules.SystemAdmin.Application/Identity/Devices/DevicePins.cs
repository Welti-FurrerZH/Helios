using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.SystemAdmin.Application.Identity.Devices;

/// <summary>Stand der PIN eines Benutzers, wie ihn die Maske «Benutzer» zeigt. Die PIN selbst gehört nie dazu.</summary>
/// <param name="HasPin">Eine PIN ist gesetzt.</param>
/// <param name="MustChange">Es ist eine Start-PIN; sie muss bei der ersten Anmeldung am Gerät ersetzt werden.</param>
/// <param name="SetAt">Zeitpunkt, zu dem die PIN gesetzt wurde.</param>
/// <param name="IsStartPinExpired">Die Start-PIN ist abgelaufen; es muss eine neue gesetzt werden.</param>
/// <param name="PersonnelNumber">Personal-Nr. des Benutzers; ohne sie ist keine Anmeldung am Gerät möglich.</param>
public sealed record DevicePinStatusDto(bool HasPin, bool MustChange, DateTimeOffset? SetAt, bool IsStartPinExpired, int? PersonnelNumber);

/// <summary>
/// Prüfungen, die für das Setzen und Löschen der PIN eines anderen Benutzers gelten, wie beim
/// Startpasswort (A-017): Recht «Benutzer ändern» und Kennzeichen «Administrator», nur Benutzer der
/// eigenen Firma, die keiner anderen Firma angehören.
/// </summary>
internal static class DevicePinAdministration
{
    public static async Task<Result<User>> FindManageableUserAsync(
        IIdentityStore store,
        ICurrentUser currentUser,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(SystemAdminPermissions.Users.Edit) || currentUser.TenantId is not { } companyId)
        {
            return Result.Fail(ForbiddenError.MissingPermission(SystemAdminPermissions.Users.Edit));
        }

        // Eine PIN gibt Zugriff auf das Konto am Handgerät. Das Recht, Benutzer zu bearbeiten,
        // genügt dafür nicht: nötig ist das Kennzeichen «Administrator».
        if (!currentUser.HasPermission(SystemAdminPermissions.Administrator))
        {
            return Result.Fail(ForbiddenError.MissingPermission(SystemAdminPermissions.Administrator));
        }

        var id = UserId.From(userId);
        var user = await store.GetUserAsync(id, cancellationToken);
        var memberships = await store.ListMembershipsAsync(id, cancellationToken);
        if (user is null || !memberships.Any(membership => membership.TenantId == companyId.Value))
        {
            return Result.Fail(new NotFoundError("Benutzer", userId));
        }

        // Die PIN gilt an den Geräten aller Firmen des Benutzers.
        if (memberships.Any(membership => membership.TenantId != companyId.Value))
        {
            return Result.Fail(new ForbiddenError(
                "Der Benutzer gehört auch einer anderen Firma an. Seine PIN kann er nur selbst ändern."));
        }

        return Result.Ok(user);
    }

    public static async Task EndDeviceSessionsAsync(ISignInDeviceStore devices, User user, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var session in await devices.ListOpenDeviceSessionsAsync(user.Id, now, cancellationToken))
        {
            session.End(now, SessionEndReason.PinChanged);
        }
    }
}

// ---------------------------------------------------------------------------
// Start-PIN setzen (WR-S02)
// ---------------------------------------------------------------------------

/// <summary>
/// Setzt eine Start-PIN. Der Benutzer muss sie bei der ersten Anmeldung am Gerät ersetzen; sie gilt
/// <see cref="AuthOptions.StartPinValidDays"/> Tage. Laufende Sitzungen des Benutzers an Geräten enden.
/// </summary>
public sealed record SetStartDevicePin(Guid UserId, string NewPin) : ICommand;

public sealed class SetStartDevicePinValidator : AbstractValidator<SetStartDevicePin>
{
    public SetStartDevicePinValidator()
    {
        RuleFor(command => command.UserId).NotEmpty();
        // Länge und Form prüft DevicePinPolicy im Befehl, damit keine PIN in den Fehlerangaben steht.
        RuleFor(command => command.NewPin).NotEmpty().WithMessage("Die PIN ist erforderlich.");
    }
}

public sealed class SetStartDevicePinHandler(
    IIdentityStore store,
    ISignInDeviceStore devices,
    IPasswordHasher hasher,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    AuthOptions options,
    ILogger<SetStartDevicePinHandler>? logger = null)
    : ICommandHandler<SetStartDevicePin>
{
    public async Task<Result> Handle(SetStartDevicePin command, CancellationToken cancellationToken)
    {
        if (currentUser.Id == UserId.From(command.UserId))
        {
            // Sonst liesse sich die Prüfung der bisherigen PIN umgehen.
            return Result.Fail(new ForbiddenError("Die eigene PIN wird am Handgerät über «PIN ändern» geändert."));
        }

        var found = await DevicePinAdministration.FindManageableUserAsync(store, currentUser, command.UserId, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        var user = found.Value;
        if (user.AbacusNumber is not { } personnelNumber)
        {
            return Result.Fail(new ValidationError(
                nameof(command.NewPin),
                "Der Benutzer hat keine Mitarbeiter-Nummer (Feld «Mitarb.-Nr.»). Ohne sie ist keine Anmeldung am Handgerät möglich."));
        }

        // WR-S01: Am Gerät wird der Benutzer allein über die Personal-Nr. gefunden. Ist sie in der
        // Firma bei einem anderen nicht gesperrten Benutzer eingetragen, könnte sich keiner der beiden
        // anmelden. Gesperrte zählen wie bei der Anmeldung nicht mit (übernommene Altkonten).
        var companyId = currentUser.TenantId!.Value;
        foreach (var other in await devices.FindUsersByAbacusNumberAsync(personnelNumber, cancellationToken))
        {
            if (other.Id != user.Id && !other.IsLocked && await store.FindMembershipAsync(other.Id, companyId, cancellationToken) is not null)
            {
                return Result.Fail(new ValidationError(
                    nameof(command.NewPin),
                    $"Die Mitarbeiter-Nummer {personnelNumber} ist in dieser Firma auch bei «{other.UserName}» eingetragen. Sie muss eindeutig sein, bevor eine PIN gesetzt wird."));
            }
        }

        if (DevicePinPolicy.Validate(command.NewPin, options.DevicePinLength, personnelNumber) is { } rule)
        {
            return Result.Fail(new ValidationError(nameof(command.NewPin), DevicePinPolicy.MessageFor(rule, options.DevicePinLength)));
        }

        var now = clock.UtcNow;
        user.SetDevicePin(hasher.Hash(command.NewPin), mustChange: true, now);
        await DevicePinAdministration.EndDeviceSessionsAsync(devices, user, now, cancellationToken);

        logger?.LogWarning(
            "Sicherheit: {Actor} (Benutzer {ActorId}) hat für Benutzer {UserId} eine Start-PIN gesetzt.",
            currentUser.UserName, currentUser.Id?.Value, user.Id.Value);

        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// PIN löschen
// ---------------------------------------------------------------------------

/// <summary>Löscht die PIN: der Benutzer kann sich an keinem Handgerät mehr anmelden; laufende Sitzungen an Geräten enden.</summary>
public sealed record ClearDevicePin(Guid UserId) : ICommand;

public sealed class ClearDevicePinHandler(
    IIdentityStore store,
    ISignInDeviceStore devices,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<ClearDevicePinHandler>? logger = null)
    : ICommandHandler<ClearDevicePin>
{
    public async Task<Result> Handle(ClearDevicePin command, CancellationToken cancellationToken)
    {
        var found = await DevicePinAdministration.FindManageableUserAsync(store, currentUser, command.UserId, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        var user = found.Value;
        var now = clock.UtcNow;
        user.ClearDevicePin();
        await DevicePinAdministration.EndDeviceSessionsAsync(devices, user, now, cancellationToken);

        logger?.LogWarning(
            "Sicherheit: {Actor} (Benutzer {ActorId}) hat die PIN von Benutzer {UserId} gelöscht.",
            currentUser.UserName, currentUser.Id?.Value, user.Id.Value);

        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Stand der PIN (Maske «Benutzer»)
// ---------------------------------------------------------------------------

/// <summary>Stand der PIN eines Benutzers der eigenen Firma.</summary>
public sealed record GetDevicePinStatus(Guid UserId) : IQuery<DevicePinStatusDto>;

public sealed class GetDevicePinStatusHandler(
    IIdentityStore store,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    AuthOptions options)
    : IQueryHandler<GetDevicePinStatus, DevicePinStatusDto>
{
    public async Task<Result<DevicePinStatusDto>> Handle(GetDevicePinStatus query, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(SystemAdminPermissions.Users.View) || currentUser.TenantId is not { } companyId)
        {
            return Result.Fail(ForbiddenError.MissingPermission(SystemAdminPermissions.Users.View));
        }

        var id = UserId.From(query.UserId);
        var user = await store.GetUserAsync(id, cancellationToken);
        if (user is null || await store.FindMembershipAsync(id, companyId, cancellationToken) is null)
        {
            return Result.Fail(new NotFoundError("Benutzer", query.UserId));
        }

        return Result.Ok(new DevicePinStatusDto(
            user.HasDevicePin,
            user.HasDevicePin && user.DevicePinMustChange,
            user.DevicePinSetAt,
            user.HasDevicePin && user.IsStartPinExpired(clock.UtcNow, options.StartPinValidity),
            user.AbacusNumber));
    }
}
