using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>
/// Paket VF, Reg. C-093 in der Einzelrechnung: «Etappe ankreuzen» mit Mietperioden bis zum Periodenende
/// des Kopfs. Bis heute plus 12 Monate ohne Weiteres, darüber nur mit Bestätigung dieses Aufrufs; ohne
/// Mietperioden ist ein weites Periodenende keine Vorausfakturierung. Heute ist der 26.11.2026; alle
/// Namen sind erfunden.
/// </summary>
public sealed class VfVorausfakturierungRechnungTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly DateOnly Limit = new(2027, 11, 26);
    private static readonly DateOnly Beyond = new(2027, 11, 27);

    private readonly InvoiceWorld _world = new();
    private readonly Guid _itemId = Guid.NewGuid();

    public VfVorausfakturierungRechnungTests()
    {
        _world.Items.Items.Add(new InvoiceItem(_itemId, "5170", "Mietgerät Test", 1, PriceLineKind.Rent, _world.AccountId, true, false, false, false, true, 0m));
        _world.Orders.Positions.Add(_world.Position(_itemId, PriceLineKind.Rent, quantity: 4m, factor: 1m, price: 12m));
        _world.Rent.IsAvailable = true;
        _world.Rent.Periods.Add(new RentPeriodLine(
            _world.OrderId, _world.TaskId, Guid.NewGuid(), _itemId, 4m, 1m, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), false, false));
    }

    [Fact]
    public async Task Periodenende_heute_plus_12_Monate_ohne_Bestaetigung()
    {
        var result = await Handler().Handle(new GetBillableLines(Request(Limit)), None);

        result.IsSuccess.Should().BeTrue(Messages(result));
        result.Value.Lines.Should().Contain(line => line.Periods != null && line.Periods.Count > 0, "die Mietperiode wird vorgeschlagen");
    }

    [Fact]
    public async Task Ein_Tag_mehr_nur_mit_Bestaetigung_dieses_Aufrufs()
    {
        var refused = await Handler().Handle(new GetBillableLines(Request(Beyond)), None);

        var error = refused.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Which;
        error.Code.Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        error.PropertyName.Should().Be(InvoiceErrors.PeriodEndDateProperty);

        var confirmed = await Handler().Handle(new GetBillableLines(Request(Beyond), ConfirmAdvanceBilling: true), None);
        confirmed.IsSuccess.Should().BeTrue(Messages(confirmed));
        confirmed.Value.Lines.Should().NotBeEmpty();

        // Die Bestätigung gilt nur für ihren Aufruf.
        var next = await Handler().Handle(new GetBillableLines(Request(Beyond)), None);
        next.IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_Mietperioden_der_angekreuzten_Etappe_wird_nicht_nachgefragt()
    {
        // Die Mietperiode gehört zu einer anderen Etappe: Der Vorschlag bringt keine Miete.
        _world.Rent.Periods.Clear();
        _world.Rent.Periods.Add(new RentPeriodLine(
            _world.OrderId, Guid.NewGuid(), Guid.NewGuid(), _itemId, 4m, 1m, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), false, false));

        var otherTask = await Handler().Handle(new GetBillableLines(Request(new DateOnly(2042, 12, 31))), None);

        otherTask.IsSuccess.Should().BeTrue(Messages(otherTask));

        // Ohne Mietkonto gibt es keine Mietperioden und damit keine Vorausfakturierung.
        _world.Rent.IsAvailable = false;
        var withoutRent = await Handler().Handle(new GetBillableLines(Request(new DateOnly(2042, 12, 31))), None);

        withoutRent.IsSuccess.Should().BeTrue(Messages(withoutRent));
    }

    [Fact]
    public async Task Ohne_Periodenende_gilt_heute()
    {
        var result = await Handler().Handle(new GetBillableLines(Request(null)), None);

        result.IsSuccess.Should().BeTrue(Messages(result));
    }

    [Fact]
    public async Task Monatsende_28_Februar_plus_12_Monate_ist_der_29_Februar_des_Schaltjahrs()
    {
        _world.Clock.Today = new DateOnly(2027, 2, 28);

        var leapDay = await Handler().Handle(new GetBillableLines(Request(new DateOnly(2028, 2, 29))), None);
        var march = await Handler().Handle(new GetBillableLines(Request(new DateOnly(2028, 3, 1))), None);

        leapDay.IsSuccess.Should().BeTrue(Messages(leapDay));
        march.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Which.Code.Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
    }

    private GetBillableLinesHandler Handler() => new(
        _world.Orders,
        _world.Feedback,
        _world.Rent,
        _world.Customers,
        _world.Items,
        _world.Composer,
        _world.Settings,
        _world.User,
        _world.Clock);

    private BillableLinesRequest Request(DateOnly? periodEnd) => new()
    {
        DossierId = _world.DossierId,
        Tasks = [new BillableTaskSelection(_world.TaskId, null)],
        DepartmentId = _world.DepartmentId,
        CustomerId = _world.CustomerId,
        CurrencyId = _world.ChfId,
        VatCodeId = _world.VatId,
        PeriodEndDate = periodEnd,
    };

    private static string Messages(IResultBase result) => string.Join("; ", result.Errors.Select(error => error.Message));
}
