using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Application.Rental.Ledger;

/// <summary>
/// Lesesicht der Projektbuchungen aus dem Mietverlauf (Entwurf Mietkonto 8.1 «M6», R-55, R-56; Gesamtplan
/// 4.2 «MU»). Liest ohne Verfolgung nur Einträge abgeschlossener, nicht gescheiterter Läufe des Mandanten.
/// Umsetzung: <c>…Infrastructure/Rental/Ledger/RentLedgerReadStore.cs</c>.
/// </summary>
public interface IRentLedgerReadStore
{
    /// <summary>
    /// Eine Seite der bereitzustellenden Einträge, aufsteigend nach Schlüssel, nur Schlüssel nach
    /// <see cref="RentProjectBookingFilter.AfterKey"/> und nur aus den Bereichen mit Leistungsart (R-55).
    /// Ohne Gesamtzahl: <see cref="RentProjectBookingPage.HasMore"/> sagt, ob nach der Seite noch Einträge folgen.
    /// </summary>
    /// <param name="filter">Bedingungen.</param>
    /// <param name="page">Seite ab 1 (versetzt um ganze Seiten nach <see cref="RentProjectBookingFilter.AfterKey"/>).</param>
    /// <param name="pageSize">Zeilen je Seite.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<RentProjectBookingPage> ListProjectBookingsAsync(
        RentProjectBookingFilter filter,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    /// <summary>
    /// Die Einträge, die nach allen Bedingungen ausser dem Bereich bereitzustellen wären, deren Bereich aber
    /// keine Leistungsart hat (R-55: kein Satz, das Protokoll nennt den Bereich), je Bereich gezählt; nur
    /// Schlüssel nach <paramref name="afterKey"/> und bis <paramref name="throughKey"/> (leer: ohne Grenze).
    /// </summary>
    Task<IReadOnlyList<RentSkippedBookings>> CountWithoutServiceTypeAsync(
        RentProjectBookingFilter filter,
        long afterKey,
        long? throughKey,
        CancellationToken cancellationToken);
}

/// <summary>Bedingungen der bereitzustellenden Einträge (R-55, R-56).</summary>
/// <param name="OnlyPending">Nur noch nicht bestätigte.</param>
/// <param name="FirstDate">
/// Stichtag: Bestand nach «Datum von» der Etappe, Verkauf nach dem Erstelldatum des Eintrags (Schweizer Tag).
/// </param>
/// <param name="AfterKey">Nur Schlüssel grösser als dieser (0: alle).</param>
/// <param name="DepartmentIds">Die Bereiche mit Leistungsart.</param>
public sealed record RentProjectBookingFilter(
    bool OnlyPending,
    DateOnly FirstDate,
    long AfterKey,
    IReadOnlyCollection<Guid> DepartmentIds);

/// <summary>Eine Seite der Lesesicht.</summary>
/// <param name="Rows">Die Einträge der Seite.</param>
/// <param name="HasMore">Nach der Seite folgen weitere Einträge.</param>
public sealed record RentProjectBookingPage(IReadOnlyList<RentProjectBookingRow> Rows, bool HasMore)
{
    public static RentProjectBookingPage Empty { get; } = new([], false);
}

/// <summary>Übergangene Einträge eines Bereichs ohne Leistungsart.</summary>
/// <param name="DepartmentId">Bereich des Auftrags.</param>
/// <param name="Count">Anzahl Einträge.</param>
/// <param name="FirstKey">Kleinster Schlüssel.</param>
/// <param name="LastKey">Grösster Schlüssel.</param>
public sealed record RentSkippedBookings(Guid DepartmentId, int Count, long FirstKey, long LastKey);

/// <summary>Ein Eintrag des Mietverlaufs, wie die Projektbuchung ihn braucht.</summary>
/// <param name="ExportKey">Schlüssel (R-54).</param>
/// <param name="Kind">«Bestand» oder «Verkauf».</param>
/// <param name="RunDate">Lauftag (Tag des Ansatzes).</param>
/// <param name="TaskDateFrom">«Datum von» der Etappe.</param>
/// <param name="DossierNumber">Dossiernummer.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="Text">Text des Eintrags.</param>
/// <param name="Quantity">Menge (bei Verkauf die der Journalzeile).</param>
/// <param name="Balance">Saldo.</param>
/// <param name="DepartmentId">Bereich des Auftrags.</param>
/// <param name="BranchId">Sparte des Auftrags.</param>
/// <param name="CreatedAt">Erstellt.</param>
/// <param name="ExportedAt">Bestätigt; leer = offen.</param>
public sealed record RentProjectBookingRow(
    long ExportKey,
    RentHistoryEntryKind Kind,
    DateOnly RunDate,
    DateOnly TaskDateFrom,
    long? DossierNumber,
    int OrderNumber,
    Guid ItemId,
    string Text,
    decimal Quantity,
    decimal Balance,
    Guid DepartmentId,
    Guid? BranchId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExportedAt);
