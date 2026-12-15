using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity.Devices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.SystemAdmin.Application.Identity.Devices;

/// <summary>Ein Handgerät in der Maske «Handgeräte». Geheimnis und Einmalcode gehören nie dazu.</summary>
/// <param name="IsEnrolled">Das Gerät ist mit einem Einmalcode eingerichtet.</param>
/// <param name="EnrolledAt">Zeitpunkt der letzten Einrichtung.</param>
/// <param name="LastSeenAt">Zeitpunkt der letzten Anmeldung am Gerät.</param>
/// <param name="LastUserName">Wer sich zuletzt angemeldet hat; leer, wenn noch niemand.</param>
/// <param name="EnrollmentExpiresAt">Ende der Gültigkeit eines offenen Einmalcodes; <c>null</c>, wenn keiner offen ist.</param>
public sealed record SignInDeviceDto(
    Guid Id,
    string Name,
    string Model,
    string SerialNumber,
    string Note,
    bool IsEnrolled,
    DateTimeOffset? EnrolledAt,
    bool IsBlocked,
    DateTimeOffset? LastSeenAt,
    string LastUserName,
    DateTimeOffset? EnrollmentExpiresAt);

/// <summary>Ein neuer Einmalcode. Er wird genau einmal gezeigt; gespeichert ist nur sein Hash.</summary>
public sealed record EnrollmentCodeDto(string Code, DateTimeOffset ExpiresAt);

/// <summary>Prüfungen und Hilfen der Maske «Handgeräte».</summary>
internal static class SignInDeviceAdministration
{
    public static Result<TenantId> RequirePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission) && currentUser.TenantId is { } companyId
            ? Result.Ok(companyId)
            : Result.Fail<TenantId>(ForbiddenError.MissingPermission(permission));

    public static async Task<Result<SignInDevice>> FindAsync(
        ISignInDeviceStore devices,
        TenantId companyId,
        Guid id,
        CancellationToken cancellationToken) =>
        await devices.GetDeviceAsync(SignInDeviceId.From(id), companyId, cancellationToken) is { } device
            ? Result.Ok(device)
            : Result.Fail<SignInDevice>(new NotFoundError("Gerät", id));

    /// <summary>Der Name eines Geräts ist in der Firma eindeutig, ohne Rücksicht auf Gross- und Kleinschreibung.</summary>
    public static async Task<Result> RequireUniqueNameAsync(
        ISignInDeviceStore devices,
        TenantId companyId,
        string? name,
        SignInDeviceId? except,
        CancellationToken cancellationToken)
    {
        var wanted = (name ?? string.Empty).Trim();
        var existing = await devices.ListDevicesAsync(companyId, cancellationToken);
        return existing.Any(device => device.Id != except && string.Equals(device.Name, wanted, StringComparison.OrdinalIgnoreCase))
            ? Result.Fail(ConflictError.AlreadyExists("Gerät", wanted))
            : Result.Ok();
    }
}

public sealed class SignInDeviceInputValidator<T> : AbstractValidator<T>
    where T : ISignInDeviceInput
{
    public SignInDeviceInputValidator()
    {
        RuleFor(input => input.Name).NotEmpty().WithMessage("Der Name ist erforderlich.")
            .MaximumLength(SignInDevice.NameMaxLength).WithMessage($"Der Name darf höchstens {SignInDevice.NameMaxLength} Zeichen lang sein.");
        RuleFor(input => input.Model).MaximumLength(SignInDevice.ModelMaxLength)
            .WithMessage($"Das Modell darf höchstens {SignInDevice.ModelMaxLength} Zeichen lang sein.");
        RuleFor(input => input.SerialNumber).MaximumLength(SignInDevice.SerialNumberMaxLength)
            .WithMessage($"Die Geräte-Nr. darf höchstens {SignInDevice.SerialNumberMaxLength} Zeichen lang sein.");
        RuleFor(input => input.Note).MaximumLength(SignInDevice.NoteMaxLength)
            .WithMessage($"Die Bemerkung darf höchstens {SignInDevice.NoteMaxLength} Zeichen lang sein.");
    }
}

/// <summary>Angaben eines Geräts beim Anlegen und Ändern.</summary>
public interface ISignInDeviceInput
{
    string? Name { get; }

    string? Model { get; }

    string? SerialNumber { get; }

    string? Note { get; }
}

// ---------------------------------------------------------------------------
// Liste
// ---------------------------------------------------------------------------

public sealed record ListSignInDevices : IQuery<IReadOnlyList<SignInDeviceDto>>;

