using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Domain.Rental;

/// <summary>
/// Repository der Mietkonten (Entwurf Mietkonto 8.3). Liefert verfolgte Aggregate; gespeichert wird über die
/// Arbeitseinheit des Befehls. Neu angelegte, noch nicht gespeicherte Konten derselben Arbeitseinheit werden
/// mitgefunden.
/// </summary>
public interface IRentAccountRepository : IRepository<RentAccount, RentAccountId>
{
    /// <summary>Das nicht gelöschte Konto des Kunden dieser Art (R-02, R-KL-11), sonst <c>null</c>.</summary>
    Task<RentAccount?> FindAsync(Guid customerId, RentAccountKind kind, CancellationToken cancellationToken = default);

    /// <summary>Konten nach Id (beliebig viele; gelesen in Blöcken zu höchstens 200).</summary>
    Task<IReadOnlyList<RentAccount>> ListAsync(IReadOnlyCollection<RentAccountId> ids, CancellationToken cancellationToken = default);
}

/// <summary>
/// Repository der Positionen mit ihrem Journal (Entwurf 8.3). Jede Abfrage ist begrenzt (Ids, Aufträge oder
/// <c>take</c>) und läuft über einen Index (Entwurf 3.6). Neue und geänderte Positionen derselben
/// Arbeitseinheit werden berücksichtigt: Abfragen, die nach Zustand filtern, prüfen die verfolgten
/// Positionen nach ihrem aktuellen Stand.
/// </summary>
public interface IRentAccountLineRepository : IRepository<RentAccountLine, RentAccountLineId>
{
    /// <summary>Eine Position mit ganzem Journal.</summary>
    Task<RentAccountLine?> GetWithEntriesAsync(RentAccountLineId id, CancellationToken cancellationToken = default);

    /// <summary>Positionen mit ganzem Journal (beliebig viele Ids; gelesen in Blöcken zu höchstens 200).</summary>
    Task<IReadOnlyList<RentAccountLine>> ListWithEntriesAsync(IReadOnlyCollection<RentAccountLineId> ids, CancellationToken cancellationToken = default);

    /// <summary>
    /// Positionen beider Kontoarten dieser Aufträge ohne Journal, nach Eingang; mit <paramref name="openOnly"/>
    /// nur nicht geschlossene.
    /// </summary>
    Task<IReadOnlyList<RentAccountLine>> ListByOrdersAsync(IReadOnlyCollection<Guid> orderIds, bool openOnly, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die Position zu Konto, Artikel und Etappe (R-02) ohne Journal: bevorzugt die jüngste nicht geschlossene,
    /// sonst die jüngste geschlossene; <c>null</c>, wenn keine besteht. Was mit einer geschlossenen geschieht,
    /// entscheidet der Aufrufer: Die Lieferung aus dem Lager legt dann eine neue Position an (Berichtigung R-05
    /// in <c>RentLedger</c>, wegen des nächtlichen Schliessens C-086); Buchungen der Maske lehnt die Position
    /// selbst ab (Regel <c>LineClosed</c>).
    /// </summary>
    Task<RentAccountLine?> FindAsync(RentAccountId accountId, Guid itemId, Guid taskId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Rücknahme (R-03): nicht geschlossene Positionen von Konten der Art «Miete» zu Auftrag und Artikel mit
    /// Saldo &gt; 0, nach Eingang (älteste zuerst), ohne Journal.
    /// </summary>
    Task<IReadOnlyList<RentAccountLine>> ListReturnableAsync(Guid orderId, Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Kandidaten des Laufs «automatisch schliessen» (R-46): mit Auftragsposition, Art 3 ohne Lagermiete und
    /// ohne Seriennummer, Saldo &gt; 0, auch geschlossene; höchstens <paramref name="take"/> mit Journal.
    /// </summary>
    Task<IReadOnlyList<RentAccountLine>> ListAutoCloseCandidatesAsync(int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Positionen für «Bestand» des Mietverlaufs (R-51): nicht geschlossen, Art 3 ohne Lagermiete, Saldo &gt; 0,
    /// mit Auftragsposition; nach Id ab <paramref name="after"/> (ausschliesslich), höchstens <paramref name="take"/>,
    /// ohne Journal.
    /// </summary>
    Task<IReadOnlyList<RentAccountLine>> ListForHistoryAsync(RentAccountLineId? after, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Positionen mit Journalzeilen «Verkauf» oder «automatische Rücknahme», die noch nicht im Mietverlauf
    /// stehen (R-52), mit Journal; höchstens <paramref name="take"/>.
    /// </summary>
    Task<IReadOnlyList<RentAccountLine>> ListWithUnrecordedSalesAsync(int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Nicht geschlossene Positionen für den Abgleich der Anzeigekopien (R-27), nach Id ab
    /// <paramref name="after"/> (ausschliesslich), höchstens <paramref name="take"/>, ohne Journal.
    /// </summary>
    Task<IReadOnlyList<RentAccountLine>> ListOpenForRefreshAsync(RentAccountLineId? after, int take, CancellationToken cancellationToken = default);

    /// <summary>Besteht diese Journalzeile schon (R-04; auch in der laufenden Arbeitseinheit)?</summary>
    Task<bool> HasEntryAsync(RentJournalEntryId entryId, CancellationToken cancellationToken = default);
}

/// <summary>Repository der Läufe des Mietverlaufs (Entwurf 8.3).</summary>
public interface IRentHistoryRepository : IRepository<RentHistoryRun, RentHistoryRunId>
{
    /// <summary>Der Lauf eines Tages ohne Einträge (R-50), sonst <c>null</c>.</summary>
    Task<RentHistoryRun?> FindByDateAsync(DateOnly runDate, CancellationToken cancellationToken = default);

    /// <summary>Ein Lauf mit allen Einträgen.</summary>
    Task<RentHistoryRun?> GetWithEntriesAsync(RentHistoryRunId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die Läufe, die Einträge mit diesen Schlüsseln tragen, je nur mit diesen Einträgen geladen (R-56,
    /// Bestätigung der Übergabe; beliebig viele Schlüssel, gelesen in Blöcken zu höchstens 200).
    /// </summary>
    Task<IReadOnlyList<RentHistoryRun>> ListForExportAsync(IReadOnlyCollection<long> exportKeys, CancellationToken cancellationToken = default);
}

/// <summary>Repository der Transfers von Mietartikeln (Entwurf 8.3).</summary>
public interface IRentTransferRepository : IRepository<RentTransfer, RentTransferId>
{
    /// <summary>Ein Transfer mit allen Schritten.</summary>
    Task<RentTransfer?> GetWithStepsAsync(RentTransferId id, CancellationToken cancellationToken = default);
}

/// <summary>
/// Vergibt die fortlaufenden Schlüssel der Projektbuchungen (R-54; Gesamtplan 3.3: Tabelle
/// <c>warehouse_counters</c>, Schlüssel <c>rent-export-key</c>). Die erste Nummer liegt über dem Zählerstand
/// und über dem grössten vergebenen Schlüssel des Mandanten.
/// </summary>
public interface IRentExportKeyCounter
{
    /// <summary>
    /// Reserviert <paramref name="count"/> fortlaufende Schlüssel und gibt den ersten zurück. Ohne obere Grenze:
    /// Mehr als ein Block des Zählers (10'000) wird in einer Transaktion in Blöcken reserviert, die lückenlos
    /// aneinander anschliessen.
    /// </summary>
    /// <param name="count">Anzahl, ab 1.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<long> ReserveAsync(int count, CancellationToken cancellationToken = default);
}
