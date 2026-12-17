using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Drafts;

/// <summary>Benutzer der Gerätesitzung mit Rechten (erfundene Werte).</summary>
internal sealed class ScannerTestUser(Guid id, params string[] permissions) : ICurrentUser
{
    public UserId? Id { get; } = new UserId(id);

    public string? UserName => "lager.test";

    public TenantId? TenantId => null;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions { get; } = permissions;

    public bool HasPermission(string permission) => Permissions.Contains(permission);
}

/// <summary>Scanlisten im Speicher.</summary>
internal sealed class MemoryScanDrafts : IScanDraftRepository
{
    public List<ScanDraft> Drafts { get; } = [];

    public List<ScanDraft> Removed { get; } = [];

    public Task<ScanDraft?> GetAsync(ScanDraftId id, CancellationToken ct = default) =>
        Task.FromResult(Drafts.Find(draft => draft.Id == id));

    public Task<ScanDraft?> FindOpenAsync(Guid userId, ScanFunction function, CancellationToken ct = default) =>
        Task.FromResult(Drafts.Find(draft => draft.UserId == userId && draft.Function == function && draft.TaskId is null));

    public Task<ScanDraft?> FindForTaskAsync(Guid taskId, ScanFunction function, CancellationToken ct = default) =>
        Task.FromResult(Drafts.Find(draft => draft.TaskId == taskId && draft.Function == function));

    public Task<(IReadOnlyList<ScanDraft> Items, int Total)> SearchOpenAsync(
        ScanFunction? function,
        Guid? userId,
        int skip,
        int take,
        CancellationToken ct = default)
    {
        var found = Drafts
            .Where(draft => (userId is null || draft.UserId == userId) && (function is null || draft.Function == function))
            .ToList();
        return Task.FromResult<(IReadOnlyList<ScanDraft>, int)>((found.Skip(skip).Take(take).ToList(), found.Count));
    }

    public void Add(ScanDraft draft) => Drafts.Add(draft);

    public void Remove(ScanDraft draft)
    {
        Drafts.Remove(draft);
        Removed.Add(draft);
    }
}

/// <summary>Sicht ohne Teil 1: Artikel nur mit Id, Zeilen mit Code und Menge.</summary>
internal sealed class PlainScanDraftViews : IScanDraftViews
{
    public Task<ScanDraftDto> BuildAsync(ScanDraft draft, DateTimeOffset? changedAt, CancellationToken cancellationToken)
    {
        var items = draft.Lines.GroupBy(line => line.ItemId)
            .Select(group => new ScanDraftItemDto(
                group.Key, string.Empty, string.Empty, group.First().IsSerial, null, group.Sum(line => line.Quantity),
                OrderLineState.Open, [], string.Empty, string.Empty, string.Empty,
                [.. group.Select(line => new ScanDraftLineDto(line.Id, line.Code, line.Quantity, line.TargetCode, line.IsCommitted))]))
            .ToList();
        return Task.FromResult(new ScanDraftDto(
            draft.Id.Value, draft.Function, draft.TaskId, ScanFunctionTexts.Title(draft.Function), draft.ClientId, string.Empty,
            draft.ItemId, string.Empty, draft.TargetCode, items, ScanDraftViews.CanComplete(draft), draft.UncommittedCount,
            changedAt ?? draft.UpdatedAt, draft.Version));
    }
}

/// <summary>Regel einer Funktion zum Einstellen im Test (Ersatz für S3/S4).</summary>
internal sealed class TestPolicy(ScanFunction function, string permission) : IScanFunctionPolicy
{
    public ScanFunction Function { get; } = function;

    public string Permission { get; } = permission;

    public int Evaluations { get; private set; }

    public Func<ScanDraft, ScanClass, ScanRequest, ScanDecision> Evaluate { get; set; } =
        (_, _, _) => ScanDecision.Rejected(ScanRuleNames.CodeUnknown, "Code unbekannt.");

    public Func<ScanDraft, Guid, Result<ScanCompletionDto>> Complete { get; set; } =
        (draft, bookingId) => Result.Ok(new ScanCompletionDto(bookingId, true, false, draft.Lines.Count, 0, []));

    public Task<ScanDecision> EvaluateAsync(ScanDraft draft, ScanClass scan, ScanRequest request, CancellationToken cancellationToken)
    {
        Evaluations++;
        return Task.FromResult(Evaluate(draft, scan, request));
    }

    public Task<Result<ScanCompletionDto>> CompleteAsync(ScanDraft draft, Guid bookingId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Complete(draft, bookingId));
}

/// <summary>Erkennung zum Einstellen im Test.</summary>
internal sealed class TestClassifier : IScanClassifier
{
    public Func<ScanInput, ScanContext, ScanClass> Classify { get; set; } =
        (input, _) => new ScanClass(ScanClassKind.UnknownCode, input.Text.Trim(), null, null, null, null, []);

    public ScanContext? LastContext { get; private set; }

    public Task<ScanClass> ClassifyAsync(ScanInput input, ScanContext context, CancellationToken cancellationToken)
    {
        LastContext = context;
        return Task.FromResult(Classify(input, context));
    }
}
