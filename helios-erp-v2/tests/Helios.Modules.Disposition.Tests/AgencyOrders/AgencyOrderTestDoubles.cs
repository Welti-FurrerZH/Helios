using System.Globalization;
using FluentResults;
using Helios.Modules.Disposition.Application.AgencyOrders;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Application.Printing.Ports;
using Helios.Modules.Disposition.Domain.AgencyOrders;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Disposition.Tests.AgencyOrders;

/// <summary>Benutzer der Tests: mit Id (für den Sachbearbeiter) und genau den angegebenen Berechtigungen.</summary>
internal sealed class AgencyTestUser(params string[] permissions) : ICurrentUser
{
    public static readonly Guid UserGuid = Guid.Parse("d5000000-0000-4000-8000-0000000000a1");

    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id => UserId.From(UserGuid);

    public string? UserName => "dora";

    public TenantId? TenantId => null;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    /// <summary>Darf alles, auch andere Bereiche.</summary>
    public static AgencyTestUser Administrator() =>
        new(DispositionPermissions.AgencyOrdersView, DispositionPermissions.AgencyOrdersEdit, DispositionPermissions.Administrator);

    /// <summary>Disponent mit Lese- und Änderungsrecht, kein Administrator.</summary>
    public static AgencyTestUser Dispatcher() =>
        new(DispositionPermissions.AgencyOrdersView, DispositionPermissions.AgencyOrdersEdit);
}

/// <summary>Feste Uhr: 26.11.2026 14:05 Schweizer Zeit (UTC+1).</summary>
internal sealed class AgencyTestClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow => new(2026, 11, 26, 13, 5, 0, TimeSpan.Zero);

    public DateOnly Today => new(2026, 11, 26);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => new(2026, 11, 26, 14, 5, 0, TimeSpan.FromHours(1));
}

/// <summary>Bestellungen im Speicher.</summary>
internal sealed class FakeAgencyOrderRepository : IAgencyOrderRepository
{
    public List<AgencyOrder> Orders { get; } = [];

    public int Updates { get; private set; }

    public Task<AgencyOrder?> FindAsync(Guid agencyId, DateOnly date, Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Orders.FirstOrDefault(order => order.AgencyId == agencyId && order.Date == date && order.DepartmentId == departmentId));

    public Task<IReadOnlyList<AgencyOrder>> ListByDayAsync(DateOnly date, Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AgencyOrder>>(Orders.Where(order => order.Date == date && order.DepartmentId == departmentId).ToList());

    public Task AddAsync(AgencyOrder order, CancellationToken cancellationToken)
    {
        Orders.Add(order);
        return Task.CompletedTask;
    }

    public void Update(AgencyOrder order) => Updates++;
}

/// <summary>Port zum Auftrag: feste Zuteilungen; merkt sich Papiere und Nachmeldungen.</summary>
internal sealed class FakeAgencyAssignments : IDispositionAgencyAssignments
{
    public List<DispoAgencyAssignment> Assignments { get; } = [];

    public List<(Guid OrderId, Guid TaskId, DispoPaperKind Kind)> BuiltPapers { get; } = [];

    public List<(IReadOnlyCollection<Guid> AssignmentIds, Guid? AgencyOrderId)> Links { get; } = [];

    /// <summary>Papiere dieser Art scheitern (Port nicht angeschlossen).</summary>
    public DispoPaperKind? FailingPaperKind { get; set; }

    public bool LinkFails { get; set; }

    /// <summary>Läuft vor jedem Papier: prüft, dass noch keine eigenen Änderungen offen sind (S-1).</summary>
    public Action? BeforePaper { get; set; }

    public bool IsAvailable => true;

    public Task<Result<IReadOnlyList<DispoAgencyAssignment>>> ListAsync(DateOnly from, DateOnly to, Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<DispoAgencyAssignment>>(Assignments));

