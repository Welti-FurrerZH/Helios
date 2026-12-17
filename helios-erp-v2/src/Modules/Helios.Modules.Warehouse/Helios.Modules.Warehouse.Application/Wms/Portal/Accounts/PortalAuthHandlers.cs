using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;

/// <summary>
/// Baut das angemeldete Konto einer Sitzung (WR-P06, WR-P14): Konto aktiv, Lagerkunde vorhanden und für das Portal
/// freigegeben, Rolle aktiv; die Funktionen der Rolle beim Lagerkunden. Bei jeder Anfrage neu gelesen (WR-P19).
/// </summary>
public static class PortalPrincipalBuilder
{
    /// <summary>Konto und Lagerkunde, oder <c>null</c> mit dem Grund (nur für das Protokoll).</summary>
    public static async Task<(PortalPrincipal? Principal, PortalClientGate? Gate, string Reason)> BuildAsync(
        IPortalAccountStore store,
        PortalAccount account,
        PortalSessionId sessionId,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(account);

        if (account.Status != PortalAccountStatus.Active)
        {
            return (null, null, "status");
        }

        var gate = await store.GetClientGateAsync(account.TenantId, account.WmsClientId, ct).ConfigureAwait(false);
        if (gate is null || !gate.AllowsSignIn)
        {
            return (null, gate, "client");
        }

        var role = await store.GetRoleAsync(account.TenantId, account.RoleId, ct).ConfigureAwait(false);
        if (role is null || !role.IsActive)
        {
            return (null, gate, "role");
        }

        var functions = await store.GetFunctionsAsync(account.TenantId, account.WmsClientId, account.RoleId, ct).ConfigureAwait(false);
        var principal = new PortalPrincipal(
            account.Id,
            account.TenantId,
            account.WmsClientId,
            gate.Number,
            account.RoleId,
            account.Email,
            account.Contact.Language,
            sessionId,
            new HashSet<string>(functions, StringComparer.Ordinal),
            account.IsMainAccount);
        return (principal, gate, string.Empty);
    }

    /// <summary>Angaben der Sitzung für die Oberfläche.</summary>
    public static PortalSessionDto ToDto(PortalPrincipal principal, PortalAccount account, PortalClientGate gate, DateTimeOffset expiresAt) => new(
        account.Id.Value,
        account.Email,
        PortalAccountSupport.DisplayName(account.Contact, account.Email),
        account.Contact.Language,
        gate.Number,
        gate.Name,
        PortalAccountSupport.Sorted(principal.Functions),
        expiresAt);

    /// <summary>Spätestes Ende der Sitzung ohne weitere Aktivität.</summary>
    public static DateTimeOffset ExpiresAt(PortalSession session, TimeSpan idle) =>
        session.ExpiresAt < session.LastSeenAt.Add(idle) ? session.ExpiresAt : session.LastSeenAt.Add(idle);
}

// ---------------------------------------------------------------------------
// Anmelden (Original: api/Authentication/Login, AU:58-126; /Token ohne Sperrprüfung → S10)
// ---------------------------------------------------------------------------

