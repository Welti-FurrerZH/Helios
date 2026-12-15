using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.SystemAdmin.Application.Identity;

/// <summary>Bereich der Sitzung, wie ihn die Oberfläche anzeigt.</summary>
public sealed record SessionDepartmentDto(Guid Id, int Number, string Abbreviation, string Name);

/// <summary>
/// Angaben zur Sitzung, wie sie die Oberfläche braucht. Enthält nichts Geheimes und keine
/// Pfade des Dateisystems: das Verzeichnis für gespeicherte Dokumente bleibt auf dem Server.
/// </summary>
public sealed record SessionInfoDto(
    string UserName,
    string DisplayName,
    Guid CompanyId,
    string CompanyName,
    string RoleName,
    bool IsAdministrator,
    bool MustChangePassword,
    string LanguageCode,
    IReadOnlyList<string> Permissions,
    DateTimeOffset ExpiresAt,
    string EnvironmentLabel,
    int PasswordMinLength)
{
    /// <summary>
    /// Sekunden bis zum Ende der Sitzung, wenn nichts weiter geschieht. Vom Server berechnet,
    /// damit die Oberfläche nicht von der Uhr des Geräts abhängt.
    /// </summary>
    public int ExpiresInSeconds { get; init; }

    /// <summary>Bereich des Benutzers in der Firma; <c>null</c>, wenn er keinen hat.</summary>
    public SessionDepartmentDto? Department { get; init; }

    /// <summary>Hauswährung der Firma; <c>null</c>, wenn keine eingetragen ist.</summary>
    public Guid? CurrencyId { get; init; }

    /// <summary>Schalter der Firma «Valutadatum änderbar».</summary>
    public bool IsInvoiceValueDateEditable { get; init; }

    /// <summary>Wirksamer «1. Drucker» (der Zuordnung, sonst der Firma); leer, wenn keiner eingetragen ist.</summary>
    public string Printer1 { get; init; } = string.Empty;

    /// <summary>Wirksamer «2. Drucker».</summary>
    public string Printer2 { get; init; } = string.Empty;

    /// <summary>Wirksamer «3. Drucker».</summary>
    public string Printer3 { get; init; } = string.Empty;

    /// <summary>Sitzung an einem Handgerät (Anmeldung mit Personal-Nr. und PIN).</summary>
    public bool IsDeviceSession { get; init; }

    /// <summary>Die Start-PIN muss ersetzt werden, bevor am Handgerät gearbeitet werden kann.</summary>
    public bool MustChangeDevicePin { get; init; }

    /// <summary>Name des Handgeräts; leer am Arbeitsplatz.</summary>
    public string DeviceName { get; init; } = string.Empty;

    public static SessionInfoDto From(SessionPrincipal principal, AuthOptions options) => new(
        principal.UserName,
        principal.DisplayName,
        principal.CompanyId.Value,
        principal.CompanyName,
        principal.RoleName,
        principal.IsAdministrator,
        principal.MustChangePassword,
        principal.LanguageCode,
        [.. principal.Permissions.Order(StringComparer.Ordinal)],
        principal.ExpiresAt,
        options.EnvironmentLabel,
        options.PasswordMinLength)
    {
        Department = principal.Department is { } department
            ? new SessionDepartmentDto(department.Id.Value, department.Number, department.Abbreviation, department.Name)
            : null,
        CurrencyId = principal.CurrencyId,
        IsInvoiceValueDateEditable = principal.IsInvoiceValueDateEditable,
        Printer1 = principal.Printer1,
        Printer2 = principal.Printer2,
        Printer3 = principal.Printer3,
        IsDeviceSession = principal.IsDeviceSession,
        MustChangeDevicePin = principal.MustChangeDevicePin,
        DeviceName = principal.DeviceName,
    };
}

/// <summary>Firma in der Auswahl der Anmeldung.</summary>
public sealed record LoginCompanyDto(Guid Id, string Name);

/// <summary>Ergebnis einer erfolgreichen Anmeldung.</summary>
/// <param name="Token">Das Sitzungs-Token. Geht ausschliesslich als Cookie an den Browser.</param>
/// <param name="ExpiresAt">Spätestes Ende der Sitzung.</param>
/// <param name="Session">Angaben für die Oberfläche.</param>
public sealed record SignInResult(string Token, DateTimeOffset ExpiresAt, SessionInfoDto Session);

