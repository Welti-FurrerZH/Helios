using System.Collections.Concurrent;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Application.DossierSteps;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferHandover;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Extensions;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Business;

/// <summary>Was im Ablauf geschieht: Befehle und Abfragen, Speichern je Modul, Konflikte.</summary>
internal sealed class FlowJournal
{
    private readonly List<string> _entries = [];

    public IReadOnlyList<string> Entries => _entries;

    public void Add(string entry) => _entries.Add(entry);

    public void Clear() => _entries.Clear();
}

/// <summary>
/// Innerstes Glied der Befehlsklammer (nach <c>UnitOfWorkBehavior</c> eingetragen): hält Beginn und
/// Ende jedes Befehls und jeder Abfrage fest, beim Beginn dazu die Module mit offenen Änderungen.
/// Das Speichern der Klammer eines Befehls steht deshalb nach seinem Ende.
/// </summary>
internal sealed class JournalBehavior<TRequest, TResponse>(FlowJournal journal, IEnumerable<ModuleStore> stores)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);

        var name = typeof(TRequest).Name;
        var open = stores.Where(store => store.PendingCount > 0).Select(store => store.Name).ToList();
        journal.Add(open.Count == 0 ? $"→ {name}" : $"→ {name} (offen: {string.Join(", ", open)})");
        var response = await next();
        journal.Add(response is IResultBase { IsFailed: true } ? $"← {name}: Fehler" : $"← {name}");
        return response;
    }
}

/// <summary>
/// Der Speicher eines Moduls als Unit of Work, wie ihn <c>UnitOfWorkBehavior</c> nach jedem
/// erfolgreichen Befehl speichert. Was die Attrappen der Repositories anlegen oder ändern, liegt
/// offen, bis gespeichert wird; geprüft wird der gespeicherte Stand (<see cref="Saved"/>).
/// </summary>
/// <remarks>
/// <para>
/// Versionskonflikt wie <c>HeliosDbContext</c>: Die Änderungen, die beim Speichern auf einen
/// Konflikt stossen, werden verworfen, bevor <see cref="ConcurrencyConflictException"/> kommt; ein
/// späteres Speichern im selben Ablauf hat dann nichts mehr zu tun. Mit
/// <see cref="DiscardsOnConflict"/> = <c>false</c> bildet der Speicher den Stand vor dieser
/// Änderung nach: Die veralteten Änderungen bleiben offen und scheitern bei jedem weiteren Speichern.
/// </para>
/// <para>
/// Grenze der Nachbildung: Ein verworfener, im Speicher schon geänderter Datensatz behält im Objekt
/// seine Änderung (die Datenbank liefert in der nächsten Anfrage den alten Stand). Die Tests prüfen
/// deshalb nur, was gespeichert ist.
/// </para>
/// </remarks>
internal sealed class ModuleStore(string name, FlowJournal journal) : IUnitOfWork
{
    private readonly List<object> _pending = [];
    private readonly List<object> _saved = [];
    private readonly HashSet<object> _stale = new(ReferenceEqualityComparer.Instance);
    private int _conflicts;

    /// <summary>Ein nie gespeicherter Datensatz wurde verworfen; die Listen nehmen ihn heraus.</summary>
    public event Action<object>? Discarded;

    public string Name => name;

    public int PendingCount => _pending.Count;

    /// <summary>Alles, was je gespeichert wurde (auch geändert gespeichert), in der Folge des ersten Speicherns.</summary>
    public IReadOnlyList<object> Saved => _saved;

    /// <summary>Wie <c>HeliosDbContext</c> seit der Änderung: veraltete Änderungen nach einem Konflikt verwerfen.</summary>
    public bool DiscardsOnConflict { get; set; } = true;

    /// <summary>Datensätze, die bei einem Speichern mit Änderungen gespeichert wurden, je Speichern.</summary>
    public List<int> SaveSizes { get; } = [];

    public IReadOnlyList<T> SavedOf<T>() => _saved.OfType<T>().ToList();

