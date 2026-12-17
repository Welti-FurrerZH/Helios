using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

/// <summary>
/// Einmal-Link für Einladung oder «Passwort zurücksetzen» (Tabelle <c>wms_portal_tokens</c>; WR-P04). Gespeichert wird nur
/// der SHA-256 des Tokens (<c>SessionTokens</c>); die URL enthält nur das Token, keine E-Mail. Einmal benutzbar; ein neuer
/// Link widerruft die offenen desselben Zwecks (Befehl).
/// </summary>
public sealed class PortalCredentialToken : AggregateRoot<PortalCredentialTokenId>, ITenantScoped
{
    private PortalCredentialToken(PortalCredentialTokenId id)
        : base(id)
    {
    }

    private PortalCredentialToken()
    {
    }

    public Guid TenantId { get; private set; }

    public PortalAccountId AccountId { get; private set; }

    public PortalTokenPurpose Purpose { get; private set; }

    /// <summary>SHA-256 des Tokens, 64 Hexadezimalzeichen in Kleinbuchstaben.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Benutzername, <c>portal:&lt;Konto-Id&gt;</c> oder <c>system:&lt;Dienst&gt;</c>.</summary>
    public string CreatedBy { get; private set; } = string.Empty;

    /// <summary>Legt einen Link an; das Token selbst erzeugt <c>SessionTokens.Create</c> im Befehl (WP2).</summary>
    public static PortalCredentialToken Issue(
        Guid tenantId,
        PortalAccountId accountId,
        PortalTokenPurpose purpose,
        string tokenHash,
        DateTimeOffset now,
        PortalTokenLifetimes lifetimes,
        string createdBy)
    {
        if (tenantId == Guid.Empty || accountId.IsEmpty)
        {
            throw new ArgumentException("Mandant und Konto müssen angegeben sein.");
        }

        return new PortalCredentialToken(PortalCredentialTokenId.New())
        {
            TenantId = tenantId,
            AccountId = accountId,
            Purpose = purpose,
            TokenHash = PortalTokenHash.Require(tokenHash),
            CreatedAt = now,
            ExpiresAt = PortalTokenRules.ExpiresAt(purpose, now, lifetimes),
            CreatedBy = PortalText.Required(createdBy, PortalLimits.ActorMaxLength, "Angelegt von"),
        };
    }

    /// <summary>Weder benutzt noch widerrufen noch abgelaufen.</summary>
    public bool IsUsable(DateTimeOffset now) => UsedAt is null && RevokedAt is null && now < ExpiresAt;

    /// <summary>Löst den Link ein; ein zweites Mal, nach Ablauf oder Widerruf: <c>invalid_link</c>.</summary>
    public PortalResult Use(DateTimeOffset now)
    {
        if (!IsUsable(now))
        {
            return PortalResult.Fail(
                PortalResultCodes.InvalidLink,
                "WR-P04",
                "Der Link ist ungültig oder abgelaufen. Bitte einen neuen Link anfordern.");
        }

        UsedAt = now;
        return PortalResult.Ok();
    }

    /// <summary>Widerruft einen offenen Link; ein benutzter oder widerrufener bleibt, wie er ist.</summary>
    public void Revoke(DateTimeOffset now)
    {
        if (UsedAt is null && RevokedAt is null)
        {
            RevokedAt = now;
        }
    }
}

/// <summary>Prüfung der gespeicherten Token-Hashes (SHA-256, <c>SessionTokens.Hash</c>).</summary>
public static class PortalTokenHash
{
    /// <summary><c>true</c> für 64 Hexadezimalzeichen in Kleinbuchstaben.</summary>
    public static bool IsValid(string? tokenHash) =>
        tokenHash is { Length: PortalLimits.TokenHashLength } && tokenHash.All(character => char.IsAsciiDigit(character) || character is >= 'a' and <= 'f');

    /// <summary>Der Hash oder eine Ausnahme (Programmfehler: nie ein Token im Klartext speichern).</summary>
    public static string Require(string? tokenHash) =>
        IsValid(tokenHash) ? tokenHash! : throw new ArgumentException("Der Token-Hash hat nicht die erwartete Form.", nameof(tokenHash));
}
