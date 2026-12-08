using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Integration;

/// <summary>
/// Paket ST, Reg. C-092 (Entscheid 08.12.2026): Die Nachmeldung einer definitiven Storno-Gutschrift
/// (<see cref="ReleaseRentInvoiced"/>) setzt «fakturiert bis» der stornierten Rechnung zurück und öffnet eine von ihr
/// geschlossene Abschlussrechnung; das Angebot (<see cref="ListOpenRentPeriods"/>) enthält die Perioden wieder.
/// Wiederholbar, ohne eine inzwischen neu verrechnete Periode anzufassen. Das Original gibt nichts frei. Alle Werte
/// sind erfunden.
/// </summary>
public sealed class StStornoFreigabeTests
{
    private static readonly DateOnly PeriodEnd = new(2026, 11, 30);

    private readonly RentTestDatabase _database = new();
    private readonly RentTestOrders _orders = new();
    private readonly RentTestItems _items = new();
    private readonly RentTestClock _clock = new();
    private readonly IRentInvoicedPeriods _invoiced = Substitute.For<IRentInvoicedPeriods>();
    private readonly ICurrentUser _user = RentTestUsers.SignedIn();
    private readonly Guid _dossierId = Guid.NewGuid();
    private readonly Guid _orderId = Guid.NewGuid();
    private readonly Guid _customerId = Guid.NewGuid();
    private readonly RentTaskReference _task;
    private readonly WarehouseItem _rentItem;
    private readonly RentAccount _account;

    public StStornoFreigabeTests()
    {
        _task = RentTestData.TaskRef(_orderId, _customerId, _dossierId);
        _orders.Tasks[_task.TaskId] = _task;
        _orders.OrdersOfDossier[_dossierId] = [_orderId];
        _rentItem = _items.Add(RentLineRules.RentGroupType);
        _account = _database.Account(_customerId);
        _invoiced.IsAvailable.Returns(false);
    }

    // ---- Ganzer Ablauf im Mietkonto: verrechnet → storniert → wieder im Angebot -------------------------------------

    [Fact]
    public async Task Die_Freigabe_setzt_fakturiert_bis_zurueck_und_die_Perioden_sind_wieder_im_Angebot()
    {
        var line = TwoPeriodLine();
        var offered = await OfferAsync();
        offered.Should().HaveCountGreaterThan(1);
        var invoice = Guid.NewGuid();
        (await ConfirmAsync(invoice, offered)).IsSuccess.Should().BeTrue();
        line.LastInvoicedThrough.Should().Be(PeriodEnd);
        (await OfferAsync()).Should().BeEmpty();

        var released = await ReleaseAsync(invoice, offered);

        released.IsSuccess.Should().BeTrue();
        line.LastInvoicedThrough.Should().Be(offered[0].DateFrom.AddDays(-1), "alle Perioden der Rechnung sind frei (mehrere Perioden, R-36)");
        line.LastInvoiceId.Should().BeNull("welche Rechnung davor verrechnet hat, weiss das Mietkonto nicht");
        (await OfferAsync()).Should().Equal(offered, "die nächste Rechnung verrechnet dieselben Perioden wieder");
    }

    [Fact]
    public async Task Teil_Gutschrift_der_letzten_Periode_bietet_nur_diese_wieder_an()
    {
        var line = TwoPeriodLine();
        var offered = await OfferAsync();
        offered.Should().HaveCountGreaterThan(1);
        var invoice = Guid.NewGuid();
        await ConfirmAsync(invoice, offered);

        await ReleaseAsync(invoice, [offered[^1]]);

        line.LastInvoicedThrough.Should().Be(offered[^2].DateTo);
        (await OfferAsync()).Should().Equal(offered[^1]);
    }

    [Fact]
    public async Task Grenze_eine_freie_Periode_vor_einer_noch_verrechneten_wird_nicht_von_selbst_angeboten()
    {
        var line = TwoPeriodLine();
        var offered = await OfferAsync();
        offered.Should().HaveCountGreaterThan(1);
        var invoice = Guid.NewGuid();
        await ConfirmAsync(invoice, offered);

        var changed = line.ReleaseInvoiced([new RentReleasedPeriod(offered[0].DateFrom, offered[0].DateTo, invoice)]);

        changed.Should().BeFalse();
        line.LastInvoicedThrough.Should().Be(PeriodEnd);
        line.LastInvoiceId.Should().Be(invoice);
        line.IsStillBilled(new RentReleasedPeriod(offered[0].DateFrom, offered[0].DateTo, invoice)).Should().BeTrue("die Gutschrift erhält eine Warnung");
        (await OfferAsync()).Should().BeEmpty("das Mietkonto rechnet ab «fakturiert bis»; die Lücke wird von Hand verrechnet (Einzelrechnung)");
    }