    public bool IsSaved(object entity) => _saved.Contains(entity, ReferenceEqualityComparer.Instance);

    /// <summary>Das nächste Speichern mit Änderungen trifft auf eine gleichzeitige Änderung.</summary>
    public void FailNextSaveWithConflict() => _conflicts++;

    public void Seed(object entity)
    {
        if (!IsSaved(entity))
        {
            _saved.Add(entity);
        }
    }

    public void Track(object entity)
    {
        if (!_pending.Contains(entity, ReferenceEqualityComparer.Instance))
        {
            _pending.Add(entity);
        }
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        if (_pending.Count == 0)
        {
            return Task.FromResult(0);
        }

        if (_conflicts > 0 || _pending.Any(_stale.Contains))
        {
            _conflicts = Math.Max(0, _conflicts - 1);
            var entityType = _pending[0].GetType().Name;
            foreach (var entity in _pending)
            {
                _stale.Add(entity);
            }

            journal.Add($"Konflikt {name}");
            if (DiscardsOnConflict)
            {
                Discard();
            }

            throw new ConcurrencyConflictException(entityType, "?");
        }

        journal.Add($"speichert {name}");
        foreach (var entity in _pending.Where(entity => !IsSaved(entity)))
        {
            _saved.Add(entity);
        }

        var count = _pending.Count;
        SaveSizes.Add(count);
        _pending.Clear();
        return Task.FromResult(count);
    }

    /// <summary>
    /// Ende einer Anfrage: Der Kontext wird verworfen. Offene Änderungen gehen verloren, und die
    /// nächste Anfrage liest frische Versionen (keine veralteten Datensätze mehr).
    /// </summary>
    public void EndRequest()
    {
        Discard();
        _stale.Clear();
    }

    private void Discard()
    {
        foreach (var entity in _pending.Where(entity => !IsSaved(entity)).ToList())
        {
            Discarded?.Invoke(entity);
        }

        _pending.Clear();
    }
}

/// <summary>Die Datensätze eines Typs in einem <see cref="ModuleStore"/>.</summary>
internal sealed class EntityList<T>
    where T : class
{
    private readonly List<T> _items = [];
    private readonly ModuleStore _store;

    public EntityList(ModuleStore store)
    {
        _store = store;
        store.Discarded += entity =>
        {
            if (entity is T item)
            {
                _items.Remove(item);
            }
        };
    }

    /// <summary>Gespeicherte und in der laufenden Anfrage angelegte Datensätze, auch gelöschte.</summary>
    public IReadOnlyList<T> Items => _items;

    public IReadOnlyList<T> Saved => _items.Where(_store.IsSaved).ToList();

    public void Seed(T item)
    {
        _items.Add(item);
        _store.Seed(item);
    }

    public Task AddAsync(T item)
    {
        _items.Add(item);
        _store.Track(item);
        return Task.CompletedTask;
    }

    public void Update(T item) => _store.Track(item);
}

/// <summary>Benutzer mit genau den angegebenen Rechten; die Rechte lassen sich im Test ändern.</summary>
internal sealed class FlowUser(params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id => new UserId(BusinessSamples.Anna);

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    public void Grant(params string[] permissions) => _permissions.UnionWith(permissions);

    public void Revoke(params string[] permissions) => _permissions.ExceptWith(permissions);

    /// <summary>Recht des Dossiers und des Auftrags (Vertrag M-9) und Leserecht der Offerte (<c>GetOfferSnapshot</c>).</summary>
    public static FlowUser Editor() => new(
        DossierPermissions.View,
        DossierPermissions.Edit,
        DossierPermissions.Delete,
        OrderPermissions.View,
        OrderPermissions.Edit,
        OfferPermissions.View);
}

/// <summary>Hält die Meldungen des Protokolls fest (ohne Inhalte, nur Stufe und Text).</summary>
internal sealed class RecordingLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<(string Category, LogLevel Level, string Message)> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, Entries);

    public void Dispose()
    {
    }

    private sealed class Logger(string category, ConcurrentQueue<(string Category, LogLevel Level, string Message)> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                entries.Enqueue((category, logLevel, formatter(state, exception)));
            }
        }
    }
}

