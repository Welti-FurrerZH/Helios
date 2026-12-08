using FluentAssertions;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Modules.Invoice.Tests.Series;
using Helios.Shared.Domain.Pricing;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Rental;

/// <summary>
/// «Festpreis je Periode» einer Mietposition (Reg. C-091): Einzelrechnung und Serie verrechnen Festpreis ×
/// Periodenzahl als Zeile mit Menge 1, Stunden/Periode = Perioden und Preis = Festpreis; die Perioden behalten die
/// tatsächliche Menge. Rabatt und Fremdwährung wirken wie auf jede andere Zeile.
/// </summary>
public sealed class RentFixedPriceInvoiceTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InvoiceWorld _world = new();

    // ---- Darstellung der Zeile -------------------------------------------------------------------

    [Fact]
    public void Preis_ist_der_Festpreis_wenn_der_Faktor_zaehlt_sonst_Festpreis_mal_Perioden()
    {
        RentFixedPrice.FactorCounts(PriceLineKind.Rent, false).Should().BeTrue();
        RentFixedPrice.FactorCounts(PriceLineKind.WarehouseRent, false).Should().BeTrue();
        RentFixedPrice.FactorCounts(PriceLineKind.Rent, true).Should().BeFalse("«Pauschalpreis»: der Faktor zählt nicht");
        RentFixedPrice.FactorCounts(PriceLineKind.Sales, false).Should().BeFalse();
        RentFixedPrice.UnitPrice(250m, 1.5m, true).Should().Be(250m);
        RentFixedPrice.UnitPrice(10.05m, 1.5m, false).Should().Be(15.08m);
    }

    [Fact]
    public void Zeile_mit_Festpreis_nur_wenn_alle_Perioden_zu_Positionen_mit_Festpreis_gehoeren()
    {
        var fixedLine = Guid.NewGuid();
        var ids = RentFixedPrice.LineIds([Period(Guid.NewGuid(), 4m, 1m, 10, fixedLine, 80m), Period(Guid.NewGuid(), 4m, 1m, 10)]);

        ids.Should().Equal(fixedLine);
        RentFixedPrice.IsFixed([fixedLine], ids).Should().BeTrue();
        RentFixedPrice.IsFixed([fixedLine, Guid.NewGuid()], ids).Should().BeFalse();
        RentFixedPrice.IsFixed([fixedLine, null], ids).Should().BeFalse();
        RentFixedPrice.IsFixed([], ids).Should().BeFalse();
        RentFixedPrice.IsFixed(null, ids).Should().BeFalse();
    }

    // ---- Vorschlag der Einzelrechnung ------------------------------------------------------------

    [Fact]
    public void Vorschlag_Menge_1_Perioden_als_Faktor_Festpreis_als_Preis_ohne_Mindestmenge()
    {
        var item = Guid.NewGuid();
        var position = _world.Position(item, PriceLineKind.WarehouseRent, quantity: 40m, factor: 1m, price: 2m) with { DiscountPercent = 5m };
        var line = Guid.NewGuid();

        var lines = InvoiceLineProposal.Build(
            [position],
            [],
            [Period(item, 40m, 1m, 10, line, 250m), Period(item, 35m, 1m, 11, line, 250m)],
            Context(RentItem(item, PriceLineKind.WarehouseRent, minQuantity: 50m)));

        var proposed = lines.Should().ContainSingle().Which;
        proposed.Origin.Should().Be(InvoiceLineOrigin.RentAccount);
        proposed.OrderPositionId.Should().Be(position.PositionId);
        proposed.Kind.Should().Be(PriceLineKind.WarehouseRent);
        proposed.Quantity.Should().Be(1m, "Pauschale, ohne Mindestmenge (R-82)");
        proposed.Factor.Should().Be(2m);
        proposed.UnitPrice.Should().Be(250m);
        proposed.UnitPriceForeign.Should().Be(0m, "den Fremdwährungspreis rechnet das Zusammenstellen zum Kurs");
        proposed.DiscountPercent.Should().Be(5m);
        proposed.Periods!.Select(period => period.Quantity).Should().Equal(40m, 35m);
        proposed.Periods!.Should().OnlyContain(period => period.RentAccountLineId == line);
    }

    [Fact]
    public void Positionen_ohne_Festpreis_bleiben_je_Artikel_zusammen_die_mit_Festpreis_einzeln()
    {
        var item = Guid.NewGuid();
        var position = _world.Position(item, PriceLineKind.Rent, quantity: 3m, factor: 1m, price: 2m);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        var lines = InvoiceLineProposal.Build(
            [position],
            [],
            [Period(item, 3m, 1m, 10), Period(item, 3m, 0.5m, 11), Period(item, 40m, 1m, 10, first, 100m), Period(item, 12m, 0.5m, 10, second, 60m)],
            Context());

        lines.Should().HaveCount(3);
        var regular = lines.Single(line => line.OrderPositionId == position.PositionId);
        regular.Quantity.Should().Be(3m);
        regular.Factor.Should().Be(1.5m);
        regular.UnitPrice.Should().Be(2m);
        var withFirst = lines.Single(line => line.Periods!.Any(period => period.RentAccountLineId == first));
        withFirst.Should().Match<InvoiceLineInput>(line => line.Quantity == 1m && line.Factor == 1m && line.UnitPrice == 100m && line.OrderPositionId == null);
        withFirst.Kind.Should().Be(PriceLineKind.Rent);
        var withSecond = lines.Single(line => line.Periods!.Any(period => period.RentAccountLineId == second));
        withSecond.Should().Match<InvoiceLineInput>(line => line.Quantity == 1m && line.Factor == 0.5m && line.UnitPrice == 60m);
        withSecond.Periods!.Single().Quantity.Should().Be(12m);
    }

    [Fact]
    public void Pauschalpreis_des_Artikels_der_Preis_traegt_Festpreis_mal_Perioden()
    {
        var item = Guid.NewGuid();

        var lines = InvoiceLineProposal.Build(
            [_world.Position(_world.SalesItemId, PriceLineKind.Sales)],
            [],
            [Period(item, 7m, 1.5m, 10, Guid.NewGuid(), 10.05m)],
            Context(RentItem(item, PriceLineKind.Rent, isFlatPrice: true)));

        var proposed = lines.Single(line => line.ItemId == item);
        proposed.Quantity.Should().Be(1m);
        proposed.Factor.Should().Be(1.5m);
        proposed.UnitPrice.Should().Be(15.08m, "der Faktor zählt bei «Pauschalpreis» nicht; R2(10.05 × 1.5)");
    }

    [Fact]
    public void Gebuehren_des_Auftrags_zaehlen_mit_den_Perioden_der_Lagermiete_mit_Festpreis_R25()
    {
        var item = Guid.NewGuid();
        var line = Guid.NewGuid();
        var fee = _world.Position(Guid.NewGuid(), PriceLineKind.Fee, quantity: 1m, price: 12m);

        var lines = InvoiceLineProposal.Build(
            [_world.Position(item, PriceLineKind.WarehouseRent, quantity: 40m, price: 2m), fee],
            [],
            [Period(item, 40m, 1m, 10, line, 250m), Period(item, 40m, 0.5m, 11, line, 250m)],
            Context());

        lines.Should().HaveCount(2);
        lines.Single(entry => entry.OrderPositionId == fee.PositionId).Should().Match<InvoiceLineInput>(entry =>
            entry.Kind == PriceLineKind.Service && entry.Factor == 1.5m);
    }

    [Fact]
    public void Zweite_Position_desselben_Artikels_mit_Festpreis_rechnet_mit_Art_und_Rabatt_der_Auftragsposition()
    {
        var item = Guid.NewGuid();
        var position = _world.Position(item, PriceLineKind.WarehouseRent, quantity: 40m, factor: 1m, price: 2m) with { DiscountPercent = 5m };
        var regular = Guid.NewGuid();
        var fixedLine = Guid.NewGuid();

        var lines = InvoiceLineProposal.Build(
            [position],
            [],
            [Period(item, 40m, 1m, 10, regular), Period(item, 12m, 1m, 10, fixedLine, 80m), Period(item, 12m, 1m, 11, fixedLine, 80m)],
            Context(RentItem(item, PriceLineKind.WarehouseRent)));

        lines.Should().HaveCount(2);
        lines.Single(line => line.Periods!.Any(period => period.RentAccountLineId == regular)).OrderPositionId.Should().Be(position.PositionId);
        var withFixed = lines.Single(line => line.Periods!.Any(period => period.RentAccountLineId == fixedLine));
        withFixed.OrderPositionId.Should().BeNull("die Auftragsposition wird nur einmal besetzt");
        withFixed.Kind.Should().Be(PriceLineKind.WarehouseRent, "Art der Auftragsposition desselben Artikels, nicht «Miete»");
        withFixed.DiscountPercent.Should().Be(5m, "Rabatt der Auftragsposition (R-24)");
        withFixed.Should().Match<InvoiceLineInput>(line => line.Quantity == 1m && line.Factor == 2m && line.UnitPrice == 80m && !line.IsFlatPrice);
    }

    [Fact]
    public void Ohne_Auftragsposition_gilt_die_Art_des_Artikels_und_die_Gebuehren_zaehlen_mit_den_Perioden_R25()
    {
        var item = Guid.NewGuid();
        var line = Guid.NewGuid();
        var fee = _world.Position(Guid.NewGuid(), PriceLineKind.Fee, quantity: 1m, price: 12m);

        var lines = InvoiceLineProposal.Build(
            [fee],
            [],
            [Period(item, 40m, 1m, 10, line, 250m), Period(item, 35m, 1m, 11, line, 250m)],
            Context(RentItem(item, PriceLineKind.WarehouseRent)));

        var rent = lines.Single(entry => entry.ItemId == item);
        rent.OrderPositionId.Should().BeNull();
        rent.Kind.Should().Be(PriceLineKind.WarehouseRent);
        rent.Factor.Should().Be(2m);
        lines.Single(entry => entry.OrderPositionId == fee.PositionId).Should().Match<InvoiceLineInput>(entry =>
            entry.Kind == PriceLineKind.Service && entry.Factor == 2m);
    }

    // ---- Einzelrechnung: Positionen laden und rechnen --------------------------------------------

    [Fact]
    public async Task Zwei_Positionen_mit_Festpreis_desselben_Artikels_rechnen_beide_mit_dem_Rabatt_der_Auftragsposition()
    {
        var item = AddRentItem();
        _world.Orders.Positions.Add(_world.Position(item.Id, PriceLineKind.Rent, quantity: 40m, factor: 1m, price: 0m) with { DiscountPercent = 5m });
        _world.Rent.IsAvailable = true;
        _world.Rent.Periods.AddRange([Period(item.Id, 40m, 1m, 10, Guid.NewGuid(), 250m), Period(item.Id, 12m, 1m, 10, Guid.NewGuid(), 80m)]);

        var result = await LinesHandler().Handle(new GetBillableLines(LinesRequest(_world.ChfId)), None);

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        result.Value.Lines.Should().HaveCount(2).And.OnlyContain(line => line.Quantity == 1m && line.EffectiveDiscountPercent == 5m);
        result.Value.Lines.Select(line => line.NetAmount).Should().BeEquivalentTo([250m, 80m]);
    }

    [Fact]
    public async Task Halbmonat_mit_ungeradem_Rappenbetrag_ergibt_genau_den_Festpreis_je_Monat()
    {
        var item = AddRentItem();
        _world.Orders.Positions.Add(_world.Position(item.Id, PriceLineKind.Rent, quantity: 3m, factor: 1m, price: 0m));
        _world.Rent.IsAvailable = true;
        var line = Guid.NewGuid();
        _world.Rent.Periods.AddRange(
        [
            HalfMonth(_world.OrderId, _world.TaskId, item.Id, line, 3m, 1, 10.05m),
            HalfMonth(_world.OrderId, _world.TaskId, item.Id, line, 2m, 16, 10.05m),
        ]);

        var result = await LinesHandler().Handle(new GetBillableLines(LinesRequest(_world.ChfId)), None);

        var billed = result.Value.Lines.Should().ContainSingle().Which;
        billed.Factor.Should().Be(1m);
        billed.NetAmount.Should().Be(10.05m, "einmal gerundet: R2(1 × 1.0 × 10.05), nicht 5.03 + 5.03");
        billed.Periods!.Select(period => period.Quantity).Should().Equal(3m, 2m);
    }

    [Fact]
    public async Task Abschliessen_meldet_dem_Mietkonto_die_tatsaechliche_Menge_R87()
    {
        var item = AddRentItem(accountId: _world.AccountId);
        var line = Guid.NewGuid();
        var proposed = FixedProposal(item, line);

        var invoice = await _world.SaveAndFinalizeAsync(null, proposed);

        invoice.Lines.Single().Should().Match<InvoiceLine>(entry => entry.Quantity == 1m && entry.Factor == 1.5m && entry.NetAmount == 375m);
        _world.Rent.Confirmations.Should().ContainSingle().Which.Periods.Should().BeEquivalentTo(
        [
            new InvoicedRentPeriod(line, 40m, 1m, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 28), false),
            new InvoicedRentPeriod(line, 38m, 0.5m, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 28), false),
        ]);
    }

    [Fact]
    public async Task Gutschrift_uebernimmt_Menge_1_Perioden_Festpreis_und_die_tatsaechliche_Menge()
    {
        var item = AddRentItem(accountId: _world.AccountId);
        var source = await _world.SaveAndFinalizeAsync(null, FixedProposal(item, Guid.NewGuid()));

        var (header, lines) = InvoiceProposalSupport.CreditNoteOf(source, _world.Settings, InvoiceWorld.Today);
        var credit = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, header, lines, []), None);

        credit.IsSuccess.Should().BeTrue(string.Join("; ", credit.Errors.Select(error => error.Message)));
        var copied = _world.Repository.Stored[InvoiceDocumentId.From(credit.Value.Id)].Lines.Should().ContainSingle().Which;
        copied.Should().Match<InvoiceLine>(entry => entry.Quantity == 1m && entry.Factor == 1.5m && entry.UnitPrice == 250m && entry.NetAmount == 375m);
        copied.Periods.Select(period => period.Quantity).Should().BeEquivalentTo([40m, 38m]);
    }

    [Fact]
    public async Task Einzelrechnung_rechnet_genau_Festpreis_mal_Perioden_ohne_Preisliste()
    {
        var item = AddRentItem(minQuantity: 50m);
        _world.Orders.Positions.Add(_world.Position(item.Id, PriceLineKind.Rent, quantity: 40m, factor: 1m, price: 0m) with { DiscountPercent = 10m });
        _world.Items.ListPrices[item.Id] = 3m;
        _world.Rent.IsAvailable = true;
        var line = Guid.NewGuid();
        _world.Rent.Periods.AddRange([Period(item.Id, 40m, 1m, 10, line, 250m), Period(item.Id, 38m, 0.5m, 11, line, 250m)]);

        var result = await LinesHandler().Handle(new GetBillableLines(LinesRequest(_world.ChfId)), None);

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        var billed = result.Value.Lines.Should().ContainSingle().Which;
        billed.Quantity.Should().Be(1m);
        billed.Factor.Should().Be(1.5m);
        billed.UnitPrice.Should().Be(250m);
        billed.NetAmount.Should().Be(375m, "250.00 × 1.5 Perioden, unabhängig von der Menge 40");
        billed.EffectiveDiscountPercent.Should().Be(10m, "der Rabatt wirkt wie auf jede andere Zeile");
        billed.Periods!.Select(period => period.Quantity).Should().Equal(40m, 38m);
        _world.Items.PriceRequests.Should().BeEmpty("der Festpreis ersetzt die Preisliste (R-23)");
    }

    [Fact]
    public async Task Festpreis_0_ist_gewollt_ohne_Warnung_und_ohne_Preisliste()
    {
        var item = AddRentItem();
        _world.Orders.Positions.Add(_world.Position(item.Id, PriceLineKind.Rent, quantity: 5m, factor: 1m, price: 0m));
        _world.Items.ListPrices[item.Id] = 3m;
        _world.Rent.IsAvailable = true;
        _world.Rent.Periods.Add(Period(item.Id, 5m, 1m, 10, Guid.NewGuid(), 0m));

        var result = await LinesHandler().Handle(new GetBillableLines(LinesRequest(_world.ChfId)), None);

        result.Value.Lines.Should().ContainSingle().Which.NetAmount.Should().Be(0m);
        result.Value.Warnings.Should().NotContain(warning => warning.Contains("kein Preis", StringComparison.Ordinal));
        _world.Items.PriceRequests.Should().BeEmpty();
    }

    [Fact]
    public async Task Fremdwaehrung_rechnet_den_Festpreis_zum_Kurs_der_Rechnung()
    {
        var item = AddRentItem();
        _world.Orders.Positions.Add(_world.Position(item.Id, PriceLineKind.Rent, quantity: 40m, factor: 1m, price: 2m));
        _world.Rent.IsAvailable = true;
        _world.Rent.Periods.Add(Period(item.Id, 40m, 1.5m, 10, Guid.NewGuid(), 250m));

        var result = await LinesHandler().Handle(new GetBillableLines(LinesRequest(_world.EurId)), None);

        var billed = result.Value.Lines.Should().ContainSingle().Which;
        var foreignPrice = CurrencyConversion.ToForeign(250m, 0.9345m);
        billed.UnitPrice.Should().Be(250m);
        billed.UnitPriceForeign.Should().Be(foreignPrice);
        billed.NetAmount.Should().Be(375m);
        billed.NetAmountForeign.Should().Be(MoneyRounding.Round2(1.5m * foreignPrice));
    }

    // ---- Serie --------------------------------------------------------------------------------------

    [Fact]
    public async Task Serie_rechnet_Festpreis_mal_Periode_die_Periode_behaelt_die_Menge()
    {
        var series = new SeriesTestWorld();
        var order = series.AddOrder(30001, series.AddCustomer(20001, "Testkunde Alpha"));
        var item = series.AddItem("M-100", minQuantity: 50m);
        var period = FixedSeriesPeriod(series, order, item, 250m);
        var regular = series.AddPeriod(order, series.AddItem("M-200"), quantity: 4m, period: 3m);

        var result = await series.Builder().BuildAsync(series.Request, null, null, null, None);

        var invoice = result.Value.Invoices.Single();
        var line = invoice.SelectedLines.Single(entry => entry.ItemId == item.Id);
        line.Quantity.Should().Be(1m);
        line.Factor.Should().Be(3m);
        line.UnitPrice.Should().Be(250m);
        line.Periods!.Single().Quantity.Should().Be(40m);
        invoice.Dto.Lines.Single(entry => entry.Key == SeriesRules.RentLineKey(period.RentAccountLineId, period.DateFrom, period.DateTo))
            .NetAmount.Should().Be(750m);
        invoice.SelectedLines.Single(entry => entry.ItemId == regular.ItemId).UnitPrice.Should().Be(100m, "ohne Festpreis wie bisher aus der Preisliste");
        await series.Items.DidNotReceive().FindPriceAsync(Arg.Is<InvoicePriceRequest>(request => request.ItemId == item.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Serie_mit_Eingabe_der_Maske_die_Periode_behaelt_die_tatsaechliche_Menge()
    {
        var series = new SeriesTestWorld();
        var order = series.AddOrder(30001, series.AddCustomer(20001, "Testkunde Alpha"));
        var period = FixedSeriesPeriod(series, order, series.AddItem("M-100"), 250m);
        var input = new SeriesInvoiceInput(order.OrderId, null, null, true, null, null, null, null, null, (int)PaymentSlipKind.Qr, 0m,
        [
            new SeriesLineInput(SeriesRules.RentLineKey(period.RentAccountLineId, period.DateFrom, period.DateTo), true, null, null, 3m, 1m, 240m, false, 10m, null, null, null, false, null),
        ]);

        var result = await series.Builder().BuildAsync(series.Request, [input], [order.OrderId], null, None);

        var line = result.Value.Invoices.Single().SelectedLines.Single();
        line.Quantity.Should().Be(1m);
        line.UnitPrice.Should().Be(240m);
        line.DiscountPercent.Should().Be(10m);
        line.Periods!.Single().Should().Match<InvoiceLinePeriodInput>(entry => entry.Quantity == 40m && entry.Period == 3m);
    }

    [Fact]
    public async Task Serie_fasst_die_Perioden_einer_Position_mit_Festpreis_zu_einer_Zeile_zusammen()
    {
        var series = new SeriesTestWorld();
        var order = series.AddOrder(30001, series.AddCustomer(20001, "Testkunde Alpha"));
        var item = series.AddItem("M-100");
        var lineId = Guid.NewGuid();
        series.OpenPeriods.AddRange([HalfMonth(order.OrderId, null, item.Id, lineId, 3m, 1, 10.05m), HalfMonth(order.OrderId, null, item.Id, lineId, 2m, 16, 10.05m)]);

        var result = await series.Builder().BuildAsync(series.Request, null, null, null, None);

        var invoice = result.Value.Invoices.Single();
        var line = invoice.SelectedLines.Should().ContainSingle("ein Mengenwechsel trennt die Zeile mit Festpreis nicht").Which;
        line.Should().Match<InvoiceLineInput>(entry =>
            entry.Quantity == 1m && entry.Factor == 1m && entry.UnitPrice == 10.05m
            && entry.DateFrom == new DateOnly(2026, 10, 1) && entry.DateTo == new DateOnly(2026, 10, 31));
        line.Periods!.Select(period => (period.Period, period.Quantity)).Should().Equal((0.5m, 3m), (0.5m, 2m));
        var dto = invoice.Dto.Lines.Should().ContainSingle().Which;
        dto.Key.Should().Be(SeriesRules.RentLineKey(lineId, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));
        dto.NetAmount.Should().Be(10.05m, "einmal gerundet wie die Einzelrechnung, nicht 5.03 + 5.03");
    }

    [Fact]
    public async Task Serie_mit_Eingabe_der_Maske_behaelt_die_Perioden_und_fasst_sie_erst_bei_Aenderung_zusammen()
    {
        var series = new SeriesTestWorld();
        var order = series.AddOrder(30001, series.AddCustomer(20001, "Testkunde Alpha"));
        var item = series.AddItem("M-100");
        var lineId = Guid.NewGuid();
        series.OpenPeriods.AddRange([HalfMonth(order.OrderId, null, item.Id, lineId, 3m, 1, 10.05m), HalfMonth(order.OrderId, null, item.Id, lineId, 2m, 16, 10.05m)]);
        var key = SeriesRules.RentLineKey(lineId, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));
        SeriesInvoiceInput Input(decimal factor) => new(order.OrderId, null, null, true, null, null, null, null, null, (int)PaymentSlipKind.Qr, 0m,
            [new SeriesLineInput(key, true, null, null, factor, 1m, 10.05m, false, 0m, null, null, null, false, null)]);

        var unchanged = await series.Builder().BuildAsync(series.Request, [Input(1m)], [order.OrderId], null, None);
        var changed = await series.Builder().BuildAsync(series.Request, [Input(0.5m)], [order.OrderId], null, None);

        unchanged.Value.Invoices.Single().SelectedLines.Single().Periods!.Select(period => (period.Period, period.Quantity, period.DateTo))
            .Should().Equal((0.5m, 3m, new DateOnly(2026, 10, 15)), (0.5m, 2m, new DateOnly(2026, 10, 31)));
        var edited = changed.Value.Invoices.Single().SelectedLines.Single();
        edited.Factor.Should().Be(0.5m);
        edited.Periods!.Single().Should().Match<InvoiceLinePeriodInput>(entry =>
            entry.Period == 0.5m && entry.Quantity == 3m && entry.RentAccountLineId == lineId
            && entry.DateFrom == new DateOnly(2026, 10, 1) && entry.DateTo == new DateOnly(2026, 10, 31));
    }

    [Fact]
    public async Task Serie_in_Fremdwaehrung_mit_Gesamtrabatt_ohne_Eingabe_der_Maske()
    {
        var series = new SeriesTestWorld();
        var euro = Guid.NewGuid();
        var customer = series.AddCustomer(20001, "Testkunde Alpha");
        series.CustomerList[0] = customer with { CurrencyId = euro };
        var order = series.AddOrder(30001, customer, discount: 7m);
        series.Finance.GetRateAsync(euro, Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(new InvoiceRate(euro, "EUR", false, 0.9345m, true));
        FixedSeriesPeriod(series, order, series.AddItem("M-100"), 250m);

        var result = await series.Builder().BuildAsync(series.Request, null, null, null, None);

        var invoice = result.Value.Invoices.Single();
        var foreignPrice = CurrencyConversion.ToForeign(250m, 0.9345m);
        invoice.SelectedLines.Single().Should().Match<InvoiceLineInput>(entry =>
            entry.Quantity == 1m && entry.Factor == 3m && entry.UnitPrice == 250m && entry.UnitPriceForeign == foreignPrice && entry.DiscountPercent == 7m);
        var dto = invoice.Dto.Lines.Single();
        dto.NetAmount.Should().Be(750m);
        dto.DiscountAmount.Should().Be(52.5m, "Gesamtrabatt des Auftrags (R-24) wie auf jeder Zeile");
        dto.NetAmountForeign.Should().Be(MoneyRounding.Round2(3m * foreignPrice));
    }

    // ---- Hilfen ---------------------------------------------------------------------------------------

    /// <summary>Eine Halbmonatszelle (Mietartikel, Periode 0.5) im Oktober 2026 ab <paramref name="startDay"/> (1 oder 16).</summary>
    private static RentPeriodLine HalfMonth(Guid orderId, Guid? taskId, Guid itemId, Guid lineId, decimal quantity, int startDay, decimal fixedPrice) =>
        new(orderId, taskId, lineId, itemId, quantity, 0.5m, new DateOnly(2026, 10, startDay), new DateOnly(2026, 10, startDay == 1 ? 15 : 31), false, false, fixedPrice);

    /// <summary>Vorschlag einer Zeile mit Festpreis 250 über 1.5 Perioden (Mengen 40 und 38), ohne Auftragsposition.</summary>
    private InvoiceLineInput FixedProposal(InvoiceItem item, Guid line) =>
        InvoiceLineProposal.Build(
            [_world.Position(_world.SalesItemId, PriceLineKind.Sales)],
            [],
            [Period(item.Id, 40m, 1m, 10, line, 250m), Period(item.Id, 38m, 0.5m, 11, line, 250m)],
            Context(item)).Single(entry => entry.ItemId == item.Id);

    private static RentPeriodLine FixedSeriesPeriod(SeriesTestWorld series, InvoicingOrderHeader order, InvoiceItem item, decimal fixedPrice)
    {
        var period = series.AddPeriod(order, item, quantity: 40m, period: 3m);
        series.OpenPeriods.Remove(period);
        var withPrice = period with { FixedPricePerPeriod = fixedPrice };
        series.OpenPeriods.Add(withPrice);
        return withPrice;
    }

    private InvoiceItem AddRentItem(decimal minQuantity = 0m, Guid? accountId = null)
    {
        var item = RentItem(Guid.NewGuid(), PriceLineKind.Rent, minQuantity: minQuantity, accountId: accountId);
        _world.Items.Items.Add(item);
        return item;
    }

    private static InvoiceItem RentItem(Guid id, PriceLineKind kind, bool isFlatPrice = false, decimal minQuantity = 0m, Guid? accountId = null) =>
        new(id, "5100", "Lagerfläche", 1, kind, accountId, true, isFlatPrice, false, false, true, minQuantity);

    private RentPeriodLine Period(Guid itemId, decimal quantity, decimal period, int month, Guid? lineId = null, decimal? fixedPrice = null) =>
        new(_world.OrderId, _world.TaskId, lineId ?? Guid.NewGuid(), itemId, quantity, period, new DateOnly(2026, month, 1), new DateOnly(2026, month, 28), false, false, fixedPrice);

    private InvoiceLineProposalContext Context(params InvoiceItem[] items) =>
        new(
            new Dictionary<Guid, DateOnly?>(),
            new[] { _world.OrderHeader(_world.ChfId) }.ToDictionary(order => order.OrderId),
            _world.ChfId,
            _world.VatId,
            new InvoiceBillingOptions(15, 15, false),
            null,
            items.ToDictionary(item => item.Id));

    private GetBillableLinesHandler LinesHandler() => new(
        _world.Orders,
        _world.Feedback,
        _world.Rent,
        _world.Customers,
        _world.Items,
        _world.Composer,
        _world.Settings,
        _world.User,
        _world.Clock);

    private BillableLinesRequest LinesRequest(Guid currencyId) => new()
    {
        DossierId = _world.DossierId,
        Tasks = [new BillableTaskSelection(_world.TaskId, null)],
        DepartmentId = _world.DepartmentId,
        CustomerId = _world.CustomerId,
        CurrencyId = currencyId,
        VatCodeId = _world.VatId,
    };
}
