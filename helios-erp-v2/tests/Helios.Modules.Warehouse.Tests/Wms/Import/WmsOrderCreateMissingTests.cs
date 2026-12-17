#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Address.Infrastructure;
using Helios.Modules.Customer.Infrastructure;
using Helios.Modules.Disposition.Infrastructure;
using Helios.Modules.Document.Infrastructure;
using Helios.Modules.Employee.Infrastructure;
using Helios.Modules.Finance.Infrastructure;
using Helios.Modules.Invoice.Infrastructure;
using Helios.Modules.Item.Infrastructure;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Order.Infrastructure;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Project.Infrastructure;
using Helios.Modules.Quotation.Infrastructure;
using Helios.Modules.SystemAdmin.Infrastructure;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using static Helios.Modules.Warehouse.Tests.Wms.Import.WmsImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Wms.Import;

/// <summary>
/// Nachbesserung WU2, Befund 2: <c>wms-orders --create-missing</c> legt WMS-Aufträge ohne ERP-Gegenstück über
/// <c>CreateWarehouseOrder</c> im Monatsdossier an (Entwurf «WMS-Kern» 7.3, WR-55/56). Der Ablauf ohne Datenbank mit
/// einer Ersatz-Anlage; alle Namen und Nummern frei erfunden.
/// </summary>
public sealed class WmsOrderCreateMissingTests : IDisposable
{
    private static readonly WmsClientId ClientId = WmsClientId.From(Id(4));

    private readonly WmsImportTestFiles _files = new();

    public void Dispose() => _files.Dispose();

    [Fact]
    public async Task Fehlender_Auftrag_im_Monatsdossier_angelegt_danach_der_WMS_Teil_und_wiederholbar()
    {
        var paths = Exports();
        var plans = new List<WmsOrderCreatePlan>();
        var requests = new HashSet<Guid>();
        Task<WmsOrderCreateOutcome> Create(WmsOrderCreatePlan plan, CancellationToken _)
        {
            plans.Add(plan);
            var first = requests.Add(plan.RequestId);
            return Task.FromResult(new WmsOrderCreateOutcome(Id(1000), Id(2000), OrderCreated: first, DossierCreated: first, null));
        }

        var (run, report) = NewRun(WmsOrderImport.Command);
        var flow = Flow(run, Client(), [], Create, createMissing: true);

        await flow.RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);

        var order = flow.Created.Single();
        (order.OrderId, order.RequestId, order.LegacyId).Should().Be((Id(1000), (Guid?)WmsImportIds.OrderRequest(Tenant, 10), (int?)10));
        order.Tasks.Select(task => task.TaskId).Should().Equal(Id(2000));
        order.Lines.Select(line => line.LegacyId).Should().Equal(30);
        var plan = plans.Single();
        plan.RequestId.Should().Be(WmsImportIds.OrderRequest(Tenant, 10), "UUID v5 aus «wms-order» und intOrderID");
        plan.Dossier.Should().Be(new WmsMonthDossierPlan(Id(5), Id(6), Id(7), 2023, 3, "Lager Monatsdossier März 2023", Id(31), Id(32), Id(33)));
        (plan.ChecklistId, plan.BranchId).Should().Be(((Guid?)null, Id(7)));
        (plan.Order.Title, plan.Order.OrderDate, plan.Order.CustomerReference, plan.Order.Notes)
            .Should().Be(("Einlagerung", new DateOnly(2023, 2, 10), "R-1", "Bitte melden"));
        (plan.Order.ContactPerson, plan.Order.ContactPhone, plan.Order.ContactMobile, plan.Order.ContactEmail, plan.Order.CostCenter)
            .Should().Be(("Erika Muster", "044 000 00 00", "079 000 00 00", "erika@example.test", "KST 42"), "Kontakt und Kostenstelle wie in XS:Lager");
        plan.Order.Addresses.Should().BeEmpty();
        plan.Order.ServicePositions.Should().BeEmpty();
        var task = plan.Order.Task;
        (task.DateFrom, task.DateTo, task.CustomerTimeFrom, task.CustomerTimeTo).Should().Be((new DateOnly(2023, 3, 5), (DateOnly?)null, (TimeOnly?)new TimeOnly(8, 0), (TimeOnly?)new TimeOnly(10, 0)));
        (task.Volume, task.Packing, task.ShowInScheduling).Should().Be(("3 Paletten", "Folie", true));
        report.Counts[WmsOrderImportFlow.CreatedCount].Should().Be(1);
        report.Counts[WmsOrderImportFlow.DossierCreatedCount].Should().Be(1);
        run.Findings.CountOf(WmsOrderImportFlow.OrderMissing).Should().Be(1, "mit ERP-Verweis entsteht der Auftrag über «orders», nicht hier");
        run.Findings.CountOf(WmsOrderCreatePlanner.DateMissing).Should().Be(1);
        run.Findings.CountOf(WmsOrderCreatePlanner.DateToDropped).Should().Be(1);
        run.Findings.CountOf(WmsOrderCreatePlanner.DepotTimesDropped).Should().Be(1);
        run.Findings.CountOf(WmsOrderCreatePlanner.RemarksDropped).Should().Be(1);
        (report.Imported, report.NotImported).Should().Be((1, 2));

