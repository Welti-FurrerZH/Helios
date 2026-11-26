using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Application.OfferPositions;

/// <summary>
/// Lesezugriff auf Positionen, Summen je Etappe und Art und MwSt.-Zeilen für die Pakete 3
/// (Kalkulation), 4 (Druck) und 7 (Übergabe) (Entwurf 8.2). Prüft keine Rechte: Der Aufrufer ist
/// ein Befehl oder eine Abfrage, die ihr Recht schon geprüft hat.
/// </summary>
public interface IOfferPositionReader
{
    /// <summary>Alle nicht gelöschten Positionen der Offerte in der Reihenfolge der Anzeige.</summary>
    Task<IReadOnlyList<OfferPositionDto>> ListAsync(OfferId id, CancellationToken ct);

    /// <summary>Summe der Zeilentotale je Etappe und Art (Kalkulation «Kosten aus Positionen», Druckblöcke).</summary>
    Task<IReadOnlyList<OfferStageKindTotal>> GetStageKindTotalsAsync(OfferId id, CancellationToken ct);

    /// <summary>Die gespeicherten MwSt.-Zeilen der Offerte; leer, solange nie gerechnet wurde.</summary>
    Task<IReadOnlyList<VatLine>> GetVatLinesAsync(OfferId id, CancellationToken ct);
}

/// <summary>Umsetzung von <see cref="IOfferPositionReader"/> über die Repositories des Pakets.</summary>
public sealed class OfferPositionReader(IOfferPositionRepository positions, IOfferTotalsRepository totals) : IOfferPositionReader
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<OfferPositionDto>> ListAsync(OfferId id, CancellationToken ct) =>
        (await positions.ListByOfferAsync(id, ct)).InDisplayOrder().Select(position => position.ToDto()).ToList();

    /// <inheritdoc />
    public async Task<IReadOnlyList<OfferStageKindTotal>> GetStageKindTotalsAsync(OfferId id, CancellationToken ct) =>
        (await positions.ListByOfferAsync(id, ct))
            .GroupBy(position => (position.StageId, position.Kind))
            .Select(group => new OfferStageKindTotal(
                group.Key.StageId,
                group.Key.Kind,
                group.Sum(position => position.TotalAmount),
                group.Sum(position => position.TotalAmountForeign)))
            .OrderBy(total => total.StageId)
            .ThenBy(total => PriceLineKinds.DisplayOrder.ToList().IndexOf(total.Kind))
            .ToList();

    /// <inheritdoc />
    public async Task<IReadOnlyList<VatLine>> GetVatLinesAsync(OfferId id, CancellationToken ct) =>
        (await totals.GetByIdAsync(OfferTotalsId.From(id.Value), ct))?.VatLines() ?? [];
}

/// <summary>
/// Summen mehrerer Offerten für Listen und Kurzangaben (Umsetzung von <see cref="IOfferAmountReader"/>,
/// Entwurf 8.1). Ein Aufruf für alle Ids. Offerten ohne gespeicherte Summen fehlen im Ergebnis.
/// </summary>
public sealed class OfferAmountReader(IOfferTotalsRepository totals) : IOfferAmountReader
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<OfferId, OfferAmounts>> GetAsync(IReadOnlyCollection<OfferId> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new Dictionary<OfferId, OfferAmounts>();
        }

        var rows = await totals.ListAsync(ids.Select(id => id.Value).Distinct().ToList(), ct);
        return rows.ToDictionary(row => OfferId.From(row.OfferId), row => OfferAmountsMapping.ToAmounts(row));
    }
}
