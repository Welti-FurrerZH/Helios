using FluentAssertions;
using FluentResults;
using FluentValidation.TestHelper;
using Helios.Modules.Warehouse.Application.Rental.Accounts;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Tests.Rental.Domain;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Accounts;

/// <summary>Buchung, schliessen, öffnen und Saldoverkauf der Maske «Mietkonto» (R-07 bis R-19, F-03 bis F-06).</summary>
public sealed class RentAccountCommandTests
{
    private const string Buchung = "Buchung";
    private const string Schliessen = "schliessen";
    private const string Oeffnen = "oeffnen";
    private const string Verkauf = "Verkauf";

    private readonly RentAccountTestKit _kit = new();
    private readonly FakeRentLines _lines = new();

    [Fact]
    public async Task Lieferung_erhoeht_die_Menge_mit_Text_Lieferung_und_Buchungstext_R08_R09()
    {
        var line = Line(10m);

        var result = await Book(RentAccountTestKit.User(RentalPermissions.View, RentalPermissions.Manage), line, RentMoveType.Delivery, 2.5m, "Nachlieferung");

        result.IsSuccess.Should().BeTrue();
        line.Quantity.Should().Be(12.5m);
        var entry = line.Entries[^1];
        entry.Text.Should().Be("Lieferung: Nachlieferung");
        entry.Source.Should().Be(RentEntrySource.Manual);
        entry.ValueDate.Should().Be(new DateOnly(2026, 11, 20));
        entry.MovedAt.Should().Be(_kit.Clock.UtcNow);
    }

    [Fact]
    public async Task Ruecknahme_ohne_Buchungstext_schreibt_Ruecknahme_statt_leer_F04()
    {
        var line = Line(10m);

        var result = await Book(RentAccountTestKit.User(RentalPermissions.Manage), line, RentMoveType.Return, 3m, "  ");

        result.IsSuccess.Should().BeTrue();
        line.ReturnedQuantity.Should().Be(3m);
        line.Entries[^1].Text.Should().Be("Rücknahme");
    }

    [Fact]
    public async Task Ruecknahme_ueber_den_Saldo_wird_abgelehnt_statt_still_gekuerzt_F04()
    {
        var line = Line(4m);

        var result = await Book(RentAccountTestKit.User(RentalPermissions.Manage), line, RentMoveType.Return, 5m, null);

        RuleOf(result).Should().Be(RentalErrors.QuantityExceedsBalanceRule);
        line.ReturnedQuantity.Should().Be(0m);
        line.Entries.Should().HaveCount(1);
    }

    [Fact]
    public void Menge_null_negativ_oder_mit_drei_Stellen_Typ_und_Valuta_fehlen_F04()
    {
        var validator = new BookRentMovementValidator();
        var valid = new BookRentMovement(Guid.NewGuid(), 0, RentMoveType.Delivery, 1m, new DateOnly(2026, 11, 20), null);

        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(valid with { Quantity = 0m }).ShouldHaveValidationErrorFor(command => command.Quantity);
        validator.TestValidate(valid with { Quantity = -1m }).ShouldHaveValidationErrorFor(command => command.Quantity);
        validator.TestValidate(valid with { Quantity = 1.005m }).ShouldHaveValidationErrorFor(command => command.Quantity);
        validator.TestValidate(valid with { MoveType = 0 }).ShouldHaveValidationErrorFor(command => command.MoveType);
        validator.TestValidate(valid with { ValueDate = default }).ShouldHaveValidationErrorFor(command => command.ValueDate);
        validator.TestValidate(valid with { Text = new string('x', RentalValues.TextMaxLength) }).ShouldHaveValidationErrorFor(command => command.Text);
    }

    [Fact]
    public void Buchungstext_hat_Platz_bis_zur_Laenge_ohne_Praefix_wie_im_Dialog_R09()
    {
        // Der Dialog begrenzt das Feld auf TextMaxLength minus «Lieferung: » bzw. «Rücknahme: » (beide 11 Zeichen).
        var validator = new BookRentMovementValidator();
        var longest = new string('x', RentalValues.TextMaxLength - "Rücknahme: ".Length);
        var command = new BookRentMovement(Guid.NewGuid(), 0, RentMoveType.Return, 1m, new DateOnly(2026, 11, 20), longest);

        "Lieferung: ".Length.Should().Be("Rücknahme: ".Length);
        validator.TestValidate(command).ShouldNotHaveValidationErrorFor(item => item.Text);
        validator.TestValidate(command with { MoveType = RentMoveType.Delivery }).ShouldNotHaveValidationErrorFor(item => item.Text);
        validator.TestValidate(command with { Text = longest + "x" }).ShouldHaveValidationErrorFor(item => item.Text);
    }

