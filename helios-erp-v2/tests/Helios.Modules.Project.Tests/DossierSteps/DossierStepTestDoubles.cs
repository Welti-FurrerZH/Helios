using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Application.DossierSteps;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.Project.Tests.DossierSteps;

/// <summary>Angemeldeter Benutzer mit genau den angegebenen Berechtigungen.</summary>
internal sealed class StepTestUser(params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id => null;

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Darf Dossiers lesen und bearbeiten.</summary>
    public static StepTestUser Editor() => new(DossierPermissions.View, DossierPermissions.Edit);

    /// <summary>Darf Dossiers nur lesen.</summary>
    public static StepTestUser Reader() => new(DossierPermissions.View);

    /// <summary>Angemeldet, ohne Recht auf die Maske.</summary>
    public static StepTestUser Nobody() => new();
}

/// <summary>Uhr mit fester Zeit.</summary>
internal sealed class StepTestClock : IDateTimeProvider
{
    public static readonly DateTimeOffset Now = new(2026, 11, 25, 8, 15, 0, TimeSpan.Zero);

    public DateTimeOffset UtcNow => Now;

    public DateOnly Today => DateOnly.FromDateTime(Now.UtcDateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => Now;
}

/// <summary>Schritte im Arbeitsspeicher; gelöschte bleiben wie in der Datenbank als Zeile erhalten.</summary>
internal sealed class InMemoryDossierStepRepository : IDossierStepRepository
{
    private readonly List<DossierStep> _items = [];

    /// <summary>Alle Schritte, auch die gelöschten.</summary>
    public IReadOnlyList<DossierStep> All => _items;

    /// <summary>Die nicht gelöschten Schritte.</summary>
    public IReadOnlyList<DossierStep> Live => _items.Where(step => !step.IsDeleted).ToList();

    public int Updates { get; private set; }

    public void Seed(params DossierStep[] steps) => _items.AddRange(steps);

    public Task<DossierStep?> GetByIdAsync(DossierStepId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(step => step.Id == id && !step.IsDeleted));

    public Task<bool> ExistsAsync(DossierStepId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(step => step.Id == id && !step.IsDeleted));

