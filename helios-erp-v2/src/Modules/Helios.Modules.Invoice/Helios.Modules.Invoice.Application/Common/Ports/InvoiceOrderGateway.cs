using FluentResults;
using Helios.Shared.Application.Business;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>
/// Port P-R1 (Entwurf «Rechnung» 6.1): fakturierbare Etappen und Positionen des Auftrags sowie die
/// Rückwirkung der Rechnung auf Auftragspositionen und Auftragskopf (R-73, R-75, R-78, W-9).
/// Adapter: <c>Integration/Invoice/Orders/InvoiceOrderGatewayAdapter.cs</c> (Paket R7) über die
/// Angebote des Auftrags (Entwurf 6.4). Alle Schreibaufrufe sind wiederholbar (Vertrag S-3).
/// </summary>
public interface IInvoiceOrderGateway
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die Etappen eines Dossiers mit fakturierbaren Positionen (R-10, R-11) oder mit Positionen, die
    /// bereits an <paramref name="forInvoiceId"/> hängen. Mit <paramref name="orderId"/> nur dieser
    /// Auftrag und seine direkten Unteraufträge (W-1).
    /// </summary>
    Task<Result<IReadOnlyList<BillableTask>>> ListBillableTasksAsync(
        Guid dossierId,
        Guid? orderId,
        Guid? forInvoiceId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Die fakturierbaren Positionen dieser Etappen (R-11), dazu jene, die bereits an
    /// <paramref name="forInvoiceId"/> hängen. Ein Aufruf mit allen Etappen (Vertrag K-2).
    /// </summary>
    Task<Result<IReadOnlyList<BillablePosition>>> GetBillablePositionsAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? forInvoiceId,
        CancellationToken cancellationToken);

    /// <summary>Kopfangaben der Aufträge für den Vorschlag (R-04, R-05, R-07, R-45, F-24); unbekannte fehlen.</summary>
    Task<IReadOnlyList<InvoicingOrderHeader>> GetOrderHeadersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);

    /// <summary>
    /// R-73 in einem Aufruf: <paramref name="reserve"/> erhält <paramref name="status"/> und den Bezug
    /// zur Rechnung, <paramref name="release"/> verliert ihn (nur Positionen, die an
    /// <paramref name="invoiceId"/> hängen und auf 35 stehen; eine inzwischen abgeschlossene bleibt).
    /// Scheitert mit <c>order.invoicing.position_taken</c>, wenn eine Position an einer anderen Rechnung
    /// hängt.
    /// </summary>
    Task<Result> SyncAsync(
        Guid invoiceId,
        IReadOnlyCollection<Guid> reserve,
        IReadOnlyCollection<Guid> release,
        int status,
        CancellationToken cancellationToken);

    /// <summary>
    /// Nachmeldung des Abschliessens (R-75): Positionen und Kopf des Auftrags steigen auf
    /// <paramref name="status"/>. Eine im Auftrag gelöschte Position wird übersprungen.
    /// </summary>
    Task<Result> MarkInvoicedAsync(IReadOnlyCollection<Guid> positionIds, Guid invoiceId, int status, CancellationToken cancellationToken);

    /// <summary>Gibt die Auftragspositionen im Status 35 frei, die an dieser Rechnung hängen (R-78).</summary>
    Task<Result> ReleaseAsync(Guid invoiceId, CancellationToken cancellationToken);

    /// <summary>
    /// Reg. C-065: Eine definitive Storno-Gutschrift gibt diese Positionen der stornierten Rechnung
    /// <paramref name="sourceInvoiceId"/> frei, auch aus Status 40 und 45.
    /// </summary>
    Task<Result> ReleaseCreditedAsync(Guid sourceInvoiceId, IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken);

    /// <summary>
    /// Die Auftragspositionen mit Bezug zu dieser Rechnung und ihr Status (Stand des Auftrags, ohne
    /// gelöschte). Grundlage, um nach dem Bestand freizugeben und vor dem Abschliessen zu prüfen.
    /// </summary>
    Task<Result<IReadOnlyList<InvoicePositionLink>>> ListInvoicePositionsAsync(Guid invoiceId, CancellationToken cancellationToken);

    /// <summary>
    /// Die Etappen und Positionen, die nicht zum Dossier gehören (unbekannt, gelöscht oder in einem
    /// anderen Dossier). Ein Aufruf mit allen Ids.
    /// </summary>
    Task<Result<InvoiceOrderScope>> CheckScopeAsync(
        Guid dossierId,
        IReadOnlyCollection<Guid> taskIds,
        IReadOnlyCollection<Guid> positionIds,
        CancellationToken cancellationToken);

    /// <summary>W-9: Positionen dieser Etappen ohne Rechnungsbezug erhalten Status 99 und den Bezug zur Rechnung.</summary>
    Task<Result> MarkClosedAsync(IReadOnlyCollection<Guid> taskIds, Guid invoiceId, CancellationToken cancellationToken);

    /// <summary>Die verschiedenen Rechnungs-Ids, auf die Auftragspositionen im Status 35 zeigen (Abgleich 5.10).</summary>
    Task<IReadOnlyList<Guid>> ListDraftInvoiceReferencesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Wie <see cref="ListDraftInvoiceReferencesAsync(CancellationToken)"/>, aber nur Bezüge von
    /// Positionen, die vor <paramref name="modifiedBefore"/> zuletzt geändert wurden (Schonfrist).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListDraftInvoiceReferencesAsync(DateTimeOffset modifiedBefore, CancellationToken cancellationToken);

    /// <summary>Dossiers, deren Aufträge den Kriterien des Suchdialogs genügen (5.1); höchstens <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<Guid>> FindDossierIdsAsync(InvoiceOrderCriteria criteria, int limit, CancellationToken cancellationToken);
}