/// <summary>
/// Die drei Module Offerte, Dossier und Auftrag mit ihren echten Handlern und Validatoren, der
/// echten Befehlsklammer (<c>AddSharedApplication</c>) und den echten Adaptern des Hosts
/// (<c>AddHeliosIntegration</c>, P-1 bis P-8). Ersetzt sind nur die Datenzugriffe (Attrappen über
/// <see cref="ModuleStore"/>) und die Ports zu den Stammdaten (Kunde, Bereich, Währung).
/// </summary>
/// <remarks>
/// Die Unit-of-Work-Speicher stehen in der Folge der Registrierung im Host: Auftrag, Dossier,
/// Offerte (<c>Program.cs</c>: <c>AddOrderInfrastructure</c> vor <c>AddProjectInfrastructure</c> vor
/// <c>AddQuotationInfrastructure</c>). Jede Anfrage (<see cref="SendAsync{TResponse}"/>) läuft in
/// einem eigenen Scope wie eine HTTP-Anfrage.
/// </remarks>
internal sealed class BusinessFlowHost : IDisposable
{
    public const long DossierPrefix = 2_261_104;
    public const int DepartmentNumber = 300;

    private readonly ServiceProvider _provider;
    private readonly Dictionary<Guid, IReadOnlyList<OfferPosition>> _offerPositions = [];
    private readonly Dictionary<Guid, OfferTotals> _offerTotals = [];
    private readonly Dictionary<Guid, IReadOnlyList<OfferCarrierDto>> _offerCarriers = [];
    private int _nextOrderSerial;
    private int _checklistLookups;

    public BusinessFlowHost()
    {
        OrderStore = new ModuleStore("Auftrag", Journal);
        ProjectStore = new ModuleStore("Dossier", Journal);
        QuotationStore = new ModuleStore("Offerte", Journal);

        Orders = new EntityList<OrderEntry>(OrderStore);
        OrderTasks = new EntityList<OrderTask>(OrderStore);
        OrderPositions = new EntityList<OrderPosition>(OrderStore);
        OrderAddresses = new EntityList<OrderTaskAddress>(OrderStore);
        OrderCarriers = new EntityList<OrderCarrier>(OrderStore);
        OrderTotalsRows = new EntityList<OrderTotals>(OrderStore);

        Dossiers = new EntityList<Dossier>(ProjectStore);
        DossierOrders = new EntityList<DossierOrder>(ProjectStore);
        DossierSteps = new EntityList<DossierStep>(ProjectStore);

        Offers = new EntityList<Offer>(QuotationStore);
        OfferOrderLinks = new EntityList<OfferOrderLink>(QuotationStore);
        OfferJournal = new EntityList<OfferJournalEntry>(QuotationStore);

        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(Logs));
        services.AddSharedApplication(
            typeof(Helios.Modules.Order.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Project.Application.AssemblyMarker).Assembly,
            typeof(Helios.Modules.Quotation.Application.AssemblyMarker).Assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(JournalBehavior<,>));
        services.AddSingleton(Journal);

        // Folge wie im Host: Auftrag, Dossier, Offerte.
        foreach (var store in new[] { OrderStore, ProjectStore, QuotationStore })
        {
            services.AddSingleton(store);
            services.AddSingleton<IUnitOfWork>(store);
        }

        services.AddSingleton<ICurrentUser>(User);
        services.AddSingleton<IDateTimeProvider>(Clock);

        AddOrderData(services);
        AddProjectData(services);
        AddQuotationData(services);

