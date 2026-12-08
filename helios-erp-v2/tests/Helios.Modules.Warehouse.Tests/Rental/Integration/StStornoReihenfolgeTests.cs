using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Integration;

/// <summary>
/// Paket ST, Nachprüfung offen 1 und 3 (Reg. C-092): Werden zwei Rechnungen derselben Mietkonto-Position storniert,
/// hängt «fakturiert bis» nicht von der Reihenfolge ab. Die Freigabe trägt alle freien Perioden der Position mit ihrer
/// stornierten Rechnung (<see cref="RentReleasedPeriodInput.InvoiceId"/>); <c>LegacyBilledThrough</c> geht nur über
/// Perioden einer übernommenen verbuchten Rechnung zurück (<see cref="RentReleasedPeriodInput.IsLegacyBooked"/>), und
/// was danach noch vor «fakturiert bis» liegt, zählt das Ergebnis (Warnung an der Gutschrift). Alle Werte sind erfunden.
/// </summary>
public sealed class StStornoReihenfolgeTests
{
    private static readonly DateOnly PeriodEnd = new(2026, 11, 30);
    private static readonly DateOnly August31 = new(2026, 8, 31);
    private static readonly DateOnly September1 = new(2026, 9, 1);
    private static readonly DateOnly September30 = new(2026, 9, 30);
    private static readonly DateOnly October1 = new(2026, 10, 1);
    private static readonly DateOnly October15 = new(2026, 10, 15);
    private static readonly DateOnly October31 = new(2026, 10, 31);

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
    private readonly Guid _older = Guid.NewGuid();
    private readonly Guid _newer = Guid.NewGuid();

    public StStornoReihenfolgeTests()
    {
        _task = RentTestData.TaskRef(_orderId, _customerId, _dossierId);
        _orders.Tasks[_task.TaskId] = _task;
        _orders.OrdersOfDossier[_dossierId] = [_orderId];
        _rentItem = _items.Add(RentLineRules.RentGroupType);
        _account = _database.Account(_customerId);
        _invoiced.IsAvailable.Returns(false);
    }

    // ---- Zwei Rechnungen des Nachbaus, beide storniert ----------------------------------------------------------------

    [Fact]
    public async Task Neuere_zuerst_storniert_dann_die_aeltere_alles_wieder_im_Angebot()
    {
        var (line, offered, older, newer) = await TwoInvoicesAsync();

        var first = await ReleaseAsync(_newer, Free(_newer, newer));
        line.LastInvoicedThrough.Should().Be(older[^1].DateTo);
        line.LastInvoiceId.Should().BeNull();
        first.Value.Should().Be(new RentReleaseResultDto(1, 0));

        var second = await ReleaseAsync(_older, [.. Free(_older, older), .. Free(_newer, newer)]);

        second.Value.Should().Be(new RentReleaseResultDto(1, 0));
        line.LastInvoicedThrough.Should().Be(offered[0].DateFrom.AddDays(-1));
        (await OfferAsync()).Should().Equal(offered);
    }

    [Fact]
    public async Task Aeltere_zuerst_storniert_dann_die_neuere_alles_wieder_im_Angebot()
    {
        var (line, offered, older, newer) = await TwoInvoicesAsync();

        var first = await ReleaseAsync(_older, Free(_older, older));

        first.Value.Should().Be(new RentReleaseResultDto(0, older.Count), "die neuere Rechnung hält «fakturiert bis»; die Lücke meldet eine Warnung");
        line.LastInvoicedThrough.Should().Be(PeriodEnd);
        line.LastInvoiceId.Should().Be(_newer);

        var second = await ReleaseAsync(_newer, [.. Free(_older, older), .. Free(_newer, newer)]);

        second.Value.Should().Be(new RentReleaseResultDto(1, 0));
        line.LastInvoicedThrough.Should().Be(offered[0].DateFrom.AddDays(-1), "bisher blieb es hier auf dem Ende der älteren stehen");
        line.LastInvoiceId.Should().BeNull();
        (await OfferAsync()).Should().Equal(offered);
    }

    [Fact]
    public async Task Gegenprobe_nur_die_eigenen_Perioden_der_neueren_blieben_auf_der_aelteren_stehen()
    {
        var (line, _, older, newer) = await TwoInvoicesAsync();
        await ReleaseAsync(_older, Free(_older, older));

        await ReleaseAsync(_newer, Free(_newer, newer));

        line.LastInvoicedThrough.Should().Be(older[^1].DateTo, "darum trägt die Freigabe alle freien Perioden der Position");
    }

