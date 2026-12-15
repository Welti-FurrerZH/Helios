using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity.Devices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.SystemAdmin.Application.Identity.Devices;

/// <summary>Ergebnis der Einrichtung eines Handgeräts.</summary>
/// <param name="DeviceSecret">Geheimnis des Geräts. Geht ausschliesslich als Cookie an den Browser und wird nie gespeichert.</param>
/// <param name="DeviceName">Name des Geräts, wie ihn die Verwaltung vergeben hat.</param>
/// <param name="CompanyName">Firma, der das Gerät gehört.</param>
/// <param name="EnvironmentLabel">Kennzeichnung der Umgebung (z. B. «Test»); leer in der Produktion.</param>
public sealed record DeviceEnrollmentResult(string DeviceSecret, string DeviceName, string CompanyName, string EnvironmentLabel);

/// <summary>Ergebnis einer Anmeldung am Handgerät.</summary>
/// <param name="SessionToken">Sitzungs-Token; geht ausschliesslich als Cookie an den Browser.</param>
/// <param name="Session">Angaben für die Oberfläche.</param>
/// <param name="RefreshedDeviceSecret">
/// Geheimnis des Geräts, mit dem das Geräte-Cookie neu gesetzt wird (400 Tage ab jetzt). Es bleibt
/// dasselbe: ginge die Antwort verloren, wäre das Gerät sonst ausgesperrt.
/// </param>
public sealed record DeviceSignInResult(string SessionToken, SessionInfoDto Session, string RefreshedDeviceSecret);

/// <summary>Meldungen der Anmeldung am Handgerät.</summary>
public static class DeviceSignInMessages
{
    /// <summary>WR-S01: eine einzige Meldung für alle Fälle, die den Benutzer betreffen.</summary>
    public const string SignInFailed = "Personal-Nr. oder PIN falsch.";

    /// <summary>Das Gerät ist unbekannt oder gesperrt; das verrät nichts über Benutzer.</summary>
    public const string DeviceNotRegistered = "Dieses Gerät ist nicht eingerichtet oder gesperrt. Bitte mit einem Einmalcode der Verwaltung einrichten.";

    public const string EnrollmentInvalid = "Der Code ist ungültig oder abgelaufen.";

    /// <summary>Regel der Antwort, an der die Oberfläche erkennt, dass das Gerät eingerichtet werden muss.</summary>
    public const string DeviceNotRegisteredRule = "systemadmin.device.not_registered";

    public const string EnrollmentInvalidRule = "systemadmin.device.enrollment_invalid";
}

// ---------------------------------------------------------------------------
// Gerät einrichten (WR-S04)
// ---------------------------------------------------------------------------

/// <summary>Richtet den Browser eines Handgeräts mit dem Einmalcode der Verwaltung ein.</summary>
public sealed record EnrollSignInDevice(string Code, string? UserAgent) : ICommand<DeviceEnrollmentResult>;

public sealed class EnrollSignInDeviceValidator : AbstractValidator<EnrollSignInDevice>
{
    public EnrollSignInDeviceValidator()
    {
        RuleFor(command => command.Code).NotEmpty().WithMessage("Der Code ist erforderlich.");
    }
}

public sealed class EnrollSignInDeviceHandler(
    ISignInDeviceStore devices,
    IIdentityStore store,
    IDateTimeProvider clock,
    AuthOptions options,
    ILogger<EnrollSignInDeviceHandler>? logger = null)
    : ICommandHandler<EnrollSignInDevice, DeviceEnrollmentResult>
{
    public async Task<Result<DeviceEnrollmentResult>> Handle(EnrollSignInDevice command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        if (EnrollmentCodes.HashOfInput(command.Code) is not { } codeHash)
        {
            return Failure("Code mit falscher Form");
        }

        var device = await devices.FindDeviceByEnrollmentHashAsync(codeHash, cancellationToken);
        if (device is null || !device.CanEnroll(codeHash, now))
        {
            return Failure("Code unbekannt, abgelaufen oder Gerät gesperrt");
        }

        var company = await store.GetCompanyAsync(TenantId.From(device.TenantId), cancellationToken);
        if (company is null || !company.IsLoginAllowed)
        {
            return Failure("Firma gesperrt");
        }

        var wasEnrolled = device.IsEnrolled;
        var (secret, secretHash) = SessionTokens.Create();
        device.Enroll(secretHash, now);

        // Wer das Gerät mit dem früheren Geheimnis benutzt, arbeitet nicht weiter.
        if (wasEnrolled)
        {
            foreach (var session in await devices.ListOpenSessionsOfDeviceAsync(device.Id, now, cancellationToken))
            {
                session.End(now, SessionEndReason.DeviceBlocked);
            }
        }

        try
        {
            await store.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            // Derselbe Code wurde gleichzeitig ein zweites Mal verwendet.
            return Failure("gleichzeitige Verwendung des Codes");
        }

        logger?.LogWarning(
            "Sicherheit: Handgerät {DeviceId} ({DeviceName}) der Firma {CompanyId} eingerichtet ({UserAgent}).",
            device.Id.Value, device.Name, device.TenantId, command.UserAgent);

        return Result.Ok(new DeviceEnrollmentResult(secret, device.Name, company.Name, options.EnvironmentLabel));
    }

    private Result<DeviceEnrollmentResult> Failure(string reason)
    {
        // Der eingegebene Code steht nie im Protokoll.
        logger?.LogWarning("Sicherheit: Einrichtung eines Handgeräts gescheitert: {Reason}.", reason);
        var error = new UnauthorizedError(DeviceSignInMessages.EnrollmentInvalid);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, DeviceSignInMessages.EnrollmentInvalidRule);
        return Result.Fail<DeviceEnrollmentResult>(error);
    }
}