/// <summary>Eine Etappe der Liste «Auftrag» (R-10).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OrderId">Ihr Auftrag.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="TaskNumber">Etappennummer.</param>
/// <param name="DateFrom">«Datum (Von)» der Etappe.</param>
/// <param name="Kinds">Arten der fakturierbaren Positionen (für die «Dokumentennr.», R-13).</param>
/// <param name="IsOnThisInvoice">Die Etappe hat Positionen, die an der angefragten Rechnung hängen.</param>
public sealed record BillableTask(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    DateOnly DateFrom,
    IReadOnlyList<PriceLineKind> Kinds,
    bool IsOnThisInvoice);

/// <summary>Eine fakturierbare Auftragsposition (R-11) mit allem, was der Vorschlag der Rechnung braucht (4.4).</summary>
/// <param name="Quantity">Bestellte Menge.</param>
/// <param name="DeliveredQuantity">Gelieferte Menge (R-21).</param>
/// <param name="Factor">Stunden/Periode (R-22).</param>
/// <param name="UnitPrice">Preis in Hauswährung.</param>
/// <param name="UnitPriceForeign">Preis in der Währung des Auftrags.</param>
/// <param name="Status">Status der Position.</param>
/// <param name="InvoiceId">Rechnungsbezug; zählt nur bei Status über 34.</param>
public sealed record BillablePosition(
    Guid PositionId,
    Guid OrderId,
    int OrderNumber,
    Guid TaskId,
    int TaskNumber,
    DateOnly TaskDateFrom,
    Guid ItemId,
    string ItemNumber,
    int UnitNumber,
    PriceLineKind Kind,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    decimal Quantity,
    decimal DeliveredQuantity,
    decimal Factor,
    decimal UnitPrice,
    decimal UnitPriceForeign,
    decimal DiscountPercent,
    int Status,
    Guid? InvoiceId);

/// <summary>Eine Auftragsposition mit Bezug zu einer Rechnung (Stand des Auftrags).</summary>
/// <param name="PositionId">Die Position.</param>
/// <param name="Status">Ihr Status: 35, 40, 45 oder 99 («Aufträge schliessen»).</param>
/// <param name="ModifiedAt">
/// Letzte Änderung der Position; leer, wenn sie nie geändert wurde. Grundlage der Schonfrist des
/// Abgleichs (5.10 c): Eine eben besetzte Position gehört womöglich zu einem Speichern, das noch läuft.
/// </param>
public sealed record InvoicePositionLink(Guid PositionId, int Status, DateTimeOffset? ModifiedAt = null)
{
    /// <summary>Seit <paramref name="cutoff"/> nicht geändert; eine nie geänderte Position zählt als alt.</summary>
    public bool IsUnchangedSince(DateTimeOffset cutoff) => ModifiedAt is not { } modifiedAt || modifiedAt < cutoff;
}

/// <summary>Was nicht zum Dossier der Rechnung gehört.</summary>
/// <param name="ForeignTaskIds">Etappen, die unbekannt, gelöscht oder in einem anderen Dossier sind.</param>
/// <param name="ForeignPositionIds">Positionen, die unbekannt, gelöscht oder in einem anderen Dossier sind.</param>
public sealed record InvoiceOrderScope(IReadOnlyList<Guid> ForeignTaskIds, IReadOnlyList<Guid> ForeignPositionIds)
{
    /// <summary>Alles gehört zum Dossier.</summary>
    public static InvoiceOrderScope Inside { get; } = new([], []);

    /// <summary><c>true</c>, wenn nichts fremd ist.</summary>
    public bool IsInside => ForeignTaskIds.Count == 0 && ForeignPositionIds.Count == 0;
}

/// <summary>Kopfangaben eines Auftrags für die Rechnung.</summary>
/// <param name="ParentOrderId">Übergeordneter Auftrag (Unterauftrag, W-1).</param>
/// <param name="SourceOrderId">Auftrag, aus dem dieser kopiert wurde.</param>
/// <param name="PaymentTermNumber">Zahlungskondition (Typgruppe 1273); 0 = nicht gesetzt.</param>
/// <param name="DeliveryTypeNumber">Zustellart der Rechnung (Typgruppe 1217).</param>
/// <param name="ExchangeRate">Gespeicherter Kurs des Auftrags (R-45).</param>
/// <param name="IsFlatRate">Pauschalauftrag (Hinweis in der Maske, F-24).</param>
public sealed record InvoicingOrderHeader(
    Guid OrderId,
    int Number,
    Guid? DossierId,
    Guid? ParentOrderId,
    Guid? SourceOrderId,
    Guid? CustomerId,
    string CustomerReference,
    int PaymentTermNumber,
    int DeliveryTypeNumber,
    Guid? PriceListId,
    Guid? CurrencyId,
    decimal ExchangeRate,
    decimal DiscountPercent,
    decimal Discount2Percent,
    decimal Discount3Percent,
    decimal Discount4Percent,
    bool IsFlatRate,
    decimal FlatTotal,
    decimal FlatTotalForeign,
    bool IsDeleted);

