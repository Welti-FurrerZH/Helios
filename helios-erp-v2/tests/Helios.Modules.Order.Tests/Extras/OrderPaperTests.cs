using FluentAssertions;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Extras;

/// <summary>
/// Auftragspapiere (Paket 7; Entwurf 5.9): Inhalt von Auftragsschein, Rüst- und Lieferschein und
/// Auftragsbestätigung, Drucklayout, Statuswirkung beim Druck (Entwurf 3.9, N-13), Rechte. Rüst- und
/// Lieferschein nach dem Entwurf Materialschein (Lager-Welle W1, Paket PS): MS-01 bis MS-07, V-01, V-02.
/// </summary>
public sealed class OrderPaperTests : OrderHandlerTestBase
{
    private static readonly Guid VatCode = Guid.Parse("7a7a0000-0000-4000-8000-0000000000c1");
    private static readonly Guid CustomerAddress = Guid.Parse("7a7a0000-0000-4000-8000-0000000000a1");
    private static readonly Guid CustomerContact = Guid.Parse("7a7a0000-0000-4000-8000-0000000000a2");
    private static readonly Guid Germany = Guid.Parse("7a7a0000-0000-4000-8000-0000000000d1");
    private static readonly Guid Clerk = Guid.Parse("7a7a0000-0000-4000-8000-0000000000b1");
    private static readonly Guid EmployeeId = Guid.Parse("7a7a0000-0000-4000-8000-0000000000e1");
    private static readonly Guid VehicleId = Guid.Parse("7a7a0000-0000-4000-8000-0000000000e2");
    private static readonly Guid DriverFunction = Guid.Parse("7a7a0000-0000-4000-8000-0000000000f1");

    private readonly TestPaperDirectory _directory = new();
    private readonly TestPrintLayoutSource _layouts = new();
    private readonly TestVatRates _vat = new();
    private readonly RecordingPdfRenderer _renderer = new();

    public OrderPaperTests()
    {
        _directory.Addresses.Add(new OrderPaperAddress(
            CustomerAddress, "", "Muster", "Hans", "", "", "Seestrasse 5", "", "79539", "Lörrach", Germany, "061 111 22 33", "", "",
            [new OrderPaperContact(CustomerContact, "Muster Erika", "061 111 22 34", "079 000 00 00", "")]));
        _directory.Countries.Add(new OrderPaperCountry(Germany, "DE", "Deutschland"));
        _directory.Users.Add(new OrderPaperPerson(Clerk, "Anna Beispiel", "044 555 66 77", "anna@example.ch"));
        _directory.Types[OrderTypeGroups.TaskInsurance] = new Dictionary<int, string> { [2] = "Vollversicherung" };
        _directory.Types[OrderTypeGroups.CarrierType] = new Dictionary<int, string> { [1] = "Seefracht" };
        _directory.Resources.Add(new OrderPaperResource(OrderResourceKinds.Employee, EmployeeId, "Träger Hans"));
        _directory.Resources.Add(new OrderPaperResource(OrderResourceKinds.Vehicle, VehicleId, "ZH 12345 Möbelwagen"));
        _directory.Functions[DriverFunction] = "Chauffeur";
        _vat.Rates[VatCode] = 8.1m;
    }

    private OrderPaperBuilder Builder()
    {
        var loader = new OrderPaperSourceLoader(
            Orders, Tasks, Positions, Addresses, Assignments, Carriers, _directory, Dossiers, Customers, Rates, _vat, Pricing, Clock,
            Departments, MaterialSlipSettings.Original);
        return new OrderPaperBuilder(loader, _layouts, _renderer, MaterialSlipSettings.Original, Clock);
    }

    private BuildOrderPaperHandler Handler(OrderTestUser user) =>
        new(Orders, Tasks, Positions, Builder(), user);

    private PrintDocument Printed => _renderer.Last ?? throw new InvalidOperationException("Es wurde nichts gedruckt.");

    private async Task<OrderEntry> SeedPaperOrderAsync(Guid? dossierId = null)
    {
        var order = await SeedOrderAsync(dossierId: dossierId);
        order.Update(order.ToData() with
        {
            CustomerAddressId = CustomerAddress,
            CustomerContactId = CustomerContact,
            ResponsibleUserId = Clerk,
            CustomerReference = "PO-77",
            TextIntroduction = "<p>Wir bestätigen den Auftrag [[Auftragsnummer]] vom [[Auftragsdatum]]. [[Unbekannt]]</p>",
            TextClosing = "<p>Freundliche Grüsse</p>",
        });
        return order;
    }

