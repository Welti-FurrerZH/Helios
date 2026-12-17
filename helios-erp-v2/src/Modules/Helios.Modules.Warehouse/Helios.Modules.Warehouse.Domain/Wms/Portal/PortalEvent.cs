using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

/// <summary>
/// Eintrag des Sicherheits- und Vorgangsprotokolls (Tabelle <c>wms_portal_events</c>; nur anhängen, WR-P61). Nie Passwort,
/// Token, Adressen oder Inhalte; <see cref="Detail"/> nur Codes und Nummern (Original: Klartextpasswort im Log, S2).
/// </summary>
/// <param name="Id">Id (UUID v7).</param>
/// <param name="TenantId">Mandant.</param>
/// <param name="WmsClientId">Lagerkunde, wenn bekannt.</param>
/// <param name="AccountId">Betroffenes oder handelndes Konto, wenn bekannt.</param>
/// <param name="Kind">Art (<see cref="PortalEventKinds"/>).</param>
/// <param name="At">Zeitpunkt.</param>
/// <param name="Actor">Benutzername, <c>portal:&lt;Konto-Id&gt;</c> oder <c>system:&lt;Dienst&gt;</c>.</param>
/// <param name="SubjectId">Gegenstand, z. B. Auftrag oder Konto.</param>
/// <param name="Detail">Codes und Nummern.</param>
public sealed record PortalEvent(
    Guid Id,
    Guid TenantId,
    Guid? WmsClientId,
    Guid? AccountId,
    string Kind,
    DateTimeOffset At,
    string Actor,
    Guid? SubjectId,
    string? Detail) : ITenantScoped
{
    /// <summary>Ein geprüfter Eintrag: Art in der Form des Katalogs, Handelnder und Detail gekürzt.</summary>
    public static PortalEvent Create(
        Guid tenantId,
        Guid? wmsClientId,
        PortalAccountId? accountId,
        string kind,
        DateTimeOffset at,
        string actor,
        Guid? subjectId,
        string? detail)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Der Mandant muss angegeben sein.", nameof(tenantId));
        }

        var cleanKind = PortalText.Clean(kind);
        if (!PortalEventKinds.HasValidFormat(cleanKind))
        {
            throw new ArgumentException("Die Art des Eintrags hat nicht die erwartete Form.", nameof(kind));
        }

        var cleanDetail = PortalText.Shorten(detail, PortalLimits.EventDetailMaxLength);
        var cleanActor = PortalText.Shorten(actor, PortalLimits.ActorMaxLength);
        return new PortalEvent(
            Guid.CreateVersion7(),
            tenantId,
            wmsClientId is { } client && client != Guid.Empty ? client : null,
            accountId is { IsEmpty: false } account ? account.Value : null,
            cleanKind,
            at,
            cleanActor.Length > 0 ? cleanActor : PortalActors.SystemPrefix + "unbekannt",
            subjectId is { } subject && subject != Guid.Empty ? subject : null,
            cleanDetail.Length > 0 ? cleanDetail : null);
    }
}