// ---------------------------------------------------------------------------
// Anmelden am Gerät mit Personal-Nr. und PIN (WR-S01 bis WR-S06)
// ---------------------------------------------------------------------------

/// <summary>Meldet am Handgerät mit Personal-Nr. und PIN an.</summary>
/// <param name="PersonnelNumber">Personal-Nr. (Feld «Mitarb.-Nr.» der Maske «Benutzer»).</param>
/// <param name="Pin">Die PIN; steht nie in einem Protokoll, einer Adresse oder einer Meldung.</param>
/// <param name="DeviceSecret">Geheimnis aus dem Geräte-Cookie; <c>null</c>, wenn der Browser keines hat.</param>
public sealed record SignInWithPin(
    int PersonnelNumber,
    string Pin,
    string? DeviceSecret,
    string? ClientAddress,
    string? UserAgent) : ICommand<DeviceSignInResult>;

public sealed class SignInWithPinValidator : AbstractValidator<SignInWithPin>
{
    public SignInWithPinValidator()
    {
        RuleFor(command => command.PersonnelNumber).GreaterThan(0).WithMessage("Die Personal-Nr. ist erforderlich.");

        // Nur «erforderlich»: eine Regel mit dem eingegebenen Wert hielte die PIN in den Fehlerangaben fest.
        RuleFor(command => command.Pin).NotEmpty().WithMessage("Die PIN ist erforderlich.");
    }
}