/// <summary>Kriterien des Suchdialogs, die dem Auftrag gehören (5.1).</summary>
public sealed record InvoiceOrderCriteria(
    string? CustomerReference,
    decimal? VolumeM3,
    int? CarrierType,
    string? EtsCity,
    string? EtaCity,
    string? LoadingCity,
    string? UnloadingCity)
{
    /// <summary><c>true</c>, wenn kein Kriterium gesetzt ist; dann fragt die Rechnung den Auftrag nicht.</summary>
    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(CustomerReference)
        && VolumeM3 is null
        && CarrierType is null
        && string.IsNullOrWhiteSpace(EtsCity)
        && string.IsNullOrWhiteSpace(EtaCity)
        && string.IsNullOrWhiteSpace(LoadingCity)
        && string.IsNullOrWhiteSpace(UnloadingCity);
}

/// <summary>
/// Ersatz-Umsetzung, solange der Auftrag nicht angeschlossen ist: Listen leer; Schreibaufrufe
/// gelingen ohne Wirkung, wenn keine Position betroffen ist, sonst scheitern sie mit
/// <c>integration.invoice_order_gateway.unavailable</c>. Folge: nur Rechnungen ohne Auftrag.
/// </summary>
public sealed class UnavailableInvoiceOrderGateway : IInvoiceOrderGateway
{
    /// <summary>Kurzname des Ports in Fehlermeldungen.</summary>
    public const string PortName = "invoice_order_gateway";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<BillableTask>>> ListBillableTasksAsync(
        Guid dossierId,
        Guid? orderId,
        Guid? forInvoiceId,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<BillableTask>>([]));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<BillablePosition>>> GetBillablePositionsAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? forInvoiceId,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<BillablePosition>>([]));

    /// <inheritdoc />
    public Task<IReadOnlyList<InvoicingOrderHeader>> GetOrderHeadersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoicingOrderHeader>>([]);

    /// <inheritdoc />
    public Task<Result> SyncAsync(
        Guid invoiceId,
        IReadOnlyCollection<Guid> reserve,
        IReadOnlyCollection<Guid> release,
        int status,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reserve);
        ArgumentNullException.ThrowIfNull(release);
        return Task.FromResult(reserve.Count == 0 && release.Count == 0 ? Result.Ok() : Unavailable());
    }

    /// <inheritdoc />
    public Task<Result> MarkInvoicedAsync(IReadOnlyCollection<Guid> positionIds, Guid invoiceId, int status, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(positionIds);
        return Task.FromResult(positionIds.Count == 0 ? Result.Ok() : Unavailable());
    }

    /// <inheritdoc />
    /// <remarks>Ohne Auftrag hängt keine Position an einer Rechnung: Erfolg ohne Wirkung.</remarks>
    public Task<Result> ReleaseAsync(Guid invoiceId, CancellationToken cancellationToken) => Task.FromResult(Result.Ok());

    /// <inheritdoc />
    public Task<Result> ReleaseCreditedAsync(Guid sourceInvoiceId, IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(positionIds);
        return Task.FromResult(positionIds.Count == 0 ? Result.Ok() : Unavailable());
    }

    /// <inheritdoc />
    /// <remarks>Ohne Auftrag hängt keine Position an einer Rechnung: leer.</remarks>
    public Task<Result<IReadOnlyList<InvoicePositionLink>>> ListInvoicePositionsAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<InvoicePositionLink>>([]));

    /// <inheritdoc />
    /// <remarks>Ohne Auftrag lässt sich nichts prüfen; wer Positionen nennt, scheitert ohnehin beim Besetzen.</remarks>
    public Task<Result<InvoiceOrderScope>> CheckScopeAsync(
        Guid dossierId,
        IReadOnlyCollection<Guid> taskIds,
        IReadOnlyCollection<Guid> positionIds,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(InvoiceOrderScope.Inside));

    /// <inheritdoc />
    public Task<Result> MarkClosedAsync(IReadOnlyCollection<Guid> taskIds, Guid invoiceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        return Task.FromResult(taskIds.Count == 0 ? Result.Ok() : Unavailable());
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<Guid>> ListDraftInvoiceReferencesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<Guid>> ListDraftInvoiceReferencesAsync(DateTimeOffset modifiedBefore, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<Guid>> FindDossierIdsAsync(InvoiceOrderCriteria criteria, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    private static Result Unavailable() => Result.Fail(IntegrationErrors.Unavailable(PortName));
}