        // Die Adapter des Hosts (P-1 bis P-8) und die Schalter des Rechenkerns.
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());

        // Stammdaten: Attrappen statt der Adapter zu den Modulen Kunden und Finanzen.
        services.Replace(ServiceDescriptor.Singleton(CustomerDirectory()));
        services.Replace(ServiceDescriptor.Singleton(DepartmentDirectory()));
        services.Replace(ServiceDescriptor.Singleton(CurrencyRates()));
        services.Replace(ServiceDescriptor.Singleton(DossierCustomers()));

        // Ohne ValidateOnBuild: Eingetragen sind alle Handler der drei Module, die Attrappen decken aber
        // nur die Dienste der Abläufe dieser Tests ab (die Vollständigkeit prüft BusinessRegistrationTests).
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    public FlowJournal Journal { get; } = new();

    public RecordingLoggerProvider Logs { get; } = new();

    public FlowUser User { get; } = FlowUser.Editor();

    public FixedClock Clock { get; } = new();

    public ModuleStore OrderStore { get; }

    public ModuleStore ProjectStore { get; }

    public ModuleStore QuotationStore { get; }

    public EntityList<OrderEntry> Orders { get; }

    public EntityList<OrderTask> OrderTasks { get; }

    public EntityList<OrderPosition> OrderPositions { get; }

    public EntityList<OrderTaskAddress> OrderAddresses { get; }

    public EntityList<OrderCarrier> OrderCarriers { get; }

    public EntityList<OrderTotals> OrderTotalsRows { get; }

    public EntityList<Dossier> Dossiers { get; }

    public EntityList<DossierOrder> DossierOrders { get; }

    public EntityList<DossierStep> DossierSteps { get; }

    public List<ProjectChecklist> Checklists { get; } = [];

    /// <summary>Wird bei jedem Lesen einer Checkliste mit der laufenden Nummer des Zugriffs aufgerufen.</summary>
    public Action<ProjectChecklist, int>? OnChecklistLookup { get; set; }

    public Dictionary<Guid, DossierCustomerInfo> DossierCustomerInfos { get; } = new()
    {
        [BusinessSamples.DossierCustomer] = new DossierCustomerInfo(BusinessSamples.DossierCustomer, 1042, "Muster AG", IsActive: true, IsBlocked: false, IsDeleted: false),
    };

    public EntityList<Offer> Offers { get; }

    public EntityList<OfferOrderLink> OfferOrderLinks { get; }

    public EntityList<OfferJournalEntry> OfferJournal { get; }

    /// <summary>Gezogene Auftragsnummern.</summary>
    public List<int> DrawnNumbers { get; } = [];

    /// <summary>Kurs, den die Stammdaten heute liefern; absichtlich nicht der Kurs der Offerte (Vertrag 2.7: übernommen, nicht neu gelesen).</summary>
    public decimal TodaysEuroRate { get; set; } = 0.9512m;

    /// <summary>Eine Anfrage wie über die HTTP-API: eigener Scope, danach sind offene Änderungen verworfen.</summary>
    public async Task<TResponse> SendAsync<TResponse>(IRequest<TResponse> request)
    {
        using var scope = _provider.CreateScope();
        try
        {
            return await scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
        }
        finally
        {
            OrderStore.EndRequest();
            ProjectStore.EndRequest();
            QuotationStore.EndRequest();
        }
    }

    /// <summary>Der Dienst, wie ihn der Container einer Anfrage liefert.</summary>
    public T Resolve<T>()
        where T : notnull
    {
        using var scope = _provider.CreateScope();
        return scope.ServiceProvider.GetRequiredService<T>();
    }

    /// <summary>Legt die Offerte samt Positionen, Summen und Verkehrsträgern als gespeichert ab.</summary>
    public void SeedOffer(OfferSample offer, params OfferCarrierDto[] carriers)
    {
        ArgumentNullException.ThrowIfNull(offer);
        Offers.Seed(offer.Offer);
        _offerPositions[offer.Offer.Id.Value] = offer.Positions;
        _offerTotals[offer.Offer.Id.Value] = offer.Totals ?? throw new InvalidOperationException("Die Offerte ist nicht gerechnet.");
        _offerCarriers[offer.Offer.Id.Value] = carriers;
    }

    /// <summary>Ein aktiviertes Dossier des Kunden <see cref="BusinessSamples.DossierCustomer"/>, wahlweise mit Offerte.</summary>
    public Dossier SeedDossier(Offer? offer, int serial = 1)
    {
        var dossier = Dossier.Open(
            DossierId.New(),
            DossierNumber.Compose(DossierPrefix, serial),
            new DossierHeader(
                BusinessSamples.Department,
                BusinessSamples.Branch,
                BusinessSamples.DossierCustomer,
                "Muster AG",
                1042,
                "Umzug Muster",
                null,
                null,
                new DateOnly(2026, 11, 20),
                BusinessSamples.Anna,
                BusinessSamples.Vera,
                BusinessSamples.Beat,
                offer?.Id.Value,
                offer?.Number),
            new DateOnly(2026, 11, 20));
        Dossiers.Seed(dossier);
        return dossier;
    }

    /// <summary>Eine Auftrags-Checkliste (ohne «Projekt») mit zwei Punkten.</summary>
    public ProjectChecklist SeedOrderChecklist(string name = "Umzug Auftrag", bool isProject = false, Guid? branchId = null)
    {
        var checklist = ProjectChecklist.Create(
            ProjectChecklistId.New(),
            new ProjectChecklistSettings(name, BusinessSamples.Department, branchId ?? BusinessSamples.Branch, isProject),
            [
                new ProjectChecklistStepData(ProjectChecklistStepId.New(), 10, "Auftrag bestätigen"),
                new ProjectChecklistStepData(ProjectChecklistStepId.New(), 20, "Material bereitstellen"),
            ]);
        Checklists.Add(checklist);
        return checklist;
    }

    public void Dispose()
    {
        _provider.Dispose();
        Logs.Dispose();
    }

    // ---- Auftrag -----------------------------------------------------------------------------

    private void AddOrderData(ServiceCollection services)
    {
        var orders = Substitute.For<IOrderEntryRepository>();
        orders.AddAsync(Arg.Any<OrderEntry>(), Arg.Any<CancellationToken>()).Returns(call => Orders.AddAsync(call.Arg<OrderEntry>()));
        orders.When(repository => repository.Update(Arg.Any<OrderEntry>())).Do(call => Orders.Update(call.Arg<OrderEntry>()));
        orders.GetByIdAsync(Arg.Any<OrderEntryId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Orders.Items.FirstOrDefault(order => order.Id == call.Arg<OrderEntryId>() && !order.IsDeleted)));
        orders.ListByDossierAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<OrderEntry>>(
                Orders.Items.Where(order => order.DossierId == call.Arg<Guid>() && !order.IsDeleted).OrderBy(order => order.Number).ToList()));
        orders.ListByQuotationAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<OrderEntry>>(
                Orders.Items.Where(order => order.QuotationId == call.Arg<Guid>() && !order.IsDeleted).OrderBy(order => order.Number).ToList()));
        orders.ListQuotationLinksAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<OrderQuotationLink>>(
                Orders.Saved
                    .Where(order => order.QuotationId is not null)
                    .Select(order => new OrderQuotationLink(order.Id, order.QuotationId!.Value, order.IsDeleted, null))
                    .ToList()));
        services.AddSingleton(orders);

        var tasks = Substitute.For<IOrderTaskRepository>();
        tasks.AddAsync(Arg.Any<OrderTask>(), Arg.Any<CancellationToken>()).Returns(call => OrderTasks.AddAsync(call.Arg<OrderTask>()));
        tasks.CountByOrdersAsync(Arg.Any<IReadOnlyCollection<OrderEntryId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyDictionary<OrderEntryId, int>>(
                OrderTasks.Items
                    .Where(task => call.Arg<IReadOnlyCollection<OrderEntryId>>().Contains(task.OrderId))
                    .GroupBy(task => task.OrderId)
                    .ToDictionary(group => group.Key, group => group.Count())));
        services.AddSingleton(tasks);

        var positions = Substitute.For<IOrderPositionRepository>();
        positions.AddAsync(Arg.Any<OrderPosition>(), Arg.Any<CancellationToken>()).Returns(call => OrderPositions.AddAsync(call.Arg<OrderPosition>()));
        services.AddSingleton(positions);

        var addresses = Substitute.For<IOrderTaskAddressRepository>();
        addresses.AddAsync(Arg.Any<OrderTaskAddress>(), Arg.Any<CancellationToken>()).Returns(call => OrderAddresses.AddAsync(call.Arg<OrderTaskAddress>()));
        services.AddSingleton(addresses);

        var carriers = Substitute.For<IOrderCarrierRepository>();
        carriers.AddAsync(Arg.Any<OrderCarrier>(), Arg.Any<CancellationToken>()).Returns(call => OrderCarriers.AddAsync(call.Arg<OrderCarrier>()));
        services.AddSingleton(carriers);

        var totals = Substitute.For<IOrderTotalsRepository>();
        totals.AddAsync(Arg.Any<OrderTotals>(), Arg.Any<CancellationToken>()).Returns(call => OrderTotalsRows.AddAsync(call.Arg<OrderTotals>()));
        services.AddSingleton(totals);

        var numbers = Substitute.For<IOrderNumberAllocator>();
        numbers.NextAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var number = (call.Arg<int>() * 100_000) + Interlocked.Increment(ref _nextOrderSerial);
            DrawnNumbers.Add(number);
            return Task.FromResult(number);
        });
        services.AddSingleton(numbers);
    }

    private static ICustomerDirectory CustomerDirectory()
    {
        var customers = Substitute.For<ICustomerDirectory>();
        customers.IsAvailable.Returns(true);
        customers.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => Task.FromResult<CustomerReference?>(
            new CustomerReference(call.Arg<Guid>(), 1042, "Muster AG", BusinessSamples.OfferAddress, null, null, 30, IsBlocked: false, IsActive: true)));
        return customers;
    }

    private static IDepartmentDirectory DepartmentDirectory()
    {
        var departments = Substitute.For<IDepartmentDirectory>();
        departments.IsAvailable.Returns(true);
        departments.GetAsync(BusinessSamples.Department, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<DepartmentReference?>(new DepartmentReference(BusinessSamples.Department, DepartmentNumber, "ZH", false)));
        return departments;
    }

    private ICurrencyRates CurrencyRates()
    {
        var rates = Substitute.For<ICurrencyRates>();
        rates.IsAvailable.Returns(true);
        rates.GetBaseCurrencyAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new BaseCurrency(BusinessSamples.HomeCurrency, BaseCurrency.ChfIsoCode)));
        rates.GetRateAsync(Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(new CurrencyRate(call.Arg<Guid>(), "EUR", TodaysEuroRate, HasValidPeriod: true)));
        return rates;
    }

    // ---- Dossier -----------------------------------------------------------------------------

    private void AddProjectData(ServiceCollection services)
    {
        var dossiers = Substitute.For<IDossierRepository>();
        dossiers.GetByIdAsync(Arg.Any<DossierId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Dossiers.Items.FirstOrDefault(dossier => dossier.Id == call.Arg<DossierId>() && !dossier.IsDeleted)));
        dossiers.FindIncludingDeletedAsync(Arg.Any<DossierId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Dossiers.Items.FirstOrDefault(dossier => dossier.Id == call.Arg<DossierId>())));
        dossiers.ListByIdsAsync(Arg.Any<IReadOnlyCollection<DossierId>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Dossier>>(
                Dossiers.Items
                    .Where(dossier => call.Arg<IReadOnlyCollection<DossierId>>().Contains(dossier.Id) && (call.Arg<bool>() || !dossier.IsDeleted))
                    .ToList()));
        dossiers.When(repository => repository.Update(Arg.Any<Dossier>())).Do(call => Dossiers.Update(call.Arg<Dossier>()));
        services.AddSingleton(dossiers);

        var links = Substitute.For<IDossierOrderRepository>();
        links.AddAsync(Arg.Any<DossierOrder>(), Arg.Any<CancellationToken>()).Returns(call => DossierOrders.AddAsync(call.Arg<DossierOrder>()));
        links.When(repository => repository.Update(Arg.Any<DossierOrder>())).Do(call => DossierOrders.Update(call.Arg<DossierOrder>()));
        links.FindByOrderAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(DossierOrders.Items.FirstOrDefault(link => link.OrderId == call.Arg<Guid>() && !link.IsDeleted)));
        links.ListByDossierAsync(Arg.Any<DossierId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<DossierOrder>>(
                DossierOrders.Items.Where(link => link.DossierId == call.Arg<DossierId>() && !link.IsDeleted).ToList()));
        links.ListByOrdersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<DossierOrder>>(
                DossierOrders.Items
                    .Where(link => link.OrderId is { } orderId && call.Arg<IReadOnlyCollection<Guid>>().Contains(orderId) && !link.IsDeleted)
                    .ToList()));
        services.AddSingleton(links);

        var checklists = Substitute.For<IProjectChecklistRepository>();
        checklists.FindIncludingDeletedAsync(Arg.Any<ProjectChecklistId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(LookUpChecklist(call.Arg<ProjectChecklistId>())));
        checklists.GetByIdAsync(Arg.Any<ProjectChecklistId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(LookUpChecklist(call.Arg<ProjectChecklistId>()) is { IsDeleted: false } live ? live : null));
        services.AddSingleton(checklists);

        var steps = Substitute.For<IDossierStepRepository>();
        steps.AddAsync(Arg.Any<DossierStep>(), Arg.Any<CancellationToken>()).Returns(call => DossierSteps.AddAsync(call.Arg<DossierStep>()));
        steps.When(repository => repository.Update(Arg.Any<DossierStep>())).Do(call => DossierSteps.Update(call.Arg<DossierStep>()));
        steps.When(repository => repository.Remove(Arg.Any<DossierStep>())).Do(call =>
        {
            call.Arg<DossierStep>().MarkDeleted(Clock.UtcNow, "anna");
            DossierSteps.Update(call.Arg<DossierStep>());
        });
        steps.ListAsync(Arg.Any<DossierId>(), Arg.Any<DossierOrderId?>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<DossierStep>>(
                DossierSteps.Items
                    .Where(step => step.DossierId == call.Arg<DossierId>() && step.DossierOrderId == call.ArgAt<DossierOrderId?>(1) && !step.IsDeleted)
                    .ToList()));
        steps.ListByOrderLinksAsync(Arg.Any<IReadOnlyCollection<DossierOrderId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<DossierStep>>(
                DossierSteps.Items
                    .Where(step => step.DossierOrderId is { } link && call.Arg<IReadOnlyCollection<DossierOrderId>>().Contains(link) && !step.IsDeleted)
                    .ToList()));
        services.AddSingleton(steps);
        services.AddScoped<IDossierStepService, DossierStepService>();

        var checklistNames = Substitute.For<IDossierOrderChecklistReader>();
        checklistNames.FindAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<DossierOrderChecklistInfo>>(
                Checklists
                    .Where(checklist => call.Arg<IReadOnlyCollection<Guid>>().Contains(checklist.Id.Value))
                    .Select(checklist => new DossierOrderChecklistInfo(checklist.Id.Value, checklist.Name, checklist.IsDeleted))
                    .ToList()));
        services.AddSingleton(checklistNames);
    }

    private ProjectChecklist? LookUpChecklist(ProjectChecklistId id)
    {
        var checklist = Checklists.FirstOrDefault(candidate => candidate.Id == id);
        if (checklist is not null)
        {
            OnChecklistLookup?.Invoke(checklist, Interlocked.Increment(ref _checklistLookups));
        }

        return checklist;
    }

    private IDossierCustomerReader DossierCustomers()
    {
        var customers = Substitute.For<IDossierCustomerReader>();
        customers.IsAvailable.Returns(true);
        customers.FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(DossierCustomerInfos.GetValueOrDefault(call.Arg<Guid>())));
        customers.FindManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<DossierCustomerInfo>>(
                call.Arg<IReadOnlyCollection<Guid>>().Distinct().Where(DossierCustomerInfos.ContainsKey).Select(id => DossierCustomerInfos[id]).ToList()));
        return customers;
    }

    // ---- Offerte -----------------------------------------------------------------------------

    private void AddQuotationData(ServiceCollection services)
    {
        var offers = Substitute.For<IOfferRepository>();
        offers.GetWithStagesAsync(Arg.Any<OfferId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Offers.Items.FirstOrDefault(offer => offer.Id == call.Arg<OfferId>() && !offer.IsDeleted)));
        offers.GetByIdAsync(Arg.Any<OfferId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Offers.Items.FirstOrDefault(offer => offer.Id == call.Arg<OfferId>() && !offer.IsDeleted)));
        offers.When(repository => repository.Update(Arg.Any<Offer>())).Do(call => Offers.Update(call.Arg<Offer>()));
        services.AddSingleton(offers);

        var positions = Substitute.For<IOfferPositionRepository>();
        positions.ListByOfferAsync(Arg.Any<OfferId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(_offerPositions.GetValueOrDefault(call.Arg<OfferId>().Value) ?? []));
        services.AddSingleton(positions);

        var totals = Substitute.For<IOfferTotalsRepository>();
        totals.GetByIdAsync(Arg.Any<OfferTotalsId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(_offerTotals.GetValueOrDefault(call.Arg<OfferTotalsId>().Value)));
        totals.ListAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<OfferTotals>>(
                call.Arg<IReadOnlyCollection<Guid>>().Where(_offerTotals.ContainsKey).Select(id => _offerTotals[id]).ToList()));
        services.AddSingleton(totals);
        services.AddScoped<IOfferPositionReader, OfferPositionReader>();
        services.AddScoped<IOfferAmountReader, OfferAmountReader>();

        var carriers = Substitute.For<IOfferCarrierReader>();
        carriers.ListAsync(Arg.Any<OfferId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(_offerCarriers.GetValueOrDefault(call.Arg<OfferId>().Value) ?? []));
        services.AddSingleton(carriers);

        var links = Substitute.For<IOfferOrderLinkRepository>();
        links.FindAsync(Arg.Any<OfferId>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(OfferOrderLinks.Items.FirstOrDefault(link =>
                link.OfferId == call.Arg<OfferId>() && link.OrderId == call.Arg<Guid>() && !link.IsDeleted)));
        links.ListByOfferAsync(Arg.Any<OfferId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<OfferOrderLink>>(
                OfferOrderLinks.Items.Where(link => link.OfferId == call.Arg<OfferId>() && !link.IsDeleted).ToList()));
        links.AnyAsync(Arg.Any<OfferId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(OfferOrderLinks.Items.Any(link => link.OfferId == call.Arg<OfferId>() && !link.IsDeleted)));
        links.AddAsync(Arg.Any<OfferOrderLink>(), Arg.Any<CancellationToken>()).Returns(call => OfferOrderLinks.AddAsync(call.Arg<OfferOrderLink>()));
        links.When(repository => repository.Remove(Arg.Any<OfferOrderLink>())).Do(call =>
        {
            call.Arg<OfferOrderLink>().MarkDeleted(Clock.UtcNow, "anna");
            OfferOrderLinks.Update(call.Arg<OfferOrderLink>());
        });
        services.AddSingleton(links);

        var journal = Substitute.For<IOfferJournal>();
        journal.RecordAsync(Arg.Any<OfferId>(), Arg.Any<OfferEventKind>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => OfferJournal.AddAsync(new OfferJournalEntry(call.Arg<OfferId>(), call.Arg<OfferEventKind>(), call.Arg<string>())));
        services.AddSingleton(journal);
    }
}

/// <summary>Ein Eintrag im Journal der Offerte, wie <c>IOfferJournal</c> ihn mit dem Befehl speichert.</summary>
internal sealed record OfferJournalEntry(OfferId OfferId, OfferEventKind Kind, string Details);
