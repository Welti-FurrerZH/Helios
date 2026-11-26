using Helios.Modules.Project.Application.DossierIntegration;

namespace Helios.Modules.Project.Tests.DossierIntegration;

/// <summary>Leser im Arbeitsspeicher; hält die Anfragen fest.</summary>
internal sealed class FakeDossierIntegrationReader : IDossierIntegrationReader
{
    public Dictionary<Guid, ChecklistSerialInvoiceFlags> Checklists { get; } = [];

    public Dictionary<int, Guid> LegacyIds { get; } = [];

    public int ChangedCount { get; set; }

    public List<IReadOnlyCollection<Guid>> RequestedChecklists { get; } = [];

    public List<IReadOnlyCollection<int>> RequestedLegacyIds { get; } = [];

    public DateTimeOffset? CountedSince { get; private set; }

    public Task<IReadOnlyList<ChecklistSerialInvoiceFlags>> FindChecklistFlagsAsync(
        IReadOnlyCollection<Guid> checklistIds,
        CancellationToken cancellationToken = default)
    {
        RequestedChecklists.Add(checklistIds);
        return Task.FromResult<IReadOnlyList<ChecklistSerialInvoiceFlags>>(checklistIds
            .Where(Checklists.ContainsKey)
            .Select(id => Checklists[id])
            .ToList());
    }

    public Task<IReadOnlyDictionary<int, Guid>> ResolveLegacyIdsAsync(
        IReadOnlyCollection<int> legacyIds,
        CancellationToken cancellationToken = default)
    {
        RequestedLegacyIds.Add(legacyIds);
        return Task.FromResult<IReadOnlyDictionary<int, Guid>>(legacyIds
            .Where(LegacyIds.ContainsKey)
            .ToDictionary(id => id, id => LegacyIds[id]));
    }

    public Task<int> CountChangedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        CountedSince = since;
        return Task.FromResult(ChangedCount);
    }
}
