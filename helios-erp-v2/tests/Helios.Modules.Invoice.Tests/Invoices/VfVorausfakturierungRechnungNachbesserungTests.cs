using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Tests.Series;
using Helios.Shared.Domain.Pricing;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>
/// Paket VF, Nachbesserung in der Einzelrechnung (Reg. C-093): Das Periodenende von «Etappe ankreuzen» hat eine
/// Plausibilitätsgrenze, auch mit Bestätigung (Nachprüfung offen 4), und die Bestätigung steht im Protokoll
/// (offen 6). Heute ist der 26.11.2026; alle Namen sind erfunden.
/// </summary>
public sealed class VfVorausfakturierungRechnungNachbesserungTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly InvoiceWorld _world = new();
    private readonly Guid _itemId = Guid.NewGuid();

    public VfVorausfakturierungRechnungNachbesserungTests()
    {
        _world.Items.Items.Add(new InvoiceItem(_itemId, "5180", "Mietgerät Protokoll", 1, PriceLineKind.Rent, _world.AccountId, true, false, false, false, true, 0m));
        _world.Orders.Positions.Add(_world.Position(_itemId, PriceLineKind.Rent, quantity: 2m, factor: 1m, price: 15m));
        _world.Rent.IsAvailable = true;
        _world.Rent.Periods.Add(new RentPeriodLine(
            _world.OrderId, _world.TaskId, Guid.NewGuid(), _itemId, 2m, 1m, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), false, false));
    }

    [Theory]
    [InlineData("2042-12-31", true)]
    [InlineData("2099-12-31", true)]
    [InlineData("2100-01-01", false)]
    [InlineData("9999-12-31", false)]
    public void Periodenende_hoechstens_31_12_2099_auch_mit_Bestaetigung(string iso, bool valid)
    {
        var date = DateOnly.Parse(iso, System.Globalization.CultureInfo.InvariantCulture);

        var result = new GetBillableLinesValidator().Validate(new GetBillableLines(Request(date), ConfirmAdvanceBilling: true));

        result.IsValid.Should().Be(valid);
        if (!valid)
        {
            var failure = result.Errors.Should().ContainSingle().Which;
            failure.ErrorMessage.Should().Be(AdvanceBilling.PeriodEndImplausibleMessage);
            failure.PropertyName.Should().Be("Request.PeriodEndDate");
        }
    }

    [Fact]
    public void Ohne_Periodenende_und_ohne_Anfrage_scheitert_der_Validator_nicht_mit_einer_Ausnahme()
    {
        new GetBillableLinesValidator().Validate(new GetBillableLines(Request(null))).IsValid.Should().BeTrue();

        var act = () => new GetBillableLinesValidator().Validate(new GetBillableLines(null!));

        act.Should().NotThrow().Which.IsValid.Should().BeFalse("die Anfrage fehlt");
    }

    [Fact]
    public async Task Bestaetigung_ueber_der_Grenze_steht_im_Protokoll()
    {
        var log = new VfProtokoll<GetBillableLinesHandler>();

        var result = await Handler(log).Handle(new GetBillableLines(Request(new DateOnly(2042, 12, 31)), ConfirmAdvanceBilling: true), None);

        result.IsSuccess.Should().BeTrue(Messages(result));
        var entry = log.Entries.Should().ContainSingle().Which;
        entry.Level.Should().Be(LogLevel.Information);
        entry.Message.Should().Contain("Vorausfakturierung").And.Contain("31.12.2042").And.Contain(_world.UserId.ToString()).And.Contain(_world.DossierId.ToString());
    }

    [Fact]
    public async Task Ohne_Bedarf_der_Bestaetigung_kein_Eintrag()
    {
        var log = new VfProtokoll<GetBillableLinesHandler>();

        // Bestätigt, aber innerhalb der Grenze.
        var atLimit = await Handler(log).Handle(new GetBillableLines(Request(new DateOnly(2027, 11, 26)), ConfirmAdvanceBilling: true), None);
        // Ohne Bestätigung abgelehnt.
        var refused = await Handler(log).Handle(new GetBillableLines(Request(new DateOnly(2042, 12, 31))), None);

        atLimit.IsSuccess.Should().BeTrue(Messages(atLimit));
        refused.IsFailed.Should().BeTrue();
        log.Entries.Should().BeEmpty();
    }

    private GetBillableLinesHandler Handler(ILogger<GetBillableLinesHandler> logger) => new(
        _world.Orders,
        _world.Feedback,
        _world.Rent,
        _world.Customers,
        _world.Items,
        _world.Composer,
        _world.Settings,
        _world.User,
        _world.Clock,
        logger);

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
