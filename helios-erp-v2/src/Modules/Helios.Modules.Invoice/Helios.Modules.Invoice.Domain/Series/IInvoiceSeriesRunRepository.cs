using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Invoice.Domain.Series;

/// <summary>Kriterien der Suche nach Läufen (Entwurf 5.9). Leere Angaben schränken nicht ein.</summary>
public sealed record InvoiceSeriesRunFilter
{
    /// <summary>Einschränkung auf Dossiers; <c>null</c> = alle, leer = kein Treffer.</summary>
    public IReadOnlyCollection<Guid>? DossierIds { get; init; }

    public DateOnly? PeriodEndFrom { get; init; }

    public DateOnly? PeriodEndTo { get; init; }

    public InvoiceSeriesRunState? State { get; init; }

    public Guid? ResponsibleUserId { get; init; }
}

/// <summary>Datenzugriff auf die Läufe der Serienfakturierung (Entwurf 8.3). Die Zeilen werden immer mitgeladen.</summary>
public interface IInvoiceSeriesRunRepository : IRepository<InvoiceSeriesRun, InvoiceSeriesRunId>
{
    /// <summary>Der offene Lauf eines Dossiers für ein Periodenende; verfolgt. Je Dossier und Periodenende höchstens einer.</summary>
    Task<InvoiceSeriesRun?> FindOpenAsync(Guid dossierId, DateOnly periodEndDate, CancellationToken ct = default);

    /// <summary>Suche mit Blättern: neuestes Periodenende zuerst; nicht verfolgt.</summary>
    Task<(IReadOnlyList<InvoiceSeriesRun> Items, int TotalCount)> SearchAsync(
        InvoiceSeriesRunFilter filter,
        int skip,
        int take,
        CancellationToken ct = default);
}