    public Task AddAsync(DossierStep entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(DossierStep entity) => Updates++;

    public void Remove(DossierStep entity) => entity.MarkDeleted(StepTestClock.Now, "anna");

    public Task<IReadOnlyList<DossierStep>> ListAsync(
        DossierId dossierId,
        DossierOrderId? dossierOrderId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DossierStep>>(_items
            .Where(step => !step.IsDeleted && step.DossierId == dossierId && step.DossierOrderId == dossierOrderId)
            .ToList());

    public Task<IReadOnlyList<DossierStep>> ListByOrderLinksAsync(
        IReadOnlyCollection<DossierOrderId> dossierOrderIds,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DossierStep>>(_items
            .Where(step => !step.IsDeleted && step.DossierOrderId is { } link && dossierOrderIds.Contains(link))
            .ToList());
}

/// <summary>Projektchecklisten im Arbeitsspeicher; gelöschte bleiben lesbar.</summary>
internal sealed class StepTestChecklists : IProjectChecklistRepository, IDossierChecklistPointReader
{
    private readonly List<ProjectChecklist> _items = [];

    public void Seed(params ProjectChecklist[] checklists) => _items.AddRange(checklists);

    public Task<ProjectChecklist?> GetByIdAsync(ProjectChecklistId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(checklist => checklist.Id == id && !checklist.IsDeleted));

    public Task<bool> ExistsAsync(ProjectChecklistId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(checklist => checklist.Id == id && !checklist.IsDeleted));

    public Task AddAsync(ProjectChecklist entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(ProjectChecklist entity)
    {
    }

    public void Remove(ProjectChecklist entity) => entity.MarkDeleted(StepTestClock.Now, "anna");

    public Task<IReadOnlyList<ProjectChecklist>> ListAsync(bool includeDeleted = false, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ProjectChecklist>>(_items.Where(checklist => includeDeleted || !checklist.IsDeleted).ToList());

    public Task<ProjectChecklist?> FindIncludingDeletedAsync(ProjectChecklistId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(checklist => checklist.Id == id));

    /// <summary>Wie der Leser der Infrastruktur: alle Punkte, auch gelöschte und solche gelöschter Checklisten.</summary>
    public Task<IReadOnlyList<DossierChecklistPoint>> FindAsync(
        IReadOnlyCollection<ProjectChecklistStepId> ids,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DossierChecklistPoint>>(_items
            .SelectMany(checklist => checklist.Steps.Select(point => (checklist, point)))
            .Where(entry => ids.Contains(entry.point.Id))
            .Select(entry => new DossierChecklistPoint(
                entry.point.Id,
                entry.checklist.Id,
                entry.point.SortOrder,
                entry.point.Name,
                entry.point.IsRequired,
                entry.point.IsUserInput,
                entry.point.ContextType,
                entry.point.ReferenceContextType,
                entry.point.TextDocumentId,
                entry.point.IsDeleted))
            .ToList());
}

/// <summary>Verknüpfungen «Auftrag im Dossier», wie sie das Paket «Aufträge im Dossier» liefern wird.</summary>
internal sealed class StepTestOrderLinks : IDossierOrderLinkLookup
{
    private readonly Dictionary<DossierOrderId, DossierOrderLinkInfo> _links = [];

    public void Add(DossierOrderLinkInfo link) => _links[link.Id] = link;

    public Task<DossierOrderLinkInfo?> FindAsync(DossierOrderId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_links.GetValueOrDefault(id));
}

/// <summary>Testdaten.</summary>
internal static class StepSample
{
    public static readonly Guid Department = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid Branch = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly Guid OtherBranch = Guid.Parse("44444444-4444-4444-4444-444444444444");
    public static readonly Guid Quotation = Guid.Parse("10101010-1010-1010-1010-101010101010");
    public static readonly Guid Order = Guid.Parse("15151515-1515-1515-1515-151515151515");

    /// <summary>Ein aktiviertes Dossier der Sparte <see cref="Branch"/>.</summary>
    public static Dossier NewDossier(Guid? quotationId = null, string? quotationNumber = null, Guid? branchId = null) =>
        Dossier.Open(
            DossierId.New(),
            2261104001,
            new DossierHeader(
                Department,
                branchId ?? Branch,
                Guid.Parse("55555555-5555-5555-5555-555555555555"),
                "Muster AG",
                1001,
                "Umzug Muster",
                null,
                null,
                new DateOnly(2026, 11, 14),
                Guid.Parse("66666666-6666-6666-6666-666666666661"),
                Guid.Parse("66666666-6666-6666-6666-666666666662"),
                Guid.Parse("66666666-6666-6666-6666-666666666663"),
                quotationId,
                quotationNumber),
            new DateOnly(2026, 11, 20));

    /// <summary>Ein Punkt mit fester Id.</summary>
    public static ProjectChecklistStepData Point(
        ProjectChecklistStepId id,
        int sortOrder,
        string name,
        bool required = false,
        bool userInput = false,
        int contextType = 0,
        int referenceContextType = 0,
        Guid? textDocumentId = null) =>
        new(id, sortOrder, name, ContextType: contextType, ReferenceContextType: referenceContextType,
            IsUserInput: userInput, IsRequired: required, TextDocumentId: textDocumentId);

    /// <summary>Eine Checkliste mit den gegebenen Punkten.</summary>
    public static ProjectChecklist Checklist(string name, bool isProject = true, Guid? branchId = null, params ProjectChecklistStepData[] points) =>
        ProjectChecklist.Create(
            ProjectChecklistId.New(),
            new ProjectChecklistSettings(name, Department, branchId ?? Branch, isProject),
            points);
}

/// <summary>Alles, was die Handler brauchen, im Arbeitsspeicher.</summary>
internal sealed class StepTestWorld
{
    private readonly List<Dossier> _dossiers = [];

    public StepTestWorld()
    {
        Dossiers = Substitute.For<IDossierRepository>();
        Dossiers.GetByIdAsync(Arg.Any<DossierId>(), Arg.Any<CancellationToken>())
            .Returns(call => _dossiers.FirstOrDefault(dossier => dossier.Id == call.Arg<DossierId>()));
        Service = new DossierStepService(Steps, Checklists);
    }

    public IDossierRepository Dossiers { get; }

    public InMemoryDossierStepRepository Steps { get; } = new();

    public StepTestChecklists Checklists { get; } = new();

    public StepTestOrderLinks OrderLinks { get; } = new();

    public StepTestClock Clock { get; } = new();

    public DossierStepService Service { get; }

    public Dossier Add(Dossier dossier)
    {
        _dossiers.Add(dossier);
        return dossier;
    }

    public ProjectChecklist Add(ProjectChecklist checklist)
    {
        Checklists.Seed(checklist);
        return checklist;
    }

    public AssignDossierChecklistHandler Assign(ICurrentUser? user = null) =>
        new(Dossiers, Checklists, Service, user ?? StepTestUser.Editor());

    public SetDossierStepDoneHandler Done(ICurrentUser? user = null) =>
        new(Dossiers, Steps, Checklists, user ?? StepTestUser.Editor(), Clock);

    public SetDossierStepNotNeededHandler NotNeeded(ICurrentUser? user = null) =>
        new(Dossiers, Steps, user ?? StepTestUser.Editor(), Clock);

    public ListDossierStepsHandler List(ICurrentUser? user = null, IDossierOrderLinkLookup? links = null) =>
        new(Dossiers, Steps, Checklists, Checklists, links ?? OrderLinks, user ?? StepTestUser.Editor());

    /// <summary>Die nicht gelöschten Schritte einer Ebene.</summary>
    public IReadOnlyList<DossierStep> LevelOf(Dossier dossier, DossierOrderId? link = null) =>
        Steps.Live.Where(step => step.DossierId == dossier.Id && step.DossierOrderId == link).ToList();

    /// <summary>Der Schritt zu einem Punkt auf einer Ebene.</summary>
    public DossierStep StepFor(Dossier dossier, ProjectChecklistStepId point, DossierOrderId? link = null) =>
        LevelOf(dossier, link).Single(step => step.ChecklistStepId == point);
}
