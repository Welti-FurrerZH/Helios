using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Application.Rental.Accounts;

/// <summary>
/// Lesesicht der Maske «Mietkonto» (Entwurf Mietkonto 8.5 «M2»): ohne Verfolgung, mit den Filtern des Modells
/// (Mandant, nicht gelöscht). Jede Abfrage ist begrenzt (Seite, Aufträge, Positionen) und läuft über einen Index.
/// Umsetzung: <c>W/Infrastructure/Rental/Accounts/RentAccountReadStore.cs</c>.
/// </summary>
public interface IRentAccountReadStore
{
    /// <summary>
    /// Suche (R-20 bis R-24): Positionen von Konten der Art «Miete», nicht gelöschter Aufträge, Artikel der Art 3
    /// oder 9; je Konto, Auftrag und Artikel eine Zeile mit den Summen; sortiert nach Auftragsdatum absteigend,
    /// dann Auftragsnummer; dazu Anzahl Zeilen und Saldo aller Treffer.
    /// </summary>
    Task<RentSearchPage> SearchAsync(RentSearchFilter filter, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>
    /// Alle nicht gelöschten Positionen von Konten der Art «Miete» dieser Aufträge (nicht gelöschte Aufträge),
    /// ohne Journal, mit dem Kunden des Kontos (R-25). Beliebig viele Aufträge, gelesen in Blöcken.
    /// </summary>
    Task<IReadOnlyList<RentLineView>> ListLinesAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);

    /// <summary>
    /// Eine Position eines Kontos der Art «Miete» ohne Journal mit dem Kunden des Kontos, sonst <c>null</c> (auch für
    /// Positionen der Art 2; darauf verlassen sich Journal und Befehle der Maske, R-20).
    /// </summary>
    Task<RentLineView?> FindLineAsync(Guid lineId, CancellationToken cancellationToken);

    /// <summary>
    /// Journal dieser Positionen, je Position nach Valuta und Datum absteigend (R-25); beliebig viele Positionen,
    /// gelesen in Blöcken.
    /// </summary>
    Task<IReadOnlyList<RentJournalEntry>> ListJournalAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken);
}

/// <summary>Kriterien, wie der Server sie anwendet (Bereich schon nach R-21 gesetzt).</summary>
public sealed record RentSearchFilter(
    Guid? DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    long? DossierNumber,
    int? OrderNumber,
    Guid? ItemId,
    RentBalanceFilter Balance);

/// <summary>Eine Trefferzeile ohne Namen.</summary>
public sealed record RentSearchRow(
    Guid AccountId,
    Guid CustomerId,
    Guid OrderId,
    int OrderNumber,
    DateOnly OrderDate,
    long? DossierNumber,
    Guid ItemId,
    decimal Quantity,
    decimal ReturnedQuantity);

/// <summary>Eine Seite der Suche.</summary>
/// <param name="Rows">Zeilen der Seite.</param>
/// <param name="TotalCount">Anzahl Zeilen (Konto, Auftrag, Artikel) aller Seiten.</param>
/// <param name="TotalBalance">Saldo aller gefilterten Positionen.</param>
public sealed record RentSearchPage(IReadOnlyList<RentSearchRow> Rows, int TotalCount, decimal TotalBalance);

/// <summary>Eine Position (nicht verfolgt, ohne Journal) mit dem Kunden ihres Kontos.</summary>
public sealed record RentLineView(RentAccountLine Line, Guid CustomerId);