public sealed class SignInWithPinHandler(
    IIdentityStore store,
    ISignInDeviceStore devices,
    IPasswordHasher hasher,
    SessionAuthenticator authenticator,
    IDateTimeProvider clock,
    AuthOptions options,
    ILogger<SignInWithPinHandler>? logger = null)
    : ICommandHandler<SignInWithPin, DeviceSignInResult>
{
    public async Task<Result<DeviceSignInResult>> Handle(SignInWithPin command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        // Zuerst das Gerät: ohne eingerichtetes Gerät wird keine PIN geprüft (C-095).
        var device = SessionTokens.HasValidFormat(command.DeviceSecret)
            ? await devices.FindDeviceBySecretHashAsync(SessionTokens.Hash(command.DeviceSecret!), cancellationToken)
            : null;
        if (device is null || device.IsBlocked)
        {
            hasher.VerifyAgainstNothing(command.Pin);
            logger?.LogWarning(
                "Sicherheit: Anmeldung mit PIN an unbekanntem oder gesperrtem Gerät von {ClientAddress}.",
                command.ClientAddress);
            var error = new UnauthorizedError(DeviceSignInMessages.DeviceNotRegistered);
            error.WithMetadata(BusinessRuleError.RuleMetadataKey, DeviceSignInMessages.DeviceNotRegisteredRule);
            return Result.Fail<DeviceSignInResult>(error);
        }

        var companyId = TenantId.From(device.TenantId);

        // WR-S01: genau ein nicht gesperrter Benutzer mit dieser Personal-Nr. in der Firma des Geräts.
        // Gesperrte zählen nicht mit: ein gesperrtes Altkonto mit derselben Nummer (aus der Übernahme)
        // darf den aktiven Benutzer nicht aussperren.
        var candidates = new List<(User User, Membership Membership)>();
        var lockedCandidates = 0;
        foreach (var candidate in await devices.FindUsersByAbacusNumberAsync(command.PersonnelNumber, cancellationToken))
        {
            if (await store.FindMembershipAsync(candidate.Id, companyId, cancellationToken) is not { } candidateMembership)
            {
                continue;
            }

            if (candidate.IsLocked)
            {
                lockedCandidates++;
                continue;
            }

            candidates.Add((candidate, candidateMembership));
        }

        if (candidates.Count != 1)
        {
            hasher.VerifyAgainstNothing(command.Pin);
            return Failure(command, device, candidates.Count switch
            {
                0 when lockedCandidates > 0 => "Benutzer gesperrt",
                0 => "Personal-Nr. in der Firma unbekannt",
                _ => "Personal-Nr. in der Firma mehrfach vergeben",
            });
        }

        var (user, membership) = candidates[0];
        if (!user.HasDevicePin || command.Pin.Length > DevicePinPolicy.MaximumLength)
        {
            hasher.VerifyAgainstNothing(command.Pin);
            return Failure(command, device, user.HasDevicePin ? "PIN zu lang" : "keine PIN gesetzt");
        }

        if (!user.MaySignInWithPin(now, options.StartPinValidity))
        {
            // Gesperrte Konten zählen keine weiteren Fehlversuche; geprüft wird trotzdem,
            // damit die Antwortzeit nichts verrät.
            hasher.Verify(user.DevicePinHash!, command.Pin);
            return Failure(command, device, user.IsStartPinExpired(now, options.StartPinValidity)
                ? "Start-PIN abgelaufen"
                : "Benutzer gesperrt");
        }

        var verification = hasher.Verify(user.DevicePinHash!, command.Pin);
        if (!verification.Succeeded)
        {
            // WR-S03: zählt mit den Fehlversuchen des Passworts zusammen.
            await FailedSignIns.CountAsync(store, user, now, options, logger, cancellationToken);
            return Failure(command, device, "falsche PIN");
        }

        // WR-S06: ohne das Recht des Handscanners keine Anmeldung am Gerät.
        var role = await store.GetRoleAsync(membership.RoleId, companyId, cancellationToken);
        if (role is null || !MenuCatalog.Default.PermissionsFor(role, isAdministrator: false).Contains(options.DeviceSignInPermission))
        {
            return Failure(command, device, "Recht für den Handscanner fehlt");
        }

        var (token, tokenHash) = SessionTokens.Create();
        var session = Session.StartOnDevice(
            SessionId.New(),
            user.Id,
            companyId,
            tokenHash,
            now,
            options.DeviceSessionAbsoluteLifetime,
            device.Id,
            command.ClientAddress,
            command.UserAgent);

        // Prüft Firma, Zuordnung, Rolle und Gerät wie bei jeder Anfrage.
        var principal = await authenticator.BuildPrincipalAsync(session, now, cancellationToken);
        if (principal is null)
        {
            return Failure(command, device, "Firma gesperrt oder Zuordnung fehlt");
        }

        if (verification.NeedsRehash)
        {
            user.UpgradeDevicePinHash(hasher.Hash(command.Pin));
        }

        user.RegisterSuccessfulDeviceSignIn(now, options.StartPinValidity);
        device.RecordSignIn(user.Id, now);
        await store.AddSessionAsync(session, cancellationToken);

        try
        {
            await store.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Failure(command, device, "gleichzeitige Änderung des Benutzers oder Geräts");
        }

        logger?.LogInformation(
            "Sicherheit: Anmeldung mit PIN von Benutzer {UserId} am Gerät {DeviceId} in Firma {CompanyId} von {ClientAddress}.",
            user.Id.Value, device.Id.Value, companyId.Value, command.ClientAddress);

        return Result.Ok(new DeviceSignInResult(token, SessionInfoDto.From(principal, options), command.DeviceSecret!));
    }

    private Result<DeviceSignInResult> Failure(SignInWithPin command, SignInDevice device, string reason)
    {
        // Der Grund steht nur im Protokoll, nie in der Antwort; die PIN nie.
        logger?.LogWarning(
            "Sicherheit: Anmeldung mit PIN gescheitert für Personal-Nr. {PersonnelNumber} am Gerät {DeviceId} von {ClientAddress}: {Reason}.",
            command.PersonnelNumber, device.Id.Value, command.ClientAddress, reason);
        return Result.Fail<DeviceSignInResult>(new UnauthorizedError(DeviceSignInMessages.SignInFailed));
    }
}

// ---------------------------------------------------------------------------
// Eigene PIN ändern
// ---------------------------------------------------------------------------

/// <summary>Ersetzt die eigene PIN. Die anderen Sitzungen des Benutzers an Handgeräten enden.</summary>
public sealed record ChangeDevicePin(string CurrentPin, string NewPin) : ICommand;