    [Fact]
    public async Task Abschlussrechnung_die_Freigabe_oeffnet_die_von_ihr_geschlossene_Position_wieder()
    {
        var line = RentTestData.Line(_database, _account, _task, _rentItem, 2m, new DateOnly(2026, 10, 5));
        line.Return(RentJournalEntryId.New(), 2m, new DateOnly(2026, 11, 20), "Rücknahme", RentEntrySource.Manual, null, _clock.UtcNow);
        var offered = await OfferAsync();
        offered[^1].IsFinalInvoice.Should().BeTrue();
        var invoice = Guid.NewGuid();
        await ConfirmAsync(invoice, offered);
        line.IsClosed.Should().BeTrue();
        line.ClosedReason.Should().Be(RentCloseReason.FinalInvoice);
        (await OfferAsync()).Should().BeEmpty();

        await ReleaseAsync(invoice, offered);

        line.IsClosed.Should().BeFalse();
        line.ClosedReason.Should().BeNull();
        line.ClosedByInvoiceId.Should().BeNull();
        (await OfferAsync()).Should().Equal(offered, "die Abschlussperiode ist wieder im Angebot");

        var next = Guid.NewGuid();
        await ConfirmAsync(next, offered);
        line.IsClosed.Should().BeTrue("die neue Abschlussrechnung schliesst wieder");
        line.ClosedByInvoiceId.Should().Be(next);
    }

    [Fact]
    public async Task Teil_Gutschrift_einer_frueheren_Periode_laesst_die_Abschlussrechnung_geschlossen()
    {
        var line = TwoPeriodLine();
        line.Return(RentJournalEntryId.New(), 1m, new DateOnly(2026, 11, 20), "Rücknahme", RentEntrySource.Manual, null, _clock.UtcNow);
        var offered = await OfferAsync();
        offered.Should().HaveCountGreaterThan(1);
        offered[^1].IsFinalInvoice.Should().BeTrue();
        var invoice = Guid.NewGuid();
        await ConfirmAsync(invoice, offered);
        line.IsClosed.Should().BeTrue();

        await ReleaseAsync(invoice, [offered[0]]);

        line.IsClosed.Should().BeTrue("es gäbe nichts zu verrechnen (Lücke)");
        line.ClosedByInvoiceId.Should().Be(invoice);
    }

    [Fact]
    public async Task Uebernommene_Rechnung_die_Freigabe_setzt_LegacyBilledThrough_zurueck()
    {
        var line = Legacy(new DateOnly(2026, 10, 31), isClosed: false);
        line.Deliver(RentJournalEntryId.New(), 2m, new DateOnly(2026, 10, 5), "Lieferung", RentEntrySource.Manual, line.PositionId, null, _clock.UtcNow);
        (await OfferAsync()).Should().OnlyContain(period => period.DateFrom > new DateOnly(2026, 10, 31));
        var legacyInvoice = Guid.NewGuid();

        var released = await ReleaseInputsAsync(legacyInvoice, [Released(line, new DateOnly(2026, 10, 16), new DateOnly(2026, 10, 31))]);

        released.IsSuccess.Should().BeTrue();
        released.Value.Should().Be(new RentReleaseResultDto(1, 0));
        line.LegacyBilledThrough.Should().Be(new DateOnly(2026, 10, 15));
        line.LastInvoicedThrough.Should().BeNull();
        var offered = await OfferAsync();
        offered[0].DateFrom.Should().Be(new DateOnly(2026, 10, 16));
        offered[^1].DateTo.Should().Be(PeriodEnd);
    }

