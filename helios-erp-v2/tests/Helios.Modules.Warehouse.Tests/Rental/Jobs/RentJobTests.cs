using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Jobs;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Tests.Rental.Integration;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Jobs;

public sealed class RentJobScheduleTests
{
    private static readonly TimeOnly OneAm = new(1, 0);

    [Theory]
    [InlineData("2026-11-20T00:59:00", null)]
    [InlineData("2026-11-20T01:00:00", "2026-11-20")]
    [InlineData("2026-11-20T03:59:00", "2026-11-20")]
    [InlineData("2026-11-20T04:00:00", null)]
    [InlineData("2026-11-20T14:00:00", null)]
    public void Faellig_zur_Uhrzeit_und_drei_Stunden_danach(string now, string? expected)
    {
        RentJobSchedule.DueDate(DateTime.Parse(now, System.Globalization.CultureInfo.InvariantCulture), OneAm, null)
            .Should().Be(expected is null ? null : DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Einmal_je_Tag_und_ein_Fenster_ueber_Mitternacht_gehoert_zum_Vortag()
    {
        RentJobSchedule.DueDate(new DateTime(2026, 11, 20, 1, 30, 0), OneAm, new DateOnly(2026, 11, 20)).Should().BeNull();
        RentJobSchedule.DueDate(new DateTime(2026, 11, 20, 1, 30, 0), OneAm, new DateOnly(2026, 11, 19)).Should().Be(new DateOnly(2026, 11, 20));
        RentJobSchedule.DueDate(new DateTime(2026, 11, 21, 0, 15, 0), new TimeOnly(23, 30), null).Should().Be(new DateOnly(2026, 11, 20));
    }
}

public sealed class RentJobHandlerTests
{
    private readonly RentTestDatabase _database = new();
    private readonly RentTestOrders _orders = new();
    private readonly RentTestItems _items = new();
    private readonly RentTestClock _clock = new();
    private readonly IWarehouseNames _names = Substitute.For<IWarehouseNames>();
    private readonly RentTestCheckpoint _checkpoint;
    private readonly Guid _dossierId = Guid.NewGuid();
    private readonly Guid _orderId = Guid.NewGuid();
    private readonly Guid _customerId = Guid.NewGuid();
    private readonly RentTaskReference _task;
    private readonly WarehouseItem _rentItem;
    private readonly RentAccount _account;

    public RentJobHandlerTests()
    {
        _checkpoint = new RentTestCheckpoint(_database);
        _task = RentTestData.TaskRef(_orderId, _customerId, _dossierId, dateFrom: new DateOnly(2026, 11, 2));
        _orders.Tasks[_task.TaskId] = _task;
        _rentItem = _items.Add(RentLineRules.RentGroupType, name: "Zügelkiste");
        _account = _database.Account(_customerId);
        _names.IsAvailable.Returns(true);
        _names.GetDossiersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<Guid>>()
                .Where(id => id == _dossierId)
                .Select(id => new WarehouseDossier(id, 300_999, "Dossier", RentTestData.DepartmentId, null, _customerId, null, true, true, false, false))
                .ToList());
    }

    [Fact]
    public async Task Automatisch_schliessen_bucht_den_Saldo_zurueck_mit_Valuta_nach_der_letzten_Buchung()
    {
        var line = Line(2m, new DateOnly(2026, 11, 3), price: 10m);

        var result = await AutoClose().Handle(new RunRentAutoClose(new DateOnly(2026, 11, 20)), CancellationToken.None);

        result.Value.Should().Be(new RentJobResultDto(1, 1, 0));
        line.IsClosed.Should().BeTrue();
        line.ClosedReason.Should().Be(RentCloseReason.AutoReturn);
        line.Balance.Should().Be(0m);
        var entry = line.Entries.Last();
        entry.Kind.Should().Be(RentEntryKind.AutoReturn);
        entry.ValueDate.Should().Be(new DateOnly(2026, 11, 4));
        entry.Source.Should().Be(RentEntrySource.Job);
        _checkpoint.Commits.Should().Be(1);
    }

    [Fact]
    public async Task Automatisch_schliessen_nimmt_auch_geschlossene_und_uebergeht_geloeschte_Auftragspositionen()
    {
        var closed = Line(2m, new DateOnly(2026, 11, 3), price: 10m);
        closed.Close(RentCloseReason.Manual, _clock.UtcNow);
        var deleted = Line(1m, new DateOnly(2026, 11, 3), price: 10m, positionDeleted: true);
        var missing = Line(1m, new DateOnly(2026, 11, 3));
        var serial = RentTestData.Line(_database, _account, _task, _items.Add(RentLineRules.RentGroupType, hasSerialNumbers: true), 1m, new DateOnly(2026, 11, 3));

        var result = await AutoClose().Handle(new RunRentAutoClose(new DateOnly(2026, 11, 20)), CancellationToken.None);

        result.Value.Should().Be(new RentJobResultDto(3, 1, 0));
        closed.Balance.Should().Be(0m);
        closed.ClosedReason.Should().Be(RentCloseReason.Manual);
        deleted.Balance.Should().Be(1m);
        missing.Balance.Should().Be(1m);
        serial.Balance.Should().Be(1m);
    }

    [Fact]
    public async Task Automatisch_schliessen_zaehlt_einen_nicht_gespeicherten_Block_als_gescheitert()
    {
        Line(2m, new DateOnly(2026, 11, 3), price: 10m);
        _database.FailingSaves = 1;

        var result = await AutoClose().Handle(new RunRentAutoClose(new DateOnly(2026, 11, 20)), CancellationToken.None);

        result.Value.Should().Be(new RentJobResultDto(1, 0, 1));
    }

    [Fact]
    public async Task Nachtlaeufe_verlangen_den_Systembenutzer_oder_einen_Administrator()
    {
        var plain = await AutoClose(RentTestUsers.SignedIn(RentalPermissions.Manage)).Handle(new RunRentAutoClose(new DateOnly(2026, 11, 20)), CancellationToken.None);
        var admin = await AutoClose(RentTestUsers.SignedIn(RentalPermissions.Administrator)).Handle(new RunRentAutoClose(new DateOnly(2026, 11, 20)), CancellationToken.None);
        var anonymous = await Refresh(RentTestUsers.Anonymous()).Handle(new RefreshRentLineReferences(), CancellationToken.None);
        _orders.IsAvailable = false;
        var noOrders = await AutoClose().Handle(new RunRentAutoClose(new DateOnly(2026, 11, 20)), CancellationToken.None);

        plain.Errors.Single().Should().BeOfType<ForbiddenError>();
        admin.IsSuccess.Should().BeTrue();
        anonymous.Errors.Single().Should().BeOfType<UnauthorizedError>();
        noOrders.IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task Anzeigekopien_folgen_dem_Auftrag_dem_Dossier_und_dem_Artikel()
    {
        var line = Line(2m, new DateOnly(2026, 11, 3));
        _orders.Tasks[_task.TaskId] = _task with { OrderNumber = 4712, TaskNumber = 3, IsOrderDeleted = true };
        _items.Items[_rentItem.Id] = _rentItem with { HasSerialNumbers = true };

        var first = await Refresh().Handle(new RefreshRentLineReferences(), CancellationToken.None);
        var second = await Refresh().Handle(new RefreshRentLineReferences(), CancellationToken.None);

        first.Value.Should().Be(new RentJobResultDto(1, 1, 0));
        second.Value.Should().Be(new RentJobResultDto(1, 0, 0));
        line.OrderNumber.Should().Be(4712);
        line.TaskNumber.Should().Be(3);
        line.IsOrderDeleted.Should().BeTrue();
        line.DossierNumber.Should().Be(300_999);
        line.HasSerialNumbers.Should().BeTrue();
    }

    [Fact]
    public async Task Mietverlauf_schreibt_Bestand_und_Verkauf_und_markiert_den_Verkauf()
    {
        var open = Line(3m, new DateOnly(2026, 11, 3), price: 12.5m);
        var sold = Line(2m, new DateOnly(2026, 11, 3), price: 8m);
        sold.Return(RentJournalEntryId.New(), 1m, new DateOnly(2026, 11, 5), "Rücknahme", RentEntrySource.Manual, null, _clock.UtcNow);
        var salePosition = Guid.NewGuid();
        _orders.Positions[salePosition] = new RentPositionReference(salePosition, _orderId, _task.TaskId, Guid.NewGuid(), 99m, 21, false);
        var sale = sold.SellBalance(Guid.NewGuid(), salePosition, new DateOnly(2026, 11, 6), _clock.UtcNow);
        _database.Save();

        var result = await History().Handle(new RecordRentHistory(new DateOnly(2026, 11, 20)), CancellationToken.None);

        result.Value.Should().Be(new RentJobResultDto(2, 2, 0));
        var run = _database.Runs.Single();
        run.RunDate.Should().Be(new DateOnly(2026, 11, 20));
        run.IsFinished.Should().BeTrue();
        run.Failed.Should().BeFalse();
        var balance = run.Entries.Single(entry => entry.Kind == RentHistoryEntryKind.Balance);
        balance.LineId.Should().Be(open.Id);
        balance.ExportKey.Should().Be(5_000);
        balance.Balance.Should().Be(3m);
        balance.UnitPrice.Should().Be(12.5m);
        balance.Amount.Should().Be(37.5m);
        balance.DossierNumber.Should().Be(300_999);
        balance.TaskDateFrom.Should().Be(new DateOnly(2026, 11, 2));
        balance.Text.Should().Be("Zügelkiste");
        var saleEntry = run.Entries.Single(entry => entry.Kind == RentHistoryEntryKind.Sale);
        saleEntry.JournalEntryId.Should().Be(sale.Id);
        saleEntry.Quantity.Should().Be(1m);
        saleEntry.Text.Should().Be("Verkauf Zügelkiste");
        sale.IsRecordedInHistory.Should().BeTrue();
        sale.HistoryRunId.Should().Be(run.Id);
    }

    [Fact]
    public async Task Mietverlauf_Verkauf_von_Hand_nimmt_den_Preis_der_Mietposition_wie_das_Original()
    {
        // Original History:118, :130: CAD.decQty * OD.decPrice über CAD.intOrderDID, nicht die Verkaufsposition.
        var sold = Line(3m, new DateOnly(2026, 11, 3), price: 8m);
        sold.Return(RentJournalEntryId.New(), 1m, new DateOnly(2026, 11, 5), "Rücknahme", RentEntrySource.Manual, null, _clock.UtcNow);
        var salePosition = Guid.NewGuid();
        _orders.Positions[salePosition] = new RentPositionReference(salePosition, _orderId, _task.TaskId, Guid.NewGuid(), 99m, 21, false);
        sold.SellBalance(Guid.NewGuid(), salePosition, new DateOnly(2026, 11, 6), _clock.UtcNow);
        var autoReturned = Line(1m, new DateOnly(2026, 11, 3), price: 6.5m, positionDeleted: true);
        autoReturned.AutoReturn(new DateOnly(2026, 11, 4), _clock.UtcNow);

        var result = await History().Handle(new RecordRentHistory(new DateOnly(2026, 11, 20)), CancellationToken.None);

        result.Value.Should().Be(new RentJobResultDto(2, 2, 0));
        var entries = _database.Runs.Single().Entries;
        var manual = entries.Single(entry => entry.LineId == sold.Id);
        manual.Quantity.Should().Be(2m);
        manual.UnitPrice.Should().Be(8m);
        manual.Amount.Should().Be(16m);
        var automatic = entries.Single(entry => entry.LineId == autoReturned.Id);
        automatic.UnitPrice.Should().Be(6.5m);
        automatic.Amount.Should().Be(6.5m);
    }

    [Fact]
    public async Task Mietverlauf_einmal_je_Tag_und_ohne_Dossier_oder_mit_geloeschter_Position_kein_Bestand()
    {
        var withoutDossier = RentTestData.TaskRef(_orderId, _customerId, null, taskNumber: 2);
        _orders.Tasks[withoutDossier.TaskId] = withoutDossier;
        Line(1m, new DateOnly(2026, 11, 3), price: 5m, task: withoutDossier);
        Line(1m, new DateOnly(2026, 11, 3), price: 5m, positionDeleted: true);

        var first = await History().Handle(new RecordRentHistory(new DateOnly(2026, 11, 20)), CancellationToken.None);
        var again = await History().Handle(new RecordRentHistory(new DateOnly(2026, 11, 20)), CancellationToken.None);

        first.Value.Should().Be(new RentJobResultDto(2, 0, 2));
        again.Value.Should().Be(new RentJobResultDto(0, 0, 0));
        _database.Runs.Should().ContainSingle().Which.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Mietverlauf_protokolliert_einen_gescheiterten_Lauf_und_scheitert_fuer_den_naechsten_Versuch()
    {
        Line(3m, new DateOnly(2026, 11, 3), price: 12.5m);
        _database.FailingSaves = 1;

        var result = await History().Handle(new RecordRentHistory(new DateOnly(2026, 11, 20)), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.OfType<BusinessRuleError>().Single().Code.Should().Be("warehouse.rent.job_checkpoint_failed");
        var run = _database.Runs.Single();
        run.Failed.Should().BeTrue();
        run.Entries.Should().BeEmpty();
        _checkpoint.Discards.Should().Be(1);
    }

    [Fact]
    public async Task Mietverlauf_ein_gescheiterter_Lauf_sperrt_den_Tag_nicht()
    {
        var open = Line(2m, new DateOnly(2026, 11, 3), price: 5m);
        _database.FailingSaves = 1;

        var failed = await History().Handle(new RecordRentHistory(new DateOnly(2026, 11, 20)), CancellationToken.None);
        var retried = await History().Handle(new RecordRentHistory(new DateOnly(2026, 11, 20)), CancellationToken.None);
        var again = await History().Handle(new RecordRentHistory(new DateOnly(2026, 11, 20)), CancellationToken.None);

        failed.IsFailed.Should().BeTrue();
        retried.Value.Should().Be(new RentJobResultDto(1, 1, 0));
        again.Value.Should().Be(new RentJobResultDto(0, 0, 0));
        _database.Runs.Should().HaveCount(2);
        _database.Runs.Single(run => run.Failed).IsDeleted.Should().BeTrue();
        var run = _database.Runs.Single(run => !run.Failed);
        run.IsDeleted.Should().BeFalse();
        run.RunDate.Should().Be(new DateOnly(2026, 11, 20));
        run.Entries.Should().ContainSingle().Which.LineId.Should().Be(open.Id);
    }

    [Fact]
    public async Task Mietverlauf_beginnt_ohne_Artikelstamm_nicht()
    {
        _items.IsAvailable = false;

        var result = await History().Handle(new RecordRentHistory(new DateOnly(2026, 11, 20)), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        _database.Runs.Should().BeEmpty();
        _database.Pending.Should().BeEmpty();
    }

    private RentAccountLine Line(decimal delivered, DateOnly valueDate, decimal? price = null, bool positionDeleted = false, RentTaskReference? task = null)
    {
        var positionId = Guid.NewGuid();
        var reference = task ?? _task;
        if (price is { } unitPrice)
        {
            _orders.Positions[positionId] = new RentPositionReference(positionId, reference.OrderId, reference.TaskId, _rentItem.Id, unitPrice, 21, positionDeleted);
        }

        return RentTestData.Line(_database, _account, reference, _rentItem, delivered, valueDate, positionId);
    }

    private RunRentAutoCloseHandler AutoClose(ICurrentUser? user = null) =>
        new(new RentTestReadStore(_database), new RentTestLines(_database), _orders, _checkpoint, user ?? RentTestUsers.JobUser(), _clock, NullLogger<RunRentAutoCloseHandler>.Instance);

    private RefreshRentLineReferencesHandler Refresh(ICurrentUser? user = null) =>
        new(new RentTestLines(_database), _orders, _names, _items, _checkpoint, user ?? RentTestUsers.JobUser(), NullLogger<RefreshRentLineReferencesHandler>.Instance);

    private RecordRentHistoryHandler History()
    {
        var history = new RentTestHistory(_database);
        return new RecordRentHistoryHandler(
            new RentTestReadStore(_database),
            new RentTestLines(_database),
            history,
            history,
            _orders,
            _names,
            _items,
            _checkpoint,
            RentTestUsers.JobUser(),
            _clock,
            NullLogger<RecordRentHistoryHandler>.Instance);
    }
}
