using FluentResults;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Quotation.Application.Offers;

// ---------------------------------------------------------------------------
// Verträge zwischen dem Kern (Paket 1) und den übrigen Paketen der Offerte (Entwurf 8.1)
// ---------------------------------------------------------------------------

/// <summary>
/// Rechnet die Positionen und Summen einer Offerte neu (4.2 bis 4.5 des Entwurfs). Umsetzung:
/// Paket 2. Der Kern ruft alle eingetragenen Umsetzungen auf; ohne Umsetzung geschieht nichts.
/// </summary>
public interface IOfferRecalculator
{
    Task RecalculateAsync(OfferId id, CancellationToken ct);
}

/// <summary>Liest die Summen mehrerer Offerten in einem Zug (Trefferliste, Übergabe). Umsetzung: Paket 2.</summary>
public interface IOfferAmountReader
{
    /// <summary>Die Summen der genannten Offerten; Offerten ohne Summen fehlen im Ergebnis.</summary>
    Task<IReadOnlyDictionary<OfferId, OfferAmounts>> GetAsync(IReadOnlyCollection<OfferId> ids, CancellationToken ct);
}

/// <summary>Summen einer Offerte (Tabelle <c>quotation.offer_totals</c> von Paket 2).</summary>
/// <param name="Subtotal">Nettobetrag.</param>
/// <param name="Discount">Rabattbetrag.</param>
/// <param name="TotalExclVat">Gesamtbetrag ohne MwSt. (bei «Pauschal» der Pauschalbetrag).</param>
/// <param name="VatAmount">MwSt.; <c>null</c>, solange nicht gerechnet (übernommene Offerte).</param>
/// <param name="TotalInclVat">Total inkl. MwSt.; <c>null</c>, solange nicht gerechnet.</param>
/// <param name="SubtotalForeign">Nettobetrag in Fremdwährung.</param>
/// <param name="DiscountForeign">Rabattbetrag in Fremdwährung.</param>
/// <param name="TotalExclVatForeign">Gesamtbetrag in Fremdwährung.</param>
/// <param name="IsLegacySnapshot">Die Beträge stammen aus der Übernahme und sind noch nicht neu gerechnet.</param>
public sealed record OfferAmounts(
    decimal Subtotal,
    decimal Discount,
    decimal TotalExclVat,
    decimal? VatAmount,
    decimal? TotalInclVat,
    decimal SubtotalForeign,
    decimal DiscountForeign,
    decimal TotalExclVatForeign,
    bool IsLegacySnapshot);

/// <summary>
/// Teilnehmer an Änderungen der Struktur einer Offerte (Pakete 2 und 3): Sie kopieren und
/// löschen, was zu Offerte und Etappe gehört, aber in ihren eigenen Wurzeln liegt (Positionen,
/// Verkehrsträger, Kalkulation). Sie fügen ihre Änderungen nur dem Kontext hinzu; gespeichert wird
/// zusammen mit dem auslösenden Befehl. Mehrere Umsetzungen sind eingetragen; der Kern ruft alle.
/// </summary>
public interface IOfferStructureParticipant
{
    /// <summary>
    /// Eine Offerte wurde kopiert. Die Kopie ist angelegt, aber noch nicht gespeichert;
    /// <see cref="IOfferRepository.GetWithStagesAsync"/> findet sie trotzdem.
    /// </summary>
    Task OfferCopiedAsync(OfferCopyContext context, CancellationToken ct);

    /// <summary>Eine Etappe wurde innerhalb der Offerte kopiert (<paramref name="target"/> ist neu).</summary>
    Task StageCopiedAsync(OfferId offerId, OfferStageId source, OfferStageId target, CancellationToken ct);

    /// <summary>Eine Etappe wurde gelöscht; was an ihr hängt, ist zu löschen.</summary>
    Task StageRemovedAsync(OfferId offerId, OfferStageId stage, CancellationToken ct);
}

