using FluentResults;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Invoice.Application.Common;

/// <summary>
/// Lesesicht auf Rechnungen für Listen und Angebote an andere Module (Entwurf 8.3). Liest ohne
/// Verfolgung, immer nur nicht gelöschte Rechnungen des Mandanten, und liefert nur Ids, Zahlen und
/// Daten: Namen holt der Aufrufer gebündelt über seine Ports (V K-2).
/// </summary>
/// <remarks>
/// Die Schnittstelle liegt in der Anwendungsschicht (nicht in der Domäne, wie Entwurf 8.3 sie
/// aufführt), weil sie <see cref="PagedResult{T}"/> und Zeilen-Datensätze der Anwendungsschicht trägt.
/// </remarks>
public interface IInvoiceReadStore
{
    /// <summary>Suche des Dialogs «nach Daten suchen» (5.1): neueste Nummer zuerst, Entwürfe ohne Nummer zuoberst.</summary>
    Task<PagedResult<InvoiceListRow>> SearchAsync(InvoiceSearchFilter filter, int page, int pageSize, CancellationToken ct);

    /// <summary>Die Rechnungen eines Dossiers (Gutschrifts-Dossier), neueste zuerst.</summary>
    Task<IReadOnlyList<InvoiceSummaryRow>> ListByDossierAsync(Guid dossierId, CancellationToken ct);

    /// <summary>Die Rechnungen, die mindestens eine Position des Auftrags tragen.</summary>
    Task<IReadOnlyList<InvoiceSummaryRow>> ListByOrderAsync(Guid orderId, CancellationToken ct);

    /// <summary>Kurzangaben zu mehreren Rechnungen (höchstens 200 Ids je Aufruf).</summary>
    Task<IReadOnlyList<InvoiceSummaryRow>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);

    /// <summary>Die Rechnungen eines Laufs der Serienfakturierung.</summary>
    Task<IReadOnlyList<InvoiceSummaryRow>> ListBySeriesRunAsync(Guid seriesRunId, CancellationToken ct);

    /// <summary>Anzahl Rechnungen und Entwürfe eines Dossiers und das späteste Rechnungsdatum (R-79).</summary>
    Task<DossierInvoiceFactsRow> GetDossierFactsAsync(Guid dossierId, CancellationToken ct);

    /// <summary>Dossiers, die eine Rechnung mit einer Nummer im Bereich tragen (Suche des Dossiers).</summary>
    Task<IReadOnlyList<Guid>> FindDossierIdsByNumberAsync(long? from, long? to, int limit, CancellationToken ct);

    /// <summary>
    /// Die definitiven Akontorechnungen desselben Dossiers und Kunden mit dem bereits angerechneten
    /// Betrag (Abzüge anderer nicht gelöschter Rechnungen als <paramref name="exceptInvoiceId"/>; R-52).
    /// </summary>
    Task<IReadOnlyList<AdvanceInvoiceRow>> ListAdvanceInvoicesAsync(Guid dossierId, Guid customerId, Guid? exceptInvoiceId, CancellationToken ct);

    /// <summary>Verwendet eine nicht gelöschte Rechnung die Währung, die Bank, den MwSt.-Code (Kopf oder Position) oder den Kunden?</summary>
    Task<bool> IsReferencedAsync(InvoiceReferenceKind kind, Guid id, CancellationToken ct);

    /// <summary>Die Übergabesätze an die Buchhaltung, älteste zuerst; ohne Zustand alle (4.13).</summary>
    Task<PagedResult<LedgerExportRow>> ListLedgerExportsAsync(LedgerExportState? state, int page, int pageSize, CancellationToken ct);
}

/// <summary>
/// Klammer des Abschliessens (Entwurf 5.5 Schritt 2, 8.3): eine Datenbank-Transaktion auf dem
/// Kontext der Rechnung, in der die Nummer vergeben (<see cref="IInvoiceNumberAllocator"/>) und der
/// Statuswechsel gespeichert wird.
/// </summary>
public interface IInvoiceFinalizeTransaction
{
    /// <summary>
    /// Öffnet eine Transaktion, führt <paramref name="work"/> aus, speichert die Änderungen des Kontexts
    /// und schliesst ab. Liefert <paramref name="work"/> einen Fehler oder wirft es eine
    /// Regelverletzung, wird alles zurückgenommen (auch die Nummer) und die noch nicht gespeicherten
    /// Änderungen werden verworfen; ein Konflikt mit einer gleichzeitigen Änderung ist ein Fehler,
    /// keine Ausnahme.
    /// </summary>
    Task<Result<T>> ExecuteAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken ct);
}

/// <summary>Kriterien der Suche nach Rechnungen (Entwurf 2.1 Dialog «nach Daten suchen», 5.1). Leere Angaben schränken nicht ein.</summary>
public sealed record InvoiceSearchFilter
{
    public Guid? DepartmentId { get; init; }

    public Guid? BranchId { get; init; }

    public long? NumberFrom { get; init; }

    public long? NumberTo { get; init; }

    public DateOnly? InvoiceDateFrom { get; init; }

    public DateOnly? InvoiceDateTo { get; init; }

    /// <summary>Status (35, 40, 45).</summary>
    public int? Status { get; init; }

    public InvoiceKind? Kind { get; init; }

    public Guid? ResponsibleUserId { get; init; }