public sealed class ChangeDevicePinValidator : AbstractValidator<ChangeDevicePin>
{
    public ChangeDevicePinValidator()
    {
        // Länge und Form prüft DevicePinPolicy im Befehl, damit keine PIN in den Fehlerangaben steht.
        RuleFor(command => command.CurrentPin).NotEmpty().WithMessage("Die bisherige PIN ist erforderlich.");
        RuleFor(command => command.NewPin).NotEmpty().WithMessage("Die neue PIN ist erforderlich.");
    }
}

public sealed class ChangeDevicePinHandler(
    IIdentityStore store,
    ISignInDeviceStore devices,
    IPasswordHasher hasher,
    SessionContext sessionContext,
    IDateTimeProvider clock,
    AuthOptions options,
    ILogger<ChangeDevicePinHandler>? logger = null)
    : ICommandHandler<ChangeDevicePin>
{
    public async Task<Result> Handle(ChangeDevicePin command, CancellationToken cancellationToken)
    {
        if (sessionContext.Current is not { } principal)
        {
            return Result.Fail(new UnauthorizedError());
        }

        var now = clock.UtcNow;
        var user = await store.GetUserAsync(principal.UserId, cancellationToken);
        if (user is null || user.IsLocked)
        {
            return Result.Fail(new UnauthorizedError());
        }

        if (!user.HasDevicePin)
        {
            return Result.Fail(new ValidationError(nameof(command.CurrentPin), "Für diesen Benutzer ist keine PIN gesetzt."));
        }

        if (user.IsLockedOut(now))
        {
            return Result.Fail(new ValidationError(
                nameof(command.CurrentPin),
                "Nach zu vielen Fehlversuchen ist die Änderung vorübergehend gesperrt. Bitte später erneut versuchen."));
        }

        if (!hasher.Verify(user.DevicePinHash!, command.CurrentPin).Succeeded)
        {
            // Zählt wie ein Fehlversuch bei der Anmeldung: wer ein fremdes, offenes Gerät
            // vorfindet, kann die PIN nicht beliebig oft raten.
            await FailedSignIns.CountAsync(store, user, now, options, logger, cancellationToken);
            return Result.Fail(new ValidationError(nameof(command.CurrentPin), "Die bisherige PIN stimmt nicht."));
        }

        if (string.Equals(command.CurrentPin, command.NewPin, StringComparison.Ordinal))
        {
            return Result.Fail(new ValidationError(nameof(command.NewPin), "Die neue PIN muss sich von der bisherigen unterscheiden."));
        }

        if (DevicePinPolicy.Validate(command.NewPin, options.DevicePinLength, user.AbacusNumber) is { } rule)
        {
            return Result.Fail(new ValidationError(nameof(command.NewPin), DevicePinPolicy.MessageFor(rule, options.DevicePinLength)));
        }

        user.SetDevicePin(hasher.Hash(command.NewPin), mustChange: false, now);

        foreach (var session in await devices.ListOpenDeviceSessionsAsync(user.Id, now, cancellationToken))
        {
            if (session.Id != principal.SessionId)
            {
                session.End(now, SessionEndReason.PinChanged);
            }
        }

        logger?.LogInformation("Sicherheit: Benutzer {UserId} hat seine PIN geändert.", user.Id.Value);
        return Result.Ok();
    }
}

/// <summary>Zählt Fehlversuche wie die Anmeldung mit Passwort (WR-S03, A-011).</summary>
internal static class FailedSignIns
{
    /// <summary>So oft wird ein Speichern wiederholt, wenn gleichzeitig ein anderer Versuch denselben Benutzer ändert.</summary>
    private const int SaveAttempts = 4;

    /// <summary>
    /// Zählt den Fehlversuch und speichert sofort: der Befehl schlägt fehl und würde sonst nichts
    /// festhalten. Laufen mehrere Versuche gleichzeitig, wird jeder gezählt.
    /// </summary>
    public static async Task CountAsync(
        IIdentityStore store,
        User user,
        DateTimeOffset now,
        AuthOptions options,
        ILogger? logger,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= SaveAttempts; attempt++)
        {
            user.RegisterFailedSignIn(now, options.MaxFailedSignIns, options.LockoutDuration);
            try
            {
                await store.SaveChangesAsync(cancellationToken);
                if (user.IsLockedOut(now))
                {
                    logger?.LogWarning(
                        "Sicherheit: Benutzer {UserId} nach {Attempts} Fehlversuchen bis {LockoutEnd} gesperrt.",
                        user.Id.Value, options.MaxFailedSignIns, user.LockoutEnd);
                }

                return;
            }
            catch (ConcurrencyConflictException) when (attempt < SaveAttempts)
            {
                await store.ReloadAsync(user, cancellationToken);
            }
            catch (ConcurrencyConflictException)
            {
                return;
            }
        }
    }
}