/// <summary>Angaben zu einer Kopie für die Teilnehmer.</summary>
/// <param name="Source">Die kopierte Offerte.</param>
/// <param name="Target">Die neue Offerte.</param>
/// <param name="StageMap">Welche Etappe der Quelle zu welcher Etappe der Kopie wurde.</param>
/// <param name="Mode">Kopie von Hand oder durch das Nachfassen.</param>
public sealed record OfferCopyContext(OfferId Source, OfferId Target, IReadOnlyDictionary<OfferStageId, OfferStageId> StageMap, OfferCopyMode Mode);

/// <summary>Anlass einer Kopie.</summary>
public enum OfferCopyMode
{
    /// <summary>«Neue Kopie anlegen» (Entwurf 5.5): neue Nummer, Status 1, Datum heute.</summary>
    Manual = 0,

    /// <summary>
    /// Nachfassen (Paket 5, Entwurf 5.9): Nummer des Originals + «-n», Datum bleibt, Original und
    /// Kopie auf Status 2.
    /// </summary>
    FollowUp = 1,
}

/// <summary>Kopiert eine Offerte samt Etappen, Adressen und den Teilen der Pakete 2 und 3.</summary>
/// <remarks>Benutzt von <c>CopyOffer</c> und vom Nachfassen (Paket 5). Prüft keine Rechte.</remarks>
public interface IOfferCopier
{
    /// <summary>Legt die Kopie an (gespeichert wird mit dem aufrufenden Befehl) und liefert ihre Id.</summary>
    /// <exception cref="InvalidOperationException">Die Quelle gibt es nicht.</exception>
    Task<OfferId> CopyAsync(OfferId source, OfferCopyMode mode, CancellationToken ct);
}

/// <summary>Schreibt einen Eintrag ins Journal der Offerte; gespeichert wird mit dem aufrufenden Befehl.</summary>
public interface IOfferJournal
{
    /// <param name="id">Die Offerte.</param>
    /// <param name="kind">Art des Eintrags.</param>
    /// <param name="details">Kurzer Text ohne Inhalte der Offerte (z. B. «Status 1 → 3»); höchstens 2000 Zeichen.</param>
    /// <param name="ct">Abbruchsignal.</param>
    Task RecordAsync(OfferId id, OfferEventKind kind, string details, CancellationToken ct);
}

/// <summary>
/// Weitere Löschsperre einer Offerte (Ergänzung zu 8.1): <c>DeleteOffer</c> fragt alle eingetragenen
/// Umsetzungen, bevor es löscht. Vorgesehen für Paket 7: «ein nicht gelöschtes Dossier führt die
/// Offerte» über den Port <c>IOfferDossierDirectory</c> (Vertrag 2.2, P-8). Die Sperren aus dem
/// Kern selbst (Auftrag besteht, Ursprung einer Nachfass-Kopie) prüft <c>DeleteOffer</c> direkt.
/// </summary>
public interface IOfferDeletionGuard
{
    /// <summary>Erfolg, wenn nichts gegen das Löschen spricht; sonst der Grund als Fehler.</summary>
    Task<Result> CanDeleteAsync(OfferId id, CancellationToken ct);
}

/// <summary>Schreibschutz einer Offerte (Entwurf 3.6, Regel 4) für die Befehle aller Pakete.</summary>
public static class OfferGuard
{
    /// <summary>Regelname des Fehlers bei einer umgewandelten Offerte.</summary>
    public const string LockedRule = "quotation.offer.locked";

    /// <summary>Regelname des Fehlers bei einer gelöschten Offerte.</summary>
    public const string DeletedRule = "quotation.offer.deleted";

    /// <summary>
    /// Erfolg, wenn die Offerte geändert werden darf; sonst ein <see cref="BusinessRuleError"/>
    /// mit dem Regelnamen <see cref="LockedRule"/> bzw. <see cref="DeletedRule"/>.
    /// </summary>
    public static Result EnsureEditable(Offer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        if (offer.IsDeleted)
        {
            return Result.Fail(Rule(DeletedRule, "Die Offerte ist gelöscht."));
        }

        return offer.IsOrdered
            ? Result.Fail(Rule(
                LockedRule,
                "Die Offerte ist in einen Auftrag umgewandelt und deshalb schreibgeschützt. Möglich bleiben Kopie, Druck und Statuswechsel."))
            : Result.Ok();
    }

    private static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }
}
