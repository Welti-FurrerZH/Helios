using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Rental;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Domain;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Rental;

/// <summary>
/// «Fakturiert bis» je Position des Mietkontos (Entwurf Mietkonto VM-4): spätestes «bis» auf nicht
/// gelöschten Rechnungen der Art «Rechnung», aus den Zeilen der Sperre (<see cref="IInvoiceSaveGuard"/>).
/// Perioden, die eine definitive Storno-Gutschrift freigegeben hat, liefert die Sperre nicht mehr (Reg. C-092);
/// diese Regel prüfen die StStorno-Tests und <c>InvoiceSaveGuardDatabaseTests</c>, hier steht eine Attrappe.
/// </summary>
public sealed class ListRentLineBillingsTests
{
    private static readonly Guid LineA = Guid.Parse("0193a5c0-0000-7000-8000-0000000000a1");
    private static readonly Guid LineB = Guid.Parse("0193a5c0-0000-7000-8000-0000000000b1");
    private static readonly Guid LineC = Guid.Parse("0193a5c0-0000-7000-8000-0000000000c1");

    private readonly FakeBilledPeriods _periods = new();
    private readonly FakeRepository _repository = new();

    private ListRentLineBillingsHandler Handler(bool signedIn = true) =>
        new(_periods, _repository, new FakeUser(Guid.NewGuid()) { IsAuthenticated = signedIn });

    [Fact]
    public async Task Spaetestes_bis_je_Position_mit_Rechnung_und_Abschluss()
    {
        var may = Final(100, (LineA, new DateOnly(2026, 5, 31), false));
        var june = Final(101, (LineA, new DateOnly(2026, 6, 30), true));
        var draft = Store(Draft((LineB, new DateOnly(2026, 7, 31), false)));

        var result = await Handler().Handle(new ListRentLineBillings([LineC, LineB, LineA]), default);

        result.Value.Should().Equal(
            new RentLineBillingDto(LineB, new DateOnly(2026, 7, 31), draft.Id.Value, false),
            new RentLineBillingDto(LineA, new DateOnly(2026, 6, 30), june.Id.Value, true));
        _periods.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo([LineC, LineB, LineA]);
        may.IsFinal.Should().BeTrue();
    }

    [Fact]
    public async Task Fakturiert_bis_folgt_den_Zeilen_der_Sperre_auch_neben_einer_Gutschrift()
    {
        // «Fakturiert bis» nimmt genau die Zeilen der Sperre, wie Serie und Speichern (R-86); sonst böte das
        // Mietkonto eine Periode an, die beide ablehnen. Welche Perioden eine Storno-Gutschrift freigibt
        // (Reg. C-092), entscheidet die Sperre; die Attrappe hier liefert alle Zeilen weiter.
        Final(100, (LineA, new DateOnly(2026, 5, 31), false));
        var june = Final(101, (LineA, new DateOnly(2026, 6, 30), true));
        CreditNote(june, final: true);
        var july = Final(102, (LineB, new DateOnly(2026, 7, 31), false));
        CreditNote(july, final: false);

        var result = await Handler().Handle(new ListRentLineBillings([LineA, LineB]), default);

        result.Value.Should().Equal(
            new RentLineBillingDto(LineA, new DateOnly(2026, 6, 30), june.Id.Value, true),
            new RentLineBillingDto(LineB, new DateOnly(2026, 7, 31), july.Id.Value, false));
    }

    [Fact]
    public async Task Ohne_Perioden_oder_Ids_ist_das_Ergebnis_leer()
    {
        var none = await Handler().Handle(new ListRentLineBillings([LineA]), default);
        var empty = await Handler().Handle(new ListRentLineBillings([Guid.Empty]), default);

        none.Value.Should().BeEmpty();
        empty.Value.Should().BeEmpty();
        _periods.Calls.Should().ContainSingle("ohne gültige Id wird nicht gelesen");
    }

    [Fact]
    public async Task Ohne_Anmeldung_oder_mit_mehr_als_200_Ids_abgelehnt()
    {
        var anonymous = await Handler(signedIn: false).Handle(new ListRentLineBillings([LineA]), default);
        var tooMany = await Handler().Handle(new ListRentLineBillings([.. Enumerable.Range(0, 201).Select(_ => Guid.NewGuid())]), default);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        tooMany.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
        _periods.Calls.Should().BeEmpty();
    }