    public Task<Result> LinkAsync(IReadOnlyCollection<Guid> assignmentIds, Guid? agencyOrderId, CancellationToken cancellationToken)
    {
        Links.Add((assignmentIds, agencyOrderId));
        return Task.FromResult(LinkFails ? Result.Fail("Verknüpfen gescheitert") : Result.Ok());
    }

    public Task<Result<DispoPaper>> BuildPaperAsync(Guid orderId, Guid taskId, DispoPaperKind kind, CancellationToken cancellationToken)
    {
        BeforePaper?.Invoke();
        BuiltPapers.Add((orderId, taskId, kind));
        return Task.FromResult(kind == FailingPaperKind
            ? Result.Fail<DispoPaper>(IntegrationErrors.Unavailable(UnavailableDispositionAgencyAssignments.PortName))
            : Result.Ok(new DispoPaper([1, 2, 3], $"{kind}-{taskId:N}.pdf")));
    }
}

/// <summary>Port zu den Mitarbeitern: Agenturen, ihre Ressourcen und Funktionen.</summary>
internal sealed class FakeAgencyDirectory : IDispositionResourceDirectory
{
    public List<DispoAgency> Agencies { get; } = [];

    public List<DispoAgencyContact> Contacts { get; } = [];

    public List<DispoAgencyResource> Resources { get; } = [];

    public List<DispoFunction> Functions { get; } = [];

    public bool IsAvailable => true;

    public Task<IReadOnlyList<DispoStaff>> ListStaffAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoStaff>>([]);

