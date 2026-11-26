using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Invoice.Domain.Invoices;

/// <summary>
/// Datenzugriff auf Rechnungen (Entwurf 8.3). Mandanten- und Löschfilter gelten für jede Abfrage.
/// </summary>
/// <remarks>
/// <see cref="IRepository{TEntity,TId}.GetByIdAsync"/> lädt nur den Kopf (mit dem Übergabesatz);
/// wer Zeilen liest oder den Entwurf ersetzt, lädt mit <see cref="GetWithLinesAsync"/>.
/// <see cref="IRepository{TEntity,TId}.Remove"/> löscht logisch und nur einen Entwurf
/// (<see cref="InvoiceDocument.MarkDeleted()"/>).
/// </remarks>
public interface IInvoiceRepository : IRepository<InvoiceDocument, InvoiceDocumentId>
{
    /// <summary>Die Rechnung mit Zeilen, Perioden, MwSt.-Summen, Akonto-Abzügen und Übergabesatz; verfolgt.</summary>
    Task<InvoiceDocument?> GetWithLinesAsync(InvoiceDocumentId id, CancellationToken ct = default);

    /// <summary>Alle nicht gelöschten Entwürfe (Status 35) mit ihren Zeilen; nicht verfolgt (Abgleich 5.10).</summary>
    Task<IReadOnlyList<InvoiceDocument>> ListDraftsAsync(CancellationToken ct = default);

    /// <summary>
    /// Die seit <paramref name="since"/> abgeschlossenen, nicht übernommenen Rechnungen mit ihren Zeilen;
    /// nicht verfolgt (Abgleich 5.10).
    /// </summary>
    Task<IReadOnlyList<InvoiceDocument>> ListFinalizedSinceAsync(DateTimeOffset since, CancellationToken ct = default);

    /// <summary>Mehrere Rechnungen mit Zeilen, Perioden, MwSt.-Summen und Abzügen; nicht verfolgt (Sammeldruck, Serie).</summary>
    Task<IReadOnlyList<InvoiceDocument>> ListWithLinesAsync(IReadOnlyCollection<InvoiceDocumentId> ids, CancellationToken ct = default);

    /// <summary>Das Journal einer Rechnung, neuester Eintrag zuerst; nicht verfolgt.</summary>
    Task<IReadOnlyList<InvoiceJournalEntry>> ListJournalAsync(InvoiceDocumentId id, CancellationToken ct = default);

    /// <summary>Übernommene Rechnung nach dem Schlüssel des Altsystems, auch gelöschte; verfolgt (Übernahme).</summary>
    Task<InvoiceDocument?> FindByLegacyIdAsync(int legacyId, CancellationToken ct = default);

    /// <summary>
    /// Die Ids der Entwürfe des Mandanten, die ab <paramref name="deletedFrom"/> und vor
    /// <paramref name="deletedBefore"/> gelöscht wurden, älteste zuerst (Zeitpunkt, dann Id), ab der Stelle
    /// <paramref name="skip"/> höchstens <paramref name="limit"/> (Abgleich 5.10 b: Ist-Zeilen einer
    /// Rechnung nur mit Stunden, deren Freigabe nach dem Löschen scheiterte; Nachzug N1). Der Abgleich
    /// liest Seite um Seite, bis eine Seite kürzer ist (Nachbesserung N1: bisher las jeder Lauf nur die
    /// ältesten). Ohne eigene Umsetzung: keine.
    /// </summary>
    Task<IReadOnlyList<InvoiceDocumentId>> ListDeletedDraftIdsAsync(DateTimeOffset deletedFrom, DateTimeOffset deletedBefore, int skip, int limit, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<InvoiceDocumentId>>([]);
}

/// <summary>
/// Vergibt die Rechnungsnummer aus dem Zähler <c>INVOICE_NO</c> (Entwurf 4.10, R-60; Reg. C-019).
/// </summary>
/// <remarks>
/// Nur innerhalb von <c>IInvoiceFinalizeTransaction</c> aufrufen: Die Anweisung läuft in der
/// Transaktion des Abschliessens und sperrt die Zeile des Zählers bis zu deren Ende. Scheitert das
/// Abschliessen, ist keine Nummer verbraucht.
/// </remarks>
public interface IInvoiceNumberAllocator
{
    /// <summary>Die nächste Nummer: das Grössere aus «Zähler + 1» und «höchste vergebene Nummer + 1».</summary>
    Task<long> NextAsync(CancellationToken ct = default);
}
