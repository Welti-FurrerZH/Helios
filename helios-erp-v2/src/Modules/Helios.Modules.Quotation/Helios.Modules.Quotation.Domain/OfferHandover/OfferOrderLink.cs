using System.Diagnostics.CodeAnalysis;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.OfferHandover;

/// <summary>Identität einer Verknüpfung Offerte → Auftrag.</summary>
public readonly record struct OfferOrderLinkId(Guid Value) : IGuidStronglyTypedId<OfferOrderLinkId>
{
    public static OfferOrderLinkId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static OfferOrderLinkId New() => new(Guid.CreateVersion7());

    public static OfferOrderLinkId From(Guid value) => new(value);

    public static OfferOrderLinkId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out OfferOrderLinkId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new OfferOrderLinkId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>
/// Ein Auftrag ist aus dieser Offerte entstanden (Tabelle <c>quotation.offer_order_links</c>;
/// Entwurf Offerte 3.1, Paket 7; Vertrag 1.4).
/// </summary>
/// <remarks>
/// <para>
/// Die Wahrheit über die Beziehung führt der Auftrag (<c>OrderEntry.QuotationId</c>); die Offerte
/// führt nur diese abgeleitete Zeile (Vertrag S-4). Sie entsteht mit <c>MarkOfferOrdered</c> und
/// verschwindet mit <c>ReleaseOfferOrder</c>; der tägliche Abgleich des Auftrags
/// (<c>ReconcileQuotationLinks</c>) holt verpasste Meldungen nach (S-5).
/// </para>
/// <para>
/// Je Offerte und Auftrag besteht höchstens eine nicht gelöschte Zeile. Mehrere Aufträge zur selben
/// Offerte sind zulässig (Vertrag 2.9) und stehen als mehrere Zeilen da. Eine aufgehobene
/// Verknüpfung bleibt als Historie erhalten (weich gelöscht).
/// </para>
/// <para>Im Original steht dafür die Spalte <c>tblOrder.intQuotationID</c>.</para>
/// </remarks>
public sealed class OfferOrderLink : AuditableEntity<OfferOrderLinkId>
{
    private OfferOrderLink(OfferOrderLinkId id)
        : base(id)
    {
    }

    private OfferOrderLink()
    {
    }

    /// <summary>Die Offerte.</summary>
    public OfferId OfferId { get; private set; }

    /// <summary>Der Auftrag (Modul Aufträge; nur als Id, Vertrag M-1).</summary>
    public Guid OrderId { get; private set; }

    /// <summary>Zeitpunkt der Meldung «Auftrag erfasst».</summary>
    public DateTimeOffset LinkedAt { get; private set; }

    /// <summary>Legt die Verknüpfung an.</summary>
    /// <param name="offerId">Die Offerte.</param>
    /// <param name="orderId">Der Auftrag, der aus ihr entstanden ist.</param>
    /// <param name="linkedAt">Zeitpunkt der Meldung.</param>
    public static OfferOrderLink Create(OfferId offerId, Guid orderId, DateTimeOffset linkedAt)
    {
        if (offerId.IsEmpty)
        {
            throw new ArgumentException("Die Verknüpfung braucht eine Offerte.", nameof(offerId));
        }

        if (orderId == Guid.Empty)
        {
            throw new ArgumentException("Die Verknüpfung braucht einen Auftrag.", nameof(orderId));
        }

        return new OfferOrderLink(OfferOrderLinkId.New())
        {
            OfferId = offerId,
            OrderId = orderId,
            LinkedAt = linkedAt,
        };
    }
}

/// <summary>
/// Zugriff auf die Verknüpfungen Offerte → Auftrag. Implementierungen liefern nur nicht gelöschte
/// Zeilen des aktuellen Mandanten.
/// </summary>
public interface IOfferOrderLinkRepository
{
    /// <summary>Die nicht gelöschte Verknüpfung dieser Offerte mit diesem Auftrag, zum Ändern; sonst <c>null</c>.</summary>
    Task<OfferOrderLink?> FindAsync(OfferId offerId, Guid orderId, CancellationToken ct);

    /// <summary>Die nicht gelöschten Verknüpfungen der Offerte, zum Ändern.</summary>
    Task<IReadOnlyList<OfferOrderLink>> ListByOfferAsync(OfferId offerId, CancellationToken ct);

    /// <summary>Gibt an, ob ein Auftrag aus der Offerte besteht (Löschsperre).</summary>
    Task<bool> AnyAsync(OfferId offerId, CancellationToken ct);

    Task AddAsync(OfferOrderLink link, CancellationToken ct);

    /// <summary>Hebt die Verknüpfung auf (weich gelöscht; bleibt als Historie erhalten).</summary>
    void Remove(OfferOrderLink link);
}

/// <summary>
/// Lesezugriff für die Kurzangaben anderer Module (Vertrag 2.1, K-4): liefert auch gelöschte
/// Offerten, aber nur solche des aktuellen Mandanten.
/// </summary>
public interface IOfferSummaryRepository
{
    /// <summary>
    /// Die Offerten mit diesen Ids, auch gelöschte, ohne Etappen und nur zum Lesen. Unbekannte Ids
    /// und Offerten anderer Mandanten fehlen im Ergebnis.
    /// </summary>
    Task<IReadOnlyList<Offer>> ListByIdsIncludingDeletedAsync(IReadOnlyCollection<OfferId> ids, CancellationToken ct);
}
