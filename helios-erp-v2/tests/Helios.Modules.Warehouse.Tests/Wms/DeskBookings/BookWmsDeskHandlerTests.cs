using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Errors;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>Handbuchung der Kundenartikel (WR-90 bis WR-96, WR-99; Ablauf 5 des Entwurfs «WMS-Kern»).</summary>
public sealed class BookWmsDeskHandlerTests
{
    private readonly DeskFixture _fixture = new();

    // ---- Rechte und Lagerkunde -------------------------------------------------------------------

    [Theory]
    [InlineData(WarehousePermissions.StockEdit)]
    [InlineData(WmsPermissions.DeskBookingsEdit)]
    public async Task Ohne_eines_der_beiden_Rechte_wird_nicht_gebucht(string permission)
    {
        _fixture.User = StructureUsers.User(null, null, permission);

        var result = await _fixture.Handler().Handle(DeskFixture.StoreSerials("SN-1"), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        await AssertNothingBookedAsync();
    }

    [Fact]
    public async Task Nur_mit_dem_Ansichtsrecht_wird_nicht_gebucht()
    {
        _fixture.User = StructureUsers.User(null, null, DeskFixture.Viewer);

        var result = await _fixture.Handler().Handle(DeskFixture.StoreSerials("SN-1"), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Lagerkunde_ausserhalb_des_Sichtbereichs_gilt_als_nicht_gefunden()
    {
        _fixture.Clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { DeskFixture.OtherClientId });

        var result = await _fixture.Handler().Handle(DeskFixture.StoreSerials("SN-1"), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        await AssertNothingBookedAsync();
    }

    [Fact]
    public async Task Geloeschter_Lagerkunde_gilt_als_nicht_gefunden()
    {
        _fixture.Clients.GetAsync(DeskFixture.ClientId, Arg.Any<CancellationToken>())
            .Returns(DeskFixture.Client(DeskFixture.ClientId, "Museum Muster", isDeleted: true));

        var result = await _fixture.Handler().Handle(DeskFixture.StoreSerials("SN-1"), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- ohne Etappe -------------------------------------------------------------------------------

    [Fact]
    public async Task Serienartikel_mit_drei_Nummern_bucht_Store_mit_drei_Zeilen_der_Maske()
    {
        var request = DeskFixture.StoreSerials("SN-1", "SN-2", "SN-3");

        var result = await _fixture.Handler().Handle(request, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Applied.Should().BeTrue();
        var input = await BookedInputAsync(WmsBookingKind.Store);
        input.BookingId.Should().Be(request.BookingId);
        input.ClientId.Should().Be(DeskFixture.ClientId);
        input.Origin.Should().Be(WmsBookingEngine.OriginMask).And.Be(1);
        input.RegisterMissingSerials.Should().BeFalse();
        input.Lines.Select(line => line.SerialNumber).Should().Equal("SN-1", "SN-2", "SN-3");
        input.Lines.Should().OnlyContain(line =>
            line.LineNumber == 1 && line.Quantity == 1m && line.TargetLocationId == DeskFixture.BinA && line.Description == "Eingang Ausstellung");
        _fixture.Session.Discards.Should().Be(0);
    }

    [Fact]
    public async Task Ohne_Etappe_bucht_der_Dienst_ohne_Auftrag_mit_dem_Benutzer()
    {
        await _fixture.Handler().Handle(DeskFixture.StoreSerials("SN-1"), CancellationToken.None);

        await _fixture.Engine.Received(1).BookAsync(
            WmsBookingKind.Store, Arg.Any<WmsBookingInput>(), null, _fixture.UserId, Arg.Any<CancellationToken>());
        await _fixture.Orders.DidNotReceiveWithAnyArgs().AcceptAsync(default, default, default, default);
    }

    [Theory]
    [InlineData(BookingMode.Store, true)]
    [InlineData(BookingMode.Remove, false)]
    public async Task Schalter_neue_Seriennummern_nur_beim_Einlagern(BookingMode mode, bool expected)
    {
        var line = new WmsDeskLineInput(1, DeskFixture.SerialItem, 1m, ["SN-NEU"], DeskFixture.BinA, DeskFixture.BinA, "x");
        var request = new BookWmsDesk(Guid.NewGuid(), DeskFixture.ClientId, mode, null, true, [line]);

        await _fixture.Handler().Handle(request, CancellationToken.None);

        var input = await BookedInputAsync(mode == BookingMode.Store ? WmsBookingKind.Store : WmsBookingKind.Dispose);
        input.RegisterMissingSerials.Should().Be(expected);
    }

    [Fact]
    public async Task Mengenartikel_ergibt_eine_Zeile_mit_der_Menge()
    {
        var request = new BookWmsDesk(Guid.NewGuid(), DeskFixture.ClientId, BookingMode.Store, null, false,
            [new WmsDeskLineInput(3, DeskFixture.QuantityItem, 12m, [], null, DeskFixture.BinB, "Kartons")]);

        await _fixture.Handler().Handle(request, CancellationToken.None);

        var line = (await BookedInputAsync(WmsBookingKind.Store)).Lines.Should().ContainSingle().Subject;
        line.Should().BeEquivalentTo(new { LineNumber = 3, SerialNumber = (string?)null, ItemId = (Guid?)DeskFixture.QuantityItem, Quantity = 12m });
    }

    [Fact]
    public async Task Auslagern_bucht_Dispose_aus_der_Quelle()
    {
        var request = new BookWmsDesk(Guid.NewGuid(), DeskFixture.ClientId, BookingMode.Remove, null, false,
            [new WmsDeskLineInput(1, DeskFixture.SerialItem, 2m, ["SN-1", "SN-2"], DeskFixture.BinA, null, "Entsorgt")]);

        await _fixture.Handler().Handle(request, CancellationToken.None);

        var input = await BookedInputAsync(WmsBookingKind.Dispose);
        input.Lines.Should().HaveCount(2).And.OnlyContain(line => line.SourceLocationId == DeskFixture.BinA && line.TargetLocationId == null);
    }

    [Fact]
    public async Task Umlagern_bucht_Relocate_mit_Quelle_und_Ziel()
    {
        var request = new BookWmsDesk(Guid.NewGuid(), DeskFixture.ClientId, BookingMode.Move, null, false,
            [new WmsDeskLineInput(1, DeskFixture.SerialItem, 1m, ["SN-1"], DeskFixture.BinA, DeskFixture.BinB, "Umzug")]);

        await _fixture.Handler().Handle(request, CancellationToken.None);

        var line = (await BookedInputAsync(WmsBookingKind.Relocate)).Lines.Should().ContainSingle().Subject;
        line.SourceLocationId.Should().Be(DeskFixture.BinA);
        line.TargetLocationId.Should().Be(DeskFixture.BinB);
    }

    [Fact]
    public async Task Regel_verletzt_der_Buchungsdienst_wird_nie_gerufen_und_die_Meldung_traegt_die_Zeilennummer()
    {
        var request = new BookWmsDesk(Guid.NewGuid(), DeskFixture.ClientId, BookingMode.Store, null, false,
        [
            new WmsDeskLineInput(1, DeskFixture.SerialItem, 1m, ["SN-1"], null, DeskFixture.BinA, "ok"),
            new WmsDeskLineInput(2, DeskFixture.SerialItem, 3m, ["SN-2", "SN-3"], null, DeskFixture.BinA, "Menge falsch"),
        ]);

        var result = await _fixture.Handler().Handle(request, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Applied.Should().BeFalse();
        result.Value.BookingId.Should().Be(request.BookingId);
        result.Value.Issues.Should().ContainSingle(issue => issue.LineNumber == 2 && issue.Rule == WmsDeskRuleNames.QuantityMismatch);
        await AssertNothingBookedAsync();
    }

    [Fact]
    public async Task Kundenartikel_eines_anderen_Lagerkunden_wird_abgelehnt()
    {
        _fixture.ItemList.Add(DeskItems.Summary(Guid.Parse("0193f1a0-0000-7000-8000-0000000000a9"), DeskFixture.OtherClientId, "X-1", "Fremd", true));
        var request = new BookWmsDesk(Guid.NewGuid(), DeskFixture.ClientId, BookingMode.Store, null, false,
            [new WmsDeskLineInput(1, Guid.Parse("0193f1a0-0000-7000-8000-0000000000a9"), 1m, ["SN-1"], null, DeskFixture.BinA, "x")]);

        var result = await _fixture.Handler().Handle(request, CancellationToken.None);

        result.Value.Issues.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            LineNumber = 1,
            Rule = WmsDeskRuleNames.ItemUnavailable,
            Message = "Artikel X-1 gehört nicht zum Lagerkunden Museum Muster oder ist nicht aktiv.",
            IsWarning = false,
        });
        await AssertNothingBookedAsync();
    }

    [Fact]
    public async Task Dieselbe_Seriennummer_in_zwei_Zeilen_wird_abgelehnt()
    {
        var request = new BookWmsDesk(Guid.NewGuid(), DeskFixture.ClientId, BookingMode.Store, null, false,
        [
            new WmsDeskLineInput(1, DeskFixture.SerialItem, 1m, ["SN-1"], null, DeskFixture.BinA, "eins"),
            new WmsDeskLineInput(2, DeskFixture.SerialItem, 1m, ["SN-1"], null, DeskFixture.BinB, "zwei"),
        ]);

        var result = await _fixture.Handler().Handle(request, CancellationToken.None);

        result.Value.Issues.Should().ContainSingle(issue => issue.LineNumber == 2 && issue.Rule == WmsDeskRuleNames.SerialDuplicate);
        await AssertNothingBookedAsync();
    }

    [Fact]
    public async Task Fach_unbekannt_oder_ausserhalb_eines_WMS_Lagerhauses_wird_abgelehnt()
    {
        var unknown = Guid.Parse("0193f1a0-0000-7000-8000-0000000000bf");
        _fixture.Facts[DeskFixture.BinB] = new WmsDeskLocationFacts(DeskFixture.BinB, "ZH-1-A-02", true, true, false, false, true);
        var request = new BookWmsDesk(Guid.NewGuid(), DeskFixture.ClientId, BookingMode.Store, null, false,
        [
            new WmsDeskLineInput(1, DeskFixture.SerialItem, 1m, ["SN-1"], null, DeskFixture.BinB, "x"),
            new WmsDeskLineInput(2, DeskFixture.SerialItem, 1m, ["SN-2"], null, unknown, "y"),
        ]);

        var result = await _fixture.Handler().Handle(request, CancellationToken.None);

        result.Value.Issues.Select(issue => (issue.LineNumber, issue.Rule))
            .Should().Equal((1, WmsDeskRuleNames.LocationNotWms), (2, WmsDeskRuleNames.TargetRequired));
        await AssertNothingBookedAsync();
    }

    [Fact]
    public async Task Fach_ausserhalb_des_Sichtbereichs_wird_abgelehnt()
    {
        _fixture.Facts[DeskFixture.BinA] = new WmsDeskLocationFacts(DeskFixture.BinA, "ZH-1-A-01", true, true, false, true, false);

        var result = await _fixture.Handler().Handle(DeskFixture.StoreSerials("SN-1"), CancellationToken.None);

        result.Value.Issues.Should().ContainSingle(issue => issue.Rule == WmsDeskRuleNames.LocationOutOfScope);
        await AssertNothingBookedAsync();
    }

    [Fact]
    public async Task Ablehnung_des_Dienstes_liefert_seine_Meldungen_mit_den_Zeilennummern_der_Maske_und_verwirft()
    {
        var request = DeskFixture.StoreSerials("SN-1", "SN-2");
        var issue = new WmsBookingIssue(1, WmsRuleNames.SerialState, "Seriennummer SN-2 ist ausgelagert.", false);
        _fixture.Engine.BookAsync(default, default!, default, default, default)
            .ReturnsForAnyArgs(Result.Ok(DeskFixture.Refused(request.BookingId, issue)));

        var result = await _fixture.Handler().Handle(request, CancellationToken.None);

        result.Value.Applied.Should().BeFalse();
        result.Value.Issues.Should().Equal(issue);
        _fixture.Session.Discards.Should().Be(1);
    }

    [Fact]
    public async Task Wiederholung_mit_derselben_BookingId_liefert_das_gespeicherte_Ergebnis_ohne_neue_Buchung()
    {
        var request = DeskFixture.StoreSerials("SN-1");
        var stored = new WmsBookingResult(request.BookingId, true, false, 1, 1m, [], [Guid.NewGuid()]);
        _fixture.Engine.FindAsync(request.BookingId, Arg.Any<CancellationToken>()).Returns(stored);
        _fixture.StoredBooking(request.BookingId, DeskFixture.ClientId);

        var result = await _fixture.Handler().Handle(request with { TaskId = DeskFixture.TaskId }, CancellationToken.None);

        result.Value.Should().Be(stored with { WasRepeated = true });
        await AssertNothingBookedAsync();
        await _fixture.Orders.DidNotReceiveWithAnyArgs().AcceptAsync(default, default, default, default);
    }

    /// <summary>
    /// Nachprüfung W5: Das gespeicherte Ergebnis (Meldungen, Seriennummern) eines Vorgangs gibt es nur für dessen
    /// Lagerkunden; mit einem anderen, sichtbaren Lagerkunden ist die Id schon vergeben, und nichts wird gebucht.
    /// </summary>
    [Fact]
    public async Task Wiederholung_mit_der_BookingId_eines_anderen_Lagerkunden_liefert_kein_Ergebnis()
    {
        var request = DeskFixture.StoreSerials("SN-1");
        _fixture.Engine.FindAsync(request.BookingId, Arg.Any<CancellationToken>())
            .Returns(new WmsBookingResult(request.BookingId, true, false, 1, 1m, [new WmsBookingIssue(0, "x", "SN-GEHEIM", true)], [Guid.NewGuid()]));
        _fixture.StoredBooking(request.BookingId, DeskFixture.OtherClientId);

        var result = await _fixture.Handler().Handle(request, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(WmsBookingRuleNames.BookingIdUsed);
        result.Errors[0].Message.Should().NotContain("SN-GEHEIM");
        await AssertNothingBookedAsync();
    }

    // ---- mit Etappe --------------------------------------------------------------------------------

    [Fact]
    public async Task Auslagern_auf_Etappe_ruft_Sperre_Annehmen_Abschluss_Haken_und_Nachmeldung_in_dieser_Reihenfolge()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 2m, WmsDirection.Issue);
        var request = RemoveForTask("SN-1", "SN-2");

        var result = await _fixture.Handler().Handle(request, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Applied.Should().BeTrue();
        Received.InOrder(() =>
        {
            _fixture.Orders.GetLockAsync(DeskFixture.TaskId, WmsDirection.Issue, Arg.Any<CancellationToken>());
            _fixture.Orders.AcceptAsync(DeskFixture.TaskId, WmsDirection.Issue, _fixture.UserId, Arg.Any<CancellationToken>());
            _fixture.Orders.CompleteAsync(DeskFixture.TaskId, WmsDirection.Issue, Arg.Any<WmsBookingInput>(), false, false, _fixture.UserId, Arg.Any<CancellationToken>());
            _fixture.ReleaseHook.OnReleasedAsync(DeskFixture.TaskId, (int)WmsDirection.Issue, Arg.Any<CancellationToken>());
            _fixture.Orders.NotifyTaskStatusAsync(DeskFixture.TaskId, Arg.Any<CancellationToken>());
        });
        await _fixture.Engine.DidNotReceiveWithAnyArgs().BookAsync(default, default!, default, default, default);
        _fixture.Session.Discards.Should().Be(0);
    }

    [Fact]
    public async Task Abschluss_erhaelt_die_Zeilen_der_Maske_mit_Herkunft_Maske()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 2m, WmsDirection.Issue);
        var request = RemoveForTask("SN-1", "SN-2");

        await _fixture.Handler().Handle(request, CancellationToken.None);

        var input = (WmsBookingInput)_fixture.Orders.ReceivedCalls()
            .Single(call => call.GetMethodInfo().Name == nameof(_fixture.Orders.CompleteAsync))
            .GetArguments()[2]!;
        input.BookingId.Should().Be(request.BookingId);
        input.Origin.Should().Be(WmsBookingEngine.OriginMask);
        input.RegisterMissingSerials.Should().BeFalse();
        input.Lines.Select(line => line.SerialNumber).Should().Equal("SN-1", "SN-2");
    }

    [Fact]
    public async Task Einlagern_auf_Etappe_ohne_Nachmeldung_mit_Haken_der_Einlagerung()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Receipt);
        var request = new BookWmsDesk(Guid.NewGuid(), DeskFixture.ClientId, BookingMode.Store, DeskFixture.TaskId, true,
            [new WmsDeskLineInput(1, DeskFixture.SerialItem, 1m, ["SN-1"], null, DeskFixture.BinA, "Rücknahme")]);

        var result = await _fixture.Handler().Handle(request, CancellationToken.None);

        result.Value.Applied.Should().BeTrue();
        await _fixture.Orders.Received(1).CompleteAsync(
            DeskFixture.TaskId, WmsDirection.Receipt, Arg.Is<WmsBookingInput>(input => !input.RegisterMissingSerials), false, false, _fixture.UserId, Arg.Any<CancellationToken>());
        await _fixture.ReleaseHook.Received(1).OnReleasedAsync(DeskFixture.TaskId, (int)WmsDirection.Receipt, Arg.Any<CancellationToken>());
        await _fixture.Orders.DidNotReceiveWithAnyArgs().NotifyTaskStatusAsync(default, default);
    }

    [Fact]
    public async Task Gelungener_Abschluss_meldet_die_abgeschlossene_Richtung_mit_den_Zeilen_ohne_Lieferung()
    {
        var order = _fixture.AddOrder(
            (DeskFixture.SerialItem, 2m, WmsDirection.Issue),
            (DeskFixture.QuantityItem, 5m, WmsDirection.Issue),
            (Guid.Parse("0193f1a0-0000-7000-8000-0000000000a7"), 1m, WmsDirection.Issue));
        DeliverOnComplete(order, 0);

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.Value.Issues.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            LineNumber = 0,
            Rule = WmsDeskRuleNames.TaskClosedDirection,
            Message = "Die Auslagerung der Etappe 150-00123-M2 ist abgeschlossen; 2 Zeilen ohne Lieferung.",
            IsWarning = true,
        });
    }

    /// <summary>
    /// Nachprüfung W5: Gezählt wird nach dem Abschluss an den Zeilen der Richtung. Eine zweite Zeile desselben
    /// Kundenartikels, die keine Zuteilung erhält, ist eine Zeile ohne Lieferung (vorher zählte sie als geliefert).
    /// </summary>
    [Fact]
    public async Task Zweite_Zeile_desselben_Kundenartikels_ohne_Zuteilung_zaehlt_als_Zeile_ohne_Lieferung()
    {
        var order = _fixture.AddOrder((DeskFixture.SerialItem, 1m, WmsDirection.Issue), (DeskFixture.SerialItem, 1m, WmsDirection.Issue));
        DeliverOnComplete(order, 0);

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.Value.Issues.Should().ContainSingle().Which.Message
            .Should().Be("Die Auslagerung der Etappe 150-00123-M2 ist abgeschlossen; 1 Zeilen ohne Lieferung.");
    }

    [Fact]
    public async Task Scheitert_die_Nachmeldung_gilt_die_Buchung()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Issue);
        _fixture.Orders.NotifyTaskStatusAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Result.Fail("Auftrag nicht erreichbar"));

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Applied.Should().BeTrue();
        _fixture.Session.Discards.Should().Be(0);
    }

    [Fact]
    public async Task Wirft_die_Nachmeldung_gilt_die_Buchung_ebenfalls()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Issue);
        _fixture.Orders.NotifyTaskStatusAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("weg"));

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.Value.Applied.Should().BeTrue();
    }

    [Fact]
    public async Task Abschluss_mit_Applied_false_verwirft_genau_einmal_ohne_Haken_und_Nachmeldung()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Issue);
        var request = RemoveForTask("SN-1");
        var issue = new WmsBookingIssue(1, WmsRuleNames.SerialState, "Seriennummer SN-1 ist ausgelagert.", false);
        _fixture.Orders.CompleteAsync(default, default, default!, default, default, default, default)
            .ReturnsForAnyArgs(Result.Ok(DeskFixture.Refused(request.BookingId, issue)));

        var result = await _fixture.Handler().Handle(request, CancellationToken.None);

        result.Value.Applied.Should().BeFalse();
        result.Value.Issues.Should().Equal(issue);
        _fixture.Session.Discards.Should().Be(1);
        await _fixture.ReleaseHook.DidNotReceiveWithAnyArgs().OnReleasedAsync(default, default, default);
        await _fixture.Orders.DidNotReceiveWithAnyArgs().NotifyTaskStatusAsync(default, default);
    }

    [Fact]
    public async Task Gescheiterter_Abschluss_verwirft_genau_einmal_und_liefert_den_Fehler()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Issue);
        _fixture.Orders.CompleteAsync(default, default, default!, default, default, default, default)
            .ReturnsForAnyArgs(Result.Fail<WmsBookingResult>(new ConflictError("Etappe geändert")));

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _fixture.Session.Discards.Should().Be(1);
        await _fixture.ReleaseHook.DidNotReceiveWithAnyArgs().OnReleasedAsync(default, default, default);
        await _fixture.Orders.DidNotReceiveWithAnyArgs().NotifyTaskStatusAsync(default, default);
    }

    [Fact]
    public async Task Von_einem_anderen_Benutzer_gesperrt_wird_nicht_angenommen()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Issue);
        _fixture.Orders.GetLockAsync(DeskFixture.TaskId, WmsDirection.Issue, Arg.Any<CancellationToken>())
            .Returns(new WmsTaskLock(DeskFixture.TaskId, WmsDirection.Issue, Guid.NewGuid(), "Beispiel Bea", DateTimeOffset.UnixEpoch));

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.Value.Applied.Should().BeFalse();
        result.Value.Issues.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            LineNumber = 0,
            Rule = WmsRuleNames.TaskLocked,
            Message = "Die Etappe 150-00123-M2 ist in Bearbeitung von Beispiel Bea.",
        });
        await _fixture.Orders.DidNotReceiveWithAnyArgs().AcceptAsync(default, default, default, default);
        await _fixture.Orders.DidNotReceiveWithAnyArgs().CompleteAsync(default, default, default!, default, default, default, default);
        _fixture.Session.Discards.Should().Be(0);
    }

    /// <summary>
    /// Nachprüfung W5: Eine Sperre in der anderen Richtung erkennt <c>GetLockAsync</c> dieser Richtung nicht; die Sicht
    /// der Etappe trägt sie. Ein anderer Benutzer → <c>wms.task.locked</c> wie in 5a, ohne Annehmen und ohne Verwerfen.
    /// </summary>
    [Fact]
    public async Task Von_einem_anderen_Benutzer_in_der_anderen_Richtung_gesperrt_wird_nicht_angenommen()
    {
        var other = Guid.NewGuid();
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Issue);
        _fixture.Task = DeskTasks.View(DeskFixture.TaskId, DeskFixture.OrderId, DeskFixture.ClientId, 15000123, 2, lockedBy: other, lockedByName: "Beispiel Bea")
            with { LockedDirection = WmsDirection.Receipt };
        _fixture.Orders.GetLockAsync(DeskFixture.TaskId, WmsDirection.Receipt, Arg.Any<CancellationToken>())
            .Returns(new WmsTaskLock(DeskFixture.TaskId, WmsDirection.Receipt, other, "Beispiel Bea", DateTimeOffset.UnixEpoch));

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Applied.Should().BeFalse();
        result.Value.Issues.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            LineNumber = 0,
            Rule = WmsRuleNames.TaskLocked,
            Message = "Die Etappe 150-00123-M2 ist in Bearbeitung von Beispiel Bea.",
            IsWarning = false,
        });
        await AssertNothingBookedAsync();
        _fixture.Session.Discards.Should().Be(0);
    }

    /// <summary>
    /// Nachprüfung W5: Hat der Buchende die Etappe in der anderen Richtung angenommen, verlegt die Handbuchung die Sperre
    /// nicht stillschweigend (deren Zeilen gingen von 21 auf 15, ihre Scanliste bliebe stehen); sie lehnt mit Hinweis ab.
    /// </summary>
    [Fact]
    public async Task Vom_Buchenden_in_der_anderen_Richtung_gesperrt_wird_mit_Hinweis_abgelehnt()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Issue);
        _fixture.Task = DeskTasks.View(DeskFixture.TaskId, DeskFixture.OrderId, DeskFixture.ClientId, 15000123, 2, lockedBy: _fixture.UserId, lockedByName: "Muster Max")
            with { LockedDirection = WmsDirection.Receipt };
        _fixture.Orders.GetLockAsync(DeskFixture.TaskId, WmsDirection.Receipt, Arg.Any<CancellationToken>())
            .Returns(new WmsTaskLock(DeskFixture.TaskId, WmsDirection.Receipt, _fixture.UserId, "Muster Max", DateTimeOffset.UnixEpoch));

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.Value.Applied.Should().BeFalse();
        result.Value.Issues.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            LineNumber = 0,
            Rule = WmsDeskRuleNames.TaskLockedOtherDirection,
            Message = "Sie bearbeiten die Einlagerung der Etappe 150-00123-M2: Schliessen Sie sie zuerst ab oder brechen Sie sie ab.",
        });
        await AssertNothingBookedAsync();
        await _fixture.ReleaseHook.DidNotReceiveWithAnyArgs().OnReleasedAsync(default, default, default);
    }

    /// <summary>Nachprüfung W5: Sperrt ein anderer Benutzer zwischen Lesen und Annehmen, antwortet der Befehl wie in 5a.</summary>
    [Fact]
    public async Task Annehmen_scheitert_an_einer_eben_gesetzten_fremden_Sperre_mit_der_Meldung_von_5a()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Issue);
        _fixture.Orders.AcceptAsync(default, default, default, default)
            .ReturnsForAnyArgs(Result.Fail<WmsTaskLock>(WmsErrors.Rule(WmsRuleNames.TaskLocked, "in Bearbeitung von Beispiel Bea")));

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Applied.Should().BeFalse();
        result.Value.Issues.Should().ContainSingle().Which.Message.Should().Be("Die Etappe 150-00123-M2 ist in Bearbeitung von Beispiel Bea.");
        _fixture.Session.Discards.Should().Be(1);
        await _fixture.Orders.DidNotReceiveWithAnyArgs().CompleteAsync(default, default, default!, default, default, default, default);
    }

    [Fact]
    public async Task Schon_vom_Buchenden_gesperrt_wird_nicht_noch_einmal_angenommen()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Issue);
        _fixture.Orders.GetLockAsync(DeskFixture.TaskId, WmsDirection.Issue, Arg.Any<CancellationToken>())
            .Returns(new WmsTaskLock(DeskFixture.TaskId, WmsDirection.Issue, _fixture.UserId, "Muster Max", DateTimeOffset.UnixEpoch));

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.Value.Applied.Should().BeTrue();
        await _fixture.Orders.DidNotReceiveWithAnyArgs().AcceptAsync(default, default, default, default);
        await _fixture.Orders.Received(1).CompleteAsync(
            DeskFixture.TaskId, WmsDirection.Issue, Arg.Any<WmsBookingInput>(), false, false, _fixture.UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Gescheitertes_Annehmen_verwirft_und_bucht_nicht()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Issue);
        _fixture.Orders.AcceptAsync(default, default, default, default)
            .ReturnsForAnyArgs(Result.Fail<WmsTaskLock>(new ConflictError("eben gesperrt")));

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _fixture.Session.Discards.Should().Be(1);
        await _fixture.Orders.DidNotReceiveWithAnyArgs().CompleteAsync(default, default, default!, default, default, default, default);
    }

    [Fact]
    public async Task Etappe_mit_201_offenen_Zeilen_ist_zu_gross_mit_200_wird_gebucht()
    {
        for (var index = 0; index < WmsDeskLimits.MaxTaskLines + 1; index++)
        {
            _fixture.AddTaskLine(index == 0 ? DeskFixture.SerialItem : Guid.NewGuid(), 1m, WmsDirection.Issue);
        }

        var tooLarge = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);
        _fixture.TaskLines.RemoveAt(_fixture.TaskLines.Count - 1);
        var fits = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        tooLarge.Value.Issues.Should().ContainSingle().Which.Rule.Should().Be(WmsDeskRuleNames.TaskTooLarge);
        tooLarge.Value.Applied.Should().BeFalse();
        fits.Value.Applied.Should().BeTrue();
        await _fixture.Orders.ReceivedWithAnyArgs(1).CompleteAsync(default, default, default!, default, default, default, default);
    }

    [Fact]
    public async Task Abgeschlossene_Zeilen_zaehlen_nicht_und_ohne_offene_Zeile_ist_die_Richtung_abgeschlossen()
    {
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Issue, 1m, WmsProcessingState.Completed);

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.Value.Issues.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Rule = WmsRuleNames.TaskCompleted,
            Message = "Die Auslagerung der Etappe 150-00123-M2 ist abgeschlossen.",
        });
        await _fixture.Orders.DidNotReceiveWithAnyArgs().AcceptAsync(default, default, default, default);
    }

    [Fact]
    public async Task Etappe_eines_anderen_Lagerkunden_wird_abgelehnt()
    {
        _fixture.Task = DeskTasks.View(DeskFixture.TaskId, DeskFixture.OrderId, DeskFixture.OtherClientId, 15000123, 2);
        _fixture.AddTaskLine(DeskFixture.SerialItem, 1m, WmsDirection.Issue);

        var result = await _fixture.Handler().Handle(RemoveForTask("SN-1"), CancellationToken.None);

        result.Value.Issues.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Rule = WmsDeskRuleNames.TaskWrongClient,
            Message = "Die Etappe 150-00123-M2 gehört nicht zum Lagerkunden Museum Muster.",
        });
        await _fixture.Orders.DidNotReceiveWithAnyArgs().GetLockAsync(default, default, default);
        await _fixture.Orders.DidNotReceiveWithAnyArgs().AcceptAsync(default, default, default, default);
    }

    [Fact]
    public async Task Unbekannte_Etappe_wird_abgelehnt()
    {
        var request = RemoveForTask("SN-1") with { TaskId = Guid.NewGuid() };

        var result = await _fixture.Handler().Handle(request, CancellationToken.None);

        result.Value.Issues.Should().ContainSingle().Which.Rule.Should().Be(WmsRuleNames.TaskNotFound);
        await _fixture.Orders.DidNotReceiveWithAnyArgs().AcceptAsync(default, default, default, default);
    }

    [Fact]
    public async Task Umlagern_mit_Etappe_wird_abgelehnt_ohne_Aufruf_des_Lagerauftrags()
    {
        var request = new BookWmsDesk(Guid.NewGuid(), DeskFixture.ClientId, BookingMode.Move, DeskFixture.TaskId, false,
            [new WmsDeskLineInput(1, DeskFixture.SerialItem, 1m, ["SN-1"], DeskFixture.BinA, DeskFixture.BinB, "x")]);

        var result = await _fixture.Handler().Handle(request, CancellationToken.None);

        result.Value.Issues.Should().ContainSingle(issue => issue.Rule == WmsDeskRuleNames.TaskNotAllowed);
        await _fixture.Tasks.DidNotReceiveWithAnyArgs().GetTaskAsync(default, default);
        await AssertNothingBookedAsync();
    }

    /// <summary>Der Abschluss liefert der Zeile an Stelle <paramref name="index"/> der Richtung eine Menge 1 (wie die Verteilung).</summary>
    private void DeliverOnComplete(WmsOrder order, int index) =>
        _fixture.Orders.CompleteAsync(default, default, default!, default, default, default, default).ReturnsForAnyArgs(call =>
        {
            order.RecordDelivery(order.LinesOf(DeskFixture.TaskId, WmsDirection.Issue)[index].Id, 1m);
            return Result.Ok(DeskFixture.Applied(call.ArgAt<WmsBookingInput?>(2)));
        });

    private static BookWmsDesk RemoveForTask(params string[] numbers) =>
        new(Guid.NewGuid(), DeskFixture.ClientId, BookingMode.Remove, DeskFixture.TaskId, false,
            [new WmsDeskLineInput(1, DeskFixture.SerialItem, numbers.Length, numbers, DeskFixture.BinA, null, "Lieferung")]);

    private async Task<WmsBookingInput> BookedInputAsync(WmsBookingKind kind)
    {
        await _fixture.Engine.Received(1).BookAsync(kind, Arg.Any<WmsBookingInput>(), null, Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        return (WmsBookingInput)_fixture.Engine.ReceivedCalls()
            .Single(call => call.GetMethodInfo().Name == nameof(IWmsBookingEngine.BookAsync))
            .GetArguments()[1]!;
    }

    private async Task AssertNothingBookedAsync()
    {
        await _fixture.Engine.DidNotReceiveWithAnyArgs().BookAsync(default, default!, default, default, default);
        await _fixture.Orders.DidNotReceiveWithAnyArgs().CompleteAsync(default, default, default!, default, default, default, default);
        await _fixture.Orders.DidNotReceiveWithAnyArgs().AcceptAsync(default, default, default, default);
    }
}