    [Fact]
    public async Task Zwei_Teil_Gutschriften_derselben_Rechnung_in_beiden_Reihenfolgen()
    {
        foreach (var lastFirst in new[] { false, true })
        {
            var test = new StStornoReihenfolgeTests();
            var line = test.TwoPeriodLine();
            var offered = await test.OfferAsync();
            offered.Should().HaveCountGreaterThan(1);
            var invoice = Guid.NewGuid();
            await test.ConfirmAsync(invoice, offered);
            var front = Free(invoice, offered.Take(offered.Count - 1));
            var back = Free(invoice, [offered[^1]]);

            await test.ReleaseAsync(invoice, lastFirst ? back : front);
            await test.ReleaseAsync(invoice, [.. front, .. back]);

            line.LastInvoicedThrough.Should().Be(offered[0].DateFrom.AddDays(-1), lastFirst ? "letzte zuerst" : "erste zuerst");
            (await test.OfferAsync()).Should().Equal(offered);
        }
    }

    [Fact]
    public async Task Abschlussrechnung_der_neueren_wird_auch_nach_der_aelteren_wieder_offen()
    {
        var line = TwoPeriodLine();
        line.Return(RentJournalEntryId.New(), 1m, new DateOnly(2026, 11, 20), "Rücknahme", RentEntrySource.Manual, null, _clock.UtcNow);
        var offered = await OfferAsync();
        offered.Should().HaveCountGreaterThan(1);
        offered[^1].IsFinalInvoice.Should().BeTrue();
        var older = offered.Take(offered.Count - 1).ToList();
        IReadOnlyList<RentPeriodDto> newer = [offered[^1]];
        await ConfirmAsync(_older, older);
        await ConfirmAsync(_newer, newer);
        line.ClosedByInvoiceId.Should().Be(_newer);

        await ReleaseAsync(_older, Free(_older, older));
        line.IsClosed.Should().BeTrue("die Abschlussrechnung ist noch verrechnet");

        await ReleaseAsync(_newer, [.. Free(_older, older), .. Free(_newer, newer)]);

        line.IsClosed.Should().BeFalse();
        line.ClosedByInvoiceId.Should().BeNull();
        (await OfferAsync()).Should().Equal(offered);
    }

    [Fact]
    public async Task Eine_inzwischen_neu_verrechnete_Periode_bleibt_stehen()
    {
        var (line, _, older, newer) = await TwoInvoicesAsync();
        await ReleaseAsync(_newer, Free(_newer, newer));
        var rebilled = Guid.NewGuid();
        await ConfirmAsync(rebilled, newer);
        line.LastInvoiceId.Should().Be(rebilled);

        var result = await ReleaseAsync(_older, [.. Free(_older, older), .. Free(_newer, newer)]);

        result.Value.Should().Be(new RentReleaseResultDto(0, older.Count));
        line.LastInvoicedThrough.Should().Be(PeriodEnd, "die Rechnung schickt neu verrechnete Perioden nicht mit; das Mietkonto prüft zudem die Rechnung der Position");
        line.LastInvoiceId.Should().Be(rebilled);
    }

    // ---- Übernommene verbuchte Rechnungen (LegacyBilledThrough) -------------------------------------------------------

    [Fact]
    public async Task Zwei_uebernommene_Rechnungen_in_beiden_Reihenfolgen()
    {
        var september = Guid.NewGuid();
        var october = Guid.NewGuid();
        foreach (var olderFirst in new[] { true, false })
        {
            var test = new StStornoReihenfolgeTests();
            var line = test.Legacy(October31);
            var sep = LegacyPeriod(line, September1, September30, september);
            var oct = LegacyPeriod(line, October1, October31, october);

            var first = await test.ReleaseAsync(olderFirst ? september : october, [olderFirst ? sep : oct]);
            first.Value.StillBilledCount.Should().Be(olderFirst ? 1 : 0);
            line.LegacyBilledThrough.Should().Be(olderFirst ? October31 : September30);

            await test.ReleaseAsync(olderFirst ? october : september, [sep, oct]);

            line.LegacyBilledThrough.Should().Be(August31, olderFirst ? "ältere zuerst" : "neuere zuerst");
        }
    }

    [Fact]
    public async Task Perioden_des_Nachbaus_setzen_LegacyBilledThrough_nicht_zurueck()
    {
        var line = Legacy(October31);

        var result = await ReleaseAsync(Guid.NewGuid(), [new RentReleasedPeriodInput(line.Id.Value, October1, October31)]);

        line.LegacyBilledThrough.Should().Be(October31, "die verbuchte Altzeit trägt nur eine übernommene Rechnung; sonst würde sie erneut angeboten");
        result.Value.Should().Be(new RentReleaseResultDto(0, 1));
    }

