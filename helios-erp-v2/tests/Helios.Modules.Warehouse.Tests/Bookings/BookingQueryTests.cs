using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Structure;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using static Helios.Modules.Warehouse.Tests.Bookings.BookingFixture;

namespace Helios.Modules.Warehouse.Tests.Bookings;

/// <summary>Abfragen des Reiters «Artikel-Lagerung» (Paket LB).</summary>
public sealed class BookingQueryTests
{
    private readonly BookingFixture _fixture = new();

    private Task<Result<IReadOnlyList<LocationOptionDto>>> Sources(Guid itemId, ICurrentUser? user = null) =>
        new ListItemSourcesHandler(_fixture.Stock, _fixture.Structure.Store, _fixture.Structure.Names, user ?? _fixture.User)
            .Handle(new ListItemSources(itemId), CancellationToken.None);

    private Task<Result<PagedResult<IssueTaskDto>>> IssueTasks(string? search = null, ICurrentUser? user = null) =>
        new ListIssueTasksHandler(_fixture.Orders, _fixture.Structure.Names, user ?? _fixture.User)
            .Handle(new ListIssueTasks(search), CancellationToken.None);

    private Task<Result<IReadOnlyList<BookingLineProposalDto>>> IssueLines(Guid taskId) =>
        new ProposeIssueLinesHandler(_fixture.Orders, _fixture.Stock, _fixture.Structure.Store, _fixture.Structure.Items, _fixture.Structure.Names, _fixture.User)
            .Handle(new ProposeIssueLines(taskId), CancellationToken.None);

    private Task<Result<ReturnProposalDto>> ReturnLines(int taskNumber, int orderNumber = OrderNumber) =>
        new ProposeReturnLinesHandler(_fixture.Orders, _fixture.Rent, _fixture.Stock, _fixture.Structure.Store, _fixture.Structure.Items, _fixture.Structure.Names, _fixture.User)
            .Handle(new ProposeReturnLines(orderNumber, taskNumber), CancellationToken.None);

    // ---- Quellen ---------------------------------------------------------------------------------

    [Fact]
    public async Task Quellen_zeigen_Orte_mit_Bestand_im_Sichtbereich_mit_Menge()
    {
        var own = _fixture.BinA("Zürich");
        var foreign = _fixture.Structure.Chain("Basel", StructureFixture.DepartmentB).Bin;
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(own, item, 3m);
        _fixture.Stock.Put(foreign, item, 7m);

        var result = await Sources(item);

        result.Value.Should().ContainSingle().Which.Should().Match<LocationOptionDto>(option => option.Id == own.Id.Value && option.Quantity == 3m);
        (await Sources(item, StructureUsers.Anonymous())).IsFailed.Should().BeTrue();
    }

    // ---- «aus Auftrag übernehmen» ----------------------------------------------------------------

    [Fact]
    public async Task Etappen_zum_Auslagern_im_Bereich_des_Benutzers_mit_Kundenname()
    {
        _fixture.Structure.Names.AddCustomer(CustomerId, "Muster AG");
        _fixture.Orders.IssueTasks.Add(new WarehouseIssueTask(TaskId, OrderId, OrderNumber, 1, new DateOnly(2026, 11, 20), null, CustomerId, 2));

        var result = await IssueTasks("  150-00123 ");

        var query = _fixture.Orders.LastIssueQuery!.Value;
        query.Department.Should().Be(StructureFixture.DepartmentA);
        query.Search.Should().Be("150-00123");
        (query.Page, query.PageSize).Should().Be((1, 50));
        result.Value.Items.Should().Equal(new IssueTaskDto(TaskId, null, OrderNumber, 1, new DateOnly(2026, 11, 20), "Muster AG"));
    }

    [Fact]
    public async Task Ohne_Auftrag_ist_die_Liste_der_Etappen_leer()
    {
        _fixture.Orders.IsAvailable = false;

        var result = await IssueTasks();

        result.Value.Items.Should().BeEmpty();
        _fixture.Orders.LastIssueQuery.Should().BeNull();
    }

    [Fact]
    public async Task Auslagern_schlaegt_die_bestellte_Menge_und_die_Quelle_mit_der_groessten_Menge_vor()
    {
        var aarau = _fixture.BinA("Aarau");
        var zurich = _fixture.BinA("Zürich");
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(aarau, item, 2m);
        _fixture.Stock.Put(zurich, item, 6m);
        var position = _fixture.Position(item, quantity: 4m);
        _fixture.Position(item, status: 35);

        var lines = (await IssueLines(TaskId)).Value;

        var line = lines.Should().ContainSingle().Subject;
        line.Should().Match<BookingLineProposalDto>(row =>
            row.ItemId == item
            && row.Quantity == 4m
            && row.SourceLocationId == zurich.Id.Value
            && row.TargetLocationId == null
            && row.OrderTaskText == "150-00123-M1"
            && row.PositionId == position.PositionId
            && row.TaskId == TaskId
            && row.ItemName == "Karton");
        line.SourcePath.Should().Contain("Zürich").And.Contain("6");
    }