    [Fact]
    public async Task Buchung_auf_geschlossene_Position_meldet_statt_still_nichts_zu_tun_F03()
    {
        var line = Line(4m);
        line.Close(RentCloseReason.Manual, RentSamples.Now);

        var result = await Book(RentAccountTestKit.User(RentalPermissions.Manage), line, RentMoveType.Delivery, 1m, null);

        RuleOf(result).Should().Be(RentalErrors.LineClosedRule);
        result.Errors.Single().Message.Should().Contain("geschlossen");
        line.Quantity.Should().Be(4m);
    }

    [Fact]
    public async Task Buchung_verlangt_manage_und_die_Versionsmarke_R10()
    {
        var line = Line(4m);

        var forbidden = await Book(RentAccountTestKit.User(RentalPermissions.View, RentalPermissions.Edit), line, RentMoveType.Delivery, 1m, null);
        var outdated = await BookHandler(RentAccountTestKit.User(RentalPermissions.Manage))
            .Handle(new BookRentMovement(line.Id.Value, line.Version + 1, RentMoveType.Delivery, 1m, _kit.Clock.Today, null), CancellationToken.None);
        var missing = await BookHandler(RentAccountTestKit.User(RentalPermissions.Manage))
            .Handle(new BookRentMovement(Guid.NewGuid(), 0, RentMoveType.Delivery, 1m, _kit.Clock.Today, null), CancellationToken.None);

        forbidden.Errors.Single().Should().BeOfType<ForbiddenError>();
        outdated.Errors.Single().Should().BeOfType<ConflictError>();
        missing.Errors.Single().Should().BeOfType<NotFoundError>();
        line.Quantity.Should().Be(4m);
    }

    [Fact]
    public async Task Schliessen_nur_bei_Saldo_groesser_null_R11()
    {
        var settled = Line(2m);
        RentSamples.Return(settled, 2m);
        var handler = CloseHandler(RentAccountTestKit.User(RentalPermissions.Manage));

        var result = await handler.Handle(new CloseRentLine(settled.Id.Value, settled.Version), CancellationToken.None);

        RuleOf(result).Should().Be(RentalErrors.BalanceZeroRule);
        settled.IsClosed.Should().BeFalse();
    }