    [Fact]
    public async Task Abweichendes_bis_der_Uebernahme_aendert_nichts_und_meldet_es()
    {
        var line = Legacy(October31);
        var invoice = Guid.NewGuid();

        var result = await ReleaseAsync(invoice, [LegacyPeriod(line, October1, October15, invoice)]);

        line.LegacyBilledThrough.Should().Be(October31, "z. B. von der Übernahme aufs Zellende gesetzt");
        result.Value.Should().Be(new RentReleaseResultDto(0, 1), "die Gutschrift erhält eine Warnung");
    }

    [Fact]
    public async Task Gezaehlt_werden_nur_die_Perioden_der_eben_stornierten_Rechnung()
    {
        var line = Legacy(October31);
        var other = Guid.NewGuid();
        var invoice = Guid.NewGuid();

        var result = await ReleaseAsync(invoice, [LegacyPeriod(line, September1, September30, other), LegacyPeriod(line, October1, October15, invoice)]);

        result.Value.StillBilledCount.Should().Be(1);
    }

    // ---- Hilfen -----------------------------------------------------------------------------------------------------

    /// <summary>Zwei Rechnungen derselben Position: die ältere bis zur vorletzten Periode, die neuere die letzte.</summary>
    private async Task<(RentAccountLine Line, IReadOnlyList<RentPeriodDto> Offered, IReadOnlyList<RentPeriodDto> Older, IReadOnlyList<RentPeriodDto> Newer)> TwoInvoicesAsync()
    {
        var line = TwoPeriodLine();
        var offered = await OfferAsync();
        offered.Should().HaveCountGreaterThan(1);
        IReadOnlyList<RentPeriodDto> older = [.. offered.Take(offered.Count - 1)];
        IReadOnlyList<RentPeriodDto> newer = [offered[^1]];
        (await ConfirmAsync(_older, older)).IsSuccess.Should().BeTrue();
        (await ConfirmAsync(_newer, newer)).IsSuccess.Should().BeTrue();
        line.LastInvoicedThrough.Should().Be(PeriodEnd);
        line.LastInvoiceId.Should().Be(_newer);
        return (line, offered, older, newer);
    }

    private static IReadOnlyList<RentReleasedPeriodInput> Free(Guid invoiceId, IEnumerable<RentPeriodDto> periods) =>
        [.. periods.Select(period => new RentReleasedPeriodInput(period.RentAccountLineId, period.DateFrom, period.DateTo, invoiceId))];

    private static RentReleasedPeriodInput LegacyPeriod(RentAccountLine line, DateOnly from, DateOnly to, Guid invoiceId) =>
        new(line.Id.Value, from, to, invoiceId, IsLegacyBooked: true);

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

    private Task<Result<RentReleaseResultDto>> ReleaseAsync(Guid invoiceId, IReadOnlyList<RentReleasedPeriodInput> periods) =>
        new ReleaseRentInvoicedHandler(new RentTestLines(_database), _user, NullLogger<ReleaseRentInvoicedHandler>.Instance)
            .Handle(new ReleaseRentInvoiced(invoiceId, periods), CancellationToken.None);

    /// <summary>Lieferung 2 am 07.09., Rücknahme 1 am 10.10.: mehrere Perioden bis 30.11. (wie in <c>StStornoFreigabeTests</c>).</summary>
    private RentAccountLine TwoPeriodLine()
    {
        var line = RentTestData.Line(_database, _account, _task, _rentItem, 2m, new DateOnly(2026, 9, 7));
        line.Return(RentJournalEntryId.New(), 1m, new DateOnly(2026, 10, 10), "Rücknahme", RentEntrySource.Manual, null, _clock.UtcNow);
        return line;
    }

    /// <summary>Eine übernommene offene Position mit «fakturiert bis» des Altsystems (wie nach «rent-accounts»).</summary>
    private RentAccountLine Legacy(DateOnly billedThrough)
    {
        var line = RentAccountLine.ImportLegacy(new RentAccountLineLegacyData
        {
            LegacyId = 81_101,
            AccountId = _account.Id,
            Reference = RentTestData.Reference(_task, Guid.NewGuid()),
            Item = new RentItemSnapshot(_rentItem.Id, _rentItem.GroupTypeNumber, _rentItem.IsWarehouseRent, _rentItem.HasSerialNumbers),
            EnteredAt = new DateTimeOffset(2026, 8, 3, 9, 0, 0, TimeSpan.FromHours(2)),
            IsClosed = false,
            LegacyBilledThrough = billedThrough,
        });
        _database.Lines.Add(line);
        return line;
    }
}
