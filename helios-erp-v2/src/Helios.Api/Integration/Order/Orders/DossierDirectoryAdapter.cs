using FluentResults;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierIntegration;
using MediatR;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Api.Integration.Order.Orders;

/// <summary>
/// Adapter des Ports <see cref="IDossierDirectory"/> (P-2, Auftrag → Dossier; Geschäftskern-Vertrag
/// 2.5; Paket V3-A): liest Vorgaben und Zustand der Dossiers über <see cref="GetDossierSummaries"/>,
/// die einzige Quelle des Auftrags dafür (2.3). Keine Fachregel: «gesperrt» bildet
/// <see cref="DossierReference.IsLocked"/> aus «Aktiv» und «offen» nach derselben Regel wie das
/// Dossier (2.9).
/// </summary>
/// <remarks>
/// <para>
/// Listen gehen in einem Aufruf mit allen Ids (K-2), aufgeteilt in Stücke zu höchstens
/// <see cref="DossierIntegrationLimits.MaxIds"/> Ids (K-6); leere und doppelte Ids fragt der
/// Adapter nicht an. Inaktive und gelöschte Dossiers kommen mit (K-4); unbekannte fehlen bzw.
/// ergeben <c>null</c>.
/// </para>
/// <para>
/// Der Port kennt kein Ergebnis mit Fehlern. Scheitert die Abfrage (sie verlangt nur eine
/// Anmeldung), ist das unerwartet und bricht mit einer Ausnahme ab, statt still als «kein Dossier»
/// zu gelten: Sonst entstünde ein Auftrag ohne die Sperre seines Dossiers (Muster der übrigen
/// Leseports des Auftrags).
/// </para>
/// </remarks>
internal sealed class DossierDirectoryAdapter(ISender sender) : IDossierDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<DossierReference?> GetAsync(Guid dossierId, CancellationToken cancellationToken)
    {
        if (dossierId == Guid.Empty)
        {
            return null;
        }

        var found = await LoadAsync([dossierId], cancellationToken);
        return found.FirstOrDefault(dossier => dossier.Id == dossierId);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DossierReference>> GetManyAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dossierIds);

        var wanted = dossierIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var result = new List<DossierReference>(wanted.Count);
        foreach (var chunk in wanted.Chunk(DossierIntegrationLimits.MaxIds))
        {
            result.AddRange(await LoadAsync(chunk, cancellationToken));
        }

        return result;
    }

    /// <summary>
    /// Ein Aufruf für höchstens <see cref="DossierIntegrationLimits.MaxIds"/> verschiedene Ids. Jedes
    /// verlangte Dossier kommt höchstens einmal, in der Reihenfolge der Ids.
    /// </summary>
    private async Task<IReadOnlyList<DossierReference>> LoadAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var summaries = await sender.Send(new GetDossierSummaries(ids), cancellationToken);
        if (summaries.IsFailed)
        {
            throw Failure(nameof(GetDossierSummaries), summaries);
        }

        var found = new Dictionary<Guid, DossierSummaryDto>(summaries.Value.Count);
        foreach (var summary in summaries.Value)
        {
            found.TryAdd(summary.Id, summary);
        }

        return ids.Where(found.ContainsKey).Select(id => ToReference(found[id])).ToList();
    }

    private static DossierReference ToReference(DossierSummaryDto summary) =>
        new(
            summary.Id,
            summary.Number,
            summary.CustomerId,
            summary.DepartmentId,
            summary.BranchId,
            summary.Responsibles,
            summary.OrderDate,
            summary.QuotationId,
            summary.IsActive,
            summary.IsOpen,
            summary.ClosingDate,
            summary.IsDeleted);

    /// <summary>Ausnahme für eine unerwartet gescheiterte Abfrage; sie nennt Abfrage und Fehlercodes, keine Inhalte.</summary>
    private static InvalidOperationException Failure(string query, IResultBase result)
    {
        var codes = result.Errors.Select(error => (error as Error)?.Code ?? error.GetType().Name);
        return new InvalidOperationException($"Die Abfrage {query} ist unerwartet gescheitert ({string.Join(", ", codes)}).");
    }
}
