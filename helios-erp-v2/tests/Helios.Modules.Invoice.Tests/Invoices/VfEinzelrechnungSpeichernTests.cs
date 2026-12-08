using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>
/// Reg. C-093 beim Speichern einer Einzelrechnung (Nachprüfung VF, offen 2): Neue oder geänderte Mietperioden mit
/// einem «bis» mehr als 12 Monate nach heute speichert der Server nur mit Bestätigung, auch wenn der Client nicht über
/// «Etappe ankreuzen» kommt. Unveränderte gespeicherte Perioden bleiben ungeprüft (übernommene Entwürfe bis 2042).
/// Heute ist der 26.11.2026; alle Werte sind erfunden.
/// </summary>
public sealed class VfEinzelrechnungSpeichernTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly DateOnly FarFrom = new(2028, 1, 1);
    private static readonly DateOnly FarTo = new(2028, 1, 31);

    private readonly InvoiceWorld _world = new();
    private readonly Guid _rentItem = Guid.NewGuid();
    private readonly Guid _rentLine = Guid.NewGuid();

    public VfEinzelrechnungSpeichernTests()
    {
        _world.Rent.IsAvailable = true;
        _world.Items.Items.Add(new InvoiceItem(_rentItem, "5000", "Miete Kiste", 1, PriceLineKind.Rent, _world.AccountId, true, false, false, false, true));
    }

    [Fact]
    public async Task Eine_neue_Periode_ueber_12_Monaten_braucht_die_Bestaetigung()
    {
        var refused = await _world.Writer.SaveAsync(Request(RentLine(FarFrom, FarTo)), None);

        refused.IsFailed.Should().BeTrue();
        RuleOf(refused).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        _world.Repository.Stored.Should().BeEmpty();

        var confirmed = await _world.Writer.SaveAsync(Request(RentLine(FarFrom, FarTo)) with { ConfirmAdvanceBilling = true }, None);

        confirmed.IsSuccess.Should().BeTrue(Messages(confirmed));
    }

    [Fact]
    public async Task Eine_Periode_innerhalb_von_12_Monaten_braucht_keine_Bestaetigung()
    {
        var saved = await _world.Writer.SaveAsync(Request(RentLine(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31))), None);

        saved.IsSuccess.Should().BeTrue(Messages(saved));
    }

    [Fact]
    public async Task Unveraenderte_gespeicherte_Perioden_werden_nicht_erneut_geprueft()
    {
        var first = await _world.Writer.SaveAsync(Request(RentLine(FarFrom, FarTo)) with { ConfirmAdvanceBilling = true }, None);
        first.IsSuccess.Should().BeTrue(Messages(first));

        var again = await _world.Writer.SaveAsync(
            new InvoiceDraftRequest(first.Value.Id, first.Value.Version, _world.Header(), [RentLine(FarFrom, FarTo)], []),
            None);

        again.IsSuccess.Should().BeTrue(Messages(again));
    }

    [Fact]
    public async Task Eine_geaenderte_Periode_wird_wieder_geprueft()
    {
        var first = await _world.Writer.SaveAsync(Request(RentLine(FarFrom, FarTo)) with { ConfirmAdvanceBilling = true }, None);
        first.IsSuccess.Should().BeTrue(Messages(first));

        var changed = await _world.Writer.SaveAsync(
            new InvoiceDraftRequest(first.Value.Id, first.Value.Version, _world.Header(), [RentLine(FarFrom, new DateOnly(2028, 2, 29))], []),
            None);

        RuleOf(changed).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
    }

    [Fact]
    public async Task Der_Befehl_reicht_die_Bestaetigung_an_den_Speicherdienst_weiter()
    {
        var handler = new SaveInvoiceDraftHandler(_world.Writer);

        var refused = await handler.Handle(new SaveInvoiceDraft(null, null, _world.Header(), [RentLine(FarFrom, FarTo)], []), None);
        var confirmed = await handler.Handle(new SaveInvoiceDraft(null, null, _world.Header(), [RentLine(FarFrom, FarTo)], [], ConfirmAdvanceBilling: true), None);

        RuleOf(refused).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        confirmed.IsSuccess.Should().BeTrue(Messages(confirmed));
    }

    private InvoiceLineInput RentLine(DateOnly from, DateOnly to) =>
        _world.ManualLine(_rentItem, 10m, 2m, factor: 1m) with
        {
            Origin = InvoiceLineOrigin.RentAccount,
            DateFrom = from,
            DateTo = to,
            Periods = [new InvoiceLinePeriodInput(null, _world.OrderId, _rentItem, _rentLine, 1m, 10m, from, to, false)],
        };

    private InvoiceDraftRequest Request(params InvoiceLineInput[] lines) => new(null, null, _world.Header(), lines, []);

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Count > 0 && result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;

    private static string Messages(IResultBase result) => string.Join("; ", result.Errors.Select(error => error.Message));
}