    [Fact]
    public async Task Uebernommen_geschlossene_Position_bleibt_geschlossen()
    {
        var line = Legacy(new DateOnly(2026, 10, 31), isClosed: true);

        await ReleaseInputsAsync(Guid.NewGuid(), [Released(line, new DateOnly(2026, 10, 16), new DateOnly(2026, 10, 31))]);

        line.LegacyBilledThrough.Should().Be(new DateOnly(2026, 10, 15));
        line.IsClosed.Should().BeTrue("«Altdaten» öffnet nur «Konto öffnen» von Hand (R-12)");
        line.ClosedReason.Should().Be(RentCloseReason.Legacy);
    }

    // ---- Wiederholung -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Wiederholung_aendert_nichts()
    {
        var line = TwoPeriodLine();
        var offered = await OfferAsync();
        var invoice = Guid.NewGuid();
        await ConfirmAsync(invoice, offered);
        await ReleaseAsync(invoice, offered);
        var through = line.LastInvoicedThrough;

        (await ReleaseAsync(invoice, offered)).IsSuccess.Should().BeTrue();

        line.LastInvoicedThrough.Should().Be(through);
        line.ReleaseInvoiced([.. offered.Select(period => new RentReleasedPeriod(period.DateFrom, period.DateTo, invoice))]).Should().BeFalse();
    }

    [Fact]
    public async Task Wiederholung_nach_neuer_Rechnung_laesst_deren_Perioden_unberuehrt()
    {
        var line = TwoPeriodLine();
        var offered = await OfferAsync();
        var cancelled = Guid.NewGuid();
        await ConfirmAsync(cancelled, offered);
        await ReleaseAsync(cancelled, offered);
        var next = Guid.NewGuid();
        await ConfirmAsync(next, offered);

        await ReleaseAsync(cancelled, offered);

        line.LastInvoicedThrough.Should().Be(PeriodEnd);
        line.LastInvoiceId.Should().Be(next);
        (await OfferAsync()).Should().BeEmpty();
    }

    /// <summary>
    /// Trägt die Position eine andere Rechnung (<see cref="RentAccountLine.LastInvoiceId"/>), hat diese die Zeit
    /// verrechnet; Perioden einer fremden Rechnung lassen sie stehen. Die Reihenfolge zweier Stornos derselben Position
    /// prüft <c>StStornoReihenfolgeTests</c> (Nachprüfung ST, offen 1).
    /// </summary>
    [Fact]
    public async Task Gegenprobe_Perioden_einer_fremden_Rechnung_lassen_die_Rechnung_der_Position_stehen()
    {
        var line = TwoPeriodLine();
        var offered = await OfferAsync();
        var invoice = Guid.NewGuid();
        await ConfirmAsync(invoice, offered);

        await ReleaseAsync(Guid.NewGuid(), offered);

        line.LastInvoicedThrough.Should().Be(PeriodEnd);
        line.LastInvoiceId.Should().Be(invoice);
    }

    // ---- Eingaben ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Freigabe_verlangt_Anmeldung_und_Rechnung_und_uebergeht_Unbekanntes()
    {
        var anonymous = new ReleaseRentInvoicedHandler(new RentTestLines(_database), RentTestUsers.Anonymous(), NullLogger<ReleaseRentInvoicedHandler>.Instance);
        (await anonymous.Handle(new ReleaseRentInvoiced(Guid.NewGuid(), []), CancellationToken.None)).Errors.Single().Should().BeOfType<UnauthorizedError>();
        (await ReleaseInputsAsync(Guid.NewGuid(), [])).Value.Should().Be(new RentReleaseResultDto(0, 0));
        (await ReleaseInputsAsync(Guid.Empty, [])).Errors.Single().Should().BeOfType<ValidationError>();

        var line = TwoPeriodLine();
        var offered = await OfferAsync();
        var invoice = Guid.NewGuid();
        await ConfirmAsync(invoice, offered);

        var result = await Handler().Handle(
            new ReleaseRentInvoiced(
                invoice,
                [
                    new RentReleasedPeriodInput(Guid.NewGuid(), new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)),
                    new RentReleasedPeriodInput(line.Id.Value, PeriodEnd, new DateOnly(2026, 11, 1)),
                    new RentReleasedPeriodInput(line.Id.Value, default, PeriodEnd),
                    new RentReleasedPeriodInput(Guid.Empty, new DateOnly(2026, 11, 1), PeriodEnd),
                ]),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        line.LastInvoicedThrough.Should().Be(PeriodEnd, "verkehrte oder leere Perioden zählen nicht");
        line.LastInvoiceId.Should().Be(invoice);
    }

