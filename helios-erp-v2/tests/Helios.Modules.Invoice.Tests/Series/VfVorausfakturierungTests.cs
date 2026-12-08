using System.Globalization;
using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Series;

/// <summary>
/// Paket VF, Reg. C-093 (Entscheid 08.12.2026): Das Periodenende eines Laufs darf bis 12 Kalendermonate
/// nach heute liegen; ein späteres nur mit «ConfirmAdvanceBilling», und die Bestätigung gilt je Aufruf
/// (Vorschlag, Rechnen, PDF des Vorschlags, Speichern). Ein gespeicherter Lauf mit späterem Periodenende
/// bleibt lesbar und ladbar. Heute ist in der Testwelt der 26.11.2026; alle Namen sind erfunden.
/// </summary>
public sealed class VfVorausfakturierungTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    /// <summary>Heute (26.11.2026) plus 12 Monate: noch ohne Bestätigung.</summary>
    private static readonly DateOnly Limit = new(2027, 11, 26);

    /// <summary>Ein Tag über der Grenze: nur mit Bestätigung.</summary>
    private static readonly DateOnly Beyond = new(2027, 11, 27);

    private readonly SeriesTestWorld _world = new();
    private readonly InvoicingOrderHeader _first;
    private readonly InvoicingOrderHeader _second;

    public VfVorausfakturierungTests()
    {
        var customer = _world.AddCustomer(20077, "Testkunde Vorauskasse");
        var item = _world.AddItem("M-700");
        _first = _world.AddOrder(30071, customer);
        _second = _world.AddOrder(30072, customer);
        _world.AddPeriod(_first, item);
        _world.AddPeriod(_second, item);
    }

    // ---- Die Regel -------------------------------------------------------------------------------

    [Theory]
    [InlineData("2026-11-26", "2027-11-26")]
    [InlineData("2026-12-08", "2027-12-08")]
    [InlineData("2026-03-15", "2027-03-15")]
    [InlineData("2026-01-31", "2027-01-31")]
    [InlineData("2026-04-30", "2027-04-30")]
    [InlineData("2026-11-30", "2027-11-30")]
    [InlineData("2027-12-31", "2028-12-31")]
    [InlineData("2028-02-29", "2029-02-28")]
    [InlineData("2027-02-28", "2028-02-29")]
    [InlineData("2026-02-28", "2027-02-28")]
    [InlineData("2028-02-28", "2029-02-28")]
    public void Grenze_ist_heute_plus_12_Kalendermonate_am_Monatsende_das_Monatsende(string today, string latest)
    {
        AdvanceBilling.LatestPeriodEnd(Date(today)).Should().Be(Date(latest));
    }

    [Fact]
    public void Die_Grenze_steht_an_einer_Stelle_und_betraegt_12_Monate()
    {
        AdvanceBilling.MaxMonthsAhead.Should().Be(12);
    }

    [Fact]
    public void Heute_plus_12_Monate_ist_erlaubt_ein_Tag_mehr_nur_mit_Bestaetigung()
    {
        var today = SeriesTestWorld.Today;

        AdvanceBilling.Check(Limit, today, confirmed: false).IsSuccess.Should().BeTrue();
        AdvanceBilling.Check(today, today, confirmed: false).IsSuccess.Should().BeTrue();
        AdvanceBilling.Check(today.AddYears(-3), today, confirmed: false).IsSuccess.Should().BeTrue("ein Periodenende in der Vergangenheit ist keine Vorausfakturierung");
        AdvanceBilling.IsBeyondLimit(Limit, today).Should().BeFalse();
        AdvanceBilling.IsBeyondLimit(Beyond, today).Should().BeTrue();

        var refused = AdvanceBilling.Check(Beyond, today, confirmed: false);
        refused.IsFailed.Should().BeTrue();
        Code(refused).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        AdvanceBilling.Check(Beyond, today, confirmed: true).IsSuccess.Should().BeTrue();
        AdvanceBilling.Check(new DateOnly(2042, 12, 31), today, confirmed: true).IsSuccess.Should().BeTrue("mit Bestätigung gibt es keine obere Grenze");
    }

    [Fact]
    public void Monatsende_31_Januar_plus_12_Monate_ist_der_31_Januar()
    {
        var today = new DateOnly(2026, 1, 31);

        AdvanceBilling.Check(new DateOnly(2027, 1, 31), today, confirmed: false).IsSuccess.Should().BeTrue();
        AdvanceBilling.Check(new DateOnly(2027, 2, 1), today, confirmed: false).IsFailed.Should().BeTrue();
    }

    [Fact]
    public void Meldung_ist_eine_Validierung_des_Periodenendes_mit_festem_Code()
    {
        var error = AdvanceBilling.Check(Beyond, SeriesTestWorld.Today, confirmed: false).Errors.Should().ContainSingle().Which;

        var validation = error.Should().BeOfType<ValidationError>().Which;
        validation.Code.Should().Be("invoice.rent.advance_beyond_limit");
        validation.PropertyName.Should().Be("PeriodEndDate");
        validation.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        validation.Message.Should().Contain("27.11.2027").And.Contain("26.11.2027").And.Contain("12 Monate").And.NotContain("\x00DF", "Schweizer Schreibweise");
    }

    // ---- Vorschlag -------------------------------------------------------------------------------

    [Fact]
    public async Task Vorschlag_bis_zur_Grenze_ohne_Bestaetigung()
    {
        var result = await ProposalHandler().Handle(new GetSeriesProposal(_world.DossierId, Limit, _world.VatCodeId, null), None);

        result.IsSuccess.Should().BeTrue(Messages(result));
        result.Value.Invoices.Should().HaveCount(2);
        result.Value.Warnings.Should().NotContain(warning => warning.Contains("Bestätigung", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Vorschlag_ueber_der_Grenze_verlangt_die_Bestaetigung_und_liest_vorher_nichts()
    {
        var refused = await ProposalHandler().Handle(new GetSeriesProposal(_world.DossierId, Beyond, _world.VatCodeId, null), None);

        Code(refused).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        await _world.Rent.DidNotReceiveWithAnyArgs().ListOpenPeriodsAsync(default, default, default, default);

        var confirmed = await ProposalHandler().Handle(new GetSeriesProposal(_world.DossierId, Beyond, _world.VatCodeId, null, ConfirmAdvanceBilling: true), None);

        confirmed.IsSuccess.Should().BeTrue(Messages(confirmed));
        confirmed.Value.PeriodEndDate.Should().Be(Beyond);
        confirmed.Value.Invoices.Should().HaveCount(2);
    }

    [Fact]
    public async Task Vorschlag_am_Monatsende_rechnet_die_Grenze_mit_dem_Tagesdatum_der_Uhr()
    {
        _world.Clock.Today.Returns(new DateOnly(2027, 2, 28));

        var leapDay = await ProposalHandler().Handle(new GetSeriesProposal(_world.DossierId, new DateOnly(2028, 2, 29), _world.VatCodeId, null), None);
        var march = await ProposalHandler().Handle(new GetSeriesProposal(_world.DossierId, new DateOnly(2028, 3, 1), _world.VatCodeId, null), None);

        leapDay.IsSuccess.Should().BeTrue(Messages(leapDay));
        Code(march).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
    }

    // ---- Rechnen und PDF des Vorschlags ------------------------------------------------------------

    [Fact]
    public async Task Rechnen_ueber_der_Grenze_nur_mit_Bestaetigung_dieses_Aufrufs()
    {
        var handler = new CalculateSeriesInvoiceHandler(_world.Builder(), _world.Rent, _world.User);
        var input = SeriesTestWorld.Selected(_first.OrderId);

        var atLimit = await handler.Handle(new CalculateSeriesInvoice(_world.DossierId, Limit, _world.VatCodeId, null, input), None);
        var refused = await handler.Handle(new CalculateSeriesInvoice(_world.DossierId, Beyond, _world.VatCodeId, null, input), None);
        var confirmed = await handler.Handle(new CalculateSeriesInvoice(_world.DossierId, Beyond, _world.VatCodeId, null, input, ConfirmAdvanceBilling: true), None);

        atLimit.IsSuccess.Should().BeTrue(Messages(atLimit));
        Code(refused).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        confirmed.IsSuccess.Should().BeTrue(Messages(confirmed));
        confirmed.Value.OrderId.Should().Be(_first.OrderId);
    }

    [Fact]
    public async Task PDF_des_Vorschlags_ueber_der_Grenze_nur_mit_Bestaetigung()
    {
        var renderer = Substitute.For<IPdfRenderer>();
        renderer.RenderAsync(Arg.Any<PrintDocument>(), Arg.Any<CancellationToken>()).Returns(new RenderedPdf([1, 2, 3], 1));
        var handler = new GetSeriesProposalPdfHandler(_world.Builder(), _world.Rent, renderer, _world.Clock, _world.User);

        var refused = await handler.Handle(new GetSeriesProposalPdf(_world.DossierId, Beyond, _world.VatCodeId, null), None);

        Code(refused).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        await renderer.DidNotReceiveWithAnyArgs().RenderAsync(default!, default);

        var confirmed = await handler.Handle(new GetSeriesProposalPdf(_world.DossierId, Beyond, _world.VatCodeId, null, ConfirmAdvanceBilling: true), None);

        confirmed.IsSuccess.Should().BeTrue(Messages(confirmed));
        confirmed.Value.PageCount.Should().Be(1);
    }

    // ---- Speichern -------------------------------------------------------------------------------

    [Fact]
    public async Task Speichern_ueber_der_Grenze_ohne_Bestaetigung_legt_weder_Lauf_noch_Rechnung_an()
    {
        var refused = await SaveHandler().Handle(Save(Beyond, confirm: false, _first.OrderId), None);

        Code(refused).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        _world.StoredRun.Should().BeNull();
        _world.Actions.SaveCalls.Should().BeEmpty();

        var atLimit = await SaveHandler().Handle(Save(Limit, confirm: false, _first.OrderId), None);

        atLimit.IsSuccess.Should().BeTrue(Messages(atLimit));
        atLimit.Value.Items.Should().ContainSingle().Which.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Die_Bestaetigung_gilt_je_Aufruf_auch_im_schon_gespeicherten_Lauf()
    {
        var first = await SaveHandler().Handle(Save(Beyond, confirm: true, _first.OrderId), None);
        first.IsSuccess.Should().BeTrue(Messages(first));
        var run = _world.StoredRun!;
        run.PeriodEndDate.Should().Be(Beyond);

        // Fortsetzen desselben Laufs: ohne erneute Bestätigung abgelehnt, nichts gespeichert.
        var again = await SaveHandler().Handle(Save(Beyond, confirm: false, _second.OrderId) with { RunId = run.Id.Value }, None);
        Code(again).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        _world.Actions.SaveCalls.Should().ContainSingle();

        var confirmed = await SaveHandler().Handle(Save(Beyond, confirm: true, _second.OrderId) with { RunId = run.Id.Value }, None);
        confirmed.IsSuccess.Should().BeTrue(Messages(confirmed));
        confirmed.Value.Items.Should().ContainSingle().Which.Succeeded.Should().BeTrue();
        _world.Actions.SaveCalls.Should().HaveCount(2);
    }

    // ---- Gespeicherter Lauf -------------------------------------------------------------------------

    [Fact]
    public async Task Gespeicherter_Lauf_mit_spaeterem_Periodenende_bleibt_ladbar_und_traegt_einen_Hinweis()
    {
        await SaveHandler().Handle(Save(Beyond, confirm: true, _first.OrderId), None);
        var run = _world.StoredRun!;

        var loaded = await RunHandler().Handle(new GetSeriesRun(run.Id.Value), None);

        loaded.IsSuccess.Should().BeTrue(Messages(loaded));
        loaded.Value.RunId.Should().Be(run.Id.Value);
        loaded.Value.PeriodEndDate.Should().Be(Beyond);
        loaded.Value.Invoices.Select(invoice => invoice.OrderId).Should().Contain([_first.OrderId, _second.OrderId], "die gespeicherte Rechnung und der restliche Vorschlag");
        loaded.Value.Invoices.Single(invoice => invoice.OrderId == _first.OrderId).Status.Should().Be(InvoiceStatus.Draft);
        loaded.Value.Warnings.Should().ContainSingle(warning => warning.Contains("27.11.2027", StringComparison.Ordinal) && warning.Contains("Bestätigung", StringComparison.Ordinal));

        // Der Vorschlag für dasselbe Periodenende setzt den Lauf fort, verlangt aber die Bestätigung dieses Aufrufs.
        var proposal = await ProposalHandler().Handle(new GetSeriesProposal(_world.DossierId, Beyond, _world.VatCodeId, null), None);
        Code(proposal).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        var confirmed = await ProposalHandler().Handle(new GetSeriesProposal(_world.DossierId, Beyond, _world.VatCodeId, null, ConfirmAdvanceBilling: true), None);
        confirmed.Value.RunId.Should().Be(run.Id.Value);
    }

    [Fact]
    public async Task Gespeicherter_Lauf_innerhalb_der_Grenze_traegt_keinen_Hinweis()
    {
        await SaveHandler().Handle(Save(Limit, confirm: false, _first.OrderId), None);

        var loaded = await RunHandler().Handle(new GetSeriesRun(_world.StoredRun!.Id.Value), None);

        loaded.IsSuccess.Should().BeTrue(Messages(loaded));
        loaded.Value.Warnings.Should().NotContain(warning => warning.Contains("Bestätigung", StringComparison.Ordinal));
    }

    // ---- Hilfen ----------------------------------------------------------------------------------

    private GetSeriesProposalHandler ProposalHandler() => new(_world.Reader(), _world.Runs, _world.Rent, _world.User);

    private GetSeriesRunHandler RunHandler() => new(_world.Reader(), _world.Runs, _world.Clock, _world.User);

    private SaveSeriesRunHandler SaveHandler() =>
        new(_world.Runs, _world.Builder(), _world.Actions, _world.Checkpoint, _world.Rent, _world.User, NullLogger<SaveSeriesRunHandler>.Instance);

    private SaveSeriesRun Save(DateOnly periodEnd, bool confirm, params Guid[] orderIds) =>
        new(null, null, _world.DossierId, periodEnd, _world.VatCodeId, null, [.. orderIds.Select(SeriesTestWorld.Selected)], confirm);

    private static DateOnly Date(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? Code(IResultBase result) =>
        result.IsFailed ? (result.Errors[0] as Helios.Shared.Application.Errors.Error)?.Code : null;

    private static string Messages(IResultBase result) => string.Join("; ", result.Errors.Select(error => error.Message));
}