// ---------------------------------------------------------------------------
// Anmelden (Altsystem: Login-Dialog mit Firma, Benutzer, Passwort; xsp_Authenticate)
// ---------------------------------------------------------------------------

public sealed record SignIn(
    string UserName,
    string Password,
    Guid CompanyId,
    string? ClientAddress,
    string? UserAgent) : ICommand<SignInResult>;

public sealed class SignInValidator : AbstractValidator<SignIn>
{
    public SignInValidator()
    {
        RuleFor(command => command.UserName).NotEmpty().WithMessage("Der Benutzername ist erforderlich.").MaximumLength(User.UserNameMaxLength);
        RuleFor(command => command.Password).NotEmpty().WithMessage("Das Passwort ist erforderlich.").MaximumLength(PasswordPolicy.MaxLength);
        RuleFor(command => command.CompanyId).NotEmpty().WithMessage("Die Firma ist erforderlich.");
    }
}

public sealed class SignInHandler(
    IIdentityStore store,
    IPasswordHasher hasher,
    SessionAuthenticator authenticator,
    IDateTimeProvider clock,
    AuthOptions options,
    ILogger<SignInHandler>? logger = null)
    : ICommandHandler<SignIn, SignInResult>
{
    /// <summary>
    /// Eine einzige Meldung für alle Fälle. Sie verrät weder, ob der Benutzername existiert,
    /// noch ob das Konto gesperrt ist oder der Firma nicht angehört.
    /// </summary>
    public const string FailureMessage = "Benutzername oder Passwort ist falsch, oder der Zugang ist gesperrt.";

    /// <summary>So oft wird ein Speichern wiederholt, wenn gleichzeitig ein anderer Versuch denselben Benutzer ändert.</summary>
    private const int SaveAttempts = 4;

    public async Task<Result<SignInResult>> Handle(SignIn command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var companyId = TenantId.From(command.CompanyId);
        var user = await store.FindUserByNameAsync(User.Normalize(command.UserName), cancellationToken);

        if (user is null || !user.HasPassword)
        {
            hasher.VerifyAgainstNothing(command.Password);
            return Failure(command, "unbekannter Benutzer oder kein Passwort gesetzt");
        }

        if (!user.MaySignIn(now))
        {
            // Gesperrte Konten zählen keine weiteren Fehlversuche; geprüft wird trotzdem,
            // damit die Antwortzeit nichts verrät.
            hasher.Verify(user.PasswordHash!, command.Password);
            return Failure(command, "Benutzer gesperrt");
        }

        var verification = hasher.Verify(user.PasswordHash!, command.Password);
        if (!verification.Succeeded)
        {
            await CountFailedSignInAsync(user, now, cancellationToken);
            return Failure(command, "falsches Passwort");
        }

        // Ein Startpasswort, das der Administrator gesetzt hat, gilt nur eine begrenzte Zeit.
        if (user.MustChangePassword
            && user.PasswordChangedAt is { } setAt
            && now - setAt > TimeSpan.FromDays(options.StartPasswordValidDays))
        {
            return Failure(command, "Startpasswort abgelaufen");
        }

        var (token, tokenHash) = SessionTokens.Create();
        var session = Session.Start(
            SessionId.New(),
            user.Id,
            companyId,
            tokenHash,
            now,
            options.SessionAbsoluteLifetime,
            command.ClientAddress,
            command.UserAgent);

        // Prüft Firma, Firmenzuordnung und Rolle. Fehlt etwas davon, scheitert die Anmeldung
        // mit derselben Meldung, obwohl das Passwort stimmt.
        var principal = await authenticator.BuildPrincipalAsync(session, now, cancellationToken);
        if (principal is null)
        {
            return Failure(command, "keine Zuordnung zur Firma oder Firma gesperrt");
        }

        if (verification.NeedsRehash)
        {
            user.UpgradePasswordHash(hasher.Hash(command.Password));
        }

        user.RegisterSuccessfulSignIn(now);
        await store.AddSessionAsync(session, cancellationToken);

        try
        {
            // Hier und nicht erst nach dem Befehl speichern: ändert ein gleichzeitiger Versuch
            // denselben Benutzer, soll die Antwort dieselbe sein wie bei jedem anderen Scheitern.
            await store.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Failure(command, "gleichzeitige Änderung des Benutzers");
        }

        logger?.LogInformation(
            "Sicherheit: Anmeldung von {UserName} (Benutzer {UserId}) in Firma {CompanyId} von {ClientAddress}.",
            user.UserName, user.Id.Value, companyId.Value, command.ClientAddress);

        return Result.Ok(new SignInResult(token, session.ExpiresAt, SessionInfoDto.From(principal, options)));
    }

    /// <summary>
    /// Zählt den Fehlversuch und speichert sofort: der Befehl schlägt fehl und würde sonst
    /// nichts festhalten. Laufen mehrere Versuche gleichzeitig, wird jeder gezählt.
    /// </summary>
    private async Task CountFailedSignInAsync(User user, DateTimeOffset now, CancellationToken cancellationToken)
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
                // Nach mehreren Anläufen aufgeben; die Anmeldung scheitert ohnehin.
                return;
            }
        }
    }

    private Result<SignInResult> Failure(SignIn command, string reason)
    {
        // Der Grund steht nur im Protokoll, nie in der Antwort. Der eingegebene Benutzername
        // wird protokolliert, das Passwort nie.
        logger?.LogWarning(
            "Sicherheit: Anmeldung gescheitert für {UserName} von {ClientAddress}: {Reason}.",
            command.UserName, command.ClientAddress, reason);
        return Result.Fail<SignInResult>(new UnauthorizedError(FailureMessage));
    }
}