    [Fact]
    public async Task Freigabe_liest_die_Positionen_in_Teilen_zu_200()
    {
        var lines = new RentTestLines(_database);
        var handler = new ReleaseRentInvoicedHandler(lines, _user, NullLogger<ReleaseRentInvoicedHandler>.Instance);

        var result = await handler.Handle(
            new ReleaseRentInvoiced(
                Guid.NewGuid(),
                [.. Enumerable.Range(0, 201).Select(_ => new RentReleasedPeriodInput(Guid.NewGuid(), new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)))]),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        lines.ListCalls.Should().Be(2);
    }

    // ---- Hilfen -----------------------------------------------------------------------------------------------------

    private async Task<IReadOnlyList<RentPeriodDto>> OfferAsync()
    {
        var result = await new ListOpenRentPeriodsHandler(new RentTestReadStore(_database), _orders, _invoiced, _user, _clock)
            .Handle(new ListOpenRentPeriods(_dossierId, null, PeriodEnd), CancellationToken.None);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    private Task<Result> ConfirmAsync(Guid invoiceId, IEnumerable<RentPeriodDto> periods) =>
        new ConfirmRentInvoicedHandler(new RentTestLines(_database), _user, _clock, NullLogger<ConfirmRentInvoicedHandler>.Instance)
            .Handle(
                new ConfirmRentInvoiced(
                    invoiceId,
                    [.. periods.Select(period => new RentInvoicedPeriodInput(period.RentAccountLineId, period.Quantity, period.Period, period.DateFrom, period.DateTo, period.IsFinalInvoice))]),
                CancellationToken.None);

    private Task<Result<RentReleaseResultDto>> ReleaseAsync(Guid invoiceId, IEnumerable<RentPeriodDto> periods) =>
        ReleaseInputsAsync(invoiceId, [.. periods.Select(period => new RentReleasedPeriodInput(period.RentAccountLineId, period.DateFrom, period.DateTo))]);

    private Task<Result<RentReleaseResultDto>> ReleaseInputsAsync(Guid invoiceId, IReadOnlyList<RentReleasedPeriodInput> periods) =>
        Handler().Handle(new ReleaseRentInvoiced(invoiceId, periods), CancellationToken.None);

    private ReleaseRentInvoicedHandler Handler() =>
        new(new RentTestLines(_database), _user, NullLogger<ReleaseRentInvoicedHandler>.Instance);

    /// <summary>
    /// Lieferung 2 am 07.09., Rücknahme 1 am 10.10.: Das Angebot bis 30.11. hat mehrere Perioden (die Menge wechselt),
    /// wie eine Rechnung über mehrere Perioden (R-36).
    /// </summary>
    private RentAccountLine TwoPeriodLine()
    {
        var line = RentTestData.Line(_database, _account, _task, _rentItem, 2m, new DateOnly(2026, 9, 7));
        line.Return(RentJournalEntryId.New(), 1m, new DateOnly(2026, 10, 10), "Rücknahme", RentEntrySource.Manual, null, _clock.UtcNow);
        return line;
    }

    /// <summary>Eine freie Periode einer übernommenen verbuchten Rechnung (Kennzeichen gesetzt, Nachprüfung ST, offen 3).</summary>
    private static RentReleasedPeriodInput Released(RentAccountLine line, DateOnly from, DateOnly to) => new(line.Id.Value, from, to, IsLegacyBooked: true);

    /// <summary>Eine übernommene Position mit «fakturiert bis» des Altsystems, ohne Journal (wie nach «rent-accounts»).</summary>
    private RentAccountLine Legacy(DateOnly billedThrough, bool isClosed)
    {
        var line = RentAccountLine.ImportLegacy(new RentAccountLineLegacyData
        {
            LegacyId = 81_001,
            AccountId = _account.Id,
            Reference = RentTestData.Reference(_task, Guid.NewGuid()),
            Item = new RentItemSnapshot(_rentItem.Id, _rentItem.GroupTypeNumber, _rentItem.IsWarehouseRent, _rentItem.HasSerialNumbers),
            EnteredAt = new DateTimeOffset(2026, 10, 5, 9, 0, 0, TimeSpan.FromHours(2)),
            IsClosed = isClosed,
            LegacyBilledThrough = billedThrough,
        });
        _database.Lines.Add(line);
        return line;
    }
}
