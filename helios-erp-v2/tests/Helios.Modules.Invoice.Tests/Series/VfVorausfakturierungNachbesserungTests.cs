using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Series;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Series;

/// <summary>
/// Paket VF, Nachbesserung nach der Nachprüfung (Reg. C-093): Das geänderte «Datum (Bis)» einer Mietzeile verlangt
/// über der Grenze dieselbe Bestätigung wie das Periodenende (offen 1), der Hinweis beim Laden steht nur am offenen
/// Lauf (offen 3), Periodenende und Daten der Positionen haben eine Plausibilitätsgrenze (offen 4), und die
/// Bestätigung steht im Protokoll (offen 6). Heute ist in der Testwelt der 26.11.2026; alle Namen sind erfunden.
/// </summary>
public sealed class VfVorausfakturierungNachbesserungTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    /// <summary>Heute (26.11.2026) plus 12 Monate: noch ohne Bestätigung.</summary>
    private static readonly DateOnly Limit = new(2027, 11, 26);

    /// <summary>Ein Tag über der Grenze.</summary>
    private static readonly DateOnly Beyond = new(2027, 11, 27);

    /// <summary>Wie der Entwurf aus den Altdaten.</summary>
    private static readonly DateOnly Far = new(2042, 12, 31);

    private readonly SeriesTestWorld _world = new();
    private readonly RentPeriodLine _period;
    private readonly InvoicingOrderHeader _order;

    public VfVorausfakturierungNachbesserungTests()
    {
        var customer = _world.AddCustomer(20081, "Testkunde Datum Bis");
        var item = _world.AddItem("M-810");
        _order = _world.AddOrder(30081, customer);
        _period = _world.AddPeriod(_order, item);
    }

    // ---- Offen 1: «Datum (Bis)» einer Mietzeile ------------------------------------------------------

    [Fact]
    public async Task Rechnen_mit_Datum_Bis_ueber_der_Grenze_verlangt_die_Bestaetigung()
    {
        var handler = new CalculateSeriesInvoiceHandler(_world.Builder(), _world.Rent, _world.User);

        var refused = await handler.Handle(Calculate(Edited(Far)), None);

        var error = refused.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Which;
        error.Code.Should().Be(InvoiceErrors.AdvanceBeyondLimitCode, "die Oberfläche fragt mit demselben Code nach");
        error.PropertyName.Should().Be(InvoiceErrors.RentPeriodDateToProperty);
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        error.Message.Should().Contain("Auftrag 30081").And.Contain("31.12.2042").And.Contain("26.11.2027").And.NotContain("\x00DF");

        var confirmed = await handler.Handle(Calculate(Edited(Far), confirm: true), None);

        confirmed.IsSuccess.Should().BeTrue(Messages(confirmed));
        confirmed.Value.Lines.Single(line => line.Key == RentKey).DateTo.Should().Be(Far);
    }

    [Fact]
    public async Task Datum_Bis_genau_auf_der_Grenze_ohne_Bestaetigung_ein_Tag_mehr_nur_mit()
    {
        var handler = new CalculateSeriesInvoiceHandler(_world.Builder(), _world.Rent, _world.User);

        var atLimit = await handler.Handle(Calculate(Edited(Limit)), None);
        var beyond = await handler.Handle(Calculate(Edited(Beyond)), None);

        atLimit.IsSuccess.Should().BeTrue(Messages(atLimit));
        atLimit.Value.Lines.Single(line => line.Key == RentKey).DateTo.Should().Be(Limit);
        Code(beyond).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
    }

    [Fact]
    public async Task Eine_nicht_angekreuzte_Mietzeile_wird_nicht_verrechnet_und_nicht_geprueft()
    {
        var handler = new CalculateSeriesInvoiceHandler(_world.Builder(), _world.Rent, _world.User);

        var result = await handler.Handle(Calculate(Edited(Far, lineSelected: false)), None);

        result.IsSuccess.Should().BeTrue(Messages(result));
    }

    [Fact]
    public async Task Speichern_mit_Datum_Bis_ueber_der_Grenze_legt_ohne_Bestaetigung_weder_Lauf_noch_Rechnung_an()
    {
        var refused = await SaveHandler().Handle(Save(Edited(Far), confirm: false), None);

        Code(refused).Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        _world.StoredRun.Should().BeNull();
        _world.Actions.SaveCalls.Should().BeEmpty();

        var confirmed = await SaveHandler().Handle(Save(Edited(Far), confirm: true), None);

        confirmed.IsSuccess.Should().BeTrue(Messages(confirmed));
        confirmed.Value.Items.Should().ContainSingle().Which.Succeeded.Should().BeTrue();
        var periods = _world.Actions.SaveCalls.Should().ContainSingle().Which.Lines.SelectMany(line => line.Periods ?? []).ToList();
        periods.Should().ContainSingle().Which.DateTo.Should().Be(Far, "die Bestätigung gilt für diesen Aufruf, gespeichert wird das geänderte «bis»");
    }

    [Fact]
    public async Task Der_reine_Vorschlag_innerhalb_der_Grenze_fragt_nicht()
    {
        var handler = new GetSeriesProposalHandler(_world.Reader(), _world.Runs, _world.Rent, _world.User);

        var result = await handler.Handle(new GetSeriesProposal(_world.DossierId, SeriesTestWorld.PeriodEnd, _world.VatCodeId, null), None);

        result.IsSuccess.Should().BeTrue(Messages(result));
        result.Value.Invoices.Should().ContainSingle();
    }

    // ---- Offen 3: Hinweis nur am offenen Lauf --------------------------------------------------------

    [Fact]
    public async Task Abgeschlossener_Lauf_mit_spaeterem_Periodenende_traegt_keinen_Hinweis()
    {
        var saved = await SaveHandler().Handle(Save(SeriesTestWorld.Selected(_order.OrderId), confirm: true, periodEnd: Beyond), None);
        saved.IsSuccess.Should().BeTrue(Messages(saved));
        var run = _world.StoredRun!;

        var open = await RunHandler().Handle(new GetSeriesRun(run.Id.Value), None);
        open.Value.Warnings.Should().ContainSingle(warning => warning.Contains("Bestätigung", StringComparison.Ordinal), "der offene Lauf trägt den Hinweis");

        // Alle Rechnungen des Laufs sind definitiv: Der Lauf ist abgeschlossen.
        run.RefreshState([]);
        run.State.Should().Be(InvoiceSeriesRunState.Finalized);

        var closed = await RunHandler().Handle(new GetSeriesRun(run.Id.Value), None);

        closed.IsSuccess.Should().BeTrue(Messages(closed));
        closed.Value.PeriodEndDate.Should().Be(Beyond);
        closed.Value.Warnings.Should().NotContain(warning => warning.Contains("Bestätigung", StringComparison.Ordinal));
    }

    // ---- Offen 4: Plausibilitätsgrenze ----------------------------------------------------------------

    [Theory]
    [InlineData("2042-12-31", true)]
    [InlineData("2099-12-31", true)]
    [InlineData("2100-01-01", false)]
    [InlineData("9999-12-31", false)]
    public void Periodenende_hoechstens_31_12_2099_auch_mit_Bestaetigung(string iso, bool valid)
    {
        var date = DateOnly.Parse(iso, System.Globalization.CultureInfo.InvariantCulture);

        var proposal = new GetSeriesProposalValidator().Validate(new GetSeriesProposal(_world.DossierId, date, _world.VatCodeId, null, ConfirmAdvanceBilling: true));
        var pdf = new GetSeriesProposalPdfValidator().Validate(new GetSeriesProposalPdf(_world.DossierId, date, _world.VatCodeId, null, ConfirmAdvanceBilling: true));
        var calculate = new CalculateSeriesInvoiceValidator().Validate(Calculate(SeriesTestWorld.Selected(_order.OrderId), confirm: true, periodEnd: date));
        var save = new SaveSeriesRunValidator().Validate(Save(SeriesTestWorld.Selected(_order.OrderId), confirm: true, periodEnd: date));

        foreach (var result in new[] { proposal, pdf, calculate, save })
        {
            result.IsValid.Should().Be(valid);
            if (!valid)
            {
                result.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(AdvanceBilling.PeriodEndImplausibleMessage);
            }
        }

        AdvanceBilling.PeriodEndImplausibleMessage.Should().Be("Das Periodenende darf nicht nach dem 31.12.2099 liegen.");
    }

    [Fact]
    public void Datum_Von_und_Bis_der_Positionen_hoechstens_31_12_2099()
    {
        var tooLate = new DateOnly(9999, 12, 31);
        var lateTo = Edited(tooLate);
        var lateFrom = Edited(Far) with { Lines = [lateTo.Lines![0] with { DateFrom = tooLate, DateTo = null }] };

        var calculateTo = new CalculateSeriesInvoiceValidator().Validate(Calculate(lateTo, confirm: true));
        var saveFrom = new SaveSeriesRunValidator().Validate(Save(lateFrom, confirm: true));
        var fine = new SaveSeriesRunValidator().Validate(Save(Edited(new DateOnly(2099, 12, 31)), confirm: true));

        calculateTo.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(AdvanceBilling.DateToImplausibleMessage);
        saveFrom.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(AdvanceBilling.DateFromImplausibleMessage);
        fine.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Rechnen_ohne_Rechnung_scheitert_im_Validator_nicht()
    {
        var query = new CalculateSeriesInvoice(_world.DossierId, SeriesTestWorld.PeriodEnd, _world.VatCodeId, null, null!);

        var act = () => new CalculateSeriesInvoiceValidator().Validate(query);

        act.Should().NotThrow().Which.IsValid.Should().BeTrue("die fehlende Rechnung meldet der Handler");
    }

    // ---- Offen 6: Protokoll ---------------------------------------------------------------------------

    [Fact]
    public async Task Speichern_mit_Bestaetigung_ueber_der_Grenze_steht_im_Protokoll()
    {
        var log = new VfProtokoll<SaveSeriesRunHandler>();
        _world.User.Id.Returns(new UserId(_world.UserId));

        var saved = await SaveHandler(log).Handle(Save(SeriesTestWorld.Selected(_order.OrderId), confirm: true, periodEnd: Beyond), None);

        saved.IsSuccess.Should().BeTrue(Messages(saved));
        var entry = log.Entries.Should().ContainSingle().Which;
        entry.Level.Should().Be(LogLevel.Information);
        entry.Message.Should().Contain(saved.Value.RunId.ToString()).And.Contain(_world.UserId.ToString()).And.Contain("Vorausfakturierung").And.Contain("27.11.2027");
    }

    [Fact]
    public async Task Bestaetigung_mit_Datum_Bis_steht_im_Protokoll_mit_diesem_Datum()
    {
        var log = new VfProtokoll<SaveSeriesRunHandler>();

        var saved = await SaveHandler(log).Handle(Save(Edited(Far), confirm: true), None);

        saved.IsSuccess.Should().BeTrue(Messages(saved));
        log.Entries.Should().ContainSingle().Which.Message.Should().Contain("31.12.2042");
    }

    [Fact]
    public async Task Ohne_Bedarf_der_Bestaetigung_kein_Eintrag()
    {
        var log = new VfProtokoll<SaveSeriesRunHandler>();

        // Bestätigt, aber innerhalb der Grenze: keine Vorausfakturierung über 12 Monate.
        var saved = await SaveHandler(log).Handle(Save(SeriesTestWorld.Selected(_order.OrderId), confirm: true, periodEnd: Limit), None);
        // Abgelehnt: nichts gespeichert.
        var refused = await SaveHandler(log).Handle(Save(Edited(Far), confirm: false), None);

        saved.IsSuccess.Should().BeTrue(Messages(saved));
        refused.IsFailed.Should().BeTrue();
        log.Entries.Should().BeEmpty();
    }

    // ---- Regel ----------------------------------------------------------------------------------------

    [Fact]
    public void Verrechnet_ueber_der_Grenze_ist_das_spaeteste_Datum_nur_mit_Bestaetigung()
    {
        var today = SeriesTestWorld.Today;
        var line = new Helios.Modules.Invoice.Application.Invoices.InvoiceLineInput
        {
            Periods = [new(null, null, Guid.NewGuid(), Guid.NewGuid(), 1m, 1m, new DateOnly(2026, 12, 1), Far, false)],
        };
        var feeWithoutRentLine = new Helios.Modules.Invoice.Application.Invoices.InvoiceLineInput
        {
            Periods = [new(null, null, Guid.NewGuid(), null, 1m, 1m, new DateOnly(2026, 12, 1), new DateOnly(2099, 1, 1), false)],
        };

        AdvanceBilling.LatestRentPeriodEnd([line, feeWithoutRentLine]).Should().Be(Far, "nur Perioden mit Mietkonto-Position zählen");
        AdvanceBilling.ConfirmedBeyondLimit(SeriesTestWorld.PeriodEnd, [line], today, confirmed: true).Should().Be(Far);
        AdvanceBilling.ConfirmedBeyondLimit(Beyond, [], today, confirmed: true).Should().Be(Beyond);
        AdvanceBilling.ConfirmedBeyondLimit(Limit, [], today, confirmed: true).Should().BeNull();
        AdvanceBilling.ConfirmedBeyondLimit(Beyond, [line], today, confirmed: false).Should().BeNull();
        AdvanceBilling.CheckRentPeriods(1, [line], today, confirmed: false).IsFailed.Should().BeTrue();
        AdvanceBilling.CheckRentPeriods(1, [line], today, confirmed: true).IsSuccess.Should().BeTrue();
        AdvanceBilling.CheckRentPeriods(1, [feeWithoutRentLine], today, confirmed: false).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Beim_Speichern_der_Einzelrechnung_zaehlen_nur_neue_oder_geaenderte_Perioden()
    {
        // Hilfe für den Einbau im Speicherdienst (Nachprüfung VF, offen 2): übernommene Perioden bis 2042 bleiben.
        var today = SeriesTestWorld.Today;
        var rentLine = Guid.NewGuid();
        var imported = new RentPeriodKey(rentLine, new DateOnly(2042, 1, 1), Far);
        var current = new RentPeriodKey(Guid.NewGuid(), new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));

        AdvanceBilling.CheckNewRentPeriods([imported], [imported, current], today, confirmed: false).IsSuccess.Should().BeTrue("unverändert übernommen");
        AdvanceBilling.CheckNewRentPeriods([], [new RentPeriodKey(rentLine, new DateOnly(2027, 11, 1), Limit)], today, confirmed: false).IsSuccess.Should().BeTrue();

        var changed = AdvanceBilling.CheckNewRentPeriods([imported], [imported with { DateTo = new DateOnly(2043, 1, 31) }], today, confirmed: false);
        var error = changed.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Which;
        error.Code.Should().Be(InvoiceErrors.AdvanceBeyondLimitCode);
        error.Message.Should().StartWith("Eine Mietperiode endet am 31.01.2043");

        AdvanceBilling.CheckNewRentPeriods([], [new RentPeriodKey(rentLine, new DateOnly(2027, 11, 1), Beyond)], today, confirmed: false).IsFailed.Should().BeTrue();
        AdvanceBilling.CheckNewRentPeriods([], [new RentPeriodKey(rentLine, new DateOnly(2027, 11, 1), Beyond)], today, confirmed: true).IsSuccess.Should().BeTrue();
    }

    // ---- Hilfen ----------------------------------------------------------------------------------------

    private string RentKey => SeriesRules.RentLineKey(_period.RentAccountLineId, _period.DateFrom, _period.DateTo);

    /// <summary>Die Rechnung des Auftrags mit geändertem «Datum (Bis)» der Mietzeile.</summary>
    private SeriesInvoiceInput Edited(DateOnly dateTo, bool lineSelected = true) =>
        SeriesTestWorld.Selected(_order.OrderId) with
        {
            Lines = [new SeriesLineInput(RentKey, lineSelected, null, null, _period.Period, _period.Quantity, 100m, false, 0m, null, null, dateTo, false, null)],
        };

    private CalculateSeriesInvoice Calculate(SeriesInvoiceInput input, bool confirm = false, DateOnly? periodEnd = null) =>
        new(_world.DossierId, periodEnd ?? SeriesTestWorld.PeriodEnd, _world.VatCodeId, null, input, confirm);

    private SaveSeriesRun Save(SeriesInvoiceInput input, bool confirm, DateOnly? periodEnd = null) =>
        new(null, null, _world.DossierId, periodEnd ?? SeriesTestWorld.PeriodEnd, _world.VatCodeId, null, [input], confirm);

    private SaveSeriesRunHandler SaveHandler(ILogger<SaveSeriesRunHandler>? logger = null) =>
        new(_world.Runs, _world.Builder(), _world.Actions, _world.Checkpoint, _world.Rent, _world.User, logger ?? new VfProtokoll<SaveSeriesRunHandler>());

    private GetSeriesRunHandler RunHandler() => new(_world.Reader(), _world.Runs, _world.Clock, _world.User);

    private static string? Code(IResultBase result) =>
        result.IsFailed ? (result.Errors[0] as Helios.Shared.Application.Errors.Error)?.Code : null;

    private static string Messages(IResultBase result) => string.Join("; ", result.Errors.Select(error => error.Message));
}

/// <summary>Protokoll im Speicher für die Tests des Pakets VF: Stufe und fertige Meldung je Eintrag.</summary>
internal sealed class VfProtokoll<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        Entries.Add((logLevel, formatter(state, exception)));
    }
}