public sealed class ListSignInDevicesHandler(ISignInDeviceStore devices, ICurrentUser currentUser, IDateTimeProvider clock)
    : IQueryHandler<ListSignInDevices, IReadOnlyList<SignInDeviceDto>>
{
    public async Task<Result<IReadOnlyList<SignInDeviceDto>>> Handle(ListSignInDevices query, CancellationToken cancellationToken)
    {
        var permitted = SignInDeviceAdministration.RequirePermission(currentUser, SignInDevicePermissions.View);
        if (permitted.IsFailed)
        {
            return permitted.ToResult<IReadOnlyList<SignInDeviceDto>>();
        }

        var now = clock.UtcNow;
        var list = await devices.ListDevicesAsync(permitted.Value, cancellationToken);
        var userIds = list.Where(device => device.LastUserId is not null).Select(device => device.LastUserId!.Value).Distinct().ToList();
        var names = userIds.Count == 0
            ? new Dictionary<UserId, string>()
            : await devices.GetUserNamesAsync(userIds, cancellationToken);

        IReadOnlyList<SignInDeviceDto> result =
        [
            .. list.Select(device => new SignInDeviceDto(
                device.Id.Value,
                device.Name,
                device.Model,
                device.SerialNumber,
                device.Note,
                device.IsEnrolled,
                device.EnrolledAt,
                device.IsBlocked,
                device.LastSeenAt,
                device.LastUserId is { } userId && names.TryGetValue(userId, out var name) ? name : string.Empty,
                device.EnrollmentCodeHash is not null && device.EnrollmentExpiresAt is { } expiresAt && expiresAt > now ? expiresAt : null)),
        ];
        return Result.Ok(result);
    }
}

// ---------------------------------------------------------------------------
// Anlegen und Ändern
// ---------------------------------------------------------------------------

public sealed record CreateSignInDevice(string? Name, string? Model, string? SerialNumber, string? Note)
    : ICommand<Guid>, ISignInDeviceInput;

public sealed class CreateSignInDeviceValidator : AbstractValidator<CreateSignInDevice>
{
    public CreateSignInDeviceValidator() => Include(new SignInDeviceInputValidator<CreateSignInDevice>());
}

public sealed class CreateSignInDeviceHandler(ISignInDeviceStore devices, ICurrentUser currentUser)
    : ICommandHandler<CreateSignInDevice, Guid>
{
    public async Task<Result<Guid>> Handle(CreateSignInDevice command, CancellationToken cancellationToken)
    {
        var permitted = SignInDeviceAdministration.RequirePermission(currentUser, SignInDevicePermissions.Edit);
        if (permitted.IsFailed)
        {
            return permitted.ToResult<Guid>();
        }

        var unique = await SignInDeviceAdministration.RequireUniqueNameAsync(devices, permitted.Value, command.Name, null, cancellationToken);
        if (unique.IsFailed)
        {
            return unique.ToResult<Guid>();
        }

        var device = SignInDevice.Create(SignInDeviceId.New(), command.Name, command.Model, command.SerialNumber, command.Note);
        await devices.AddDeviceAsync(device, cancellationToken);
        return Result.Ok(device.Id.Value);
    }
}

public sealed record UpdateSignInDevice(Guid Id, string? Name, string? Model, string? SerialNumber, string? Note)
    : ICommand, ISignInDeviceInput;

public sealed class UpdateSignInDeviceValidator : AbstractValidator<UpdateSignInDevice>
{
    public UpdateSignInDeviceValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        Include(new SignInDeviceInputValidator<UpdateSignInDevice>());
    }
}

