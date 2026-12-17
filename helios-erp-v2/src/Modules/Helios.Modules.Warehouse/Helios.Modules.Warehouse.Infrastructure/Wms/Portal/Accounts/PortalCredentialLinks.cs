using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Accounts;

/// <summary>
/// Einmal-Links für die Mails «Einladung» und «Passwort zurücksetzen» (WR-P04; Original: Token in der Antwort von
/// <c>ForgotPassword</c>, S3). Nur der Hash wird gespeichert; ältere offene Links desselben Zwecks werden widerrufen. Der
/// neue Link wird sofort gespeichert, damit keine Mail einen Link enthält, den es in der Datenbank nicht gibt.
/// </summary>
internal sealed class PortalCredentialLinks(
    IPortalAccountRepository accounts,
    IPortalAccountStore store,
    PortalSettings settings,
    IDateTimeProvider clock,
    ICurrentUser currentUser) : IPortalCredentialLinks
{
    /// <summary>Seite der Oberfläche für die Einladung (WP3).</summary>
    public const string InvitationPath = "/portal/einladung";

    /// <summary>Seite der Oberfläche für «Passwort zurücksetzen» (WP3).</summary>
    public const string PasswordResetPath = "/portal/passwort";

    /// <summary>Name des Parameters mit dem Token.</summary>
    public const string TokenParameter = "token";

    /// <summary>Code, wenn kein Link entstehen kann.</summary>
    public const string LinkFailedCode = "warehouse.wms.portal.link_failed";

    public async Task<Result<string>> CreateLinkAsync(PortalAccountId accountId, PortalTokenPurpose purpose, CancellationToken cancellationToken)
    {
        var baseUrl = (settings.PublicBaseUrl ?? string.Empty).Trim().TrimEnd('/');
        if (baseUrl.Length == 0)
        {
            return Fail("Die Adresse des Portals (PublicBaseUrl) ist nicht eingestellt.");
        }

        var account = await accounts.GetAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return Result.Fail<string>(PortalAccountErrors.AccountNotFound(accountId.Value));
        }

        var allowed = purpose switch
        {
            PortalTokenPurpose.Invitation => account.Status == PortalAccountStatus.Invited,
            PortalTokenPurpose.PasswordReset => account.Status is PortalAccountStatus.Invited or PortalAccountStatus.Active,
            _ => false,
        };
        if (!allowed)
        {
            return Fail("Für dieses Konto entsteht kein Link dieser Art.");
        }

        var now = clock.UtcNow;
        await PortalAccountSupport.RevokeTokensAsync(store, account.TenantId, account.Id, purpose, now, cancellationToken).ConfigureAwait(false);

        var (token, hash) = SessionTokens.Create();
        var actor = string.IsNullOrWhiteSpace(currentUser.UserName) ? PortalActors.ForService("portal-links") : currentUser.UserName;
        store.AddToken(PortalCredentialToken.Issue(
            account.TenantId, account.Id, purpose, hash, now, PortalAccountSupport.TokenLifetimes(settings), PortalText.Shorten(actor, PortalLimits.ActorMaxLength)));

        try
        {
            await store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ConcurrencyConflictException)
        {
            return Fail("Der Link liess sich nicht speichern.");
        }

        var path = purpose == PortalTokenPurpose.Invitation ? InvitationPath : PasswordResetPath;
        return Result.Ok($"{baseUrl}{path}?{TokenParameter}={Uri.EscapeDataString(token)}");
    }

    private static Result<string> Fail(string message) => Result.Fail<string>(new BusinessRuleError(LinkFailedCode, message));
}