    private async Task<OrderPosition> AddPositionAsync(
        OrderEntry order,
        OrderTask task,
        int groupType,
        string name,
        decimal quantity,
        decimal price,
        decimal factor = 0m,
        int sequence = 1,
        bool warehouseRent = false)
    {
        var position = OrderPosition.Create(
            OrderPositionId.New(),
            order.Id,
            task.Id,
            sequence,
            new OrderPositionItem(Guid.NewGuid(), "A-" + sequence, name, 1, groupType, warehouseRent, true, false, VatCode),
            new OrderPositionData { Quantity = quantity, Factor = factor, UnitPrice = price, UnitPriceForeign = price, Room = "Küche" });
        var net = quantity * price * (groupType is 2 or 3 ? factor : 1m);
        var amounts = new PriceAmounts(net, 0m, 0m, 0m, 0m, net);
        position.ApplyCalculation(new PriceLineResult(position.Id.Value, 0m, amounts, amounts));
        await Positions.AddAsync(position);
        return position;
    }

    private async Task<OrderTaskAddress> AddAddressAsync(OrderTask task, int kind, string company, bool onMaterialSlip, int sortOrder)
    {
        var address = OrderTaskAddress.Create(
            OrderTaskAddressId.New(),
            task.Id,
            sortOrder,
            new OrderTaskAddressData
            {
                Kind = kind,
                Company = company,
                Street = "Bahnhofstrasse " + sortOrder,
                Zip = "8001",
                City = "Zürich",
                Floor = "3. OG",
                Elevator = "ja",
                Remarks = "Schlüssel beim Hauswart",
                PrintOnMaterialSlip = onMaterialSlip,
            });
        await Addresses.AddAsync(address);
        return address;
    }

    private static IEnumerable<string> Cells(PrintDocument document) =>
        document.Blocks.OfType<PrintTable>().SelectMany(table => table.Rows).SelectMany(row => row.Cells);

    private static IEnumerable<string> Headings(PrintDocument document) =>
        document.Blocks.OfType<PrintHeading>().Select(heading => heading.Text);

    /// <summary>Die Zeilen der Materialtabelle (Spalten «Liefern · Retour · Artikel» zweimal).</summary>
    private static IReadOnlyList<PrintTableRow> MaterialRows(PrintDocument document) =>
        document.Blocks.OfType<PrintTable>().Single(table => table.Columns[0].Header == "Liefern").Rows;

    private static IEnumerable<PrintInfoLine> KeyValues(PrintDocument document) =>
        document.Blocks.OfType<PrintKeyValues>().SelectMany(block => block.Lines);

    /// <summary>Ein Auftrag, der aus <paramref name="source"/> entstand (Referenzauftrag, MS-07).</summary>
    private async Task<OrderEntry> SeedFollowUpOrderAsync(OrderEntry source, Guid dossierId, int number)
    {
        var order = OrderEntry.Create(
            OrderEntryId.New(),
            number,
            new OrderOrigin { DepartmentId = Zurich, DossierId = dossierId, SourceOrderId = source.Id },
            new OrderHeaderData { OrderDate = Today, Title = "Rücknahme Muster", CustomerId = source.CustomerId });
        await Orders.AddAsync(order);
        return order;
    }

    // ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Auftragsschein_zeigt_Kopf_Etappe_Adressen_Ressourcen_und_bestellte_Leistungen()
    {
        var dossier = Dossiers.Add(null, Zurich, number: 30020261878);
        var order = await SeedPaperOrderAsync(dossier.Id);
        var task = await SeedTaskAsync(order, status: OrderStatusRules.Dispatched);
        await AddAddressAsync(task, OrderTaskAddressKinds.Loading, "Lager Nord", onMaterialSlip: false, sortOrder: 1);
        await AddAddressAsync(task, OrderTaskAddressKinds.Unloading, "Neubau Süd", onMaterialSlip: true, sortOrder: 2);
        await AddPositionAsync(order, task, groupType: 2, "Möbelpacker", quantity: 3, price: 80m, factor: 8m);
        await AddPositionAsync(order, task, groupType: 1, "Kartonschachtel", quantity: 20, price: 3m, sequence: 2);
        await Assignments.AddAsync(OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), task.Id, new OrderTaskAssignmentData
        {
            ResourceKind = OrderResourceKinds.Employee,
            ResourceId = EmployeeId,
            FunctionId = DriverFunction,
            DateFrom = task.DateFrom,
            DateTo = task.DateFrom,
            IsLeader = true,
        }));
        await Assignments.AddAsync(OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), task.Id, new OrderTaskAssignmentData
        {
            ResourceKind = OrderResourceKinds.Vehicle,
            ResourceId = VehicleId,
            DateFrom = task.DateFrom,
            DateTo = task.DateFrom,
        }));
        await Carriers.AddAsync(OrderCarrier.Create(OrderCarrierId.New(), order.Id, new OrderCarrierData { SortOrder = 1, CarrierTypeNumber = 1, VolumeM3 = 30.5m, ContainerNo = "MSCU-1" }));

        var result = await Handler(OrderTestUser.Reader()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.OrderSlip), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Auftragsschein-3-00001-A1.pdf");
        result.Value.PageCount.Should().Be(2);
        var document = Printed;
        document.Title.Should().Be("Auftragsschein 3-00001-A1");
        document.Letterhead.Should().Be(TestPrintLayoutSource.Letterhead);
        _layouts.Departments.Should().Equal(Zurich);
        document.Address!.Lines.Should().Equal("Hans Muster", "Muster Erika", "Seestrasse 5", "79539 Lörrach", "DEUTSCHLAND");
        document.Info.Should().Contain(new PrintInfoLine("Auftrag", "3-00001"))
            .And.Contain(new PrintInfoLine("Bestellung", "1"))
            .And.Contain(new PrintInfoLine("Dossier", "300.20.26.1878"))
            .And.Contain(new PrintInfoLine("Sachbearbeiter", "Anna Beispiel"));
        Headings(document).Should().Contain(["Auftragsschein", "Bestellung 1: Etappe 1", "Adressen", "Mitarbeiter und Fahrzeuge", "Bestellte Leistungen", "Verkehrsträger"]);
        document.Blocks.OfType<PrintKeyValues>().SelectMany(block => block.Lines).Should().Contain(new PrintInfoLine("Versicherung", "Vollversicherung"))
            .And.Contain(new PrintInfoLine("Kontakt", "Muster Erika"));
        Cells(document).Should().Contain(["Ladeadresse", "Abladeadresse", "Träger Hans", "Chauffeur", "Leiter", "ZH 12345 Möbelwagen", "Möbelpacker", "Seefracht", "30.5"]);
        Cells(document).Should().Contain(cell => cell.Contains("Lager Nord") && cell.Contains("Schlüssel beim Hauswart"));
        Cells(document).Should().NotContain("Kartonschachtel", "der Auftragsschein fasst nur die bestellten Dienstleistungen zusammen");
        task.Status.Should().Be(OrderStatusRules.Dispatched, "die Vorschau ändert nichts");
    }

    [Fact]
    public async Task Auftragsschein_drucken_hebt_die_disponierte_Etappe_auf_26()
    {
        var order = await SeedPaperOrderAsync();
        var task = await SeedTaskAsync(order, status: OrderStatusRules.Dispatched);

        var result = await Handler(OrderTestUser.Editor()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.OrderSlip, MarkPrinted: true), default);

        result.IsSuccess.Should().BeTrue();
        task.Status.Should().Be(OrderStatusRules.PaperPrinted);
        Tasks.Updates.Should().Be(1);
        result.Value.Warnings.Should().Contain("Als gedruckt vermerkt: Bestellung 1 mit Status 26.");
    }

    [Fact]
    public async Task Auftragsschein_einer_nicht_disponierten_Etappe_laesst_den_Status()
    {
        var order = await SeedPaperOrderAsync();
        var task = await SeedTaskAsync(order);

        var result = await Handler(OrderTestUser.Editor()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.OrderSlip, MarkPrinted: true), default);

        result.IsSuccess.Should().BeTrue();
        task.Status.Should().Be(OrderStatusRules.Captured);
        Tasks.Updates.Should().Be(0);
        result.Value.Warnings.Should().Contain("Die Bestellung ist nicht disponiert; ihr Status bleibt.");
    }

    [Fact]
    public async Task Ruestschein_zeigt_Material_ohne_Lagermiete_zweispaltig_und_alle_Adressen()
    {
        var dossier = Dossiers.Add(null, Zurich, number: 30020261878);
        var order = await SeedPaperOrderAsync(dossier.Id);
        order.Update(order.ToData() with { Contact1 = "Erika Muster", Phone1 = "061 111 22 34" });
        var task = await SeedTaskAsync(order);
        await AddAddressAsync(task, OrderTaskAddressKinds.Loading, "Lager Nord", onMaterialSlip: false, sortOrder: 1);
        await AddAddressAsync(task, OrderTaskAddressKinds.Unloading, "Neubau Süd", onMaterialSlip: true, sortOrder: 2);
        var service = await AddPositionAsync(order, task, groupType: 2, "Möbelpacker", quantity: 3, price: 80m, factor: 8m);
        var sale = await AddPositionAsync(order, task, groupType: 1, "Kartonschachtel", quantity: 20, price: 3m, sequence: 2);
        var rent = await AddPositionAsync(order, task, groupType: 3, "Kleiderbox", quantity: 4, price: 10m, factor: 2m, sequence: 3);
        var fee = await AddPositionAsync(order, task, groupType: 4, "Parkbewilligung", quantity: 1, price: 50m, sequence: 4);
        var storage = await AddPositionAsync(order, task, groupType: 3, "Lagerplatz", quantity: 12, price: 5m, factor: 1m, sequence: 5, warehouseRent: true);
        var zero = await AddPositionAsync(order, task, groupType: 1, "abdeckfolie", quantity: 0, price: 9m, sequence: 6);

        var result = await Handler(OrderTestUser.Editor()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.PickingSlip, MarkPrinted: true), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Rüstschein-3-00001-M1.pdf");
        var document = Printed;
        document.Title.Should().Be("Rüstschein 3-00001-M1");
        document.Address.Should().BeNull("das Formular ist ein Arbeitspapier ohne Adressfenster");
        document.Letterhead.Should().Be(TestPrintLayoutSource.Letterhead);
        document.Info.Should().Equal(
            new PrintInfoLine("", "300.20.26.1878"),
            new PrintInfoLine("", "3-00001-M1"),
            new PrintInfoLine("Sachbearbeiter/Tel.", "Anna Beispiel, 044 555 66 77"),
            new PrintInfoLine("Auftraggeber", "Muster, Hans"),
            new PrintInfoLine("Referenz", "PO-77"),
            new PrintInfoLine("Ausstelldatum", "25.11.2026"),
            new PrintInfoLine("Kontakt", "Erika Muster"),
            new PrintInfoLine("Telefon", "061 111 22 34"),
            new PrintInfoLine("", "FM-062"),
            new PrintInfoLine("", "00/17.01.2012"));
        Headings(document).First().Should().Be("Rüstschein");

        // MS-01, MS-02, MS-04, MS-05: Verkauf und Miete ohne Lagermiete, Menge 0 leer, sortiert, links ⌈3/2⌉ = 2 Zeilen.
        var rows = MaterialRows(document);
        rows.Should().HaveCount(2);
        rows[0].Cells.Should().Equal("", "", "abdeckfolie (V)", "4", "", "Kleiderbox (M)");
        rows[1].Cells.Should().Equal("20", "", "Kartonschachtel (V)", "", "", "");

        // N-02: alle Adressen der Etappe, auch ohne Kennzeichen «Materialschein».
        KeyValues(document).Should().Contain(new PrintInfoLine("Ladeadresse", "8001 Zürich, Bahnhofstrasse 1, Lager Nord, 3. OG, ja\nSchlüssel beim Hauswart"))
            .And.Contain(new PrintInfoLine("Abladeadresse", "8001 Zürich, Bahnhofstrasse 2, Neubau Süd, 3. OG, ja\nSchlüssel beim Hauswart"))
            .And.Contain(new PrintInfoLine("Ausführungsdatum", "Dienstag, 1. Dezember 2026"));

        // V-01, V-02: nur die gedruckten Materialpositionen auf 20; die Etappe bleibt.
        sale.Status.Should().Be(OrderStatusRules.Ready);
        rent.Status.Should().Be(OrderStatusRules.Ready);
        zero.Status.Should().Be(OrderStatusRules.Ready, "die Zeile steht mit leerer Menge auf dem Schein");
        storage.Status.Should().Be(OrderStatusRules.Captured, "Lagermiete ist kein Material (berichtigt N-03)");
        service.Status.Should().Be(OrderStatusRules.Captured);
        fee.Status.Should().Be(OrderStatusRules.Captured);
        task.Status.Should().Be(OrderStatusRules.Captured, "der Rüstschein setzt nur die Positionen");
        result.Value.Warnings.Should().Contain("Als gedruckt vermerkt: 3 Position(en) mit Status 20.");
    }

    [Fact]
    public async Task Lieferschein_druckt_die_Liefermenge_und_hebt_nur_gedruckte_Positionen_und_die_Etappe_auf_22()
    {
        var order = await SeedPaperOrderAsync();
        var task = await SeedTaskAsync(order);
        var delivered = await AddPositionAsync(order, task, groupType: 1, "Kartonschachtel", quantity: 20, price: 3m);
        var notDelivered = await AddPositionAsync(order, task, groupType: 3, "Kleiderbox", quantity: 4, price: 10m, factor: 2m, sequence: 2);
        delivered.SetDeliveredQuantity(18m);

        var result = await Handler(OrderTestUser.Editor()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.DeliveryNote, MarkPrinted: true), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Lieferschein-3-00001-M1.pdf");
        Printed.Title.Should().Be("Lieferschein 3-00001-M1");
        MaterialRows(Printed).Should().ContainSingle().Which.Cells.Should().Equal("18", "", "Kartonschachtel (V)", "", "", "");
        delivered.Status.Should().Be(OrderStatusRules.DeliverySlipPrinted);
        notDelivered.Status.Should().Be(OrderStatusRules.Captured, "eine Zeile ohne Liefermenge steht nicht auf dem Schein (V-02)");
        task.Status.Should().Be(OrderStatusRules.DeliverySlipPrinted);

        // Abschluss: drei leere Felder zum Unterschreiben, ohne Firmenname; danach «Bemerkung».
        Printed.Blocks.OfType<PrintSignature>().Should().BeEmpty();
        Printed.Blocks.OfType<PrintTable>().Last().Columns.Select(column => column.Header).Should().Equal("Absender", "", "Empfänger");
        Printed.Blocks.Last().Should().BeOfType<PrintKeyValues>().Which.Lines.Should().ContainSingle().Which.Label.Should().Be("Bemerkung");
    }

    [Fact]
    public async Task Lieferschein_eines_Bereichs_der_Einstellung_druckt_die_bestellte_Menge_aller_Zeilen()
    {
        Departments.Departments[Zurich] = new DepartmentReference(Zurich, 305, "BE", false);
        var order = await SeedPaperOrderAsync();
        var task = await SeedTaskAsync(order);
        var delivered = await AddPositionAsync(order, task, groupType: 1, "Kartonschachtel", quantity: 20, price: 3m);
        var notDelivered = await AddPositionAsync(order, task, groupType: 3, "Kleiderbox", quantity: 4, price: 10m, factor: 2m, sequence: 2);
        delivered.SetDeliveredQuantity(18m);

        var result = await Handler(OrderTestUser.Editor()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.DeliveryNote, MarkPrinted: true), default);

        result.IsSuccess.Should().BeTrue();
        MaterialRows(Printed).Should().ContainSingle().Which.Cells.Should().Equal("20", "", "Kartonschachtel (V)", "4", "", "Kleiderbox (M)");
        delivered.Status.Should().Be(OrderStatusRules.DeliverySlipPrinted);
        notDelivered.Status.Should().Be(OrderStatusRules.DeliverySlipPrinted);
    }

    [Fact]
    public async Task Lieferschein_ohne_Systemverwaltung_druckt_die_Liefermenge_mit_Hinweis()
    {
        Departments.Departments[Zurich] = new DepartmentReference(Zurich, 305, "BE", false);
        Departments.IsAvailable = false;
        var order = await SeedPaperOrderAsync();
        var task = await SeedTaskAsync(order);
        await AddPositionAsync(order, task, groupType: 1, "Kartonschachtel", quantity: 20, price: 3m);

        var result = await Handler(OrderTestUser.Reader()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.DeliveryNote), default);

        result.IsSuccess.Should().BeTrue();
        MaterialRows(Printed).Should().BeEmpty();
        result.Value.Warnings.Should().Contain("Die Systemverwaltung ist nicht angeschlossen; der Lieferschein zeigt die gelieferte Menge.");
    }

    [Fact]
    public async Task Lieferschein_ohne_gedruckte_Zeile_hebt_die_Etappe_trotzdem_auf_22()
    {
        var order = await SeedPaperOrderAsync();
        var task = await SeedTaskAsync(order);
        var open = await AddPositionAsync(order, task, groupType: 1, "Kartonschachtel", quantity: 20, price: 3m);

        var result = await Handler(OrderTestUser.Editor()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.DeliveryNote, MarkPrinted: true), default);

        result.IsSuccess.Should().BeTrue();
        MaterialRows(Printed).Should().BeEmpty();
        KeyValues(Printed).Should().Contain(new PrintInfoLine("", "Keine Positionen mit Liefermenge (Verkauf und Miete)."));
        open.Status.Should().Be(OrderStatusRules.Captured);
        task.Status.Should().Be(OrderStatusRules.DeliverySlipPrinted, "V-01: der Lieferschein vermerkt die Etappe auch ohne Zeile");
        Tasks.Updates.Should().Be(1);
        result.Value.Warnings.Should().NotContain(warning => warning.Contains("Position(en)"));
    }

    [Fact]
    public async Task Materialschein_zeigt_die_Referenz_nur_bei_einem_Referenzauftrag_aus_einem_anderen_Dossier()
    {
        var ownDossier = Dossiers.Add(null, Zurich, number: 30020261878);
        var otherDossier = Dossiers.Add(null, Zurich, number: 30020261000);
        var reference = await SeedOrderAsync(dossierId: otherDossier.Id, number: 300_002);
        var sameDossierReference = await SeedOrderAsync(dossierId: ownDossier.Id, number: 300_004);
        var followUp = await SeedFollowUpOrderAsync(reference, ownDossier.Id, 300_003);
        var sameDossierFollowUp = await SeedFollowUpOrderAsync(sameDossierReference, ownDossier.Id, 300_005);
        var task = await SeedTaskAsync(followUp, number: 2);
        var sameDossierTask = await SeedTaskAsync(sameDossierFollowUp, number: 2);

        var other = await Handler(OrderTestUser.Reader()).Handle(new BuildOrderPaper(followUp.Id.Value, task.Id.Value, OrderPaperKind.PickingSlip), default);
        var otherInfo = Printed.Info.Take(2).ToList();
        var same = await Handler(OrderTestUser.Reader()).Handle(new BuildOrderPaper(sameDossierFollowUp.Id.Value, sameDossierTask.Id.Value, OrderPaperKind.DeliveryNote), default);
        var sameInfo = Printed.Info.Take(2).ToList();

        other.IsSuccess.Should().BeTrue();
        same.IsSuccess.Should().BeTrue();
        otherInfo.Should().Equal(new PrintInfoLine("", "300.20.26.1000 / 300.20.26.1878"), new PrintInfoLine("", "3-00002-M2 / 3-00003-M2"));
        sameInfo.Should().Equal(new PrintInfoLine("", "300.20.26.1878"), new PrintInfoLine("", "3-00005-M2"));
    }

    [Fact]
    public async Task Der_leere_Materialschein_nimmt_das_Layout_des_Bereichs_oder_der_Firma()
    {
        MaterialSlipCatalogItem[] items =
        [
            new(Guid.NewGuid(), "V-2", "Kartonschachtel", PriceLineKind.Sales),
            new(Guid.NewGuid(), "M-1", "Kleiderbox", PriceLineKind.Rent),
            new(Guid.NewGuid(), "D-1", "Möbelpacker", PriceLineKind.Service),
        ];

        var forDepartment = await Builder().BuildBlankMaterialSlipAsync(Zurich, items, default);
        var forCompany = await Builder().BuildBlankMaterialSlipAsync(null, [], default);

        forDepartment.IsSuccess.Should().BeTrue();
        forDepartment.Value.FileName.Should().Be(MaterialSlipFactory.BlankFileName);
        forDepartment.Value.Warnings.Should().BeEmpty();
        forCompany.IsSuccess.Should().BeTrue();
        forCompany.Value.Warnings.Should().ContainSingle().Which.Should().Contain("drucken auf Materialschein (leer)");
        _layouts.Departments.Should().Equal(Zurich, Guid.Empty);
        Printed.Title.Should().Be("Material");
        Printed.Info.Should().Contain(new PrintInfoLine("Ausstelldatum", "25.11.2026"));
    }

    [Fact]
    public async Task Bestaetigung_fuehrt_Optionen_getrennt_und_den_Zusammenzug_mit_MwSt()
    {
        var order = await SeedPaperOrderAsync();
        var fixedTask = await SeedTaskAsync(order, number: 1);
        var optionTask = await SeedTaskAsync(order, number: 2, isOption: true, dateFrom: new DateOnly(2026, 12, 2));
        await AddPositionAsync(order, fixedTask, groupType: 2, "Möbelpacker", quantity: 2, price: 80m, factor: 3m);
        await AddPositionAsync(order, optionTask, groupType: 1, "Kartonschachtel", quantity: 10, price: 10m);

        var result = await Handler(OrderTestUser.Editor()).Handle(new BuildOrderPaper(order.Id.Value, null, OrderPaperKind.Confirmation, MarkPrinted: true), default);

        result.IsSuccess.Should().BeTrue();
        var document = Printed;
        document.Title.Should().Be("Auftragsbestätigung 3-00001");
        document.Info.Should().Contain(new PrintInfoLine("Ihre Referenz", "PO-77")).And.Contain(new PrintInfoLine("Datum", "25.11.2026"));
        Headings(document).Should().ContainInOrder("Auftragsbestätigung", "Bestellung 1: Etappe 1 – 01.12.2026", "Optionen", "Bestellung 2: Etappe 2 – 02.12.2026", "Zusammenzug");
        var summary = document.Blocks.OfType<PrintTable>().Last().Rows;
        summary.Should().Contain(row => row.Cells[0] == "Total exkl. MwSt." && row.Cells[2] == "580.00");
        summary.Should().Contain(row => row.Cells[0] == "MwSt. 8.1 % auf 580.00" && row.Cells[2] == "46.98");
        summary.Should().Contain(row => row.Cells[0] == "Total inkl. MwSt." && row.Cells[2] == "627.00" && row.Style == PrintRowStyle.Total);
        summary.Should().Contain(row => row.Cells[0] == "davon Optionen (exkl. MwSt.)" && row.Cells[2] == "100.00");
        document.Blocks.OfType<PrintRichText>().First().RichText.Should().Contain("3-00001").And.Contain("25.11.2026");
        result.Value.Unresolved.Should().Equal("Unbekannt");
        result.Value.Warnings.Should().Contain(warning => warning.Contains("[[Unbekannt]]"));
        fixedTask.Status.Should().Be(OrderStatusRules.Captured, "die Bestätigung ändert keinen Status");
        document.Blocks.OfType<PrintSignature>().Should().ContainSingle().Which.Caption.Should().Be("Anna Beispiel");
    }

    [Fact]
    public async Task Bestaetigung_in_Fremdwaehrung_zeigt_die_Betraege_in_ihr_und_das_Total_in_Hauswaehrung()
    {
        var order = await SeedOrderAsync(currencyId: TestCurrencyRates.Eur, exchangeRate: 0.95m);
        var task = await SeedTaskAsync(order);
        await AddPositionAsync(order, task, groupType: 1, "Kartonschachtel", quantity: 10, price: 10m);

        var result = await Handler(OrderTestUser.Reader()).Handle(new BuildOrderPaper(order.Id.Value, null, OrderPaperKind.Confirmation), default);

        result.IsSuccess.Should().BeTrue();
        var summary = Printed.Blocks.OfType<PrintTable>().Last().Rows;
        summary.Should().Contain(row => row.Cells[0] == "Total exkl. MwSt." && row.Cells[1] == "EUR" && row.Cells[2] == "100.00");
        summary.Should().Contain(row => row.Cells[0] == "Total in CHF (Kurs 0.95)" && row.Cells[1] == "CHF");
        summary.Should().NotContain(row => row.Cells[0].StartsWith("MwSt.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ohne_angeschlossene_Module_entsteht_das_Papier_mit_Hinweisen()
    {
        _directory.IsAvailable = false;
        _layouts.IsAvailable = false;
        var order = await SeedPaperOrderAsync();
        var task = await SeedTaskAsync(order);

        var result = await Handler(OrderTestUser.Reader()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.OrderSlip), default);

        result.IsSuccess.Should().BeTrue();
        Printed.Letterhead.Should().BeNull();
        Printed.Address.Should().BeNull();
        _directory.Calls.Should().BeEmpty();
        result.Value.Warnings.Should().HaveCount(2);
    }

    [Fact]
    public async Task Lesen_genuegt_fuer_die_Vorschau_vermerken_verlangt_das_Aenderungsrecht()
    {
        var order = await SeedPaperOrderAsync();
        var task = await SeedTaskAsync(order, status: OrderStatusRules.Dispatched);

        var preview = await Handler(OrderTestUser.Reader()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.OrderSlip), default);
        var print = await Handler(OrderTestUser.Reader()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.OrderSlip, MarkPrinted: true), default);
        var nobody = await Handler(OrderTestUser.SignedInOnly()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.OrderSlip), default);

        preview.IsSuccess.Should().BeTrue();
        print.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        nobody.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        task.Status.Should().Be(OrderStatusRules.Dispatched);
    }

    [Fact]
    public async Task Eine_Etappe_eines_anderen_Auftrags_ist_nicht_auffindbar()
    {
        var order = await SeedPaperOrderAsync();
        var other = await SeedOrderAsync(number: 300_002);
        var task = await SeedTaskAsync(other);

        var result = await Handler(OrderTestUser.Reader()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.PickingSlip), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _renderer.Last.Should().BeNull();
    }

    [Fact]
    public async Task Ein_nicht_darstellbares_Dokument_wird_als_Regel_gemeldet()
    {
        _renderer.FailWith = "zu viele Zeilen";
        var order = await SeedPaperOrderAsync();
        var task = await SeedTaskAsync(order, status: OrderStatusRules.Dispatched);

        var result = await Handler(OrderTestUser.Editor()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.OrderSlip, MarkPrinted: true), default);

        RuleOf(result).Should().Be(OrderPaperBuilder.NotPrintableRule);
        task.Status.Should().Be(OrderStatusRules.Dispatched, "ohne PDF wird nichts vermerkt");
    }

    [Fact]
    public void Papiere_je_Etappe_verlangen_eine_Etappe()
    {
        var validator = new BuildOrderPaperValidator();

        validator.Validate(new BuildOrderPaper(Guid.NewGuid(), null, OrderPaperKind.DeliveryNote)).IsValid.Should().BeFalse();
        validator.Validate(new BuildOrderPaper(Guid.NewGuid(), null, OrderPaperKind.Confirmation)).IsValid.Should().BeTrue();
        validator.Validate(new BuildOrderPaper(Guid.NewGuid(), Guid.NewGuid(), (OrderPaperKind)9)).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("order-slip", OrderPaperKind.OrderSlip)]
    [InlineData("Picking-Slip", OrderPaperKind.PickingSlip)]
    [InlineData("delivery-note", OrderPaperKind.DeliveryNote)]
    [InlineData(" confirmation ", OrderPaperKind.Confirmation)]
    public void Kuerzel_der_Route_werden_gelesen(string code, OrderPaperKind expected)
    {
        OrderPaperKinds.TryParse(code, out var kind).Should().BeTrue();
        kind.Should().Be(expected);
        OrderPaperKinds.TryParse(OrderPaperKinds.Code(expected), out _).Should().BeTrue();
    }

    [Fact]
    public void Unbekannte_Kuerzel_werden_abgelehnt()
    {
        OrderPaperKinds.TryParse("etiketten", out _).Should().BeFalse();
        OrderPaperKinds.TryParse(null, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(30020261878L, "300.20.26.1878")]
    [InlineData(2026303L, "202.63.03")]
    [InlineData(4711L, "4711")]
    [InlineData(0L, "")]
    public void Dossiernummern_stehen_wie_in_der_Oberflaeche(long number, string expected) =>
        OrderPaperFormat.DossierNumber(number).Should().Be(expected);
}
