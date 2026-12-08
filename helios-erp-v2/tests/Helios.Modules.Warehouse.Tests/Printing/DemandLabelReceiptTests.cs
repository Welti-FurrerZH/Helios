using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Printing;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Tests.Printing;

/// <summary>Bestelllisten (R-L53), Lagerfach-Etiketten (A-L14), Buchungsbeleg und Vorgaben des Dialogs.</summary>
public sealed class DemandLabelReceiptTests
{
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 31);

    private readonly PrintingFixture _fixture = new();

    private WarehouseDemandRow Demand(int groupType, Guid department, int orderNumber, int taskNumber, DateOnly date, WarehouseItem item, decimal quantity, Guid? customerId = null)
    {
        var row = new WarehouseDemandRow(Guid.NewGuid(), orderNumber, Guid.NewGuid(), taskNumber, date, customerId, item.Id, quantity);
        _fixture.Demand.Rows.Add((groupType, department, row));
        return row;
    }

    // ---- Bestelllisten ------------------------------------------------------------------------

    [Fact]
    public async Task Mietartikelbestellungen_summieren_je_Artikel_und_listen_nach_Auftrag_Etappe_Bezeichnung()
    {
        var decke = _fixture.Item("2001", "Decke");
        var buegel = _fixture.Item("2002", "Bügel");
        var customer = new WarehouseCustomer(Guid.NewGuid(), 4711, "Muster AG", null, true, false);
        _fixture.Names.Customers.Add(customer);
        Demand(3, PrintingFixture.DepartmentA, 30000002, 1, From.AddDays(1), decke, 5m, customer.Id);
        Demand(3, PrintingFixture.DepartmentA, 30000001, 2, From.AddDays(3), decke, 2m);
        Demand(3, PrintingFixture.DepartmentA, 30000001, 2, From.AddDays(3), buegel, 1m);
        Demand(3, PrintingFixture.DepartmentB, 30000003, 1, From.AddDays(1), decke, 9m);

        var result = await _fixture.Build(_fixture.Viewer(PrintingFixture.DepartmentA), WarehouseListKind.RentOrders, new WarehouseListFilter(From: From, To: To));

        result.IsSuccess.Should().BeTrue();
        _fixture.Demand.Calls.Should().Equal((From, To, PrintingFixture.DepartmentA, 3));
        var tables = _fixture.Renderer.Last!.Blocks.OfType<PrintTable>().ToList();
        tables[0].Rows.Select(row => string.Join("|", row.Cells)).Should().Equal("2002|Bügel|1", "2001|Decke|7");
        // Original: ORDER BY Auftrag, Etappe, udf_ITEM_ItemDescr (Bezeichnung), nicht die Artikelnummer.
        tables[1].Rows.Select(row => string.Join("|", row.Cells)).Should().Equal(
            "300-00001-M2||2002|Bügel|1",
            "300-00001-M2||2001|Decke|2",
            "300-00002-M1|Muster AG|2001|Decke|5");
        _fixture.Renderer.Last.Title.Should().Be(DemandList.RentTitle);
    }

    [Fact]
    public async Task Verkaufsartikelbestellung_ordnet_zuerst_nach_Datum_und_zeigt_es()
    {
        var karton = _fixture.Item("1001", "Karton", groupType: 1);
        Demand(1, PrintingFixture.DepartmentA, 30000001, 1, From.AddDays(5), karton, 10m);
        Demand(1, PrintingFixture.DepartmentA, 30000009, 1, From.AddDays(2), karton, 20m);

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.SalesOrders, new WarehouseListFilter(From: From, To: To, DepartmentId: PrintingFixture.DepartmentA));

        result.IsSuccess.Should().BeTrue();
        var details = _fixture.Renderer.Last!.Blocks.OfType<PrintTable>().Last();
        details.Rows.Select(row => string.Join("|", row.Cells)).Should().Equal(
            "03.12.2026|300-00009-M1||1001|Karton|20",
            "06.12.2026|300-00001-M1||1001|Karton|10");
        result.Value.FileName.Should().Be("Verkaufsartikelbestellung-2026-12-01_2026-12-31.pdf");
    }

    [Fact]
    public async Task Bestelllisten_brauchen_einen_Bereich()
    {
        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.RentOrders, new WarehouseListFilter(From: From, To: To));

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
        _fixture.Demand.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Auftrag_im_Host_sind_die_Bestelllisten_gesperrt()
    {
        _fixture.Demand.IsAvailable = false;

        var result = await _fixture.Build(_fixture.Viewer(PrintingFixture.DepartmentA), WarehouseListKind.SalesOrders, new WarehouseListFilter(From: From, To: To));

        result.ShouldFailWithListRule($"integration.{UnavailableWarehouseDemandSource.PortName}.unavailable");
    }

    [Fact]
    public async Task Bestelllisten_mit_zu_vielen_Zeilen_ergeben_die_Regel()
    {
        _fixture.Settings = WarehouseSettings.Default with { MaxListRows = 2 };
        var decke = _fixture.Item("2001", "Decke");
        Demand(3, PrintingFixture.DepartmentA, 30000001, 1, From, decke, 1m);
        Demand(3, PrintingFixture.DepartmentA, 30000002, 1, From, decke, 1m);

        var result = await _fixture.Build(_fixture.Viewer(PrintingFixture.DepartmentA), WarehouseListKind.RentOrders, new WarehouseListFilter(From: From, To: To));

        // Eine Summenzeile und zwei Einzelzeilen.
        result.ShouldFailWithListRule(WarehouseRuleNames.ListTooManyRows);
    }

    // ---- Etiketten ----------------------------------------------------------------------------

    [Fact]
    public async Task Etiketten_fuer_jedes_Fach_unter_dem_Ort_in_der_Reihenfolge_des_Baums()
    {
        var (warehouse, floor, rack, f1) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var f2 = _fixture.Tree.Add(StorageLocationKind.Bin, rack, "F2");
        var container = _fixture.Tree.Add(StorageLocationKind.Container, f2, string.Empty, "C-7");
        var otherRack = _fixture.Tree.Add(StorageLocationKind.Rack, floor, "R2");
        _fixture.Tree.Add(StorageLocationKind.Bin, otherRack, "F9");

        var result = await _fixture.Build(_fixture.Viewer(PrintingFixture.DepartmentA), WarehouseListKind.BinLabels, new WarehouseListFilter(LocationId: rack.Id.Value));

        result.IsSuccess.Should().BeTrue();
        _fixture.Renderer.Last!.Blocks.OfType<PrintHeading>().Skip(1).Select(heading => heading.Text)
            .Should().Equal("Halle/EG/R1/F1", "Halle/EG/R1/F2", "Halle/EG/R1/F2/C-7");
        _fixture.Renderer.Head().Should().Contain("Etiketten: 3");
        BinLabelList.Labels(_fixture.Tree.Build(), warehouse, new WarehouseScope(true, null)).Should().HaveCount(4);
        f1.Kind.Should().Be(StorageLocationKind.Bin);
        container.Kind.Should().Be(StorageLocationKind.Container);
    }

    [Fact]
    public async Task Etiketten_eines_fremden_Bereichs_werden_abgelehnt()
    {
        var (_, _, rack, _) = _fixture.Chain("Halle Basel", PrintingFixture.DepartmentB);

        var result = await _fixture.Build(_fixture.Viewer(PrintingFixture.DepartmentA), WarehouseListKind.BinLabels, new WarehouseListFilter(LocationId: rack.Id.Value));

        result.ShouldFailWithListRule(WarehouseRuleNames.LocationNotVisible);
    }

    [Fact]
    public async Task Zu_viele_Etiketten_ergeben_die_Regel()
    {
        var (_, _, rack, _) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        for (var index = 0; index < WarehouseListRules.MaxLabels; index++)
        {
            _fixture.Tree.Add(StorageLocationKind.Bin, rack, $"G{index:0000}");
        }

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.BinLabels, new WarehouseListFilter(LocationId: rack.Id.Value));

        result.ShouldFailWithListRule(WarehouseListRules.TooManyLabels);
    }

    [Fact]
    public async Task Etiketten_eines_unbekannten_Orts_ergeben_nicht_gefunden()
    {
        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.BinLabels, new WarehouseListFilter(LocationId: Guid.NewGuid()));

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Buchungsbeleg ------------------------------------------------------------------------

    private List<StockMovement> Booking(LocationNode from, LocationNode to, Guid userId)
    {
        var bookingId = Guid.NewGuid();
        var karton = _fixture.Item("1001", "Karton");
        var task = _fixture.Orders.AddTask(30000001, 1);
        var position = _fixture.Orders.Position(task, karton.Id);
        var tree = _fixture.Tree.Build();
        StockMovement Line(int line, StockMovementKind kind, LocationNode? source, LocationNode? target, string text, Guid? positionId = null) =>
            StockMovement.Record(
                StockMovementId.New(),
                new StockMovementDraft(
                    bookingId, line, kind, karton.Id, 2m,
                    source?.Id, source is null ? string.Empty : tree.PathOf(source.Id),
                    target?.Id, target is null ? string.Empty : tree.PathOf(target.Id),
                    From, userId, null, positionId is null ? null : task.OrderId, positionId is null ? null : task.TaskId, positionId,
                    false, StockMovementOrigin.Mask, null, text, false),
                new DateTimeOffset(2026, 12, 1, 9, 15, 0, TimeSpan.Zero));
        var lines = new List<StockMovement>
        {
            Line(2, StockMovementKind.Transfer, from, to, "umlagern"),
            Line(1, StockMovementKind.Outbound, from, null, "zum Auftrag", position.PositionId),
        };
        _fixture.Stock.Bookings.AddRange(lines);
        return lines;
    }

    [Fact]
    public async Task Buchungsbeleg_zeigt_die_Zeilen_in_Folge_mit_Auftrag_und_Buchendem()
    {
        var (_, _, rack, f1) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var f2 = _fixture.Tree.Add(StorageLocationKind.Bin, rack, "F2");
        var userId = Guid.NewGuid();
        _fixture.Names.Users.Add(new WarehouseUserName(userId, "Erika Muster", "EM", PrintingFixture.DepartmentA, null));
        var lines = Booking(f1, f2, userId);

        var result = await _fixture.ReceiptHandler(_fixture.Viewer(PrintingFixture.DepartmentA))
            .Handle(new BuildBookingReceipt(lines[0].BookingId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Buchungsbeleg-2026-12-01.pdf");
        _fixture.Renderer.Rows().Select(row => string.Join("|", row.Cells)).Should().Equal(
            "1|Auslagerung|1001|Karton|2|Halle/EG/R1/F1||300-00001-M1|zum Auftrag",
            "2|Umlagerung|1001|Karton|2|Halle/EG/R1/F1|Halle/EG/R1/F2||umlagern");
        _fixture.Renderer.Head().Should().Contain("von Erika Muster").And.Contain("Valuta: 01.12.2026").And.Contain("Gebucht: 01.12.2026 09:15");
    }

    [Fact]
    public async Task Buchungsbeleg_eines_fremden_Bereichs_wird_abgelehnt_und_ein_unbekannter_nicht_gefunden()
    {
        var (_, _, rack, f1) = _fixture.Chain("Halle Basel", PrintingFixture.DepartmentB);
        var f2 = _fixture.Tree.Add(StorageLocationKind.Bin, rack, "F2");
        var lines = Booking(f1, f2, Guid.NewGuid());
        var viewer = _fixture.Viewer(PrintingFixture.DepartmentA);

        var foreign = await _fixture.ReceiptHandler(viewer).Handle(new BuildBookingReceipt(lines[0].BookingId), CancellationToken.None);
        foreign.ShouldFailWithListRule(WarehouseRuleNames.LocationNotVisible);

        var unknown = await _fixture.ReceiptHandler(viewer).Handle(new BuildBookingReceipt(Guid.NewGuid()), CancellationToken.None);
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();

        var admin = await _fixture.ReceiptHandler(_fixture.Administrator()).Handle(new BuildBookingReceipt(lines[0].BookingId), CancellationToken.None);
        admin.IsSuccess.Should().BeTrue();
    }

    // ---- Vorgaben -----------------------------------------------------------------------------

    [Fact]
    public async Task Vorgaben_sperren_den_Bereich_ohne_Administratorrecht()
    {
        var viewer = await _fixture.OptionsHandler(_fixture.Viewer(PrintingFixture.DepartmentA)).Handle(new GetWarehouseListOptions(), CancellationToken.None);
        viewer.Value.Should().Be(new WarehouseListOptionsDto(false, PrintingFixture.DepartmentA, true, 366, WarehouseListRules.MaxLabels));

        _fixture.Demand.IsAvailable = false;
        var admin = await _fixture.OptionsHandler(_fixture.Administrator(PrintingFixture.DepartmentB)).Handle(new GetWarehouseListOptions(), CancellationToken.None);
        admin.Value.Should().Be(new WarehouseListOptionsDto(true, PrintingFixture.DepartmentB, false, 366, WarehouseListRules.MaxLabels));
    }
}
