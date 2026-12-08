#if HELIOS_INVOICE_INFRASTRUCTURE
using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Rental;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Modules.Invoice.Tests.Persistence;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Invoice.Tests.Rental;

/// <summary>
/// Paket ST, Nachbesserung nach der Nachprüfung (Reg. C-092): (1) Die Freigabe an das Mietkonto trägt je Position alle
/// Perioden, die definitive Storno-Gutschriften freigegeben haben und die keine andere Rechnung wieder hält, je mit ihrer
/// Rechnung; so hängt «fakturiert bis» nicht von der Reihenfolge der Stornos ab. (2) Eine Kulanz- oder Preisgutschrift
/// (geänderte Menge, geänderter Preis oder Rabatt) gibt nichts frei. (3) Das Kennzeichen «übernommene verbuchte Rechnung»
/// geht mit; liegt danach eine freie Periode noch vor «fakturiert bis», erhält die Gutschrift eine Warnung. Alle Werte
/// sind erfunden.
/// </summary>
public sealed class StStornoNachbesserungTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Guid Tenant = Guid.Parse("7e000000-0000-0000-0000-0000000000d3");
    private static readonly DateOnly September1 = new(2026, 9, 1);
    private static readonly DateOnly September30 = new(2026, 9, 30);
    private static readonly DateOnly October1 = new(2026, 10, 1);
    private static readonly DateOnly October31 = new(2026, 10, 31);

    private readonly InvoiceWorld _world = new();
    private readonly StStornoGuard _guard;
    private readonly Guid _rentItem = Guid.NewGuid();
    private readonly Guid _rentLine = Guid.NewGuid();
    private int _legacyKey = 940_000;

    public StStornoNachbesserungTests()
    {
        _guard = new StStornoGuard(_world.Repository);
        _world.Rent.IsAvailable = true;
        _world.Items.Items.Add(new InvoiceItem(_rentItem, "5001", "Miete Gerüst", 1, PriceLineKind.Rent, _world.AccountId, true, false, false, false, true));
    }

    // ---- Offen 1: Reihenfolge zweier Stornos derselben Position ------------------------------------------------------

    [Fact]
    public async Task Aeltere_zuerst_storniert_die_Freigabe_der_neueren_traegt_auch_die_freie_Periode_der_aelteren()
    {
        var september = await FinalizeNewAsync(RentLine(September1, September30));
        var october = await FinalizeNewAsync(RentLine(October1, October31));

        await CreditNoteAsync(september);
        await CreditNoteAsync(october);

        _world.Rent.Releases.Should().HaveCount(2);
        _world.Rent.Releases[0].Should().BeEquivalentTo((september.Id.Value, new[] { Freed(September1, September30, september) }));
        _world.Rent.Releases[1].InvoiceId.Should().Be(october.Id.Value);
        _world.Rent.Releases[1].Periods.Should().Equal(Freed(September1, September30, september), Freed(October1, October31, october));
        (await _guard.ListBilledRentPeriodsAsync([_rentLine], Guid.Empty, None)).Should().BeEmpty();
    }

    [Fact]
    public async Task Neuere_zuerst_storniert_die_Freigabe_der_aelteren_traegt_auch_die_freie_Periode_der_neueren()
    {
        var september = await FinalizeNewAsync(RentLine(September1, September30));
        var october = await FinalizeNewAsync(RentLine(October1, October31));

        await CreditNoteAsync(october);
        await CreditNoteAsync(september);

        _world.Rent.Releases[0].Periods.Should().Equal(Freed(October1, October31, october));
        _world.Rent.Releases[1].Should().BeEquivalentTo(
            (september.Id.Value, new[] { Freed(September1, September30, september), Freed(October1, October31, october) }),
            options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task Eine_inzwischen_neu_verrechnete_Periode_fehlt_in_der_Freigabe()
    {
        var september = await FinalizeNewAsync(RentLine(September1, September30));
        var october = await FinalizeNewAsync(RentLine(October1, October31));
        await CreditNoteAsync(september);
        var rebilled = await FinalizeNewAsync(RentLine(September1, September30));

        await CreditNoteAsync(october);

        _world.Rent.Releases[^1].Periods.Should().Equal(
            [Freed(October1, October31, october)],
            "der September steht wieder auf einer Rechnung; das Mietkonto darf nicht über ihn zurückgehen");
        (await _guard.ListBilledRentPeriodsAsync([_rentLine], Guid.Empty, None)).Should().ContainSingle().Which.InvoiceId.Should().Be(rebilled.Id.Value);
    }

    [Fact]
    public async Task Abgleich_traegt_ebenso_alle_freien_Perioden_der_Position()
    {
        var september = await FinalizeNewAsync(RentLine(September1, September30));
        var october = await FinalizeNewAsync(RentLine(October1, October31));
        await CreditNoteAsync(september);
        await CreditNoteAsync(october);
        _world.Rent.Releases.Clear();
        _world.Rent.Confirmations.Clear();
        _world.User.Granted.Add(InvoicePermissions.Administrator);

        var result = await new ReconcileInvoiceLinksHandler(_world.Repository, _world.ReadStore, _world.Orders, _world.Rent, _world.User, _world.Clock, saveGuard: _guard)
            .Handle(new ReconcileInvoiceLinks(), None);

        result.IsSuccess.Should().BeTrue(Messages(result));
        _world.Rent.Releases.Should().HaveCount(2).And.OnlyContain(release => release.Periods.Count == 2);
        _world.Rent.Releases.Select(release => release.InvoiceId).Should().BeEquivalentTo([september.Id.Value, october.Id.Value]);
        _world.Rent.Confirmations.Should().BeEmpty("beide Perioden sind frei");
    }

    // ---- Offen 2: Kulanz- oder Preisgutschrift ----------------------------------------------------------------------

    [Theory]
    [InlineData("Preis")]
    [InlineData("Menge")]
    [InlineData("Positionsrabatt")]
    [InlineData("Gesamtrabatt")]
    public async Task Kulanzgutschrift_mit_geaenderten_Betraegen_gibt_nichts_frei(string change)
    {
        var source = await FinalizeNewAsync(RentLine(October1, October31));

        var (credit, finalized) = await CreditNoteAsync(source, change);

        finalized.Warnings.Should().BeEmpty();
        credit.Status.Should().Be(InvoiceStatus.Final);
        credit.Lines.SelectMany(line => line.Periods).Should().ContainSingle("die Abschrift trägt die Periode weiter");
        _world.Rent.Releases.Should().BeEmpty("kein Storno: die Periode bleibt verrechnet");
        InvoiceLinks.CreditedRentPeriods(credit, source).Should().BeEmpty();
        (await _guard.ListBilledRentPeriodsAsync([_rentLine], Guid.Empty, None)).Should().ContainSingle().Which.InvoiceId.Should().Be(source.Id.Value);
        (await _guard.ListReleasedRentPeriodsAsync([_rentLine], None)).Should().BeEmpty();
        InvoiceCredits.HeldRentPeriods([.. _world.Repository.Stored.Values])
            .Should().Equal([new RentPeriodKey(_rentLine, October1, October31)], "die Serie schlägt die Periode nicht erneut vor");
        RuleOf(await Writer().SaveAsync(Request(RentLine(October1, October31)), None)).Should().Be(InvoiceLinks.RentPeriodBilledRule);
        (await BillingsAsync()).Should().Equal(new RentLineBillingDto(_rentLine, October31, source.Id.Value, false));
    }

    [Fact]
    public async Task Gegenprobe_nur_der_Text_geaendert_bleibt_ein_Storno()
    {
        var source = await FinalizeNewAsync(RentLine(October1, October31));

        await CreditNoteAsync(source, "Text");

        _world.Rent.Releases.Should().ContainSingle().Which.Periods.Should().Equal(Freed(October1, October31, source));
        (await _guard.ListBilledRentPeriodsAsync([_rentLine], Guid.Empty, None)).Should().BeEmpty();
    }

    [Fact]
    public async Task Wiederholung_der_Rechnung_meldet_nach_einer_Kulanzgutschrift_weiter_als_fakturiert()
    {
        var source = await FinalizeNewAsync(RentLine(October1, October31));
        var (credit, _) = await CreditNoteAsync(source, "Preis");
        _world.ReadStore.Summaries.Add(FakeReadStore.Summary(credit.Id.Value, _world.DossierId, InvoiceStatus.Final, credit.Number) with { Kind = InvoiceKind.CreditNote });
        _world.Rent.Confirmations.Clear();

        var repeated = await Finalizer().FinalizeAsync(source.Id.Value, null, None);

        repeated.IsSuccess.Should().BeTrue(Messages(repeated));
        _world.Rent.Confirmations.Should().ContainSingle().Which.Periods.Should().ContainSingle().Which.DateTo.Should().Be(October31);
    }

    // ---- Offen 3: übernommene Rechnungen und Warnung -----------------------------------------------------------------

    [Fact]
    public async Task Eine_uebernommene_Gutschrift_gibt_nichts_frei()
    {
        var source = Legacy(Stored(await SaveAsync(RentLine(September1, September30))), InvoiceStatus.Final);
        var proposal = await ProposalAsync(source);
        var draft = await Writer().SaveAsync(new InvoiceDraftRequest(null, null, proposal.Header, proposal.Lines, []), None);
        draft.IsSuccess.Should().BeTrue(Messages(draft));
        var credit = Legacy(Stored(draft.Value.Id), InvoiceStatus.Final);

        credit.SourceInvoiceId.Should().Be(source.Id.Value);
        InvoiceLinks.FreesRentPeriods(credit).Should().BeFalse("wie im Original: übernommene Gutschriften geben nichts frei");
        InvoiceLinks.CreditedRentPeriods(credit, source).Should().BeEmpty();
        (await _guard.ListReleasedRentPeriodsAsync([_rentLine], None)).Should().BeEmpty();
        (await RentReleasePlan.ForAsync(_world.Repository, _guard, credit, None)).Should().BeEmpty();
    }

    [Fact]
    public async Task Die_Freigabe_einer_uebernommenen_Rechnung_traegt_das_Kennzeichen()
    {
        var source = Legacy(Stored(await SaveAsync(RentLine(September1, September30))), InvoiceStatus.Final);

        var (credit, _) = await CreditNoteAsync(source);

        _world.Rent.Releases.Should().ContainSingle().Which.Periods.Should().Equal(
            new ReleasedRentPeriod(_rentLine, September1, September30, source.Id.Value, IsLegacyBooked: true));
        (await _guard.ListReleasedRentPeriodsAsync([_rentLine], None))
            .Should().Equal(new ReleasedRentPeriodRow(source.Id.Value, _rentLine, September1, September30, IsLegacy: true));
        (await RentReleasePlan.ForAsync(_world.Repository, null, credit, None))
            .Should().Equal([new ReleasedRentPeriod(_rentLine, September1, September30, source.Id.Value, true)], "ohne Abfragen nur die eigenen Perioden");
    }

    [Fact]
    public async Task Ein_im_Nachbau_abgeschlossener_uebernommener_Entwurf_traegt_das_Kennzeichen_nicht()
    {
        // Ablauf der Nachprüfung: Der übernommene Entwurf überschneidet eine verbuchte Altperiode (DraftPeriodOverlapsBooked)
        // und wird im Nachbau abgeschlossen. Seine Stornierung darf LegacyBilledThrough nicht zurücksetzen.
        var draft = Legacy(Stored(await SaveAsync(RentLine(September1, September30))), InvoiceStatus.Draft);
        var finalized = await Finalizer().FinalizeAsync(draft.Id.Value, null, None);
        finalized.IsSuccess.Should().BeTrue(Messages(finalized));
        var source = _world.Repository.Stored[draft.Id];
        source.IsLegacy.Should().BeFalse("das Abschliessen im Nachbau löscht das Kennzeichen");

        await CreditNoteAsync(source);

        _world.Rent.Releases.Should().ContainSingle().Which.Periods.Should().Equal(
            new ReleasedRentPeriod(_rentLine, September1, September30, source.Id.Value, IsLegacyBooked: false));
    }

    [Fact]
    public async Task Liegt_eine_freie_Periode_noch_vor_fakturiert_bis_warnt_die_Gutschrift()
    {
        var source = await FinalizeNewAsync(RentLine(September1, September30));
        _world.Rent.ReleaseResult = Result.Ok(new RentReleaseOutcome(0, 1));

        var (credit, finalized) = await CreditNoteAsync(source);

        credit.Status.Should().Be(InvoiceStatus.Final);
        finalized.Warnings.Should().Equal(InvoiceFinalizer.RentReleaseGapWarning);
    }

    [Fact]
    public async Task Ohne_Mietkonto_keine_Freigabe_und_keine_Abfragen()
    {
        var source = await FinalizeNewAsync(RentLine(October1, October31));
        _world.Rent.IsAvailable = false;
        _guard.Events.Clear();

        var (_, finalized) = await CreditNoteAsync(source);

        finalized.Warnings.Should().BeEmpty();
        _world.Rent.Releases.Should().BeEmpty();
        _guard.Events.Should().NotContain("released");
    }

    // ---- Abfragen (SQL) ---------------------------------------------------------------------------------------------

    [Fact]
    public void Die_Abfrage_der_Freigabe_liest_ueber_den_Index_und_vergleicht_die_Abschrift()
    {
        using var context = InvoiceModelTests.CreateContext(Tenant);
        var guard = new InvoiceSaveGuard(context);

        var released = guard.ReleasedPeriodsQuery([Guid.NewGuid()]).ToQueryString();
        var billed = guard.BilledPeriodsQuery([Guid.NewGuid()], InvoiceDocumentId.New()).ToQueryString();

        released.Should().NotContain("NOT EXISTS").And.Contain("EXISTS").And.Contain("is_legacy");
        billed.Should().Contain("NOT EXISTS");
        foreach (var sql in new[] { released, billed })
        {
            CountOf(sql, "rent_account_line_id = ANY").Should().BeGreaterThanOrEqualTo(2, "auch die Unterabfrage liest über den Index der Mietkonto-Position");
            sql.Should().Contain("status = 45").And.Contain("is_legacy").And.Contain("source_invoice_id");
            sql.Should().Contain(".unit_price = ").And.Contain(".quantity = ").And.Contain(".factor = ").And.Contain(".discount4_percent = ");
            CountOf(sql, "tenant_id").Should().BeGreaterThanOrEqualTo(4, "Mandant in Abfrage und Unterabfragen");
            CountOf(sql, "is_deleted").Should().BeGreaterThanOrEqualTo(4);
        }
    }

    // ---- Hilfen -----------------------------------------------------------------------------------------------------

    private InvoiceDraftWriter Writer() =>
        new(
            _world.Repository,
            _world.Transaction,
            _world.Dossiers,
            _world.Finance,
            _world.Organisation,
            _world.Orders,
            _world.Composer,
            _world.User,
            _world.Clock,
            _world.Feedback,
            null,
            _guard);

    private InvoiceFinalizer Finalizer() =>
        new(
            _world.Repository,
            _world.Transaction,
            _world.Numbers,
            _world.Guard,
            _world.Dossiers,
            _world.Addresses,
            _world.Finance,
            _world.Organisation,
            _world.Orders,
            _world.Rent,
            _world.Composer,
            _world.Settings,
            _world.User,
            _world.Clock,
            NullLogger<InvoiceFinalizer>.Instance,
            _world.PdfArchive,
            _world.Feedback,
            _world.ReadStore,
            _guard);

    private InvoiceLineInput RentLine(DateOnly from, DateOnly to) =>
        _world.ManualLine(_rentItem, 10m, 2m, factor: 1m) with
        {
            Origin = InvoiceLineOrigin.RentAccount,
            DateFrom = from,
            DateTo = to,
            Periods = [new InvoiceLinePeriodInput(null, _world.OrderId, _rentItem, _rentLine, 1m, 10m, from, to, false)],
        };

    private InvoiceDraftRequest Request(params InvoiceLineInput[] lines) => new(null, null, _world.Header(), lines, []);

    private async Task<Guid> SaveAsync(params InvoiceLineInput[] lines)
    {
        var saved = await Writer().SaveAsync(Request(lines), None);
        saved.IsSuccess.Should().BeTrue(Messages(saved));
        return saved.Value.Id;
    }

    private InvoiceDocument Stored(Guid id) => _world.Repository.Stored[InvoiceDocumentId.From(id)];

    private async Task<InvoiceDocument> FinalizeNewAsync(params InvoiceLineInput[] lines)
    {
        var id = await SaveAsync(lines);
        var finalized = await Finalizer().FinalizeAsync(id, null, None);
        finalized.IsSuccess.Should().BeTrue(Messages(finalized));
        return Stored(id);
    }

    private async Task<InvoiceDto> ProposalAsync(InvoiceDocument source)
    {
        var proposal = await new GetCreditNoteProposalHandler(_world.Repository, _world.Composer, _world.Factory, _world.Settings, _world.User, _world.Clock)
            .Handle(new GetCreditNoteProposal(source.Id.Value), None);
        proposal.IsSuccess.Should().BeTrue(Messages(proposal));
        return proposal.Value;
    }

    /// <summary>Gutschrift über Vorschlag, Speichern und Abschliessen; wahlweise mit einer Änderung wie von Hand.</summary>
    private async Task<(InvoiceDocument Credit, InvoiceFinalizedDto Finalized)> CreditNoteAsync(InvoiceDocument source, string? change = null)
    {
        var proposal = await ProposalAsync(source);
        var header = change == "Gesamtrabatt" ? proposal.Header with { DiscountPercent = 5m } : proposal.Header;
        IReadOnlyList<InvoiceLineInput> lines =
        [
            .. proposal.Lines.Select(line => change switch
            {
                "Preis" => line with { UnitPrice = line.UnitPrice / 2m },
                "Menge" => line with { Quantity = line.Quantity - 1m },
                "Positionsrabatt" => line with { DiscountPercent = 10m },
                "Text" => line with { TextBlock = "Storno gemäss Absprache" },
                _ => (InvoiceLineInput)line,
            }),
        ];
        var saved = await Writer().SaveAsync(new InvoiceDraftRequest(null, null, header, lines, []), None);
        saved.IsSuccess.Should().BeTrue(Messages(saved));
        var finalized = await Finalizer().FinalizeAsync(saved.Value.Id, null, None);
        finalized.IsSuccess.Should().BeTrue(Messages(finalized));
        return (Stored(saved.Value.Id), finalized.Value);
    }

    /// <summary>Macht aus einem gespeicherten Entwurf eine übernommene Rechnung bzw. Gutschrift (wie nach «invoices»).</summary>
    private InvoiceDocument Legacy(InvoiceDocument stored, int status)
    {
        _legacyKey++;
        var legacy = InvoiceDocument.ImportLegacy(new InvoiceLegacyData
        {
            Id = InvoiceDocumentId.New(),
            LegacyId = _legacyKey,
            Number = status == InvoiceStatus.Final ? 270_000L + _legacyKey : null,
            Status = status,
            Header = stored.ToHeaderData(),
            NetAmount = stored.NetAmount,
            DiscountAmount = stored.DiscountAmount,
            VatAmount = stored.VatAmount,
            GrossAmount = stored.GrossAmount,
            NetAmountForeign = stored.NetAmountForeign,
            DiscountAmountForeign = stored.DiscountAmountForeign,
            VatAmountForeign = stored.VatAmountForeign,
            GrossAmountForeign = stored.GrossAmountForeign,
            RoundingDifference = stored.RoundingDifference,
            Lines = [.. stored.Lines.Select(LegacyLine)],
            VatTotals = [.. stored.VatTotals.Select(total => total.ToGroup())],
        });
        _world.Repository.Stored.Remove(stored.Id);
        _world.Repository.Stored[legacy.Id] = legacy;
        return legacy;
    }

    private InvoiceLegacyLineData LegacyLine(InvoiceLine line)
    {
        _legacyKey++;
        var amounts = line.ToAmounts();
        return new InvoiceLegacyLineData
        {
            Line = line.ToData(),
            LegacyId = _legacyKey,
            Home = amounts.Home,
            Foreign = amounts.Foreign,
            VatAmount = amounts.VatAmount,
            VatAmountForeign = amounts.VatAmountForeign,
            GrossAmount = amounts.GrossAmount,
            GrossAmountForeign = amounts.GrossAmountForeign,
        };
    }

    private async Task<IReadOnlyList<RentLineBillingDto>> BillingsAsync()
    {
        var result = await new ListRentLineBillingsHandler(_guard, _world.Repository, _world.User).Handle(new ListRentLineBillings([_rentLine]), None);
        result.IsSuccess.Should().BeTrue(Messages(result));
        return result.Value;
    }

    private ReleasedRentPeriod Freed(DateOnly from, DateOnly to, InvoiceDocument source) =>
        new(_rentLine, from, to, source.Id.Value, source.IsLegacy);

    private static int CountOf(string text, string part)
    {
        var count = 0;
        for (var index = text.IndexOf(part, StringComparison.Ordinal); index >= 0; index = text.IndexOf(part, index + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Count > 0 && result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;

    private static string Messages(IResultBase result) => string.Join("; ", result.Errors.Select(error => error.Message));
}

/// <summary>
/// Paket ST: Sperre im Speicher mit der Regel der Abfragen (<see cref="InvoiceSaveGuard.BilledPeriodsQuery"/>,
/// <see cref="InvoiceSaveGuard.ReleasedPeriodsQuery"/>): Rechnungen, die ihre Perioden halten
/// (<see cref="InvoiceSaveGuard.HoldsRentPeriods"/>), ohne die Perioden, die eine definitive, im Nachbau gebuchte
/// Storno-Gutschrift derselben Rechnung mit derselben Mietkonto-Position, demselben «von» und «bis» auf einer
/// unveränderten Abschrift (Menge, Faktor, Preis, Positionsrabatt, Gesamtrabatte) trägt. Eigene Umsetzung, nicht die
/// Hilfen der Anwendung, damit die Tests die Regel prüfen und nicht sich selbst.
/// </summary>
internal sealed class StStornoGuard(FakeRepository repository) : IInvoiceSaveGuard
{
    private static readonly Func<InvoiceDocument, bool> Holds = InvoiceSaveGuard.HoldsRentPeriods.Compile();

    public List<string> Events { get; } = [];

    public List<IReadOnlyCollection<Guid>> Locks { get; } = [];

    public Task LockOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
    {
        Events.Add("lock");
        Locks.Add(orderIds);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<BilledRentPeriodRow>> ListBilledRentPeriodsAsync(IReadOnlyCollection<Guid> rentAccountLineIds, Guid exceptInvoiceId, CancellationToken ct)
    {
        Events.Add("list");
        var documents = repository.Stored.Values.ToList();
        IReadOnlyList<BilledRentPeriodRow> rows =
        [
            .. PeriodsOn(documents, rentAccountLineIds, Holds)
                .Where(entry => entry.Invoice.Id.Value != exceptInvoiceId && !IsReleased(documents, entry.Invoice, entry.Line, entry.Period))
                .Select(entry => new BilledRentPeriodRow(entry.Invoice.Id.Value, entry.Invoice.Number, entry.Period.RentAccountLineId!.Value, entry.Period.DateFrom, entry.Period.DateTo)),
        ];
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<ReleasedRentPeriodRow>> ListReleasedRentPeriodsAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken ct)
    {
        Events.Add("released");
        var documents = repository.Stored.Values.ToList();
        IReadOnlyList<ReleasedRentPeriodRow> rows =
        [
            .. PeriodsOn(documents, rentAccountLineIds, invoice => invoice.Kind == InvoiceKind.Invoice)
                .Where(entry => IsReleased(documents, entry.Invoice, entry.Line, entry.Period))
                .Select(entry => new ReleasedRentPeriodRow(entry.Invoice.Id.Value, entry.Period.RentAccountLineId!.Value, entry.Period.DateFrom, entry.Period.DateTo, entry.Invoice.IsLegacy)),
        ];
        return Task.FromResult(rows);
    }

    private static IEnumerable<(InvoiceDocument Invoice, InvoiceLine Line, InvoiceLinePeriod Period)> PeriodsOn(
        List<InvoiceDocument> documents,
        IReadOnlyCollection<Guid> rentAccountLineIds,
        Func<InvoiceDocument, bool> owners) =>
        documents
            .Where(owners)
            .SelectMany(invoice => invoice.Lines.SelectMany(line => line.Periods
                .Where(period => period.RentAccountLineId is { } id && rentAccountLineIds.Contains(id))
                .Select(period => (invoice, line, period))));

    private static bool IsReleased(List<InvoiceDocument> documents, InvoiceDocument invoice, InvoiceLine line, InvoiceLinePeriod period) =>
        documents.Any(note => note.Kind == InvoiceKind.CreditNote
            && note.Status == InvoiceStatus.Final
            && !note.IsLegacy
            && note.SourceInvoiceId == invoice.Id.Value
            && note.DiscountPercent == invoice.DiscountPercent
            && note.Discount2Percent == invoice.Discount2Percent
            && note.Discount3Percent == invoice.Discount3Percent
            && note.Discount4Percent == invoice.Discount4Percent
            && note.Lines.Any(copy => copy.Quantity == line.Quantity
                && copy.Factor == line.Factor
                && copy.UnitPrice == line.UnitPrice
                && copy.DiscountPercent == line.DiscountPercent
                && copy.Periods.Any(credit =>
                    credit.RentAccountLineId == period.RentAccountLineId && credit.DateFrom == period.DateFrom && credit.DateTo == period.DateTo)));
}
#endif