    public Task<IReadOnlyList<DispoVehicle>> ListVehiclesAsync(IReadOnlyCollection<Guid> departmentIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoVehicle>>([]);

    public Task<IReadOnlyList<DispoAgencyResource>> ListAgencyResourcesAsync(Guid departmentId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoAgencyResource>>(Resources.Where(resource => resource.DepartmentId == departmentId).ToList());

    public Task<IReadOnlyList<DispoAbsence>> ListAbsencesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoAbsence>>([]);

    public Task<IReadOnlyList<DispoFunction>> ListFunctionsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoFunction>>(Functions);

    public Task<IReadOnlyList<DispoAgency>> ListAgenciesAsync(Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoAgency>>(Agencies);

    public Task<DispoAgencyContact?> GetAgencyContactAsync(Guid agencyId, CancellationToken cancellationToken) =>
        Task.FromResult(Contacts.FirstOrDefault(contact => contact.Id == agencyId));
}

/// <summary>Port zu den Namen: Benutzer, Bereiche und Dossiers.</summary>
internal sealed class FakeAgencyNames : IDispositionNames
{
    public List<DispoUser> Users { get; } = [];

    public List<DispoDepartment> Departments { get; } = [];

    public List<DispoDossier> Dossiers { get; } = [];

    public bool IsAvailable => true;

    public Task<IReadOnlyList<DispoCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoCustomer>>([]);

    public Task<IReadOnlyList<DispoAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoAddress>>([]);

    public Task<IReadOnlyList<DispoDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoDossier>>(Dossiers.Where(dossier => ids.Contains(dossier.Id)).ToList());

    public Task<DispoUser?> GetUserAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Users.FirstOrDefault(user => user.Id == userId));

    public Task<IReadOnlyList<DispoDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DispoDepartment>>(Departments);
}

/// <summary>Standortnamen (Port des Pakets D6).</summary>
internal sealed class FakePrintLookups : IDispositionPrintLookups
{
    public Dictionary<Guid, string> Locations { get; } = [];

    public bool IsAvailable => true;

    public Task<IReadOnlyDictionary<int, string>> GetTypeNamesAsync(int typeGroup, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<int, string>>(new Dictionary<int, string>());

    public Task<IReadOnlyDictionary<Guid, string>> GetLocationNamesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(Locations);
}

/// <summary>Hält das Druckdokument fest und liefert ein kleines «PDF».</summary>
internal sealed class FakePdfRenderer : IPdfRenderer
{
    public PrintDocument? Document { get; private set; }

    public bool Fails { get; set; }

    public Task<RenderedPdf> RenderAsync(PrintDocument document, CancellationToken cancellationToken = default)
    {
        if (Fails)
        {
            throw new PrintDocumentException("Zu viele Tabellenzeilen.");
        }

        Document = document;
        return Task.FromResult(new RenderedPdf([37, 80, 68, 70], 1));
    }
}

/// <summary>Hält die Mails fest; auf Wunsch scheitert der Versand.</summary>
internal sealed class FakeMailSender : IMailSender
{
    public List<MailMessage> Sent { get; } = [];

    public string? FailWith { get; set; }

    public Task<Result> SendAsync(MailMessage message, CancellationToken cancellationToken)
    {
        if (FailWith is not null)
        {
            return Task.FromResult(Result.Fail(FailWith));
        }

        Sent.Add(message);
        return Task.FromResult(Result.Ok());
    }
}

/// <summary>Beispieldaten: ein Tag in Zürich mit zwei Agenturen und ihren Ressourcen.</summary>
internal sealed class AgencyScene
{
    public static readonly DateOnly Day = new(2026, 11, 30);
    public static readonly Guid Zurich = Guid.Parse("d5000000-0000-4000-8000-0000000000b1");
    public static readonly Guid Basel = Guid.Parse("d5000000-0000-4000-8000-0000000000b2");
    public static readonly Guid Adecco = Guid.Parse("d5000000-0000-4000-8000-0000000000c1");
    public static readonly Guid Manpower = Guid.Parse("d5000000-0000-4000-8000-0000000000c2");
    public static readonly Guid Dossier = Guid.Parse("d5000000-0000-4000-8000-0000000000d1");
    public static readonly Guid Packer = Guid.Parse("d5000000-0000-4000-8000-0000000000e1");
    public static readonly Guid Depot = Guid.Parse("d5000000-0000-4000-8000-0000000000e2");

    public FakeAgencyOrderRepository Orders { get; } = new();

    public FakeAgencyAssignments Assignments { get; } = new();

    public FakeAgencyDirectory Directory { get; } = new();

    public FakeAgencyNames Names { get; } = new();

    public FakePrintLookups Lookups { get; } = new();

    public FakePdfRenderer Renderer { get; } = new();

    public FakeMailSender Mail { get; } = new();

    public AgencyTestClock Clock { get; } = new();

    public UnavailableAgencyOrderPrintLayoutSource Layouts { get; } = new();

    public AgencyOrderDayLoader Loader => new(Assignments, Directory);

    public AgencyOrderPdfBuilder PdfBuilder(ICurrentUser user) => new(Names, Directory, Lookups, Layouts, Renderer, user);

    /// <summary>Zwei Agenturen (Adecco mit Empfänger, Manpower ohne), Benutzer «Dora Disponentin» im Bereich Zürich.</summary>
    public static AgencyScene Create()
    {
        var scene = new AgencyScene();
        scene.Directory.Agencies.Add(new DispoAgency(Adecco, "Adecco", Zurich, true, "16:00", true));
        scene.Directory.Agencies.Add(new DispoAgency(Manpower, "Manpower", Zurich, true, null, false));
        scene.Directory.Contacts.Add(new DispoAgencyContact(
            Adecco, "Adecco", "Hans Muster", ["Adecco", "Hans Muster", "Bahnhofstrasse 1", "8001 Zürich"], null, "044 000 00 00", string.Empty,
            ["dispo@adecco.example"], "Guten Tag\nBitte die Bestellung bestätigen.\nFreundliche Grüsse\n[[Sachbearbeiter]]", "16:00", true, Zurich));
        scene.Directory.Contacts.Add(new DispoAgencyContact(
            Manpower, "Manpower", string.Empty, ["Manpower"], null, string.Empty, string.Empty, [], string.Empty, null, true, Zurich));
        scene.Directory.Functions.Add(new DispoFunction(Packer, "Packer", 1, null, 10, false, true));
        scene.Names.Users.Add(new DispoUser(AgencyTestUser.UserGuid, "Dora Disponentin", Zurich, "044 111 11 11", "dora@welti.example"));
        scene.Names.Departments.Add(new DispoDepartment(Zurich, 300, "Umzug Zürich", true));
        scene.Names.Departments.Add(new DispoDepartment(Basel, 400, "Umzug Basel", true));
        scene.Names.Dossiers.Add(new DispoDossier(Dossier, 1232611001, true));
        scene.Lookups.Locations[Depot] = "Depot Nord";
        return scene;
    }

    /// <summary>Legt eine Agentur-Ressource an und liefert ihre Id.</summary>
    public Guid Resource(Guid agencyId, int number, string name, int kind = DispoResourceKinds.AgencyEmployee, Guid? departmentId = null)
    {
        var id = Guid.NewGuid();
        Directory.Resources.Add(new DispoAgencyResource(
            kind, id, number, name, agencyId, agencyId == Adecco ? "Adecco" : "Manpower", null, false, true, departmentId ?? Zurich,
            [new DispoPeriod(Day.AddDays(-30), Day.AddDays(30))]));
        return id;
    }

    /// <summary>Stellt eine Ressource auf eine Etappe und liefert die Zuteilung.</summary>
    public DispoAgencyAssignment Assign(
        Guid resourceId,
        Guid taskId,
        int orderNumber = 30000012,
        int taskNumber = 1,
        int status = 25,
        int kind = DispoResourceKinds.AgencyEmployee,
        DateOnly? date = null,
        Guid? departmentId = null,
        string? time = "07:00-16:30",
        string remarks = "")
    {
        TimeOnly? from = null;
        TimeOnly? to = null;
        if (time is not null)
        {
            var parts = time.Split('-');
            from = TimeOnly.ParseExact(parts[0], "HH:mm", CultureInfo.InvariantCulture);
            to = TimeOnly.ParseExact(parts[1], "HH:mm", CultureInfo.InvariantCulture);
        }

        var day = date ?? Day;
        var entry = new DispoAgencyAssignment
        {
            Assignment = new DispoAssignment
            {
                Id = Guid.NewGuid(),
                TaskId = taskId,
                ResourceKind = kind,
                ResourceId = resourceId,
                FunctionId = kind == DispoResourceKinds.AgencyEmployee ? Packer : null,
                DateFrom = day,
                DateTo = day,
                DepotTimeFrom = from,
                DepotTimeTo = to,
                IsWish = false,
                IsLeader = false,
                IsScheduled = true,
                ScheduleState = 1,
                IsDeletable = true,
                SmsStatus = 0,
                Version = 1,
                SmsRemarks = remarks,
                LocationId = kind == DispoResourceKinds.AgencyEmployee ? Depot : null,
            },
            OrderId = OrderIdOf(orderNumber),
            OrderNumber = orderNumber,
            OrderTitle = "Umzug Muster",
            TaskId = taskId,
            TaskNumber = taskNumber,
            TaskName = "Umzug",
            TaskDateFrom = day,
            SchedulingDepartmentId = departmentId ?? Zurich,
            Addresses =
            [
                new DispoTaskAddress(2, 2, string.Empty, "Meier", "Anna", "Seeweg 4", "6300", "Zug", null, string.Empty),
                new DispoTaskAddress(1, 1, "Muster AG", "Muster", "Max", "Hauptstrasse 9", "8000", "Zürich", null, "3. Stock"),
            ],
            TaskStatus = status,
            DossierId = Dossier,
        };
        Assignments.Assignments.Add(entry);
        return entry;
    }

    /// <summary>Feste Id je Auftragsnummer, damit Etappen desselben Auftrags denselben Auftrag tragen.</summary>
    public static Guid OrderIdOf(int orderNumber) => new(orderNumber, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);
}
