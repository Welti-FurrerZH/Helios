#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Domain.Primitives;
using static Helios.Modules.Warehouse.Tests.Wms.Import.WmsImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Wms.Import;

/// <summary>
/// Nachzug W6, Paket WUP (Abgleich N, K1): <c>wms-orders</c> legt für jeden übernommenen Lagerauftrag die Portaldaten an
/// (sonst ist er im Kundenportal unsichtbar) und führt unberührte bei einem weiteren Lauf nach. Ohne Datenbank; alle
/// Namen, Nummern und Adressen frei erfunden.
/// </summary>
public sealed class WmsOrderPortalDataImportTests : IDisposable
{
    private static readonly WmsClientId ClientId = WmsClientId.From(Id(4));

    private readonly WmsImportTestFiles _files = new();

    public void Dispose() => _files.Dispose();

    [Theory]
    [InlineData("[{\"name\":\"Muster\",\"zip\":\"8000\"}]", "[{\"zip\": \"8000\", \"name\": \"Muster\"}]", true)]
    [InlineData("[{\"name\":\"Muster\"}]", "[{\"name\":\"Beispiel\"}]", false)]
    [InlineData(null, "", true)]
    [InlineData(null, "[]", false)]
    public void Adressen_aus_jsonb_in_anderer_Schreibweise_gelten_als_unveraendert(string? stored, string? fresh, bool expected) =>
        WmsOrderPortalValues.SameJson(stored, fresh).Should().Be(expected, "jsonb ordnet Schlüssel und Leerraum neu");

    [Fact]
    public async Task Neuer_Lagerauftrag_erhaelt_Portaldaten_aus_Kopf_Etappe_1_und_Adressen_der_Etappe_1()
    {
        var paths = Exports(Order(), [TaskRow(20, reference: 200, number: 1, status: 14), TaskRow(21, reference: 201, number: 2, status: 15)],
        [
            Address(1, task: 20, type: 2, sort: 1, name: "Muster AG", company: "12", country: 756, floor: "3. OG", distance: "B7", remarks: "Rampe\r\nlinks"),
            Address(2, task: 20, type: 1, sort: 0, name: "Lager Nord", company: "0"),
            Address(3, task: 20, type: 1, sort: 1, name: "Gelöscht", deleted: true),
            Address(4, task: 21, type: 2, sort: 0, name: "Andere Etappe"),
            Address(5, task: 20, type: 2, sort: 2, name: "Zweite", company: "Beispiel GmbH", country: 999),
        ]);
        var (run, report) = NewRun(WmsOrderImport.Command);
        var persisted = new List<object>();
        var portal = Portal(new Dictionary<Guid, WmsOrderPortalData>());
        var flow = Flow(run, Client(), [], portal, persisted);

        await flow.RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);

