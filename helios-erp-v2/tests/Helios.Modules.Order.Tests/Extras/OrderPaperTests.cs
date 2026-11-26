using FluentAssertions;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Extras;

/// <summary>
/// Auftragspapiere (Paket 7; Entwurf 5.9): Inhalt von Auftragsschein, Rüst- und Lieferschein und
/// Auftragsbestätigung, Drucklayout, Statuswirkung beim Druck (Entwurf 3.9, N-13), Rechte.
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

    private BuildOrderPaperHandler Handler(OrderTestUser user)
    {
        var loader = new OrderPaperSourceLoader(Orders, Tasks, Positions, Addresses, Assignments, Carriers, _directory, Dossiers, Customers, Rates, _vat, Pricing, Clock);
        return new BuildOrderPaperHandler(Orders, Tasks, Positions, new OrderPaperBuilder(loader, _layouts, _renderer), user);
    }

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
        int sequence = 1)
    {
        var position = OrderPosition.Create(
            OrderPositionId.New(),
            order.Id,
            task.Id,
            sequence,
            new OrderPositionItem(Guid.NewGuid(), "A-" + sequence, name, 1, groupType, false, true, false, VatCode),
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
        result.Value.FileName.Should().Be("Auftragsschein-3-00001-M1.pdf");
        result.Value.PageCount.Should().Be(2);
        var document = Printed;
        document.Title.Should().Be("Auftragsschein 3-00001-M1");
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
    public async Task Ruestschein_zeigt_Verkauf_und_Miete_und_nur_Adressen_mit_Materialschein()
    {
        var order = await SeedPaperOrderAsync();
        var task = await SeedTaskAsync(order);
        await AddAddressAsync(task, OrderTaskAddressKinds.Loading, "Lager Nord", onMaterialSlip: false, sortOrder: 1);
        await AddAddressAsync(task, OrderTaskAddressKinds.Unloading, "Neubau Süd", onMaterialSlip: true, sortOrder: 2);
        var service = await AddPositionAsync(order, task, groupType: 2, "Möbelpacker", quantity: 3, price: 80m, factor: 8m);
        var sale = await AddPositionAsync(order, task, groupType: 1, "Kartonschachtel", quantity: 20, price: 3m, sequence: 2);
        var rent = await AddPositionAsync(order, task, groupType: 3, "Kleiderbox", quantity: 4, price: 10m, factor: 2m, sequence: 3);
        var fee = await AddPositionAsync(order, task, groupType: 4, "Parkbewilligung", quantity: 1, price: 50m, sequence: 4);

        var result = await Handler(OrderTestUser.Editor()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.PickingSlip, MarkPrinted: true), default);

        result.IsSuccess.Should().BeTrue();
        var cells = Cells(Printed).ToList();
        cells.Should().Contain(["Verkauf", "Kartonschachtel", "Miete", "Kleiderbox", "Küche"]);
        cells.Should().NotContain(["Möbelpacker", "Parkbewilligung"]);
        cells.Should().Contain(cell => cell.Contains("Neubau Süd"));
        cells.Should().NotContain(cell => cell.Contains("Lager Nord"));
        sale.Status.Should().Be(OrderStatusRules.Ready);
        rent.Status.Should().Be(OrderStatusRules.Ready);
        service.Status.Should().Be(OrderStatusRules.Captured);
        fee.Status.Should().Be(OrderStatusRules.Captured);
        task.Status.Should().Be(OrderStatusRules.Captured, "der Rüstschein setzt nur die Positionen");
    }

    [Fact]
    public async Task Lieferschein_hebt_Positionen_und_Etappe_auf_22()
    {
        var order = await SeedPaperOrderAsync();
        var task = await SeedTaskAsync(order);
        var sale = await AddPositionAsync(order, task, groupType: 1, "Kartonschachtel", quantity: 20, price: 3m);

        var result = await Handler(OrderTestUser.Editor()).Handle(new BuildOrderPaper(order.Id.Value, task.Id.Value, OrderPaperKind.DeliveryNote, MarkPrinted: true), default);

        result.IsSuccess.Should().BeTrue();
        sale.Status.Should().Be(OrderStatusRules.DeliverySlipPrinted);
        task.Status.Should().Be(OrderStatusRules.DeliverySlipPrinted);
        Printed.Blocks.OfType<PrintSignature>().Should().ContainSingle();
        Printed.Title.Should().StartWith("Lieferschein");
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
    [InlineData(4711L, "4711")]
    [InlineData(0L, "")]
    public void Dossiernummern_stehen_wie_in_der_Oberflaeche(long number, string expected) =>
        OrderPaperFormat.DossierNumber(number).Should().Be(expected);
}