    /// <summary>Gesamtbetrag in Hauswährung von/bis.</summary>
    public decimal? AmountFrom { get; init; }

    public decimal? AmountTo { get; init; }

    /// <summary>Angekreuzte Kunden; leer oder <c>null</c> = alle.</summary>
    public IReadOnlyCollection<Guid>? CustomerIds { get; init; }

    /// <summary>Einschränkung auf Dossiers (Kriterien des Auftrags, 5.1); <c>null</c> = alle, leer = kein Treffer.</summary>
    public IReadOnlyCollection<Guid>? DossierIds { get; init; }

    public bool? IsSeries { get; init; }

    public Guid? SeriesRunId { get; init; }

    /// <summary>Schnellsuche: Ziffern = Anfang der Rechnungsnummer.</summary>
    public string? Text { get; init; }
}

/// <summary>Eine Zeile der Trefferliste (Entwurf 2.1): «Re.-Nr.», «Re.-Datum», Kunde, Rechnungsart, Betrag, Währung, Sachbearbeiter.</summary>
public sealed record InvoiceListRow(
    Guid Id,
    long? Number,
    InvoiceKind Kind,
    int Status,
    DateOnly InvoiceDate,
    Guid DossierId,
    Guid DepartmentId,
    Guid? BranchId,
    Guid CustomerId,
    Guid ResponsibleUserId,
    Guid CurrencyId,
    decimal GrossAmount,
    decimal GrossAmountForeign,
    bool IsSeries,
    bool IsLegacy,
    LedgerExportState LedgerExportState);

/// <summary>Kurzangaben einer Rechnung für Dossier, Auftrag und Serie.</summary>
public sealed record InvoiceSummaryRow(
    Guid Id,
    long? Number,
    InvoiceKind Kind,
    int Status,
    DateOnly InvoiceDate,
    DateOnly PeriodEndDate,
    Guid DossierId,
    Guid? TargetDossierId,
    Guid CustomerId,
    Guid? InvoiceAddressId,
    Guid? InvoiceContactId,
    Guid VatCodeId,
    Guid CurrencyId,
    decimal GrossAmount,
    decimal GrossAmountForeign,
    decimal AdvanceAmount,
    bool IsSeries,
    Guid? SeriesRunId,
    bool IsLegacy,
    LedgerExportState LedgerExportState,
    uint Version);

/// <summary>Was das Dossier von seinen Rechnungen wissen muss (R-79; Entwurf 6.5).</summary>
/// <param name="InvoiceCount">Nicht gelöschte Rechnungen des Dossiers.</param>
/// <param name="DraftCount">Davon Entwürfe (Status 35).</param>
/// <param name="LatestInvoiceDate">Spätestes Rechnungsdatum; leer ohne Rechnung.</param>
public sealed record DossierInvoiceFactsRow(int InvoiceCount, int DraftCount, DateOnly? LatestInvoiceDate);

/// <summary>Eine Akontorechnung im Dialog «Akonto» (R-52).</summary>
/// <param name="InvoiceId">Die Akontorechnung.</param>
/// <param name="Number">Rechnungsnummer.</param>
/// <param name="InvoiceDate">Rechnungsdatum.</param>
/// <param name="CurrencyId">Währung der Akontorechnung.</param>
/// <param name="GrossAmount">Gesamtbetrag in Hauswährung.</param>
/// <param name="GrossAmountForeign">Gesamtbetrag in Fremdwährung.</param>
/// <param name="DeductedAmount">Bereits angerechnet (andere Rechnungen), Hauswährung.</param>
/// <param name="DeductedAmountForeign">Bereits angerechnet, Fremdwährung.</param>
/// <param name="IsLegacy">
/// Übernommene Akontorechnung: «bereits angerechnet» enthält das Akonto späterer übernommener Rechnungen,
/// der Reihe nach verteilt (uebernahme/B3). Das Altsystem führt nicht, welche Akontorechnung es
/// angerechnet hat; der Wert ist geschätzt («Anrechnung im Altsystem geschätzt»).
/// </param>
public sealed record AdvanceInvoiceRow(
    Guid InvoiceId,
    long Number,
    DateOnly InvoiceDate,
    Guid CurrencyId,
    decimal GrossAmount,
    decimal GrossAmountForeign,
    decimal DeductedAmount,
    decimal DeductedAmountForeign,
    bool IsLegacy = false)
{
    /// <summary>Rest in Hauswährung, nie unter 0.</summary>
    public decimal RemainingAmount => Math.Max(0m, GrossAmount - DeductedAmount);

    /// <summary>Rest in Fremdwährung, nie unter 0.</summary>
    public decimal RemainingAmountForeign => Math.Max(0m, GrossAmountForeign - DeductedAmountForeign);
}

/// <summary>Ein Übergabesatz an die Buchhaltung in der Liste der Administratoren (4.13).</summary>
public sealed record LedgerExportRow(
    Guid InvoiceId,
    long? Number,
    InvoiceKind Kind,
    DateOnly InvoiceDate,
    Guid CurrencyId,
    decimal GrossAmount,
    decimal GrossAmountForeign,
    LedgerExportState State,
    DateTimeOffset QueuedAt,
    DateTimeOffset? ExportedAt,
    int Attempts,
    string LastError,
    string ExternalReference);