public sealed class UpdateSignInDeviceHandler(ISignInDeviceStore devices, ICurrentUser currentUser)
    : ICommandHandler<UpdateSignInDevice>
{
    public async Task<Result> Handle(UpdateSignInDevice command, CancellationToken cancellationToken)
    {
        var permitted = SignInDeviceAdministration.RequirePermission(currentUser, SignInDevicePermissions.Edit);
        if (permitted.IsFailed)
        {
            return permitted.ToResult();
        }

        var found = await SignInDeviceAdministration.FindAsync(devices, permitted.Value, command.Id, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        var unique = await SignInDeviceAdministration.RequireUniqueNameAsync(devices, permitted.Value, command.Name, found.Value.Id, cancellationToken);
        if (unique.IsFailed)
        {
            return unique;
        }

        found.Value.Change(command.Name, command.Model, command.SerialNumber, command.Note);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Einmalcode (WR-S04)
// ---------------------------------------------------------------------------

/// <summary>Erzeugt einen Einmalcode, mit dem ein Handgerät eingerichtet wird; ein früherer offener Code verfällt.</summary>
public sealed record IssueDeviceEnrollmentCode(Guid Id) : ICommand<EnrollmentCodeDto>;

public sealed class IssueDeviceEnrollmentCodeHandler(
    ISignInDeviceStore devices,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    AuthOptions options,
    ILogger<IssueDeviceEnrollmentCodeHandler>? logger = null)
    : ICommandHandler<IssueDeviceEnrollmentCode, EnrollmentCodeDto>
{
    public async Task<Result<EnrollmentCodeDto>> Handle(IssueDeviceEnrollmentCode command, CancellationToken cancellationToken)
    {
        var permitted = SignInDeviceAdministration.RequirePermission(currentUser, SignInDevicePermissions.Edit);
        if (permitted.IsFailed)
        {
            return permitted.ToResult<EnrollmentCodeDto>();
        }

        var found = await SignInDeviceAdministration.FindAsync(devices, permitted.Value, command.Id, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult<EnrollmentCodeDto>();
        }

        var device = found.Value;
        if (device.IsBlocked)
        {
            var error = new BusinessRuleError("Das Gerät ist gesperrt. Zuerst die Sperre aufheben.");
            error.WithMetadata(BusinessRuleError.RuleMetadataKey, "systemadmin.device.blocked");
            return Result.Fail<EnrollmentCodeDto>(error);
        }

        var (code, codeHash) = EnrollmentCodes.Create();
        var expiresAt = clock.UtcNow.Add(options.EnrollmentCodeValidity);
        device.IssueEnrollmentCode(codeHash, expiresAt);

        // Der Code selbst steht nie im Protokoll.
        logger?.LogWarning(
            "Sicherheit: {Actor} (Benutzer {ActorId}) hat einen Einmalcode für Gerät {DeviceId} erzeugt, gültig bis {ExpiresAt}.",
            currentUser.UserName, currentUser.Id?.Value, device.Id.Value, expiresAt);

        return Result.Ok(new EnrollmentCodeDto(code, expiresAt));
    }
}

// ---------------------------------------------------------------------------
// Sperren und Entsperren
// ---------------------------------------------------------------------------

/// <summary>Sperrt ein Handgerät; die Sitzungen daran enden sofort (WR-S05).</summary>
public sealed record BlockSignInDevice(Guid Id) : ICommand;

public sealed class BlockSignInDeviceHandler(
    ISignInDeviceStore devices,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<BlockSignInDeviceHandler>? logger = null)
    : ICommandHandler<BlockSignInDevice>
{
    public async Task<Result> Handle(BlockSignInDevice command, CancellationToken cancellationToken)
    {
        var permitted = SignInDeviceAdministration.RequirePermission(currentUser, SignInDevicePermissions.Delete);
        if (permitted.IsFailed)
        {
            return permitted.ToResult();
        }

        var found = await SignInDeviceAdministration.FindAsync(devices, permitted.Value, command.Id, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        var device = found.Value;
        var now = clock.UtcNow;
        device.Block(now);
        foreach (var session in await devices.ListOpenSessionsOfDeviceAsync(device.Id, now, cancellationToken))
        {
            session.End(now, SessionEndReason.DeviceBlocked);
        }

        logger?.LogWarning(
            "Sicherheit: {Actor} (Benutzer {ActorId}) hat Gerät {DeviceId} gesperrt.",
            currentUser.UserName, currentUser.Id?.Value, device.Id.Value);
        return Result.Ok();
    }
}

public sealed record UnblockSignInDevice(Guid Id) : ICommand;

public sealed class UnblockSignInDeviceHandler(
    ISignInDeviceStore devices,
    ICurrentUser currentUser,
    ILogger<UnblockSignInDeviceHandler>? logger = null)
    : ICommandHandler<UnblockSignInDevice>
{
    public async Task<Result> Handle(UnblockSignInDevice command, CancellationToken cancellationToken)
    {
        var permitted = SignInDeviceAdministration.RequirePermission(currentUser, SignInDevicePermissions.Delete);
        if (permitted.IsFailed)
        {
            return permitted.ToResult();
        }

        var found = await SignInDeviceAdministration.FindAsync(devices, permitted.Value, command.Id, cancellationToken);
        if (found.IsFailed)
        {
            return found.ToResult();
        }

        found.Value.Unblock();
        logger?.LogWarning(
            "Sicherheit: {Actor} (Benutzer {ActorId}) hat die Sperre von Gerät {DeviceId} aufgehoben.",
            currentUser.UserName, currentUser.Id?.Value, found.Value.Id.Value);
        return Result.Ok();
    }
}