        var data = persisted.OfType<WmsOrderPortalData>().Single();
        (data.OrderId, data.TaskId, data.ClientId, data.OrderNumber, data.TaskNumber).Should().Be((Id(1000), Id(2000), ClientId, 30_412_345, 1));
        (data.Title, data.OrderDate, data.CustomerReference, data.CostCenter).Should().Be(("Umzug Lager", new DateOnly(2024, 2, 3), "REF-1", "KST-7"));
        (data.ContactPerson, data.ContactPhone, data.ContactMobile, data.ContactEmail).Should().Be(("Erika Beispiel", "044 000 00 00", "079 000 00 00", "erika@example.test"));
        (data.ExecutionDate, data.ExecutionTime).Should().Be(((DateOnly?)new DateOnly(2024, 3, 1), (TimeOnly?)new TimeOnly(8, 30)));
        data.Description.Should().Be("Zeile 1\nZeile 2", "ohne CR wie usp_WEBAPI_ORDE_GetOrder.sql:306");
        data.Remarks.Should().Be("Bitte läuten\nHinten", "der Umfang ohne den Titel und ohne CR");
        data.RequestedStatus.Should().Be(WmsPortalOrderStatuses.Reservation, "die Etappe hat den Status 14");
        var addresses = data.Addresses();
        addresses.Select(address => (address.Kind, address.SortOrder, address.Name)).Should().Equal((1, 0, "Lager Nord"), (2, 1, "Muster AG"), (2, 2, "Zweite"));
        var first = addresses[1];
        (first.BuildingNumber, first.AddressLine3, first.BuildingCode, first.CountryId, first.Remarks).Should().Be(((int?)12, "3. OG", "B7", (Guid?)Id(756), "Rampe\nlinks"));
        addresses[0].BuildingNumber.Should().BeNull("das Portal schrieb 0 für «keine Gebäude-Nr.»");
        (addresses[2].BuildingNumber, addresses[2].CountryId).Should().Be(((int?)null, (Guid?)null));
        (data.Names1, data.Names2).Should().Be(("Lager Nord", "Muster AG / Zweite"));
        data.TenantId.Should().Be(Tenant);
        data.ModifiedBy.Should().StartWith("altsystem:", "so erkennt ein späterer Lauf die Zeile als unberührt");
        report.Counts[WmsOrderPortalStep.CreatedCount].Should().Be(1);
        report.Counts[WmsOrderPortalStep.OtherTasksCount].Should().Be(1);
        report.Counts[WmsOrderPortalValues.CompanyTextCount].Should().Be(1);
        report.Counts[WmsOrderPortalValues.CountryMissingCount].Should().Be(1);
    }

    [Fact]
    public async Task Zweiter_Lauf_fuehrt_unberuehrte_Portaldaten_nach_und_laesst_im_Portal_geaenderte()
    {
        var first = Exports(Order(), [TaskRow(20, reference: 200, number: 1, status: 14)], [Address(1, task: 20, type: 1, sort: 0, name: "Lager Nord")]);
        var (run, _) = NewRun(WmsOrderImport.Command);
        var persisted = new List<object>();
        var flow = Flow(run, Client(), [], Portal(new Dictionary<Guid, WmsOrderPortalData>()), persisted);
        await flow.RunAsync(first.Orders, first.Tasks, first.Details, null, null, CancellationToken.None);
        var order = flow.Created.Single();
        var data = persisted.OfType<WmsOrderPortalData>().Single();
        var stored = new Dictionary<Guid, WmsOrderPortalData> { [Id(1000)] = data };

        // Im Altsystem geändert: Titel, Status 15 und eine weitere Adresse.
        var changed = Exports(
            With(Order(), ("strOrderTitle", "Umzug Lager neu")),
            [TaskRow(20, reference: 200, number: 1, status: 15)],
            [Address(1, task: 20, type: 1, sort: 0, name: "Lager Nord"), Address(2, task: 20, type: 2, sort: 0, name: "Ziel AG")],
            "zweiter-");
        var (second, secondReport) = NewRun(WmsOrderImport.Command);
        persisted.Clear();
        await Flow(second, Client(), new Dictionary<int, WmsOrder> { [10] = order }, Portal(stored), persisted)
            .RunAsync(changed.Orders, changed.Tasks, changed.Details, null, null, CancellationToken.None);

        persisted.OfType<WmsOrderPortalData>().Should().BeEmpty("die Zeile besteht schon; kein Doppel");
        (data.Title, data.RequestedStatus, data.Names2).Should().Be(("Umzug Lager neu", WmsPortalOrderStatuses.Entered, "Ziel AG"));
        secondReport.Counts[WmsOrderPortalStep.UpdatedCount].Should().Be(1);

        // Derselbe Stand noch einmal: unverändert.
        var (third, thirdReport) = NewRun(WmsOrderImport.Command);
        await Flow(third, Client(), new Dictionary<int, WmsOrder> { [10] = order }, Portal(stored), persisted)
            .RunAsync(changed.Orders, changed.Tasks, changed.Details, null, null, CancellationToken.None);
        thirdReport.Counts[WmsOrderPortalStep.UnchangedCount].Should().Be(1);
        thirdReport.Counts.Should().NotContainKey(WmsOrderPortalStep.UpdatedCount);

        // Im Portal geändert (der Benutzer steht in den Änderungs-Angaben): bleibt, auch wenn das Altsystem abweicht.
        ((IAuditStamp)data).SetModified(DateTimeOffset.UtcNow, "portal-konto");
        var again = Exports(With(Order(), ("strOrderTitle", "Umzug Lager alt")), [TaskRow(20, reference: 200, number: 1, status: 14)], [], "dritter-");
        var (fourth, fourthReport) = NewRun(WmsOrderImport.Command);
        await Flow(fourth, Client(), new Dictionary<int, WmsOrder> { [10] = order }, Portal(stored), persisted)
            .RunAsync(again.Orders, again.Tasks, again.Details, null, null, CancellationToken.None);
        (data.Title, data.RequestedStatus, data.Names2).Should().Be(("Umzug Lager neu", WmsPortalOrderStatuses.Entered, "Ziel AG"));
        fourth.Findings.CountOf(WmsOrderPortalStep.ChangedInHelios).Should().Be(1);
        fourthReport.Counts[WmsOrderPortalStep.ChangedInHelios].Should().Be(1);
        fourthReport.Counts.Should().NotContainKeys(WmsOrderPortalStep.UpdatedCount, WmsOrderPortalStep.CreatedCount);
    }

    [Fact]
    public async Task Probelauf_zaehlt_angelegt_und_nachgefuehrt_und_schreibt_nichts()
    {
        var paths = Exports(Order(), [TaskRow(20, reference: 200, number: 1, status: 15)], []);
        var (run, report) = NewRun(WmsOrderImport.Command, dryRun: true);
        var persisted = new List<object>();
        await Flow(run, Client(), [], Portal(new Dictionary<Guid, WmsOrderPortalData>()), persisted)
            .RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);

        report.Counts[WmsOrderPortalStep.CreatedCount].Should().Be(1);
        persisted.Should().BeEmpty("im Probelauf wird nichts gespeichert");

        // Vorhandene Portaldaten mit anderem Titel: gezählt als nachgeführt, aber nicht geändert.
        var order = WmsOrder.Create(WmsOrderId.New(), Id(1000), ClientId, null, WmsOrderSource.Migration, null, null, null, 10);
        order.AddTask(Id(2000), 20);
        var data = WmsOrderPortalData.Create(Id(5000), Id(1000), Id(2000), ClientId, 30_412_345, 1, WmsOrderPortalValues.Header(new WmsOrderRow { Title = "Alter Titel" }, null, [], new Dictionary<int, Guid>(), []));
        var (dry, dryReport) = NewRun(WmsOrderImport.Command, dryRun: true);
        await Flow(dry, Client(), new Dictionary<int, WmsOrder> { [10] = order }, Portal(new Dictionary<Guid, WmsOrderPortalData> { [Id(1000)] = data }), persisted)
            .RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);

        dryReport.Counts[WmsOrderPortalStep.UpdatedCount].Should().Be(1);
        data.Title.Should().Be("Alter Titel");
    }

    [Fact]
    public async Task Etappe_1_nach_der_ERP_Nummer_ohne_Etappe_und_ohne_Auftragsnummer_mit_Befund()
    {
        // Die ERP-Etappe 1 (2000) ist gelöscht: Etappe 1 der Portaldaten ist die nicht gelöschte mit der kleinsten Nummer.
        var paths = Exports(Order(), [TaskRow(20, reference: 200, number: 1, status: 15), TaskRow(21, reference: 201, number: 2, status: 14, dateFrom: "2024-04-02T00:00:00")], []);
        var tasks = new Dictionary<Guid, WmsOrderPortalTask> { [Id(2000)] = new(1, IsDeleted: true), [Id(2001)] = new(2, IsDeleted: false) };
        var (run, _) = NewRun(WmsOrderImport.Command);
        var persisted = new List<object>();
        await Flow(run, Client(), [], Portal(new Dictionary<Guid, WmsOrderPortalData>(), tasks), persisted)
            .RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);

        var data = persisted.OfType<WmsOrderPortalData>().Single();
        (data.TaskId, data.TaskNumber, data.ExecutionDate, data.RequestedStatus).Should().Be((Id(2001), 2, (DateOnly?)new DateOnly(2024, 4, 2), WmsPortalOrderStatuses.Reservation));

        // Keine Etappe übernommen (ERP-Etappe fehlt): keine Portaldaten, Befund.
        var (without, _) = NewRun(WmsOrderImport.Command);
        persisted.Clear();
        await Flow(without, Client(), [], Portal(new Dictionary<Guid, WmsOrderPortalData>()), persisted, withTaskTargets: false)
            .RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);
        persisted.OfType<WmsOrderPortalData>().Should().BeEmpty();
        without.Findings.CountOf(WmsOrderPortalStep.WithoutTask).Should().Be(1);

        // Auftragsnummer nicht gefunden: keine Portaldaten, Befund.
        var (unknown, _) = NewRun(WmsOrderImport.Command);
        persisted.Clear();
        await Flow(unknown, Client(), [], Portal(new Dictionary<Guid, WmsOrderPortalData>(), numbers: new Dictionary<Guid, int>()), persisted)
            .RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);
        persisted.OfType<WmsOrderPortalData>().Should().BeEmpty();
        unknown.Findings.CountOf(WmsOrderPortalStep.OrderNumberMissing).Should().Be(1);
    }

    [Fact]
    public async Task Adressexport_aus_der_falschen_Datenbank_bricht_vor_der_Anlage_ab()
    {
        var paths = Exports(Order(), [TaskRow(20, reference: 200, number: 1, status: 15)], [Address(1, task: 20, type: 1, sort: 0, name: "Lager Nord", source: WmsImportSource.ErpDatabase)]);
        var (run, _) = NewRun(WmsOrderImport.Command);
        var persisted = new List<object>();
        var flow = Flow(run, Client(), [], Portal(new Dictionary<Guid, WmsOrderPortalData>()), persisted);

        var act = () => flow.RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>();
        flow.Created.Should().BeEmpty("die Adressen werden vor den Aufträgen gelesen");
        persisted.Should().BeEmpty();
    }

    [Fact]
    public async Task Im_Helios_geloeschter_Lagerauftrag_und_geloeschte_Portaldaten_bleiben_wie_sie_sind()
    {
        var paths = Exports(Order(), [TaskRow(20, reference: 200, number: 1, status: 15)], [Address(1, task: 20, type: 1, sort: 0, name: "Lager Nord")]);

        // Lagerauftrag in Helios gelöscht: keine Portaldaten, keine Abfrage der Portaldaten.
        var deleted = ExistingOrder();
        deleted.MarkDeleted(DateTimeOffset.UtcNow, "anna");
        var (run, report) = NewRun(WmsOrderImport.Command);
        var persisted = new List<object>();
        var untouchable = new WmsOrderPortalStep
        {
            AddressPath = Path.Combine(_files.Folder, WmsOrderImport.AddressFile),
            Countries = new Dictionary<int, Guid>(),
            ExistingAsync = (_, _) => throw new InvalidOperationException("Für gelöschte Lageraufträge werden keine Portaldaten gelesen."),
            OrderNumbersAsync = (_, _) => throw new InvalidOperationException("Für gelöschte Lageraufträge werden keine Nummern gelesen."),
            TasksAsync = (_, _) => throw new InvalidOperationException("Für gelöschte Lageraufträge werden keine Etappen gelesen."),
        };
        await Flow(run, Client(), new Dictionary<int, WmsOrder> { [10] = deleted }, untouchable, persisted)
            .RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);
        report.Counts[WmsOrderPortalStep.OrderDeletedCount].Should().Be(1);
        report.Counts.Should().NotContainKeys(WmsOrderPortalStep.CreatedCount, WmsOrderPortalStep.UpdatedCount, WmsOrderPortalStep.UnchangedCount);
        persisted.OfType<WmsOrderPortalData>().Should().BeEmpty();

        // Portaldaten in Helios gelöscht (die Änderungs-Angaben sind noch die der Übernahme): bleiben gelöscht und unverändert.
        var data = StoredData(Id(2000), 1);
        data.MarkDeleted(DateTimeOffset.UtcNow, "anna");
        var (second, secondReport) = NewRun(WmsOrderImport.Command);
        await Flow(second, Client(), new Dictionary<int, WmsOrder> { [10] = ExistingOrder() }, Portal(new Dictionary<Guid, WmsOrderPortalData> { [Id(1000)] = data }), persisted)
            .RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);
        (data.IsDeleted, data.Title, data.Names1).Should().Be((true, "Alter Titel", string.Empty));
        second.Findings.CountOf(WmsOrderPortalStep.ChangedInHelios).Should().Be(1);
        secondReport.Counts[WmsOrderPortalStep.ChangedInHelios].Should().Be(1);
        secondReport.Counts.Should().NotContainKeys(WmsOrderPortalStep.CreatedCount, WmsOrderPortalStep.UpdatedCount);
        persisted.OfType<WmsOrderPortalData>().Should().BeEmpty("eine gelöschte Zeile entsteht nicht neu");
    }

    [Fact]
    public async Task Portaldaten_an_einer_anderen_Etappe_behalten_sie_und_nehmen_Kopf_und_Adressen_aus_ihr()
    {
        // Etappe 1 (WMS 20, Status 14) ist heute die erste; die Portaldaten hängen an Etappe 2 (WMS 21, Status 15).
        var paths = Exports(
            Order(),
            [TaskRow(20, reference: 200, number: 1, status: 14), TaskRow(21, reference: 201, number: 2, status: 15, dateFrom: "2024-04-02T00:00:00")],
            [Address(1, task: 20, type: 1, sort: 0, name: "Lager Nord"), Address(2, task: 21, type: 2, sort: 0, name: "Ziel AG")]);
        var data = StoredData(Id(2001), 2);
        var (run, report) = NewRun(WmsOrderImport.Command);
        var persisted = new List<object>();
        await Flow(run, Client(), new Dictionary<int, WmsOrder> { [10] = ExistingOrder() }, Portal(new Dictionary<Guid, WmsOrderPortalData> { [Id(1000)] = data }), persisted)
            .RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);

        (data.TaskId, data.TaskNumber).Should().Be((Id(2001), 2), "die Etappe der Portaldaten ändert nie");
        (data.Title, data.ExecutionDate, data.RequestedStatus).Should().Be(("Umzug Lager", (DateOnly?)new DateOnly(2024, 4, 2), WmsPortalOrderStatuses.Entered));
        data.Addresses().Select(address => address.Name).Should().Equal("Ziel AG");
        (data.Names1, data.Names2).Should().Be((string.Empty, "Ziel AG"));
        run.Findings.CountOf(WmsOrderPortalStep.TaskDiffersCount).Should().Be(1);
        report.Counts[WmsOrderPortalStep.TaskDiffersCount].Should().Be(1);
        report.Counts[WmsOrderPortalStep.UpdatedCount].Should().Be(1);
        report.Counts[WmsOrderPortalStep.OtherTasksCount].Should().Be(1);
        persisted.OfType<WmsOrderPortalData>().Should().BeEmpty();

        // Die Etappe der Portaldaten hat keine WMS-Zeile im Export: unverändert, Befund.
        var orphan = StoredData(Id(2999), 3);
        var (second, secondReport) = NewRun(WmsOrderImport.Command);
        await Flow(second, Client(), new Dictionary<int, WmsOrder> { [10] = ExistingOrder() }, Portal(new Dictionary<Guid, WmsOrderPortalData> { [Id(1000)] = orphan }), persisted)
            .RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);
        (orphan.TaskId, orphan.Title, orphan.ExecutionDate).Should().Be((Id(2999), "Alter Titel", (DateOnly?)null));
        second.Findings.CountOf(WmsOrderPortalStep.StoredTaskMissing).Should().Be(1);
        secondReport.Counts.Should().NotContainKeys(WmsOrderPortalStep.UpdatedCount, WmsOrderPortalStep.UnchangedCount, WmsOrderPortalStep.CreatedCount);
    }

    [Fact]
    public async Task Probelauf_mit_create_missing_zaehlt_die_Portaldaten_mit_vorlaeufiger_Auftragsnummer()
    {
        var paths = Exports(With(Order(), ("intReferenceOrderID", 0)), [TaskRow(20, reference: 0, number: 1, status: 15)], [Address(1, task: 20, type: 1, sort: 0, name: "Lager Nord")]);
        var asked = new List<Guid>();
        var portal = new WmsOrderPortalStep
        {
            AddressPath = Path.Combine(_files.Folder, WmsOrderImport.AddressFile),
            Countries = new Dictionary<int, Guid>(),
            ExistingAsync = (_, _) => Task.FromResult<IReadOnlyDictionary<Guid, WmsOrderPortalData>>(new Dictionary<Guid, WmsOrderPortalData>()),
            OrderNumbersAsync = (ids, _) =>
            {
                asked.AddRange(ids);
                return Task.FromResult<IReadOnlyDictionary<Guid, int>>(new Dictionary<Guid, int>());
            },
            TasksAsync = (_, _) => Task.FromResult<IReadOnlyDictionary<Guid, WmsOrderPortalTask>>(new Dictionary<Guid, WmsOrderPortalTask>()),
        };
        var (run, report) = NewRun(WmsOrderImport.Command, dryRun: true);
        var persisted = new List<object>();
        var flow = Flow(run, Client(withResponsibles: true), [], portal, persisted, withTaskTargets: false, createMissing: true);

        await flow.RunAsync(paths.Orders, paths.Tasks, paths.Details, null, null, CancellationToken.None);

        report.Counts[WmsOrderImportFlow.WouldCreateCount].Should().Be(1);
        asked.Should().Equal(flow.Created.Single().OrderId);
        report.Counts[WmsOrderPortalStep.CreatedCount].Should().Be(1, "der ERP-Auftrag besteht im Probelauf noch nicht; gezählt mit Auftragsnummer 0");
        run.Findings.CountOf(WmsOrderPortalStep.OrderNumberMissing).Should().Be(0);
        persisted.Should().BeEmpty();
    }

    [Fact]
    public void Mehr_Adressen_als_das_Portal_annimmt_werden_gekuerzt_und_gezaehlt()
    {
        var notes = new List<string>();
        var rows = Enumerable.Range(1, PortalOrderLimits.MaxAddresses + 1)
            .Select(index => new WmsOrderAddressRow { Id = index, Type = 2, Sort = PortalOrderLimits.MaxAddresses + 1 - index, Name = "Ort " + index })
            .ToList();

        var addresses = WmsOrderPortalValues.Addresses(rows, new Dictionary<int, Guid>(), notes);

        addresses.Should().HaveCount(PortalOrderLimits.MaxAddresses);
        addresses.Select(address => address.SortOrder).Should().BeInAscendingOrder();
        addresses.Select(address => address.Name).Should().NotContain("Ort 1", "nach Art und Folge zuletzt");
        notes.Should().Equal(WmsOrderPortalValues.TooManyAddressesCount);
    }

    [Theory]
    [InlineData("Titel\n\rBemerkung", "Titel", "Bemerkung")]
    [InlineData("Titel\n\rTitel\n\rBemerkung", "Titel", "Bemerkung")]
    [InlineData("Titel\n\rTitel\n\rTitel\n\rZeile 1\r\nZeile 2", "Titel", "Zeile 1\nZeile 2")]
    [InlineData("Titel\n\rTitel\n\r", "Titel", "")]
    [InlineData("Titel\n\rTitel", "Titel", "")]
    [InlineData("Titel\n\rZeile 1\r\nZeile 2", "Titel", "Zeile 1\nZeile 2")]
    [InlineData("Titel\n\r", "Titel", "")]
    [InlineData("Titel", "Titel", "")]
    [InlineData("\n\rNur Bemerkung", "", "Nur Bemerkung")]
    [InlineData("In der Maske erfasst\r\nZeile", "Titel", "In der Maske erfasst\nZeile")]
    [InlineData(null, "Titel", "")]
    public void Bemerkungen_sind_der_Umfang_ohne_Titel_und_ohne_CR(string? volume, string title, string expected) =>
        WmsOrderPortalValues.Remarks(volume, title).Should().Be(expected);

    [Theory]
    [InlineData("12", 12, false)]
    [InlineData(" 7 ", 7, false)]
    [InlineData("0", null, false)]
    [InlineData("", null, false)]
    [InlineData(null, null, false)]
    [InlineData("Beispiel GmbH", null, true)]
    public void Gebaeude_Nr_aus_Firma(string? company, int? expected, bool noted)
    {
        var notes = new List<string>();

        WmsOrderPortalValues.BuildingNumber(company, notes).Should().Be(expected);

        notes.Should().HaveCount(noted ? 1 : 0);
    }

    [Fact]
    public void Adressfelder_auf_die_Laenge_des_Portals_gekuerzt()
    {
        var notes = new List<string>();
        var row = new WmsOrderAddressRow { Id = 1, Type = 1, Name = new string('N', 300), City = new string('O', 120), Zip = "8000", Remarks = "kurz" };

        var address = WmsOrderPortalValues.Addresses([row], new Dictionary<int, Guid>(), notes).Single();

        (address.Name.Length, address.City.Length, address.Zip).Should().Be((WmsValues.NameMaxLength, WmsOrderPortalValues.PortalFieldMaxLength, "8000"));
        notes.Should().Equal(WmsOrderPortalValues.TruncatedCount);
    }

    private (string Orders, string Tasks, string Details) Exports(
        Dictionary<string, object?> order,
        IEnumerable<Dictionary<string, object?>> tasks,
        IEnumerable<Dictionary<string, object?>> addresses,
        string prefix = "")
    {
        _files.Write(WmsOrderImport.AddressFile, addresses);
        return (
            _files.Write(prefix + WmsOrderImport.OrderFile, [order]),
            _files.Write(prefix + WmsOrderImport.TaskFile, tasks),
            _files.Write(prefix + WmsOrderImport.DetailFile, []));
    }

    private static Dictionary<string, object?> Order(string title = "Umzug Lager") =>
        With(Row("intOrderID", 10),
            ("intReferenceOrderID", 100),
            ("intCompDepID", 4),
            ("strOrderTitle", title),
            ("dtmOrderDate", "2024-02-03T00:00:00"),
            ("strCustomerOrderNo1", "REF-1"),
            ("strContactFax", "KST-7"),
            ("strContacPerson1", "Erika Beispiel"),
            ("strContacTel1", "044 000 00 00"),
            ("strContactMobile", "079 000 00 00"),
            ("strContactEMail", "erika@example.test"));

    private static Dictionary<string, object?> TaskRow(int id, int reference, int number, int status, string dateFrom = "2024-03-01T00:00:00") =>
        With(Row("intOrderTaskID", id),
            ("intOrderID", 10),
            ("intReferenceOrderTaskID", reference),
            ("intTaskNumber", number),
            ("intStatus", status),
            ("dtmDateFrom", dateFrom),
            ("dtmTimeFrom", "1900-01-01T08:30:00"),
            ("strInstruction", "Zeile 1\r\nZeile 2"),
            ("strVolume", "Umzug Lager\n\rBitte läuten\r\nHinten"));

    private static Dictionary<string, object?> Address(
        int id,
        int task,
        int type,
        int sort,
        string name,
        string company = "0",
        int country = 0,
        string? floor = null,
        string? distance = null,
        string? remarks = null,
        bool deleted = false,
        string source = WmsImportSource.WmsDatabase) =>
        With(Row(WmsOrderAddressRow.IdColumn, id, deleted, source),
            ("intOrderID", 10),
            ("intOrderTaskID", task),
            ("intType", type),
            ("intSort", sort),
            ("strCompanyName", company),
            ("strName", name),
            ("strFirstName", null),
            ("strAddress1", "Beispielweg 1"),
            ("strZip", "8000"),
            ("strCity", "Zürich"),
            ("intCountryID", country),
            ("strFloor", floor),
            ("strDistance", distance),
            ("strRemarks", remarks));

    private static WmsClient Client(bool withResponsibles = false) =>
        WmsClient.Create(
            ClientId,
            withResponsibles
                ? new WmsClientData(4711, "KD", "Kunde AG", Id(5), Id(6), Id(7), Id(31), Id(32), Id(33), null, "lager@example.test", WmsClientTexts.Empty, "ZH", null, string.Empty)
                : new WmsClientData(4711, "KD", "Kunde AG", Id(5), Id(6), Id(7), null, null, null, null, "lager@example.test", WmsClientTexts.Empty, "ZH", null, string.Empty),
            legacyId: 4);

    /// <summary>Ein schon übernommener Lagerauftrag mit den Etappen 2000 (WMS 20) und 2001 (WMS 21).</summary>
    private static WmsOrder ExistingOrder()
    {
        var order = WmsOrder.Create(WmsOrderId.New(), Id(1000), ClientId, null, WmsOrderSource.Migration, null, null, null, 10);
        order.AddTask(Id(2000), 20);
        order.AddTask(Id(2001), 21);
        return order;
    }

    /// <summary>Vorhandene Portaldaten einer früheren Übernahme (Titel «Alter Titel», ohne Adressen).</summary>
    private static WmsOrderPortalData StoredData(Guid taskId, int taskNumber) =>
        WmsOrderPortalData.Create(Id(5000), Id(1000), taskId, ClientId, 30_412_345, taskNumber,
            WmsOrderPortalValues.Header(new WmsOrderRow { Title = "Alter Titel" }, null, [], new Dictionary<int, Guid>(), []));

    private WmsOrderPortalStep Portal(
        IReadOnlyDictionary<Guid, WmsOrderPortalData> existing,
        IReadOnlyDictionary<Guid, WmsOrderPortalTask>? tasks = null,
        IReadOnlyDictionary<Guid, int>? numbers = null) => new()
    {
        AddressPath = Path.Combine(_files.Folder, WmsOrderImport.AddressFile),
        Countries = new Dictionary<int, Guid> { [756] = Id(756) },
        ExistingAsync = (_, _) => Task.FromResult(existing),
        OrderNumbersAsync = (_, _) => Task.FromResult(numbers ?? new Dictionary<Guid, int> { [Id(1000)] = 30_412_345 }),
        TasksAsync = (_, _) => Task.FromResult(tasks ?? new Dictionary<Guid, WmsOrderPortalTask> { [Id(2000)] = new(1, false), [Id(2001)] = new(2, false) }),
    };

    private static WmsOrderImportFlow Flow(
        OrderImportRun run,
        WmsClient client,
        Dictionary<int, WmsOrder> existing,
        WmsOrderPortalStep portal,
        List<object> persisted,
        bool withTaskTargets = true,
        bool createMissing = false)
    {
        var taskTargets = withTaskTargets
            ? new Dictionary<int, OrderTaskTarget> { [200] = new(Id(2000), Id(1000), false, false), [201] = new(Id(2001), Id(1000), false, false) }
            : [];
        return new WmsOrderImportFlow
        {
            Run = run,
            Options = WmsImportOptions.Default with { CreateMissing = createMissing },
            Clients = new Dictionary<int, WmsClient> { [4] = client },
            OrdersAsync = (_, _) => Task.FromResult<IReadOnlyDictionary<int, OrderTarget>>(new Dictionary<int, OrderTarget> { [100] = new(Id(1000), false) }),
            TasksAsync = (_, _) => Task.FromResult<IReadOnlyDictionary<int, OrderTaskTarget>>(taskTargets),
            PositionsAsync = (_, _) => Task.FromResult<IReadOnlyDictionary<int, Guid>>(new Dictionary<int, Guid>()),
            Items = new Dictionary<int, WmsItemId>(),
            Users = new WmsUserMatcher([(Id(30), 555, "anna")]),
            Existing = existing,
            UsedOrders = [.. existing.Values.Select(order => order.OrderId)],
            UsedTasks = [.. existing.Values.SelectMany(order => order.Tasks).Select(task => task.TaskId)],
            Keys = new[] { WmsLegacyEntities.Order, WmsLegacyEntities.Task, WmsLegacyEntities.Position }
                .ToDictionary(entity => entity, entity => new WmsKeyBook(entity, new Dictionary<int, Guid>())),
            Persist = (added, _) =>
            {
                persisted.AddRange(added);
                return Task.CompletedTask;
            },
            LinkAsync = (_, _, ids, _) => Task.FromResult(ids.Count),
            CreateMissingAsync = createMissing ? (_, _) => throw new InvalidOperationException("Im Probelauf wird nichts angelegt.") : null,
            Portal = portal,
        };
    }
}
#endif