public sealed class SignInPortalHandler(
    IPortalAccountStore store,
    IPortalPasswordHasher hasher,
    IDateTimeProvider clock,
    PortalSettings settings,
    ILogger<SignInPortalHandler>? logger = null)
    : ICommandHandler<SignInPortal, PortalSignInResult>
{
    /// <summary>So oft wird das Zählen eines Fehlversuchs wiederholt, wenn ein gleichzeitiger Versuch dasselbe Konto ändert.</summary>
    private const int SaveAttempts = 4;

    public async Task<Result<PortalSignInResult>> Handle(SignInPortal command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var account = await store.FindAccountByEmailAsync(PortalAccount.Normalize(command.Email ?? string.Empty), cancellationToken)
            .ConfigureAwait(false);

        if (account?.PasswordHash is null)
        {
            // Gleich viel Arbeit wie mit einem Konto: die Antwortzeit verrät nicht, ob es die E-Mail gibt.
            hasher.VerifyAgainstNothing(command.Password ?? string.Empty);
            return Failure(command, null, "unbekannt oder ohne Passwort");
        }

        if (!account.CanSignIn(now))
        {
            // Gesperrte und deaktivierte Konten zählen keine weiteren Fehlversuche; geprüft wird trotzdem.
            _ = hasher.Verify(account.PasswordHash, command.Password ?? string.Empty);
            await RecordAsync(account, PortalEventKinds.SignInFailed, now, account.Status == PortalAccountStatus.Active ? "locked_out" : "status", cancellationToken)
                .ConfigureAwait(false);
            return Failure(command, account, "gesperrt oder nicht aktiv");
        }

        if (!hasher.Verify(account.PasswordHash, command.Password ?? string.Empty))
        {
            await CountFailedSignInAsync(account, now, cancellationToken).ConfigureAwait(false);
            return Failure(command, account, "falsches Passwort");
        }

        var (token, tokenHash) = SessionTokens.Create();
        var session = PortalSession.Start(
            account.TenantId,
            account.Id,
            tokenHash,
            now,
            PortalAccountSupport.AbsoluteLifetime(settings),
            PortalAccountSupport.Clip(command.ClientAddress, PortalAccountLimits.ClientAddressMaxLength),
            PortalAccountSupport.Clip(command.UserAgent, PortalAccountLimits.UserAgentMaxLength));

        var (principal, gate, reason) = await PortalPrincipalBuilder.BuildAsync(store, account, session.Id, cancellationToken).ConfigureAwait(false);
        if (principal is null || gate is null)
        {
            // Passwort richtig, aber Portal gesperrt, Lagerkunde gelöscht oder Rolle deaktiviert: dieselbe Meldung.
            await RecordAsync(account, PortalEventKinds.SignInFailed, now, reason, cancellationToken).ConfigureAwait(false);
            return Failure(command, account, reason);
        }

        account.RecordSignIn(now);
        store.AddSession(session);
        store.AddEvent(PortalAccountSupport.Event(
            account.TenantId, account.WmsClientId, account.Id, PortalEventKinds.SignIn, now, PortalActors.ForAccount(account.Id), session.Id.Value));

        try
        {
            // Hier und nicht erst nach dem Befehl speichern: ändert ein gleichzeitiger Versuch dasselbe Konto, soll die
            // Antwort dieselbe sein wie bei jedem anderen Scheitern.
            await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConcurrencyConflictException)
        {
            return Failure(command, account, "gleichzeitige Änderung des Kontos");
        }

        logger?.LogInformation(
            "Portal: Anmeldung von Konto {AccountId} (Lagerkunde {ClientNumber}) von {ClientAddress}.",
            account.Id.Value, gate.Number, command.ClientAddress);

        var idle = PortalAccountSupport.IdleTimeout(settings);
        return Result.Ok(new PortalSignInResult(token, PortalPrincipalBuilder.ToDto(principal, account, gate, PortalPrincipalBuilder.ExpiresAt(session, idle))));
    }

    /// <summary>
    /// Zählt den Fehlversuch und speichert sofort: der Befehl schlägt fehl und würde sonst nichts festhalten. Nach
    /// <see cref="PortalSettings.MaxFailedSignIns"/> Fehlversuchen in Folge ist das Konto zeitlich gesperrt (WR-P06).
    /// </summary>
    private async Task CountFailedSignInAsync(PortalAccount account, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var max = PortalAccountSupport.MaxFailedSignIns(settings);
        var lockout = PortalAccountSupport.LockoutDuration(settings);
        for (var attempt = 1; attempt <= SaveAttempts; attempt++)
        {
            var lockedNow = account.RecordFailedSignIn(now, max, lockout);
            var actor = PortalActors.ForAccount(account.Id);
            store.AddEvent(PortalAccountSupport.Event(
                account.TenantId, account.WmsClientId, account.Id, PortalEventKinds.SignInFailed, now, actor, detail: "password"));
            if (lockedNow)
            {
                store.AddEvent(PortalAccountSupport.Event(
                    account.TenantId, account.WmsClientId, account.Id, PortalEventKinds.LockedOut, now, actor, detail: max.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }

            try
            {
                await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                if (lockedNow)
                {
                    logger?.LogWarning(
                        "Portal: Konto {AccountId} nach {Attempts} Fehlversuchen bis {LockedOutUntil} gesperrt.",
                        account.Id.Value, max, account.LockedOutUntil);
                }

                return;
            }
            catch (ConcurrencyConflictException) when (attempt < SaveAttempts)
            {
                await store.ReloadAsync(account, cancellationToken).ConfigureAwait(false);
            }
            catch (ConcurrencyConflictException)
            {
                // Nach mehreren Anläufen aufgeben; die Anmeldung scheitert ohnehin.
                return;
            }
        }
    }

    /// <summary>Protokolliert einen Versuch an einem Konto, das nicht zählt (gesperrt, Portal zu); speichert sofort.</summary>
    private async Task RecordAsync(PortalAccount account, string kind, DateTimeOffset now, string detail, CancellationToken cancellationToken)
    {
        store.AddEvent(PortalAccountSupport.Event(
            account.TenantId, account.WmsClientId, account.Id, kind, now, PortalActors.ForAccount(account.Id), detail: detail));
        try
        {
            await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConcurrencyConflictException)
        {
            // Das Protokoll eines gescheiterten Versuchs darf die Antwort nicht ändern.
        }
    }

    private Result<PortalSignInResult> Failure(SignInPortal command, PortalAccount? account, string reason)
    {
        // Der Grund steht nur im Protokoll, nie in der Antwort; die E-Mail und das Passwort nie.
        logger?.LogWarning(
            "Portal: Anmeldung gescheitert (Konto {AccountId}) von {ClientAddress}: {Reason}.",
            account?.Id.Value, command.ClientAddress, reason);
        return Result.Fail<PortalSignInResult>(PortalAccountErrors.SignInFailed());
    }
}

// ---------------------------------------------------------------------------
// Abmelden, Sitzung
// ---------------------------------------------------------------------------

public sealed class SignOutPortalHandler(IPortalRequestContext context, IPortalAccountStore store, IDateTimeProvider clock)
    : ICommandHandler<SignOutPortal>
{
    public async Task<Result> Handle(SignOutPortal command, CancellationToken cancellationToken)
    {
        // Abmelden ohne Sitzung ist kein Fehler: das Ziel «nicht angemeldet» ist erreicht.
        if (context.Current is not { } principal)
        {
            return Result.Ok();
        }

        var session = await store.GetSessionAsync(principal.TenantId, principal.SessionId, cancellationToken).ConfigureAwait(false);
        if (session is { EndedAt: null })
        {
            session.End(clock.UtcNow, PortalSessionEndReasons.SignedOut);
        }

        return Result.Ok();
    }
}

public sealed class GetPortalSessionHandler(
    IPortalAccessGuard guard,
    IPortalAccountStore store,
    PortalSettings settings)
    : IQueryHandler<GetPortalSession, PortalSessionDto>
{
    public async Task<Result<PortalSessionDto>> Handle(GetPortalSession query, CancellationToken cancellationToken)
    {
        var signedIn = guard.RequireSignedIn();
        if (signedIn.IsFailed)
        {
            return signedIn.ToResult<PortalSessionDto>();
        }

        var principal = signedIn.Value;
        var account = await store.GetAccountAsync(principal.TenantId, principal.AccountId, cancellationToken).ConfigureAwait(false);
        var gate = await store.GetClientGateAsync(principal.TenantId, principal.WmsClientId, cancellationToken).ConfigureAwait(false);
        var session = await store.GetSessionAsync(principal.TenantId, principal.SessionId, cancellationToken).ConfigureAwait(false);
        if (account is null || gate is null || session is null)
        {
            return Result.Fail<PortalSessionDto>(PortalErrors.NotSignedIn());
        }

        var expiresAt = PortalPrincipalBuilder.ExpiresAt(session, PortalAccountSupport.IdleTimeout(settings));
        return Result.Ok(PortalPrincipalBuilder.ToDto(principal, account, gate, expiresAt));
    }
}

// ---------------------------------------------------------------------------
// Passwort vergessen (Original: ForgotPassword AC:134-162 liefert das Token in der Antwort → S3; 500 bei
// unbekannter E-Mail → WF-P19) und Passwort setzen (ResetPassword AC:164-201)
// ---------------------------------------------------------------------------

public sealed class RequestPortalPasswordResetHandler(
    IPortalAccountStore store,
    IDateTimeProvider clock,
    ILogger<RequestPortalPasswordResetHandler>? logger = null)
    : ICommandHandler<RequestPortalPasswordReset>
{
    public async Task<Result> Handle(RequestPortalPasswordReset command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var account = await store.FindAccountByEmailAsync(PortalAccount.Normalize(command.Email ?? string.Empty), cancellationToken)
            .ConfigureAwait(false);

        // Jeder Ausgang antwortet gleich (WR-P08); der Grund steht nur im Protokoll des Hosts.
        if (account is null || account.Status is not (PortalAccountStatus.Invited or PortalAccountStatus.Active))
        {
            logger?.LogInformation("Portal: «Passwort vergessen» ohne passendes Konto (Konto {AccountId}).", account?.Id.Value);
            return Result.Ok();
        }

        var gate = await store.GetClientGateAsync(account.TenantId, account.WmsClientId, cancellationToken).ConfigureAwait(false);
        if (gate is null || !gate.AllowsSignIn)
        {
            logger?.LogInformation("Portal: «Passwort vergessen» für Konto {AccountId}: Portal des Lagerkunden nicht freigegeben.", account.Id.Value);
            return Result.Ok();
        }

        var recent = await store.CountEventsSinceAsync(
            account.TenantId, account.Id, PortalEventKinds.PasswordResetRequested, now.AddHours(-1), cancellationToken).ConfigureAwait(false);
        if (recent >= PortalAccountLimits.PasswordResetRequestsPerHour)
        {
            logger?.LogWarning("Portal: «Passwort vergessen» für Konto {AccountId}: mehr als {Max} Anfragen je Stunde.", account.Id.Value, PortalAccountLimits.PasswordResetRequestsPerHour);
            return Result.Ok();
        }

        // Ein eingeladenes Konto hat noch kein Passwort: es erhält eine neue Einladung statt eines Links «Passwort
        // zurücksetzen» (der Versand schickt diesen nur an aktive Konten).
        var invited = account.Status == PortalAccountStatus.Invited;
        var kind = invited ? PortalNotificationKind.Invitation : PortalNotificationKind.PasswordReset;
        store.AddNotification(PortalNotification.ForAccount(account.TenantId, account.WmsClientId, kind, account.Id, now));
        store.AddEvent(PortalAccountSupport.Event(
            account.TenantId, account.WmsClientId, account.Id, PortalEventKinds.PasswordResetRequested, now, PortalActors.ForAccount(account.Id),
            detail: invited ? "invitation" : null));
        return Result.Ok();
    }
}

public sealed class ConfirmPortalPasswordResetHandler(
    IPortalAccountStore store,
    IPortalPasswordHasher hasher,
    IDateTimeProvider clock,
    PortalSettings settings)
    : ICommandHandler<ConfirmPortalPasswordReset>
{
    public async Task<Result> Handle(ConfirmPortalPasswordReset command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var link = await PortalLinks.FindUsableAsync(store, command.Token, PortalTokenPurpose.PasswordReset, now, cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            return Result.Fail(PortalAccountErrors.InvalidLink());
        }

        var (token, account) = link.Value;
        if (account.Status is not (PortalAccountStatus.Invited or PortalAccountStatus.Active))
        {
            return Result.Fail(PortalAccountErrors.InvalidLink());
        }

        var rule = PortalPasswordRules.Check(command.NewPassword, account.Email, settings.PasswordMinLength);
        if (rule is not null)
        {
            return Result.Fail(PortalAccountErrors.PasswordRule(rule));
        }

        var used = token.Use(now);
        if (used.IsFailed)
        {
            return Result.Fail(PortalAccountErrors.InvalidLink());
        }

        var set = account.SetPassword(hasher.Hash(command.NewPassword), now);
        if (set.IsFailed)
        {
            return PortalAccountSupport.ToResult(set);
        }

        await PortalPasswordChange.CompleteAsync(store, account, now, null, cancellationToken).ConfigureAwait(false);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Einladung (ersetzt: der Anlegende setzt das Passwort, AC:233-238 → WR-P02)
// ---------------------------------------------------------------------------

public sealed class CheckPortalInvitationHandler(IPortalAccountStore store, IDateTimeProvider clock, PortalSettings settings)
    : IQueryHandler<CheckPortalInvitation, PortalInvitationDto>
{
    public async Task<Result<PortalInvitationDto>> Handle(CheckPortalInvitation query, CancellationToken cancellationToken)
    {
        var link = await PortalLinks.FindUsableAsync(store, query.Token, PortalTokenPurpose.Invitation, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        if (link is not { } found || found.Account.Status != PortalAccountStatus.Invited)
        {
            return Result.Fail<PortalInvitationDto>(PortalAccountErrors.InvalidLink());
        }

        return Result.Ok(new PortalInvitationDto(
            PortalAccountSupport.MaskEmail(found.Account.Email),
            found.Token.ExpiresAt,
            Math.Max(1, settings.PasswordMinLength)));
    }
}

public sealed class AcceptPortalInvitationHandler(
    IPortalAccountStore store,
    IPortalPasswordHasher hasher,
    IDateTimeProvider clock,
    PortalSettings settings,
    ILogger<AcceptPortalInvitationHandler>? logger = null)
    : ICommandHandler<AcceptPortalInvitation, PortalSignInResult>
{
    public async Task<Result<PortalSignInResult>> Handle(AcceptPortalInvitation command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var link = await PortalLinks.FindUsableAsync(store, command.Token, PortalTokenPurpose.Invitation, now, cancellationToken).ConfigureAwait(false);
        if (link is not { } found || found.Account.Status != PortalAccountStatus.Invited)
        {
            return Result.Fail<PortalSignInResult>(PortalAccountErrors.InvalidLink());
        }

        var (token, account) = found;
        var gate = await store.GetClientGateAsync(account.TenantId, account.WmsClientId, cancellationToken).ConfigureAwait(false);
        if (gate is null || !gate.AllowsSignIn)
        {
            // Ohne freigegebenes Portal bliebe nach dem Annehmen nichts zu tun; der Link bleibt unverbraucht.
            return Result.Fail<PortalSignInResult>(PortalAccountErrors.InvalidLink());
        }

        var rule = PortalPasswordRules.Check(command.NewPassword, account.Email, settings.PasswordMinLength);
        if (rule is not null)
        {
            return Result.Fail<PortalSignInResult>(PortalAccountErrors.PasswordRule(rule));
        }

        if (token.Use(now).IsFailed)
        {
            return Result.Fail<PortalSignInResult>(PortalAccountErrors.InvalidLink());
        }

        var set = account.SetPassword(hasher.Hash(command.NewPassword), now);
        if (set.IsFailed)
        {
            return PortalAccountSupport.ToResult(set).ToResult<PortalSignInResult>();
        }

        await PortalLinks.RevokeOthersAsync(store, account, token, now, cancellationToken).ConfigureAwait(false);
        store.AddEvent(PortalAccountSupport.Event(
            account.TenantId, account.WmsClientId, account.Id, PortalEventKinds.PasswordSet, now, PortalActors.ForAccount(account.Id), detail: "invitation"));

        var (sessionToken, tokenHash) = SessionTokens.Create();
        var session = PortalSession.Start(
            account.TenantId,
            account.Id,
            tokenHash,
            now,
            PortalAccountSupport.AbsoluteLifetime(settings),
            PortalAccountSupport.Clip(command.ClientAddress, PortalAccountLimits.ClientAddressMaxLength),
            PortalAccountSupport.Clip(command.UserAgent, PortalAccountLimits.UserAgentMaxLength));
        var (principal, builtGate, _) = await PortalPrincipalBuilder.BuildAsync(store, account, session.Id, cancellationToken).ConfigureAwait(false);
        if (principal is null || builtGate is null)
        {
            // Rolle deaktiviert: der Befehl scheitert, gespeichert wird nichts (UnitOfWorkBehavior). Passwort und Verbrauch
            // des Links bleiben ungespeichert; der Link bleibt bis zu seinem Ablauf gültig und lässt sich annehmen, sobald
            // die Rolle wieder gilt.
            return Result.Fail<PortalSignInResult>(PortalAccountErrors.SignInFailed());
        }

        account.RecordSignIn(now);
        store.AddSession(session);
        store.AddEvent(PortalAccountSupport.Event(
            account.TenantId, account.WmsClientId, account.Id, PortalEventKinds.SignIn, now, PortalActors.ForAccount(account.Id), session.Id.Value));
        logger?.LogInformation("Portal: Einladung von Konto {AccountId} angenommen.", account.Id.Value);

        var expiresAt = PortalPrincipalBuilder.ExpiresAt(session, PortalAccountSupport.IdleTimeout(settings));
        return Result.Ok(new PortalSignInResult(sessionToken, PortalPrincipalBuilder.ToDto(principal, account, builtGate, expiresAt)));
    }
}

// ---------------------------------------------------------------------------
// Eigenes Passwort ändern (5.4)
// ---------------------------------------------------------------------------

public sealed class ChangeMyPortalPasswordHandler(
    IPortalAccessGuard guard,
    IPortalAccountStore store,
    IPortalPasswordHasher hasher,
    IDateTimeProvider clock,
    PortalSettings settings)
    : ICommandHandler<ChangeMyPortalPassword>
{
    public async Task<Result> Handle(ChangeMyPortalPassword command, CancellationToken cancellationToken)
    {
        var signedIn = guard.RequireSignedIn();
        if (signedIn.IsFailed)
        {
            return signedIn.ToResult();
        }

        var principal = signedIn.Value;
        var now = clock.UtcNow;
        var account = await store.GetAccountAsync(principal.TenantId, principal.AccountId, cancellationToken).ConfigureAwait(false);
        if (account?.PasswordHash is null)
        {
            return Result.Fail(PortalErrors.NotSignedIn());
        }

        if (account.IsLockedOut(now))
        {
            // WR-P06: die zeitliche Sperre beendet die Sitzungen nicht; während der Sperre wird das bisherige Passwort
            // darum weder geprüft noch gezählt, sonst liesse sich über eine laufende Sitzung weiter raten.
            return Result.Fail(PortalAccountErrors.CurrentPasswordLockedOut());
        }

        if (!hasher.Verify(account.PasswordHash, command.CurrentPassword ?? string.Empty))
        {
            // Ein falsches bisheriges Passwort zählt wie ein Fehlversuch der Anmeldung (WR-P06) und wird sofort gespeichert.
            account.RecordFailedSignIn(now, PortalAccountSupport.MaxFailedSignIns(settings), PortalAccountSupport.LockoutDuration(settings));
            try
            {
                await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (ConcurrencyConflictException)
            {
                // Der Fehlversuch geht dann verloren; die Antwort bleibt dieselbe.
            }

            return Result.Fail(PortalAccountErrors.CurrentPasswordWrong());
        }

        var rule = PortalPasswordRules.Check(command.NewPassword, account.Email, settings.PasswordMinLength);
        if (rule is not null)
        {
            return Result.Fail(PortalAccountErrors.PasswordRule(rule));
        }

        var set = account.SetPassword(hasher.Hash(command.NewPassword), now);
        if (set.IsFailed)
        {
            return PortalAccountSupport.ToResult(set);
        }

        await PortalPasswordChange.CompleteAsync(store, account, now, principal.SessionId, cancellationToken).ConfigureAwait(false);
        return Result.Ok();
    }
}

/// <summary>Einmal-Links: Suchen nach dem Token und Widerrufen der übrigen (WR-P04).</summary>
public static class PortalLinks
{
    /// <summary>Link und Konto, wenn das Token gültig, offen und vom verlangten Zweck ist; sonst <c>null</c>.</summary>
    public static async Task<(PortalCredentialToken Token, PortalAccount Account)?> FindUsableAsync(
        IPortalAccountStore store,
        string? token,
        PortalTokenPurpose purpose,
        DateTimeOffset now,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (!SessionTokens.HasValidFormat(token))
        {
            return null;
        }

        var link = await store.FindTokenAsync(SessionTokens.Hash(token!), ct).ConfigureAwait(false);
        if (link is null || link.Purpose != purpose || !link.IsUsable(now))
        {
            return null;
        }

        var account = await store.GetAccountAsync(link.TenantId, link.AccountId, ct).ConfigureAwait(false);
        return account is null ? null : (link, account);
    }

    /// <summary>Widerruft alle übrigen offenen Links des Kontos (beide Zwecke).</summary>
    public static async Task RevokeOthersAsync(IPortalAccountStore store, PortalAccount account, PortalCredentialToken used, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(account);
        var open = await store.ListOpenTokensAsync(account.TenantId, account.Id, null, ct).ConfigureAwait(false);
        foreach (var token in open.Where(token => token.Id != used.Id && token.UsedAt is null && token.RevokedAt is null))
        {
            token.Revoke(now);
        }
    }
}

/// <summary>Was nach jedem neuen Passwort geschieht (5.4): Sitzungen enden, Links verfallen, Mail und Protokoll.</summary>
public static class PortalPasswordChange
{
    /// <param name="store">Speicher.</param>
    /// <param name="account">Das Konto mit neuem Passwort.</param>
    /// <param name="now">Zeitpunkt.</param>
    /// <param name="keepSession">Diese Sitzung bleibt (eigener Wechsel unter «Mein Konto»).</param>
    /// <param name="ct">Abbruchsignal.</param>
    public static async Task CompleteAsync(IPortalAccountStore store, PortalAccount account, DateTimeOffset now, PortalSessionId? keepSession, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(account);
        await PortalAccountSupport.EndSessionsAsync(store, account.TenantId, account.Id, now, PortalSessionEndReasons.PasswordChanged, ct, keepSession)
            .ConfigureAwait(false);
        await PortalAccountSupport.RevokeTokensAsync(store, account.TenantId, account.Id, null, now, ct).ConfigureAwait(false);
        store.AddNotification(PortalNotification.ForAccount(account.TenantId, account.WmsClientId, PortalNotificationKind.PasswordChanged, account.Id, now));
        store.AddEvent(PortalAccountSupport.Event(
            account.TenantId, account.WmsClientId, account.Id, PortalEventKinds.PasswordSet, now, PortalActors.ForAccount(account.Id)));
    }
}