    [Fact]
    public async Task Bei_gleicher_Menge_entscheidet_der_Pfad_F_L29()
    {
        var zurich = _fixture.BinA("Zürich");
        var aarau = _fixture.BinA("Aarau");
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(zurich, item, 2m);
        _fixture.Stock.Put(aarau, item, 2m);
        _fixture.Position(item);

        var line = (await IssueLines(TaskId)).Value.Single();

        line.SourceLocationId.Should().Be(aarau.Id.Value);
    }

    [Fact]
    public async Task Vorgeschlagen_werden_nur_Orte_mit_Freigabe_fuer_den_Bereich_des_Benutzers()
    {
        var chain = _fixture.Structure.Chain("Zürich", StructureFixture.DepartmentA);
        var sharedForB = _fixture.Structure.Child(chain.Rack, StorageLocationKind.Bin, "F2", shareDepartment: StructureFixture.DepartmentB);
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(chain.Bin, item, 1m);
        _fixture.Stock.Put(sharedForB, item, 9m);
        _fixture.Position(item);

        var line = (await IssueLines(TaskId)).Value.Single();

        line.SourceLocationId.Should().Be(chain.Bin.Id.Value);
    }

    // ---- «Artikel einlagern» ---------------------------------------------------------------------

    [Fact]
    public async Task Ruecknahme_einer_Etappe_schlaegt_offene_Miete_und_gelieferten_Verkauf_der_Etappe_vor()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Wolldecke", group: 3);
        var sale = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, rent, 1m);
        var rentPosition = _fixture.Position(rent, group: 3, status: 21, delivered: 4m);
        var otherRent = _fixture.Position(rent, group: 3, status: 21, delivered: 4m, taskId: SecondTaskId, taskNumber: 2);
        _fixture.Rent.Open.Add(new OpenRentQuantity(OrderId, TaskId, rentPosition.PositionId, rent, Guid.NewGuid(), 3m));
        _fixture.Rent.Open.Add(new OpenRentQuantity(OrderId, SecondTaskId, otherRent.PositionId, rent, Guid.NewGuid(), 4m));
        var salePosition = _fixture.Position(sale, status: 21, delivered: 2m);
        _fixture.Position(sale, status: 21, delivered: 5m, taskId: SecondTaskId, taskNumber: 2);

        var proposal = (await ReturnLines(1)).Value;

        proposal.IsReturnTask.Should().BeFalse();
        proposal.Notes.Should().BeEmpty();
        proposal.Lines.Select(line => (line.ItemId, line.Quantity, line.PositionId, line.OrderTaskText)).Should().BeEquivalentTo(new[]
        {
            (rent, 3m, (Guid?)rentPosition.PositionId, "150-00123-M1"),
            (sale, 2m, (Guid?)salePosition.PositionId, "150-00123-M1"),
        });
        proposal.Lines.Single(line => line.ItemId == rent).TargetLocationId.Should().Be(bin.Id.Value);
        proposal.Lines.Single(line => line.ItemId == sale).TargetLocationId.Should().BeNull("ohne Bestand gibt es keinen Vorschlag");
    }

    [Fact]
    public async Task Ruecknahme_Etappe_nimmt_den_ganzen_Auftrag_ohne_Seriennummern()
    {
        var rent = _fixture.Item("Wolldecke", group: 3);
        var serial = _fixture.Item("Klavier", group: 3, serialNumbers: true);
        var sale = _fixture.Item("Karton");
        var first = _fixture.Position(rent, group: 3, status: 21, delivered: 4m);
        var second = _fixture.Position(rent, group: 3, status: 21, delivered: 4m, taskId: SecondTaskId, taskNumber: 2);
        var piano = _fixture.Position(serial, group: 3, status: 21, delivered: 1m);
        _fixture.Rent.Open.Add(new OpenRentQuantity(OrderId, TaskId, first.PositionId, rent, Guid.NewGuid(), 3m));
        _fixture.Rent.Open.Add(new OpenRentQuantity(OrderId, SecondTaskId, second.PositionId, rent, Guid.NewGuid(), 4m));
        _fixture.Rent.Open.Add(new OpenRentQuantity(OrderId, TaskId, piano.PositionId, serial, Guid.NewGuid(), 1m));
        _fixture.Position(sale, status: 21, delivered: 5m, taskId: SecondTaskId, taskNumber: 2);

        var proposal = (await ReturnLines(3)).Value;

        proposal.TaskId.Should().Be(ReturnTaskId);
        proposal.IsReturnTask.Should().BeTrue();
        proposal.Lines.Select(line => (line.ItemId, line.Quantity, line.OrderTaskText)).Should().BeEquivalentTo(new[]
        {
            (rent, 3m, "150-00123-M1"),
            (rent, 4m, "150-00123-M2"),
            (sale, 5m, "150-00123-M2"),
        });
        proposal.Lines.Should().OnlyContain(line => line.TaskId == ReturnTaskId, "gebucht wird auf die Rücknahme-Etappe");
        proposal.Notes.Should().ContainSingle().Which.Should().Contain("Klavier").And.Contain("Scanner");
    }

    [Fact]
    public async Task Ruecknahme_ohne_Offenes_meldet_einen_Hinweis_und_unbekannte_Etappen_scheitern()
    {
        var proposal = (await ReturnLines(1)).Value;

        proposal.Lines.Should().BeEmpty();
        proposal.Notes.Should().Equal("Für diesen Arbeitsschritt ist nichts zurückzunehmen.");
        (await ReturnLines(9)).Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }
}
