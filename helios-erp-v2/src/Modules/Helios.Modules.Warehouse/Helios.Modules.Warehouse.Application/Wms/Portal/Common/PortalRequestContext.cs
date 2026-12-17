using FluentResults;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Common;

/// <summary>
/// Das angemeldete Portalkonto einer Anfrage (Entwurf «Kundenportal» 8.2). Lagerkunde und Mandant kommen nur aus dem Konto,
/// nie aus der Anfrage (WR-P01); <see cref="Functions"/> sind die für Lagerkunde und Rolle freigegebenen Funktionen, je
/// Anfrage neu gelesen (WR-P19).
/// </summary>
public sealed record PortalPrincipal(
    PortalAccountId AccountId,
    Guid TenantId,
    Guid WmsClientId,
    int ClientNumber,
    PortalRoleId RoleId,
    string Email,
    string Language,
    PortalSessionId SessionId,
    IReadOnlySet<string> Functions,
    bool IsMainAccount);

/// <summary>Portal-Kontext der Anfrage (scoped); gesetzt vom Anmeldeschema (WP2), gelesen vom Host (V-P2).</summary>
public interface IPortalRequestContext
{
    PortalPrincipal? Current { get; }

    /// <summary>Setzt das Konto einmal je Anfrage; ein anderes Konto danach ist ein Programmfehler.</summary>
    void Set(PortalPrincipal principal);
}

/// <summary>Berechtigungsprüfung der Portalendpunkte (WR-P14, WR-P58).</summary>
public interface IPortalAccessGuard
{
    /// <summary>Das angemeldete Konto oder 401.</summary>
    Result<PortalPrincipal> RequireSignedIn();

    /// <summary>Das angemeldete Konto mit der Funktion oder 401 bzw. 403 (fehlende Zeile = verboten).</summary>
    Result<PortalPrincipal> Require(string function);
}

/// <summary>Protokoll <c>wms_portal_events</c> (WR-P61); der Handelnde kommt aus dem Kontext.</summary>
public interface IPortalEventLog
{
    /// <summary>
    /// Hängt einen Eintrag an; gespeichert mit der Speicherung des Befehls. Ohne bekannten Mandanten (z. B. Anmeldung mit
    /// unbekannter E-Mail) entsteht kein Eintrag; dafür steht das Protokoll des Hosts.
    /// </summary>
    void Append(string kind, Guid? wmsClientId, PortalAccountId? accountId, Guid? subjectId, string? detail);
}

/// <summary>Einmal-Links für Mails (Umsetzung WP2; benutzt vom Versanddienst WP4).</summary>
public interface IPortalCredentialLinks
{
    /// <summary>Widerruft ältere offene Links desselben Zwecks und liefert die URL mit dem neuen Token.</summary>
    Task<Result<string>> CreateLinkAsync(PortalAccountId accountId, PortalTokenPurpose purpose, CancellationToken cancellationToken);
}

/// <summary>Zuordnung alter WMS-Benutzer zu Portalkonten für Teil 1 (B-6).</summary>
public interface IPortalAccountLookup
{
    /// <summary><c>tblUser.intUserID</c> → Id des Portalkontos; nicht gefundene fehlen im Ergebnis.</summary>
    Task<IReadOnlyDictionary<int, Guid>> MapLegacyUsersAsync(IReadOnlyCollection<int> legacyUserIds, CancellationToken cancellationToken);
}

/// <summary>Passwort-Hash der Portalkonten über <c>IPasswordHasher</c> (V-P1, PBKDF2 wie Reg. A-010); keine eigene Kryptografie.</summary>
public interface IPortalPasswordHasher
{
    string Hash(string password);

    bool Verify(string hash, string password);

    /// <summary>Gleicher Rechenaufwand ohne Konto, damit die Antwortzeit nicht verrät, ob es die E-Mail gibt (WR-P06).</summary>
    void VerifyAgainstNothing(string password);
}

/// <summary>Umsetzung von <see cref="IPortalRequestContext"/> (scoped).</summary>
public sealed class PortalRequestContext : IPortalRequestContext
{
    /// <inheritdoc />
    public PortalPrincipal? Current { get; private set; }

    /// <inheritdoc />
    public void Set(PortalPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (Current is not null && (Current.AccountId != principal.AccountId || Current.SessionId != principal.SessionId))
        {
            throw new InvalidOperationException("Der Portal-Kontext dieser Anfrage ist bereits gesetzt.");
        }

        Current = principal;
    }
}

/// <summary>Umsetzung von <see cref="IPortalAccessGuard"/> über den Portal-Kontext.</summary>
public sealed class PortalAccessGuard(IPortalRequestContext context) : IPortalAccessGuard
{
    /// <inheritdoc />
    public Result<PortalPrincipal> RequireSignedIn() =>
        context.Current is { } principal ? Result.Ok(principal) : Result.Fail<PortalPrincipal>(PortalErrors.NotSignedIn());

    /// <inheritdoc />
    public Result<PortalPrincipal> Require(string function)
    {
        if (context.Current is not { } principal)
        {
            return Result.Fail<PortalPrincipal>(PortalErrors.NotSignedIn());
        }

        return PortalPermissionRules.IsAllowed(principal.Functions, function)
            ? Result.Ok(principal)
            : Result.Fail<PortalPrincipal>(PortalErrors.FunctionMissing(function));
    }
}
