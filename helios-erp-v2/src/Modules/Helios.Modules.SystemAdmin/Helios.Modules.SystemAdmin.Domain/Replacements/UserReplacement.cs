using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Replacements;

/// <summary>Identität einer Stellvertretung (Benutzer vertritt Benutzer).</summary>
public readonly record struct UserReplacementId(Guid Value) : IGuidStronglyTypedId<UserReplacementId>
{
    public static UserReplacementId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    public static UserReplacementId New() => new(Guid.CreateVersion7());

    public static UserReplacementId From(Guid value) => new(value);

    public static UserReplacementId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out UserReplacementId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new UserReplacementId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>
/// Stellvertretung in einer Firma: <see cref="UserId"/> handelt als Stellvertreter oder
/// Gruppenleiter für <see cref="RepresentedUserId"/> und sieht dessen Vorgänge zusätzlich
/// zu den eigenen.
/// </summary>
/// <remarks>
/// <para>
/// Altsystem: <c>tblUserReplacement</c> (Maske «Benutzer Stellvertreter / Gruppenleiter»).
/// <c>intUserID</c> ist der in der Maske gewählte Benutzer, <c>intReplacementUserID</c> ein
/// Eintrag seiner Liste. Die Richtung ergibt sich aus den Dashboard-Prozeduren: sie bilden
/// für den angemeldeten Benutzer den Benutzerkreis «eigene Id, 0 und alle
/// <c>intReplacementUserID</c> der Zeilen mit <c>intUserID</c> = angemeldeter Benutzer»
/// (<c>usp_DASH_InitDashboard.sql:45-54</c>, <c>usp_DASH_GetQuotationList.sql:38-46</c>).
/// Der gewählte Benutzer sieht also die Offerten und Aufgaben der Benutzer seiner Liste,
/// nicht umgekehrt. Eine Unterscheidung zwischen «Stellvertreter» und «Gruppenleiter» gibt
/// es in den Daten nicht.
/// </para>
/// <para>
/// Die Zeile wird nie geändert, nur angelegt und gelöscht. Dasselbe Paar kommt je Firma
/// unter den nicht gelöschten Zeilen nur einmal vor (eindeutiger Index); niemand vertritt
/// sich selbst. Das Altsystem prüfte beides nicht.
/// </para>
/// </remarks>
public sealed class UserReplacement : AuditableEntity<UserReplacementId>
{
    /// <summary>Name der Regel «niemand vertritt sich selbst».</summary>
    public const string SelfReplacementRule = "systemadmin.replacement.self";

    public const string SelfReplacementMessage = "Ein Benutzer kann nicht sein eigener Stellvertreter sein.";

    private UserReplacement(UserReplacementId id)
        : base(id)
    {
    }

    private UserReplacement()
    {
    }

    /// <summary>
    /// Der Stellvertreter oder Gruppenleiter: er sieht die Vorgänge von
    /// <see cref="RepresentedUserId"/> (Altsystem: <c>intUserID</c>).
    /// </summary>
    public UserId UserId { get; private set; }

    /// <summary>Der vertretene Benutzer (Altsystem: <c>intReplacementUserID</c>).</summary>
    public UserId RepresentedUserId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblUserReplacement.intUserReplacementID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static UserReplacement Create(
        UserReplacementId id,
        UserId userId,
        UserId representedUserId,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Stellvertretung darf nicht leer sein.", nameof(id));
        }

        if (userId.IsEmpty)
        {
            throw new ArgumentException("Der Benutzer der Stellvertretung fehlt.", nameof(userId));
        }

        if (representedUserId.IsEmpty)
        {
            throw new ArgumentException("Der vertretene Benutzer fehlt.", nameof(representedUserId));
        }

        if (userId == representedUserId)
        {
            throw new BusinessRuleViolationException(SelfReplacementRule, SelfReplacementMessage);
        }

        return new UserReplacement(id)
        {
            UserId = userId,
            RepresentedUserId = representedUserId,
            LegacyId = legacyId,
        };
    }
}