// ---------------------------------------------------------------------------
// Abmelden
// ---------------------------------------------------------------------------

public sealed record SignOut : ICommand;

public sealed class SignOutHandler(IIdentityStore store, SessionContext sessionContext, IDateTimeProvider clock)
    : ICommandHandler<SignOut>
{
    public async Task<Result> Handle(SignOut command, CancellationToken cancellationToken)
    {
        // Abmelden ohne Sitzung ist kein Fehler: das Ziel «nicht angemeldet» ist erreicht.
        if (sessionContext.Current is not { } principal)
        {
            return Result.Ok();
        }

        var session = await store.GetSessionAsync(principal.SessionId, cancellationToken);
        session?.End(clock.UtcNow, SessionEndReason.SignedOut);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Abfragen für die Oberfläche
// ---------------------------------------------------------------------------

/// <summary>Firmen für die Auswahl in der Anmeldung (Altsystem: <c>usp_COMM_GetCompany @IsLoginAllowed=1</c>).</summary>
public sealed record GetLoginCompanies : IQuery<IReadOnlyList<LoginCompanyDto>>;

public sealed class GetLoginCompaniesHandler(IIdentityStore store)
    : IQueryHandler<GetLoginCompanies, IReadOnlyList<LoginCompanyDto>>
{
    public async Task<Result<IReadOnlyList<LoginCompanyDto>>> Handle(GetLoginCompanies query, CancellationToken cancellationToken)
    {
        var companies = await store.ListLoginCompaniesAsync(cancellationToken);
        IReadOnlyList<LoginCompanyDto> result = [.. companies.Select(company => new LoginCompanyDto(company.Id.Value, company.Name))];
        return Result.Ok(result);
    }
}

/// <summary>Angaben zur laufenden Sitzung.</summary>
public sealed record GetSessionInfo : IQuery<SessionInfoDto>;

public sealed class GetSessionInfoHandler(SessionContext sessionContext, AuthOptions options)
    : IQueryHandler<GetSessionInfo, SessionInfoDto>
{
    public Task<Result<SessionInfoDto>> Handle(GetSessionInfo query, CancellationToken cancellationToken) =>
        Task.FromResult(sessionContext.Current is { } principal
            ? Result.Ok(SessionInfoDto.From(principal, options))
            : Result.Fail<SessionInfoDto>(new UnauthorizedError()));
}