    [Fact]
    public async Task Schliessen_setzt_Grund_von_Hand_und_aendert_keine_Rechnung_R11_F05()
    {
        var line = Line(5m);
        var invoiceId = Guid.NewGuid();
        line.ConfirmInvoiced(invoiceId, new DateOnly(2026, 10, 31), closes: false, RentSamples.Now);
        var handler = CloseHandler(RentAccountTestKit.User(RentalPermissions.Manage));

        var result = await handler.Handle(new CloseRentLine(line.Id.Value, line.Version), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        line.IsClosed.Should().BeTrue();
        line.ClosedReason.Should().Be(RentCloseReason.Manual);
        line.ClosedByInvoiceId.Should().BeNull();
        line.LastInvoicedThrough.Should().Be(new DateOnly(2026, 10, 31));
        line.LastInvoiceId.Should().Be(invoiceId);
        await _kit.Invoiced.DidNotReceive().GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Schliessen_einer_geschlossenen_Position_meldet_LineClosed()
    {
        var line = Line(5m);
        line.Close(RentCloseReason.Manual, RentSamples.Now);
        var handler = CloseHandler(RentAccountTestKit.User(RentalPermissions.Manage));

        RuleOf(await handler.Handle(new CloseRentLine(line.Id.Value, line.Version), CancellationToken.None)).Should().Be(RentalErrors.LineClosedRule);
    }

    [Fact]
    public async Task Oeffnen_nur_bei_geschlossener_Position_und_ohne_Rechnungsaenderung_R12_F05()
    {
        var open = Line(5m);
        var closed = Line(5m);
        closed.ConfirmInvoiced(Guid.NewGuid(), new DateOnly(2026, 10, 31), closes: true, RentSamples.Now);
        var handler = ReopenHandler(RentAccountTestKit.User(RentalPermissions.Manage));

        var rejected = await handler.Handle(new ReopenRentLine(open.Id.Value, open.Version), CancellationToken.None);
        var reopened = await handler.Handle(new ReopenRentLine(closed.Id.Value, closed.Version), CancellationToken.None);

        RuleOf(rejected).Should().Be(RentalRules.LineNotClosed);
        reopened.IsSuccess.Should().BeTrue();
        closed.IsClosed.Should().BeFalse();
        closed.ClosedReason.Should().BeNull();
        closed.LastInvoicedThrough.Should().Be(new DateOnly(2026, 10, 31));
    }

    [Fact]
    public async Task Oeffnen_verlangt_manage()
    {
        var line = Line(5m);
        line.Close(RentCloseReason.Manual, RentSamples.Now);

        var result = await ReopenHandler(RentAccountTestKit.User(RentalPermissions.View, RentalPermissions.Edit))
            .Handle(new ReopenRentLine(line.Id.Value, line.Version), CancellationToken.None);

        result.Errors.Single().Should().BeOfType<ForbiddenError>();
        line.IsClosed.Should().BeTrue();
    }

    [Fact]
    public async Task Verkauf_legt_zuerst_die_Verkaufsposition_an_dann_Journal_Verkauf_und_schliesst_R16_bis_R19()
    {
        var line = Line(7.5m);
        RentSamples.Return(line, 2.5m);
        SaleItems(RentAccountTestKit.SaleItemId);
        RentSalePositionRequest? request = null;
        _kit.Orders.AddSalePositionAsync(Arg.Any<RentSalePositionRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                request = call.Arg<RentSalePositionRequest>();
                line.IsClosed.Should().BeFalse("die Verkaufsposition entsteht vor der eigenen Änderung");
                return Task.FromResult(Result.Ok(new RentSalePosition(request.PositionId, 12m, 60m)));
            });

        var result = await SellHandler(RentAccountTestKit.User(RentalPermissions.Edit)).Handle(new SellRentBalance(line.Id.Value, line.Version), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var expectedId = RentDeterministicIds.SalePosition(line.Id, 0);
        result.Value.Should().Be(expectedId);
        request.Should().Be(new RentSalePositionRequest(expectedId, line.OrderId, line.TaskId, RentAccountTestKit.SaleItemId, 5m, _kit.Clock.Today, 83));
        line.IsClosed.Should().BeTrue();
        line.ClosedReason.Should().Be(RentCloseReason.Sale);
        line.ReturnedQuantity.Should().Be(line.Quantity);
        var sale = line.Entries[^1];
        sale.Kind.Should().Be(RentEntryKind.Sale);
        sale.Quantity.Should().Be(5m);
        sale.ItemId.Should().Be(RentAccountTestKit.SaleItemId);
        sale.PositionId.Should().Be(expectedId);
        sale.Text.Should().Be(RentAccountLine.SaleText);
        await _kit.Serials.Received(1).MarkSoldAsync(line.Id.Value, expectedId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Verkauf_ohne_oder_mit_mehreren_Verkaufsartikeln_wird_abgelehnt_F06()
    {
        var line = Line(3m);
        var handler = SellHandler(RentAccountTestKit.User(RentalPermissions.Edit));

        SaleItems();
        var none = await handler.Handle(new SellRentBalance(line.Id.Value, line.Version), CancellationToken.None);
        SaleItems(Guid.NewGuid(), Guid.NewGuid());
        var many = await handler.Handle(new SellRentBalance(line.Id.Value, line.Version), CancellationToken.None);

        RuleOf(none).Should().Be(RentalErrors.NoSaleItemRule);
        RuleOf(many).Should().Be(RentalErrors.SaleItemAmbiguousRule);
        line.IsClosed.Should().BeFalse();
        await _kit.Orders.DidNotReceive().AddSalePositionAsync(Arg.Any<RentSalePositionRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Verkauf_bei_Saldo_null_oder_geschlossener_Position_wird_gemeldet_F03_F06()
    {
        var settled = Line(2m);
        RentSamples.Return(settled, 2m);
        var closed = Line(2m);
        closed.Close(RentCloseReason.Manual, RentSamples.Now);
        SaleItems(RentAccountTestKit.SaleItemId);
        var handler = SellHandler(RentAccountTestKit.User(RentalPermissions.Edit));

        RuleOf(await handler.Handle(new SellRentBalance(settled.Id.Value, settled.Version), CancellationToken.None)).Should().Be(RentalErrors.BalanceZeroRule);
        RuleOf(await handler.Handle(new SellRentBalance(closed.Id.Value, closed.Version), CancellationToken.None)).Should().Be(RentalErrors.LineClosedRule);
        await _kit.Orders.DidNotReceive().AddSalePositionAsync(Arg.Any<RentSalePositionRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Scheitert_der_Auftrag_bleibt_die_Position_offen_und_die_Wiederholung_nimmt_dieselbe_Id_R19()
    {
        var line = Line(3m);
        SaleItems(RentAccountTestKit.SaleItemId);
        var requested = new List<Guid>();
        _kit.Orders.AddSalePositionAsync(Arg.Any<RentSalePositionRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                requested.Add(call.Arg<RentSalePositionRequest>().PositionId);
                return Task.FromResult(Result.Fail<RentSalePosition>(new BusinessRuleError("Auftrag gesperrt")));
            });
        var handler = SellHandler(RentAccountTestKit.User(RentalPermissions.Edit));

        var first = await handler.Handle(new SellRentBalance(line.Id.Value, line.Version), CancellationToken.None);
        await handler.Handle(new SellRentBalance(line.Id.Value, line.Version), CancellationToken.None);

        first.IsFailed.Should().BeTrue();
        line.IsClosed.Should().BeFalse();
        line.Entries.Should().HaveCount(1);
        requested.Should().HaveCount(2).And.OnlyContain(id => id == requested[0]);
    }

    [Fact]
    public async Task Verkauf_verlangt_edit_und_den_angeschlossenen_Auftrag_R19()
    {
        var line = Line(3m);
        SaleItems(RentAccountTestKit.SaleItemId);

        var forbidden = await SellHandler(RentAccountTestKit.User(RentalPermissions.View, RentalPermissions.Manage)).Handle(new SellRentBalance(line.Id.Value, line.Version), CancellationToken.None);
        _kit.Orders.IsAvailable.Returns(false);
        var unavailable = await SellHandler(RentAccountTestKit.User(RentalPermissions.Edit)).Handle(new SellRentBalance(line.Id.Value, line.Version), CancellationToken.None);

        forbidden.Errors.Single().Should().BeOfType<ForbiddenError>();
        unavailable.IsFailed.Should().BeTrue();
        unavailable.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be($"integration.{UnavailableRentOrderDirectory.PortName}.unavailable");
        line.IsClosed.Should().BeFalse();
    }

    [Theory]
    [InlineData(Buchung)]
    [InlineData(Schliessen)]
    [InlineData(Oeffnen)]
    [InlineData(Verkauf)]
    public async Task Position_der_Art_Kundenlager_ist_fuer_die_Befehle_der_Maske_nicht_gefunden_R20(string command)
    {
        var line = Line(5m, account: _kit.StorageAccount());
        if (command == Oeffnen)
        {
            line.Close(RentCloseReason.Manual, RentSamples.Now);
        }

        SaleItems(RentAccountTestKit.SaleItemId);
        var administrator = RentAccountTestKit.User(RentalPermissions.Manage, RentalPermissions.Edit, RentalPermissions.Administrator);

        var result = await Run(command, administrator, line);

        // Art 2 bucht nur das Kundenlager (Gesamtplan 2.2); sonst liefen Güterjournal und Belegung auseinander.
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        AssertUnchanged(line, closed: command == Oeffnen);
        await _kit.Orders.DidNotReceive().AddSalePositionAsync(Arg.Any<RentSalePositionRequest>(), Arg.Any<CancellationToken>());
        await _kit.Serials.DidNotReceive().MarkSoldAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(Buchung)]
    [InlineData(Schliessen)]
    [InlineData(Oeffnen)]
    [InlineData(Verkauf)]
    public async Task Position_ausserhalb_des_Bereichs_ist_fuer_Nicht_Administratoren_nicht_gefunden_R21(string command)
    {
        var line = Line(5m, departmentId: RentAccountTestKit.OtherDepartmentId);
        if (command == Oeffnen)
        {
            line.Close(RentCloseReason.Manual, RentSamples.Now);
        }

        SaleItems(RentAccountTestKit.SaleItemId);
        var user = RentAccountTestKit.User(RentalPermissions.View, RentalPermissions.Manage, RentalPermissions.Edit);

        var result = await Run(command, user, line);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        AssertUnchanged(line, closed: command == Oeffnen);
        await _kit.Orders.DidNotReceive().AddSalePositionAsync(Arg.Any<RentSalePositionRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Bereich_trifft_ueber_Dispositionsbereich_ueber_die_Zeile_oder_fuer_Administratoren_wie_beim_Laden_R21()
    {
        var scheduled = Line(5m, departmentId: RentAccountTestKit.OtherDepartmentId, schedulingDepartmentId: RentAccountTestKit.DepartmentId);
        var foreign = Line(5m, departmentId: RentAccountTestKit.OtherDepartmentId);
        // Eine Position derselben Zeile (Konto, Auftrag, Artikel) im eigenen Bereich: die Zeile ist sichtbar, also alle ihre Positionen.
        _kit.Line(delivered: 1m, orderId: foreign.OrderId, taskNumber: 2);
        var elsewhere = Line(5m, departmentId: RentAccountTestKit.OtherDepartmentId);
        var user = RentAccountTestKit.User(RentalPermissions.Manage);
        var administrator = RentAccountTestKit.User(RentalPermissions.Manage, RentalPermissions.Administrator);

        (await CloseHandler(user).Handle(new CloseRentLine(scheduled.Id.Value, scheduled.Version), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await CloseHandler(user).Handle(new CloseRentLine(foreign.Id.Value, foreign.Version), CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await CloseHandler(administrator).Handle(new CloseRentLine(elsewhere.Id.Value, elsewhere.Version), CancellationToken.None)).IsSuccess.Should().BeTrue();
        new[] { scheduled, foreign, elsewhere }.Should().OnlyContain(line => line.IsClosed);
    }

    private RentAccountLine Line(decimal delivered, RentAccount? account = null, Guid? departmentId = null, Guid? schedulingDepartmentId = null)
    {
        var line = _kit.Line(delivered: delivered, orderId: Guid.NewGuid(), departmentId: departmentId, schedulingDepartmentId: schedulingDepartmentId, account: account);
        _lines.Lines.Add(line);
        return line;
    }

    private async Task<IResultBase> Run(string command, ICurrentUser user, RentAccountLine line) =>
        command switch
        {
            Buchung => await BookHandler(user).Handle(new BookRentMovement(line.Id.Value, line.Version, RentMoveType.Delivery, 1m, _kit.Clock.Today, null), CancellationToken.None),
            Schliessen => await CloseHandler(user).Handle(new CloseRentLine(line.Id.Value, line.Version), CancellationToken.None),
            Oeffnen => await ReopenHandler(user).Handle(new ReopenRentLine(line.Id.Value, line.Version), CancellationToken.None),
            Verkauf => (IResultBase)await SellHandler(user).Handle(new SellRentBalance(line.Id.Value, line.Version), CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Unbekannter Befehl."),
        };

    private static void AssertUnchanged(RentAccountLine line, bool closed)
    {
        line.Quantity.Should().Be(5m);
        line.ReturnedQuantity.Should().Be(0m);
        line.IsClosed.Should().Be(closed);
        line.Entries.Should().HaveCount(1);
    }

    private Task<Result> Book(ICurrentUser user, RentAccountLine line, RentMoveType moveType, decimal quantity, string? text) =>
        BookHandler(user)
            .Handle(new BookRentMovement(line.Id.Value, line.Version, moveType, quantity, _kit.Clock.Today, text), CancellationToken.None);

    private BookRentMovementHandler BookHandler(ICurrentUser user) =>
        new(_lines, _kit.Store, _kit.Names, _kit.Clock, user);

    private CloseRentLineHandler CloseHandler(ICurrentUser user) =>
        new(_lines, _kit.Store, _kit.Names, _kit.Clock, user);

    private ReopenRentLineHandler ReopenHandler(ICurrentUser user) =>
        new(_lines, _kit.Store, _kit.Names, user);

    private SellRentBalanceHandler SellHandler(ICurrentUser user) =>
        new(_lines, _kit.Store, _kit.Names, _kit.Orders, _kit.Pricing, _kit.Serials, _kit.Settings, _kit.Clock, user);

    private void SaleItems(params Guid[] saleItemIds) =>
        _kit.Pricing.FindSaleItemsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<RentSaleItem>>(
                call.Arg<IReadOnlyCollection<Guid>>().Select(id => new RentSaleItem(id, saleItemIds)).ToList()));

    private static string? RuleOf(IResultBase result) =>
        result.Errors.SingleOrDefault()?.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) == true ? rule as string : null;
}