    [Fact]
    public void Bei_gleichem_bis_gilt_die_definitive_Rechnung_vor_dem_Entwurf_dann_die_hoehere_Nummer()
    {
        var to = new DateOnly(2026, 6, 30);
        var draft = new BilledRentPeriodRow(Guid.NewGuid(), null, LineA, new DateOnly(2026, 6, 1), to);
        var older = new BilledRentPeriodRow(Guid.NewGuid(), 100, LineA, new DateOnly(2026, 6, 1), to);
        var newer = new BilledRentPeriodRow(Guid.NewGuid(), 101, LineA, new DateOnly(2026, 6, 1), to);
        var earlier = new BilledRentPeriodRow(Guid.NewGuid(), 102, LineA, new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31));

        RentLineBillingRules.Latest([draft, older, newer, earlier]).Should().ContainSingle().Which.Should().Be(newer);
        RentLineBillingRules.Latest([draft, earlier]).Should().ContainSingle().Which.Should().Be(draft);
    }

    // ---- Hilfen ----------------------------------------------------------------------------------

    private static InvoiceDocument Draft(params (Guid Line, DateOnly To, bool IsFinal)[] periods)
    {
        var line = InvoiceTestData.Line(kind: PriceLineKind.Rent) with
        {
            Periods =
            [
                .. periods.Select(period => new InvoiceLinePeriodData
                {
                    ItemId = InvoiceTestData.ItemId,
                    RentAccountLineId = period.Line,
                    Period = 1m,
                    Quantity = 1m,
                    DateFrom = new DateOnly(period.To.Year, period.To.Month, 1),
                    DateTo = period.To,
                    IsFinalInvoice = period.IsFinal,
                }),
            ],
        };
        return InvoiceTestData.Draft(line);
    }

    private InvoiceDocument Final(long number, params (Guid Line, DateOnly To, bool IsFinal)[] periods) =>
        Store(InvoiceTestData.FinalizeDraft(Draft(periods), number));

    /// <summary>Wie die Datenbank: Rechnung im Speicher, Perioden im Index (nur Rechnungen der Art «Rechnung»).</summary>
    private InvoiceDocument Store(InvoiceDocument invoice)
    {
        _repository.Stored[invoice.Id] = invoice;
        if (invoice.Kind == InvoiceKind.Invoice)
        {
            _periods.Rows.AddRange(invoice.Lines
                .SelectMany(line => line.Periods)
                .Where(period => period.RentAccountLineId is not null)
                .Select(period => new BilledRentPeriodRow(invoice.Id.Value, invoice.Number, period.RentAccountLineId!.Value, period.DateFrom, period.DateTo)));
        }

        return invoice;
    }

    private void CreditNote(InvoiceDocument source, bool final)
    {
        var header = InvoiceTestData.Header(InvoiceKind.CreditNote) with { SourceInvoiceId = source.Id.Value };
        var creditNote = InvoiceTestData.Draft(header, InvoiceTestData.Line(origin: InvoiceLineOrigin.Copy, orderPositionId: Guid.NewGuid()));
        if (final)
        {
            var amounts = InvoiceAmounts.Calculate(creditNote.ToAmountsInput(true), InvoiceTestData.Options);
            creditNote.Finalize(
                900,
                InvoiceTestData.Today,
                PaymentReferenceType.None,
                string.Empty,
                InvoiceTestData.Debtor(),
                InvoiceTestData.Payment(string.Empty),
                amounts,
                InvoiceTestData.ClerkId,
                InvoiceTestData.Now,
                true);
        }

        Store(creditNote);
    }

    /// <summary>Perioden im Index der Mietkonto-Position, wie <c>InvoiceSaveGuard</c> sie liest.</summary>
    private sealed class FakeBilledPeriods : IInvoiceSaveGuard
    {
        public List<BilledRentPeriodRow> Rows { get; } = [];

        public List<IReadOnlyCollection<Guid>> Calls { get; } = [];

        public Task LockOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<BilledRentPeriodRow>> ListBilledRentPeriodsAsync(IReadOnlyCollection<Guid> rentAccountLineIds, Guid exceptInvoiceId, CancellationToken ct)
        {
            Calls.Add(rentAccountLineIds);
            return Task.FromResult<IReadOnlyList<BilledRentPeriodRow>>([.. Rows.Where(row => rentAccountLineIds.Contains(row.RentAccountLineId) && row.InvoiceId != exceptInvoiceId)]);
        }
    }
}
