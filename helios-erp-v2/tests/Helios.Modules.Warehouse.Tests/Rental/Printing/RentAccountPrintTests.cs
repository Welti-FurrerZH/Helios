using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Accounts;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Printing;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Tests.Rental.Accounts;
using Helios.Modules.Warehouse.Tests.Rental.Domain;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Printing;

/// <summary>Druck «Mietkonto» (R-70 bis R-73, F-07): Druckbild, Journal im Druck, Layout, Seriennummern, Fehler.</summary>
public sealed class RentAccountPrintTests
{
    private static readonly DateTimeOffset Morning = new(2026, 11, 3, 9, 15, 10, TimeSpan.Zero);

    private readonly RentAccountTestKit _kit = new();
    private readonly IWarehousePrintLayoutSource _layouts = Substitute.For<IWarehousePrintLayoutSource>();
    private readonly IPdfRenderer _renderer = Substitute.For<IPdfRenderer>();
    private PrintDocument? _rendered;

    public RentAccountPrintTests()
    {
        _layouts.IsAvailable.Returns(true);
        _layouts.GetAsync(Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok<WarehousePrintLayout?>(null)));
        _renderer.RenderAsync(Arg.Any<PrintDocument>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _rendered = call.Arg<PrintDocument>();
                return Task.FromResult(new RenderedPdf([1, 2, 3], 2));
            });
    }

    [Fact]
    public void Journal_im_Druck_fasst_Art_Valuta_und_Minute_zusammen_R71()
    {
        var line = RentSamples.Line();
        line.Deliver(RentJournalEntryId.New(), 2m, new DateOnly(2026, 11, 3), "Lieferung", RentEntrySource.Manual, null, null, Morning);
        line.Deliver(RentJournalEntryId.New(), 3m, new DateOnly(2026, 11, 3), "Lieferung", RentEntrySource.Manual, null, null, Morning.AddSeconds(30));
        line.Deliver(RentJournalEntryId.New(), 1m, new DateOnly(2026, 11, 3), "Lieferung", RentEntrySource.Manual, null, null, Morning.AddMinutes(1));
        line.Return(RentJournalEntryId.New(), 4m, new DateOnly(2026, 11, 4), "Rücknahme", RentEntrySource.Manual, null, Morning.AddDays(1));

        var rows = RentAccountPrintComposer.MergeJournal(line.Entries);

        rows.Select(row => (row.Label, row.Quantity, row.RunningBalance)).Should().Equal(
            (RentAccountPrintComposer.DeliveryLabel, 5m, 5m),
            (RentAccountPrintComposer.DeliveryLabel, 1m, 6m),
            (RentAccountPrintComposer.ReturnLabel, 4m, 2m));
        rows[0].Minute.Should().Be(new DateTime(2026, 11, 3, 10, 15, 0), "Minute in Schweizer Zeit");
    }

    [Fact]
    public void Journal_im_Druck_folgt_Datum_und_Zeit_der_Bewegung_nicht_der_Valuta_R71()
    {
        var line = RentSamples.Line();
        line.Deliver(RentJournalEntryId.New(), 5m, new DateOnly(2026, 11, 3), "Lieferung", RentEntrySource.Manual, null, null, Morning);
        line.Deliver(RentJournalEntryId.New(), 3m, new DateOnly(2026, 11, 4), "Lieferung", RentEntrySource.Manual, null, null, Morning.AddDays(1));
        // Heute gebuchte Rücknahme mit zurückdatierter Valuta: im Original nach den älteren Lieferungen (ORDER BY dtmMoveDate, dtmMoveTime).
        line.Return(RentJournalEntryId.New(), 4m, new DateOnly(2026, 11, 1), "Rücknahme", RentEntrySource.Manual, null, Morning.AddDays(2));

        var rows = RentAccountPrintComposer.MergeJournal(line.Entries);

        rows.Select(row => (row.Label, row.Quantity, row.RunningBalance)).Should().Equal(
            (RentAccountPrintComposer.DeliveryLabel, 5m, 5m),
            (RentAccountPrintComposer.DeliveryLabel, 3m, 8m),
            (RentAccountPrintComposer.ReturnLabel, 4m, 4m));
        rows[^1].ValueDate.Should().Be(new DateOnly(2026, 11, 1));
        rows[^1].Minute.Should().Be(new DateTime(2026, 11, 5, 10, 15, 0));
    }

    [Fact]
    public async Task Spalten_Datum_und_Zeit_zeigen_die_Bewegung_die_abweichende_Valuta_steht_beim_Text_R71()
    {
        var line = _kit.Line(delivered: 6m);
        line.Return(RentJournalEntryId.New(), 2m, new DateOnly(2026, 11, 1), "Rücknahme", RentEntrySource.Manual, null, Morning.AddDays(2));

        await Handler(RentAccountTestKit.User(RentalPermissions.View)).Handle(new GetRentAccountPdf([RentAccountTestKit.KeyOf(line)], false), CancellationToken.None);

        var journal = _rendered!.Blocks.OfType<PrintTable>().ElementAt(1).Rows.Where(row => row.Cells[0].Length == 0).ToList();
        journal.Select(row => (row.Cells[1], row.Cells[2], row.Cells[3], row.Cells[6])).Should().Equal(
            ("05.03.2026", "10:00", "\x2013 Lieferung \x00B7 Valuta 03.11.2026", "6"),
            ("05.11.2026", "10:15", "\x2013 Rücknahme \x00B7 Valuta 01.11.2026", "4"));
    }

    [Fact]
    public void Laufender_Saldo_ist_die_Summe_mit_Vorzeichen_auch_nach_Saldo_null_F07()
    {
        var line = RentSamples.Line();
        line.ImportLegacyEntry(Legacy(1, RentMoveType.Delivery, RentEntryKind.Delivery, 5m, new DateOnly(2026, 1, 5)));
        line.ImportLegacyEntry(Legacy(2, RentMoveType.Return, RentEntryKind.Return, 5m, new DateOnly(2026, 1, 6)));
        line.ImportLegacyEntry(Legacy(3, RentMoveType.Return, RentEntryKind.Return, 2m, new DateOnly(2026, 1, 7)));

        var rows = RentAccountPrintComposer.MergeJournal(line.Entries);

        // Original: nach Saldo 0 beginnt der Saldo neu mit der nächsten Menge, also 2 statt -2.
        rows.Select(row => row.RunningBalance).Should().Equal(5m, 0m, -2m);
    }

    [Fact]
    public void Verkauf_und_automatische_Ruecknahme_heissen_Verkauf_eine_getippte_Ruecknahme_mit_Verkauf_im_Text_nicht()
    {
        var line = RentSamples.Delivered(10m);
        line.Return(RentJournalEntryId.New(), 1m, RentSamples.Day, "Rücknahme: Verkauf besprochen", RentEntrySource.Manual, null, RentSamples.Now.AddMinutes(5));
        line.SellBalance(Guid.NewGuid(), Guid.NewGuid(), RentSamples.Day, RentSamples.Now.AddMinutes(10));

        var labels = RentAccountPrintComposer.MergeJournal(line.Entries).Select(row => row.Label);

        labels.Should().Equal(RentAccountPrintComposer.DeliveryLabel, RentAccountPrintComposer.ReturnLabel, RentAccountPrintComposer.SaleLabel);
    }

    [Fact]
    public void Position_heisst_Auftrag_M_Etappe_R70()
    {
        RentAccountPrintComposer.LineLabel(30_000_001, 1).Should().Be("300-00001-M1");
        RentAccountPrintComposer.OrderNumber(0).Should().BeEmpty();
        RentAccountPrintComposer.Quantity(1234.5m).Should().Be(1234.5m.ToString("#,##0.##", System.Globalization.CultureInfo.GetCultureInfo("de-CH")));
    }

    [Fact]
    public async Task Druck_je_Kunde_mit_Uebersicht_Positionen_Journal_und_Summen_R70()
    {
        var line = _kit.Line(delivered: 4m, taskNumber: 2);
        var second = _kit.Line(delivered: 6m, taskNumber: 1);
        second.Return(RentJournalEntryId.New(), 1m, new DateOnly(2026, 11, 10), "Rücknahme", RentEntrySource.Manual, null, RentSamples.Now);
        var otherAccount = RentAccount.Create(Guid.NewGuid(), RentAccountKind.Rent, RentAccountTestKit.DepartmentId);
        var other = _kit.Line(delivered: 1m, account: otherAccount);
        _kit.Customers[otherAccount.CustomerId] = new WarehouseCustomer(otherAccount.CustomerId, 99, "Zeta GmbH", null, true, false);

        var result = await Handler(RentAccountTestKit.User(RentalPermissions.View))
            .Handle(new GetRentAccountPdf([RentAccountTestKit.KeyOf(line), RentAccountTestKit.KeyOf(other)], false), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Mietkonto-2026-11-20.pdf");
        result.Value.PageCount.Should().Be(2);
        result.Value.ToString().Should().NotContain("1, 2, 3");
        var blocks = _rendered!.Blocks;
        blocks.OfType<PrintHeading>().Where(heading => heading.Level == 2).Select(heading => heading.Text)
            .Should().Equal("Muster AG (Kunden-Nr. 10234)", "Zeta GmbH (Kunden-Nr. 99)");
        blocks.OfType<PrintPageBreak>().Should().ContainSingle();
        var overview = blocks.OfType<PrintTable>().First();
        overview.Rows[0].Cells.Should().Equal("M-100", "Absperrgitter", "10", "1", "9", "2");
        overview.Rows[^1].Style.Should().Be(PrintRowStyle.Total);
        var detail = blocks.OfType<PrintTable>().ElementAt(1);
        detail.Rows[0].Style.Should().Be(PrintRowStyle.GroupHeader);
        detail.Rows[0].Cells[0].Should().Be("300-00001");
        detail.Rows.Select(row => row.Cells[0]).Should().ContainInOrder("300-00001-M1", "300-00001-M2");
        // Datum und Zeit der Bewegung (05.03.2026, 10:00 Schweizer Zeit); die abweichende Valuta steht beim Text.
        detail.Rows.Should().Contain(row =>
            row.Cells[1] == "05.03.2026" && row.Cells[2] == "10:00" && row.Cells[3] == "\x2013 Rücknahme \x00B7 Valuta 10.11.2026" && row.Cells[5] == "1" && row.Cells[6] == "5");
        detail.Rows[^1].Style.Should().Be(PrintRowStyle.Subtotal);
        detail.Rows[^1].Cells.Skip(4).Should().Equal("10", "1", "9");
    }

    [Fact]
    public async Task Ein_Konto_heisst_nach_der_Kundennummer_und_traegt_das_Layout_des_Benutzerbereichs_R73()
    {
        var line = _kit.Line();
        var letterhead = new PrintLetterhead { SenderLine = "Welti-Furrer" };
        _layouts.GetAsync(RentAccountTestKit.DepartmentId, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<WarehousePrintLayout?>(new WarehousePrintLayout(null, "Bereich", "department", PrintPageSetup.A4Portrait, letterhead))));

        var result = await Handler(RentAccountTestKit.User(RentalPermissions.View)).Handle(new GetRentAccountPdf([RentAccountTestKit.KeyOf(line)], false), CancellationToken.None);

        result.Value.FileName.Should().Be("Mietkonto-10234.pdf");
        _rendered!.Letterhead.Should().BeSameAs(letterhead);
    }

    [Fact]
    public async Task Scheitert_das_Layout_erscheint_der_Druck_ohne_Briefkopf()
    {
        var line = _kit.Line();
        _layouts.GetAsync(Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Fail<WarehousePrintLayout?>("Layout fehlt")));

        var result = await Handler(RentAccountTestKit.User(RentalPermissions.View)).Handle(new GetRentAccountPdf([RentAccountTestKit.KeyOf(line)], false), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _rendered!.Letterhead.Should().BeNull();
    }

    [Fact]
    public async Task Seriennummern_nur_wenn_gewuenscht_und_das_Lager_sie_fuehrt_R72()
    {
        var line = _kit.Line();
        _kit.Serials.ListAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<RentSerialNumberEntry>>([new RentSerialNumberEntry(line.Id.Value, "SN-4711", 1, string.Empty, RentSamples.Now)]));
        var handler = Handler(RentAccountTestKit.User(RentalPermissions.View));

        await handler.Handle(new GetRentAccountPdf([RentAccountTestKit.KeyOf(line)], true), CancellationToken.None);
        await _kit.Serials.DidNotReceive().ListAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());

        _kit.Serials.IsAvailable.Returns(true);
        await handler.Handle(new GetRentAccountPdf([RentAccountTestKit.KeyOf(line)], true), CancellationToken.None);

        _rendered!.Blocks.OfType<PrintTable>().ElementAt(1).Rows.Should().Contain(row => row.Cells[3] == "Seriennr. SN-4711");
    }

    [Fact]
    public async Task Druck_verlangt_das_Leserecht_und_eine_geladene_Auswahl()
    {
        var forbidden = await Handler(RentAccountTestKit.User()).Handle(new GetRentAccountPdf([], false), CancellationToken.None);
        var empty = await Handler(RentAccountTestKit.User(RentalPermissions.View)).Handle(new GetRentAccountPdf([], false), CancellationToken.None);

        forbidden.Errors.Single().Should().BeOfType<ForbiddenError>();
        empty.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(GetRentAccountPdfHandler.NothingToPrintRule);
    }

    [Fact]
    public async Task Laesst_sich_das_PDF_nicht_erstellen_kommt_eine_Meldung_mit_Regel()
    {
        var line = _kit.Line();
        _renderer.RenderAsync(Arg.Any<PrintDocument>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException<RenderedPdf>(new PrintDocumentException("zu gross")));

        var result = await Handler(RentAccountTestKit.User(RentalPermissions.View)).Handle(new GetRentAccountPdf([RentAccountTestKit.KeyOf(line)], false), CancellationToken.None);

        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(GetRentAccountPdfHandler.NotPrintableRule);
        result.Errors.Single().Message.Should().Contain("zu gross");
    }

    private GetRentAccountPdfHandler Handler(ICurrentUser user) =>
        new(
            _kit.Store,
            _kit.Names,
            _kit.Items,
            _kit.Invoiced,
            _kit.Serials,
            _layouts,
            _renderer,
            _kit.Settings,
            _kit.Clock,
            user,
            NullLogger<GetRentAccountPdfHandler>.Instance);

    private static RentJournalEntryLegacyData Legacy(int legacyId, RentMoveType moveType, RentEntryKind kind, decimal quantity, DateOnly valueDate) =>
        new()
        {
            LegacyId = legacyId,
            MoveType = moveType,
            Kind = kind,
            Quantity = quantity,
            ValueDate = valueDate,
            MovedAt = new DateTimeOffset(valueDate.ToDateTime(new TimeOnly(8, 0)), TimeSpan.Zero),
            IsRecordedInHistory = false,
        };
}