        // Abbruch nach der Anlage, vor dem Speichern des WMS-Teils: derselbe Auftrag über dieselbe RequestId.
        var (retry, retryReport) = NewRun(WmsOrderImport.Command);
        var again = Flow(retry, Client(), [], Create, createMissing: true);
        await again.RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);
        again.Created.Single().OrderId.Should().Be(Id(1000));
        retryReport.Counts[WmsOrderImportFlow.CreatedEarlierCount].Should().Be(1);
        plans.Select(entry => entry.RequestId).Distinct().Should().ContainSingle();

        // Nächster Lauf mit gespeichertem WMS-Teil: nur noch nachführen, nichts anlegen.
        var (third, thirdReport) = NewRun(WmsOrderImport.Command);
        var resync = Flow(third, Client(), new Dictionary<int, WmsOrder> { [10] = order }, Create, createMissing: true);
        await resync.RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);
        plans.Should().HaveCount(2);
        resync.Created.Should().BeEmpty();
        thirdReport.Unchanged.Should().Be(1);
    }

    [Fact]
    public async Task Probelauf_legt_nichts_an_und_zaehlt()
    {
        var paths = Exports();
        var (run, report) = NewRun(WmsOrderImport.Command, dryRun: true);
        var flow = Flow(run, Client(), [], (_, _) => throw new InvalidOperationException("Im Probelauf wird nichts angelegt."), createMissing: true);

        await flow.RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);

        report.Counts[WmsOrderImportFlow.WouldCreateCount].Should().Be(1);
        report.Counts[WmsOrderImportFlow.DossierMonthsCount].Should().Be(1);
        report.Counts.Should().NotContainKey(WmsOrderImportFlow.CreatedCount);
        flow.Created.Single().Lines.Should().ContainSingle("die Zeilen werden im Probelauf mitgezählt");
        flow.Planned.Should().ContainKey(10);
    }

    [Fact]
    public async Task Ohne_Schalter_ohne_Zustaendige_oder_abgelehnt_nicht_uebernommen()
    {
        var paths = Exports();
        var (plain, plainReport) = NewRun(WmsOrderImport.Command);
        var withoutSwitch = Flow(plain, Client(), [], (_, _) => throw new InvalidOperationException("ohne Schalter"), createMissing: false);
        await withoutSwitch.RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);
        plain.Findings.CountOf(WmsOrderImportFlow.WithoutCounterpart).Should().Be(2);
        plainReport.Imported.Should().Be(0);

        var (missing, _) = NewRun(WmsOrderImport.Command);
        var noResponsibles = WmsClient.Create(ClientId, new WmsClientData(4711, "KD", "Kunde AG", Id(5), Id(6), Id(7), null, null, null, null, "lager@example.test", WmsClientTexts.Empty, "ZH", null, string.Empty), legacyId: 4);
        var withoutResponsibles = Flow(missing, noResponsibles, [], (_, _) => throw new InvalidOperationException("ohne Zuständige"), createMissing: true);
        await withoutResponsibles.RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);
        missing.Findings.CountOf(WmsOrderCreatePlanner.ResponsiblesMissing).Should().Be(2);

        const string Rejected = "--create-missing: Auftrag abgelehnt (Der Kunde ist gesperrt.); nicht übernommen (ein späterer Lauf versucht es wieder)";
        var (refused, refusedReport) = NewRun(WmsOrderImport.Command);
        var rejected = Flow(refused, Client(), [], (_, _) => Task.FromResult(WmsOrderCreateOutcome.Failed(Rejected)), createMissing: true);
        await rejected.RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);
        refused.Findings.CountOf(Rejected).Should().Be(1);
        rejected.Created.Should().BeEmpty();
        refusedReport.NotImported.Should().Be(3);
    }

    [Fact]
    public void Vorlage_des_Monatsdossiers_aus_der_Konfiguration()
    {
        WmsOrderCreatePlanner.Template(null).Should().Be("Lager Monatsdossier {0} {1}");
        WmsOrderCreatePlanner.Template(" Lager {0}/{1} ").Should().Be("Lager {0}/{1}");
        var invalid = () => WmsOrderCreatePlanner.Template("Lager {0}");
        invalid.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public async Task Handler_und_Ports_lassen_sich_im_Werkzeug_ohne_Datenbank_bauen()
    {
        const string ConnectionString = "Host=localhost;Database=helios_test;Username=test;Password=test";
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ICurrentUser>(new ImportUser(Tenant));
        services.AddSharedInfrastructure();
        services.AddFinanceInfrastructure(ConnectionString);
        services.AddSystemAdminInfrastructure(ConnectionString);
        services.AddItemInfrastructure(ConnectionString);
        services.AddAddressInfrastructure(ConnectionString);
        services.AddEmployeeInfrastructure(ConnectionString);
        services.AddWarehouseInfrastructure(ConnectionString);
        services.AddDispositionInfrastructure(ConnectionString);
        services.AddInvoiceInfrastructure(ConnectionString);
        services.AddOrderInfrastructure(ConnectionString);
        services.AddProjectInfrastructure(ConnectionString);
        services.AddQuotationInfrastructure(ConnectionString);
        services.AddDocumentInfrastructure(ConnectionString);
        services.AddCustomerInfrastructure(ConnectionString);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var ports = new WmsOrderCreatePorts(sp);
        _ = new WmsOrderCreateSteps(sp);
        var recalculator = ActivatorUtilities.CreateInstance<OrderRecalculator>(sp, ports.CurrencyRates, new PricingOptions());

        ActivatorUtilities.CreateInstance<CreateWarehouseOrderHandler>(sp, ports.Dossiers, ports.Customers, ports.Departments, ports.CurrencyRates, recalculator)
            .Should().NotBeNull();
        ActivatorUtilities.CreateInstance<EnsureWarehouseMonthDossierHandler>(sp, ports.DossierCustomers, ports.DossierBranches, ports.DossierUsers).Should().NotBeNull();
        ActivatorUtilities.CreateInstance<EnsureDossierOrderLinkHandler>(sp, ports.DossierOrders).Should().NotBeNull();
        ActivatorUtilities.CreateInstance<GetDefaultWarehouseOrderChecklistHandler>(sp).Should().NotBeNull();
    }

    private (string Orders, string Tasks, string Details) Exports() =>
    (
        _files.Write(WmsOrderImport.OrderFile,
        [
            With(Row("intOrderID", 10), ("intReferenceOrderID", 0), ("intCompDepID", 4), ("intOrderStatus", 15), ("strOrderTitle", "Einlagerung"),
                ("dtmOrderDate", "2023-02-10T00:00:00"), ("strCustomerOrderNo1", "R-1"), ("strNotes", "Bitte melden"),
                ("strContacPerson1", "Erika Muster"), ("strContacTel1", "044 000 00 00"), ("strContactMobile", "079 000 00 00"),
                ("strContactEMail", "erika@example.test"), ("strContactFax", "KST 42")),
            With(Row("intOrderID", 11), ("intReferenceOrderID", 0), ("intCompDepID", 4), ("intOrderStatus", 15)),
            With(Row("intOrderID", 12), ("intReferenceOrderID", 777), ("intCompDepID", 4), ("intOrderStatus", 15)),
        ]),
        _files.Write(WmsOrderImport.TaskFile,
        [
            With(Row("intOrderTaskID", 20), ("intOrderID", 10), ("intStatus", 15), ("dtmDateFrom", "2023-03-05T00:00:00"), ("dtmDateTo", "2023-03-04T00:00:00"),
                ("dtmTimeFrom", "1900-01-01T08:00:00"), ("dtmTimeTo", "1900-01-01T10:00:00"), ("dtmGrossTimeFrom", "1900-01-01T07:00:00"),
                ("strVolume", "3 Paletten"), ("strPacking", "Folie"), ("strRemarks", "Rampe hinten"), ("IsShowInScheduling", 1)),
        ]),
        _files.Write(WmsOrderImport.DetailFile,
        [
            With(Row("intOrderDID", 30), ("intOrderID", 10), ("intOrderTaskID", 20), ("intItemID", 7), ("decQty", 2), ("intOrderTyp", 1), ("intStatus", 15), ("intGroupType", 1)),
        ])
    );

    private static WmsClient Client() =>
        WmsClient.Create(ClientId, new WmsClientData(4711, "KD", "Kunde AG", Id(5), Id(6), Id(7), Id(31), Id(32), Id(33), null, "lager@example.test", WmsClientTexts.Empty, "ZH", null, string.Empty), legacyId: 4);

    private static WmsOrderImportFlow Flow(
        OrderImportRun run,
        WmsClient client,
        Dictionary<int, WmsOrder> existing,
        Func<WmsOrderCreatePlan, CancellationToken, Task<WmsOrderCreateOutcome>> create,
        bool createMissing) =>
        new()
        {
            Run = run,
            Options = WmsImportOptions.Default with { CreateMissing = createMissing },
            Clients = new Dictionary<int, WmsClient> { [4] = client },
            OrdersAsync = (_, _) => Task.FromResult<IReadOnlyDictionary<int, OrderTarget>>(new Dictionary<int, OrderTarget>()),
            TasksAsync = (_, _) => Task.FromResult<IReadOnlyDictionary<int, OrderTaskTarget>>(new Dictionary<int, OrderTaskTarget>()),
            PositionsAsync = (_, _) => Task.FromResult<IReadOnlyDictionary<int, Guid>>(new Dictionary<int, Guid>()),
            Items = new Dictionary<int, WmsItemId> { [7] = WmsItemId.From(Id(70)) },
            Users = new WmsUserMatcher([]),
            Existing = existing,
            UsedOrders = [.. existing.Values.Select(order => order.OrderId)],
            UsedTasks = [.. existing.Values.SelectMany(order => order.Tasks).Select(task => task.TaskId)],
            Keys = new[] { WmsLegacyEntities.Order, WmsLegacyEntities.Task, WmsLegacyEntities.Position }
                .ToDictionary(entity => entity, entity => new WmsKeyBook(entity, new Dictionary<int, Guid>())),
            Persist = (_, _) => run.DryRun ? throw new InvalidOperationException("Im Probelauf wird nichts gespeichert.") : Task.CompletedTask,
            LinkAsync = (_, _, ids, _) => Task.FromResult(ids.Count),
            CreateMissingAsync = create,
        };
}
#endif
