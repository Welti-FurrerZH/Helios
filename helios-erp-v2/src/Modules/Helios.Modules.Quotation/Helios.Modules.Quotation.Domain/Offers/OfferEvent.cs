using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.Offers;

/// <summary>Art eines Eintrags im Journal einer Offerte (Entwurf Offerte 8.1).</summary>
/// <remarks>Gespeichert wird der Name; die Reihenfolge der Werte darf sich ändern, ihre Namen nicht.</remarks>
public enum OfferEventKind
{
    /// <summary>Offerte angelegt.</summary>
    Created,

    /// <summary>Offerte kopiert (an Quelle und Kopie).</summary>
    Copied,

    /// <summary>Status gewechselt.</summary>
    StatusChanged,

    /// <summary>Als gedruckt festgehalten (Paket 4).</summary>
    Printed,

    /// <summary>Dem Kunden gemailt (Paket 5).</summary>
    Mailed,

    /// <summary>Automatisch nachgefasst (Paket 5).</summary>
    FollowedUp,

    /// <summary>In einen Auftrag umgewandelt (Paket 7).</summary>
    Ordered,
}

/// <summary>
/// Eintrag im Journal einer Offerte (Tabelle <c>quotation.offer_events</c>). Ersetzt den Eintrag ins
/// Adressjournal des Altsystems (Kontext 10), bis es das Adressjournal im Modul Adressen gibt.
/// </summary>
/// <remarks>Einträge werden nur angelegt, nie geändert oder gelöscht.</remarks>
public sealed class OfferEvent : AuditableEntity<OfferEventId>
{
    public const int DetailsMaxLength = 2000;

    public const int UserNameMaxLength = 100;

    private OfferEvent(OfferEventId id)
        : base(id)
    {
    }

    private OfferEvent()
    {
    }

    public OfferId OfferId { get; private set; }

    public OfferEventKind Kind { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>Benutzer, der den Eintrag ausgelöst hat; leer bei einem Hintergrunddienst.</summary>
    public Guid? UserId { get; private set; }

    /// <summary>Anmeldename zum Zeitpunkt des Eintrags (bleibt lesbar, auch wenn der Benutzer gelöscht ist).</summary>
    public string UserName { get; private set; } = string.Empty;

    /// <summary>Kurzer Text zum Eintrag, z. B. «Status 1 → 3» oder «Kopie von ZH2026-1001»; ohne Inhalte der Offerte.</summary>
    public string Details { get; private set; } = string.Empty;

    /// <summary>Legt einen Eintrag an. Zu lange Angaben werden gekürzt, nicht abgelehnt: Das Journal darf eine Änderung nie verhindern.</summary>
    public static OfferEvent Create(OfferId offerId, OfferEventKind kind, DateTimeOffset occurredAt, Guid? userId, string? userName, string? details)
    {
        if (offerId.IsEmpty)
        {
            throw new ArgumentException("Der Eintrag braucht eine Offerte.", nameof(offerId));
        }

        return new OfferEvent(OfferEventId.New())
        {
            OfferId = offerId,
            Kind = kind,
            OccurredAt = occurredAt,
            UserId = userId is { } id && id != Guid.Empty ? id : null,
            UserName = Cut(userName, UserNameMaxLength),
            Details = Cut(details, DetailsMaxLength),
        };
    }

    private static string Cut(string? value, int maxLength)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }
}
