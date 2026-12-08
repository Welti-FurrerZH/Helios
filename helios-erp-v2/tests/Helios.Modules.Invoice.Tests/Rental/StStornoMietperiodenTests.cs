#if HELIOS_INVOICE_INFRASTRUCTURE
using System.Globalization;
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
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Rental;

/// <summary>
/// Paket ST, Reg. C-092 (Entscheid 08.12.2026): Eine definitive Storno-Gutschrift gibt die Mietperioden ihrer Rechnung
/// frei. Die Sperre gegen Doppelfaktura (R-86) und «fakturiert bis» der Rechnung zählen sie nicht mehr, das Mietkonto
/// erhält die Freigabe (<see cref="IInvoiceRentSource.ReleaseCreditedAsync"/>), und eine Wiederholung der Nachmeldung
/// (Abschliessen, Abgleich 5.10) meldet sie nicht erneut als fakturiert. Dazu Nachprüfung RU, offen 1: «Abschliessen»
/// eines übernommenen Entwurfs sperrt und prüft wie das Speichern. Alle Werte sind erfunden.
/// </summary>
/// <remarks>
/// Die Sperre im Speicher (<see cref="StStornoGuard"/>) bildet die Regel der Abfrage nach
/// (<see cref="InvoiceSaveGuard.BilledPeriodsQuery"/>); die Abfrage selbst prüft der Test der SQL-Übersetzung.
/// Die Nachbesserung (Reihenfolge, Kulanzgutschrift, Kennzeichen «übernommen») prüft <see cref="StStornoNachbesserungTests"/>.
/// </remarks>
public sealed class StStornoMietperiodenTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Guid Tenant = Guid.Parse("7e000000-0000-0000-0000-0000000000d2");
    private static readonly DateOnly September1 = new(2026, 9, 1);
    private static readonly DateOnly September30 = new(2026, 9, 30);
    private static readonly DateOnly October1 = new(2026, 10, 1);
    private static readonly DateOnly October16 = new(2026, 10, 16);
    private static readonly DateOnly October31 = new(2026, 10, 31);

    private readonly InvoiceWorld _world = new();
    private readonly StStornoGuard _guard;
    private readonly Guid _rentItem = Guid.NewGuid();
    private int _legacyKey = 930_000;

    public StStornoMietperiodenTests()
    {
        _guard = new StStornoGuard(_world.Repository);
        _world.Rent.IsAvailable = true;
        _world.Items.Items.Add(new InvoiceItem(_rentItem, "5000", "Miete Kiste", 1, PriceLineKind.Rent, _world.AccountId, true, false, false, false, true));
    }

    // ---- Ganzer Ablauf: Rechnung definitiv → Gutschrift definitiv → wieder im Angebot ----------------------------

    [Fact]
    public async Task Ganzer_Ablauf_die_Gutschrift_gibt_die_Periode_frei_und_eine_neue_Rechnung_verrechnet_sie_wieder()
    {
        var rentLine = Guid.NewGuid();
        var source = await FinalizeNewAsync(RentLine(rentLine, October1, October31));
        _world.Rent.Confirmations.Should().ContainSingle().Which.InvoiceId.Should().Be(source.Id.Value);
        RuleOf(await Writer().SaveAsync(Request(RentLine(rentLine, October1, October31)), None)).Should().Be(InvoiceLinks.RentPeriodBilledRule);
        (await BillingsAsync(rentLine)).Should().Equal(new RentLineBillingDto(rentLine, October31, source.Id.Value, false));

        var (credit, finalized) = await CreditNoteAsync(source);

        finalized.Warnings.Should().BeEmpty();
        _world.Rent.Releases.Should().ContainSingle().Which.Should().BeEquivalentTo((source.Id.Value, new[] { Freed(rentLine, October1, October31, source) }));
        _world.Rent.Confirmations.Should().ContainSingle("die Abschrift der Gutschrift meldet keine Periode als fakturiert");
        credit.SourceInvoiceId.Should().Be(source.Id.Value);
        (await _guard.ListBilledRentPeriodsAsync([rentLine], Guid.Empty, None)).Should().BeEmpty("die Sperre zählt die freigegebene Periode nicht mehr");
        (await BillingsAsync(rentLine)).Should().BeEmpty("«fakturiert bis» der Rechnung zählt sie ebenso nicht mehr");

        var again = await FinalizeNewAsync(RentLine(rentLine, October1, October31));

        again.Status.Should().Be(InvoiceStatus.Final);
        _world.Rent.Confirmations.Should().HaveCount(2);
        _world.Rent.Confirmations[1].InvoiceId.Should().Be(again.Id.Value);
        (await BillingsAsync(rentLine)).Should().Equal(new RentLineBillingDto(rentLine, October31, again.Id.Value, false));
        RuleOf(await Writer().SaveAsync(Request(RentLine(rentLine, October16, October31)), None))
            .Should().Be(InvoiceLinks.RentPeriodBilledRule, "die neue Rechnung hält die Periode wieder");
    }

    [Fact]
    public async Task Teil_Gutschrift_gibt_nur_ihre_Perioden_frei()
    {
        var credited = Guid.NewGuid();
        var kept = Guid.NewGuid();
        var source = await FinalizeNewAsync(RentLine(credited, October1, October31), RentLine(kept, October1, October31));

        await CreditNoteAsync(source, line => line.Periods!.Any(period => period.RentAccountLineId == credited));

        _world.Rent.Releases.Should().ContainSingle().Which.Periods.Should().Equal(Freed(credited, October1, October31, source));
        var held = await _guard.ListBilledRentPeriodsAsync([credited, kept], Guid.Empty, None);
        held.Should().ContainSingle().Which.Should().Be(new BilledRentPeriodRow(source.Id.Value, source.Number, kept, October1, October31));
        InvoiceCredits.HeldRentPeriods([.. _world.Repository.Stored.Values])
            .Should().Equal(new[] { new RentPeriodKey(kept, October1, October31) }, "dieselbe Regel im Speicher für die Serienfakturierung");
        (await Writer().SaveAsync(Request(RentLine(credited, October1, October31)), None)).IsSuccess.Should().BeTrue();
        RuleOf(await Writer().SaveAsync(Request(RentLine(kept, October1, October31)), None)).Should().Be(InvoiceLinks.RentPeriodBilledRule);
    }

    [Fact]
    public async Task Nur_dieselbe_Periode_einer_definitiven_Gutschrift_derselben_Rechnung_gibt_frei()
    {
        var rentLine = Guid.NewGuid();
        var source = await FinalizeNewAsync(RentLine(rentLine, October1, October31));
        var other = await FinalizeNewAsync(RentLine(Guid.NewGuid(), September1, September30));

        // Gutschrift-Entwurf: gibt nichts frei, bis er definitiv ist.
        var proposal = await ProposalAsync(source);
        var draft = await Writer().SaveAsync(new InvoiceDraftRequest(null, null, proposal.Header, proposal.Lines, []), None);
        draft.IsSuccess.Should().BeTrue(Messages(draft));
        // Definitive Gutschrift mit geänderter Periode (01.–15.10.): nicht dieselbe Periode.
        var changed = await CreditNoteAsync(source, null, period => period with { DateTo = new DateOnly(2026, 10, 15) });
        // Definitive Gutschrift einer anderen Rechnung.
        await CreditNoteAsync(other);

        changed.Credit.Lines.SelectMany(line => line.Periods).Should().ContainSingle().Which.DateTo.Should().Be(new DateOnly(2026, 10, 15));
        (await _guard.ListBilledRentPeriodsAsync([rentLine], Guid.Empty, None)).Should().ContainSingle().Which.InvoiceId.Should().Be(source.Id.Value);
        InvoiceCredits.HeldRentPeriods([.. _world.Repository.Stored.Values]).Should().Contain(new RentPeriodKey(rentLine, October1, October31));
        InvoiceLinks.CreditedRentPeriods(_world.Repository.Stored[InvoiceDocumentId.From(draft.Value.Id)], source).Should().BeEmpty("ein Entwurf gibt nichts frei");
        InvoiceLinks.CreditedRentPeriods(changed.Credit, source).Should().BeEmpty("die Rechnung trägt keine Periode 01.–15.10.");
    }

    [Fact]
    public async Task Abschlussrechnung_die_Freigabe_traegt_die_Periode_der_Abschlussrechnung()
    {
        var rentLine = Guid.NewGuid();
        var source = await FinalizeNewAsync(RentLine(rentLine, October1, October31, isFinalInvoice: true));
        _world.Rent.Confirmations.Single().Periods.Single().IsFinalInvoice.Should().BeTrue();

        await CreditNoteAsync(source);

        // Das Mietkonto öffnet die von dieser Rechnung geschlossene Position wieder (StStornoFreigabeTests).
        _world.Rent.Releases.Should().ContainSingle().Which.Should().BeEquivalentTo((source.Id.Value, new[] { Freed(rentLine, October1, October31, source) }));
        (await BillingsAsync(rentLine)).Should().BeEmpty();
    }

    [Fact]
    public async Task Uebernommene_Rechnung_die_Gutschrift_gibt_ihre_Perioden_im_Mietkonto_frei()
    {
        var rentLine = Guid.NewGuid();
        var source = await LegacyAsync(InvoiceStatus.Final, RentLine(rentLine, September1, September30));
        (await _guard.ListBilledRentPeriodsAsync([rentLine], Guid.Empty, None))
            .Should().BeEmpty("die Zeit einer verbuchten Altrechnung trägt das Mietkonto (LegacyBilledThrough)");

        var (credit, finalized) = await CreditNoteAsync(source);

        finalized.Warnings.Should().BeEmpty();
        credit.Lines.Should().OnlyContain(line => line.Origin == InvoiceLineOrigin.Copy);
        _world.Rent.Releases.Should().ContainSingle().Which.Should().BeEquivalentTo(
            (source.Id.Value, new[] { new ReleasedRentPeriod(rentLine, September1, September30, source.Id.Value, IsLegacyBooked: true) }),
            "LegacyBilledThrough geht nur mit dem Kennzeichen zurück (Nachprüfung ST, offen 3)");
        (await Writer().SaveAsync(Request(RentLine(rentLine, September1, September30)), None)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Scheitert_die_Freigabe_bleibt_die_Gutschrift_definitiv_mit_Warnung()
    {
        var source = await FinalizeNewAsync(RentLine(Guid.NewGuid(), October1, October31));
        _world.Rent.ReleaseResult = Result.Fail<RentReleaseOutcome>("Das Mietkonto antwortet nicht.");

        var (credit, finalized) = await CreditNoteAsync(source);

        credit.Status.Should().Be(InvoiceStatus.Final);
        finalized.Warnings.Should().Equal(InvoiceFinalizer.RentFollowUpWarning);
    }

    // ---- Wiederholung (5.5) und Abgleich (5.10) --------------------------------------------------------------------

    [Fact]
    public async Task Wiederholung_meldet_freigegebene_Perioden_nicht_erneut_und_die_Gutschrift_gibt_erneut_frei()
    {
        var credited = Guid.NewGuid();
        var kept = Guid.NewGuid();
        var source = await FinalizeNewAsync(RentLine(credited, October1, October31), RentLine(kept, October1, October31));
        var (credit, _) = await CreditNoteAsync(source, line => line.Periods!.Any(period => period.RentAccountLineId == credited));
        _world.ReadStore.Summaries.Add(FakeReadStore.Summary(credit.Id.Value, _world.DossierId, InvoiceStatus.Final, credit.Number) with { Kind = InvoiceKind.CreditNote });
        _world.Rent.Confirmations.Clear();
        _world.Rent.Releases.Clear();

        var repeated = await Finalizer().FinalizeAsync(source.Id.Value, null, None);

        repeated.IsSuccess.Should().BeTrue(Messages(repeated));
        repeated.Value.Warnings.Should().BeEmpty();
        _world.Rent.Confirmations.Should().ContainSingle().Which.Periods.Select(period => period.RentAccountLineId).Should().Equal(kept);
        _world.Rent.Releases.Should().BeEmpty("die Rechnung selbst gibt nichts frei");

        var creditRepeated = await Finalizer().FinalizeAsync(credit.Id.Value, null, None);

        creditRepeated.IsSuccess.Should().BeTrue(Messages(creditRepeated));
        _world.Rent.Releases.Should().ContainSingle().Which.Should().BeEquivalentTo((source.Id.Value, new[] { Freed(credited, October1, October31, source) }));
        _world.Rent.Confirmations.Should().ContainSingle();
    }

    [Fact]
    public async Task Wiederholung_ohne_Kenntnis_der_Gutschriften_meldet_keine_Periode_und_warnt()
    {
        var source = await FinalizeNewAsync(RentLine(Guid.NewGuid(), October1, October31));
        _world.Rent.Confirmations.Clear();
        var broken = Substitute.For<IInvoiceReadStore>();
        broken.ListByDossierAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<InvoiceSummaryRow>>>(_ => throw new InvalidOperationException("Die Lesesicht antwortet nicht."));

        var repeated = await Finalizer(broken).FinalizeAsync(source.Id.Value, null, None);

        repeated.IsSuccess.Should().BeTrue(Messages(repeated));
        repeated.Value.Warnings.Should().Contain(InvoiceFinalizer.RentFollowUpWarning);
        _world.Rent.Confirmations.Should().BeEmpty("sonst setzte sie «fakturiert bis» auf eine vielleicht stornierte Periode");
    }

    [Fact]
    public async Task Abgleich_meldet_freigegebene_Perioden_nicht_und_wiederholt_die_Freigabe()
    {
        _world.Rent.IsAvailable = true;
        var credited = Guid.NewGuid();
        var kept = Guid.NewGuid();
        var source = await FinalizeNewAsync(RentLine(credited, October1, October31), RentLine(kept, October1, October31));
        await CreditNoteAsync(source, line => line.Periods!.Any(period => period.RentAccountLineId == credited));
        _world.Rent.Confirmations.Clear();
        _world.Rent.Releases.Clear();
        _world.User.Granted.Add(InvoicePermissions.Administrator);

        var result = await new ReconcileInvoiceLinksHandler(_world.Repository, _world.ReadStore, _world.Orders, _world.Rent, _world.User, _world.Clock, saveGuard: _guard)
            .Handle(new ReconcileInvoiceLinks(), None);

        result.IsSuccess.Should().BeTrue(Messages(result));
        var confirmed = _world.Rent.Confirmations.Should().ContainSingle().Subject;
        confirmed.InvoiceId.Should().Be(source.Id.Value);
        confirmed.Periods.Select(period => period.RentAccountLineId).Should().Equal(kept);
        _world.Rent.Releases.Should().ContainSingle().Which.Should().BeEquivalentTo((source.Id.Value, new[] { Freed(credited, October1, October31, source) }));
    }

    // ---- Abfrage der Sperre (SQL) ------------------------------------------------------------------------------------

    [Fact]
    public void Die_Abfrage_der_Sperre_schliesst_Perioden_einer_definitiven_Storno_Gutschrift_aus()
    {
        using var context = InvoiceModelTests.CreateContext(Tenant);

        var sql = new InvoiceSaveGuard(context).BilledPeriodsQuery([Guid.NewGuid()], InvoiceDocumentId.New()).ToQueryString();

        sql.Should().Contain("NOT EXISTS").And.Contain("status = 45");
        sql.Should().MatchRegex(@"source_invoice_id = i\d+\.id", "die Gutschrift gehört zur haltenden Rechnung (Spalte gegen Spalte)");
        sql.Should().MatchRegex(@"date_from = i\d*\.date_from AND i\d+\.date_to = i\d*\.date_to", "dieselbe Periode");
        sql.Should().Contain("status = 35", "übernommene Entwürfe zählen weiter");
        CountOf(sql, "rent_account_line_id = ANY").Should().BeGreaterThanOrEqualTo(2, "auch die Unterabfrage liest über den Index der Mietkonto-Position");
        CountOf(sql, "tenant_id").Should().BeGreaterThanOrEqualTo(2, "Mandant in Abfrage und Unterabfrage");
        CountOf(sql, "is_deleted").Should().BeGreaterThanOrEqualTo(2);
    }

    // ---- Übernommene Entwürfe direkt abschliessen (Nachprüfung RU, offen 1) -------------------------------------------

    [Fact]
    public async Task Zwei_uebernommene_Entwuerfe_derselben_Periode_direkt_abschliessen_der_zweite_scheitert()
    {
        var rentLine = Guid.NewGuid();
        var first = await LegacyAsync(InvoiceStatus.Draft, RentLine(rentLine, October1, October31));

        var finalized = await Finalizer().FinalizeAsync(first.Id.Value, null, None);

        finalized.IsSuccess.Should().BeTrue(Messages(finalized));
        _guard.Events.Should().Equal("lock", "list");
        _guard.Locks.Single().Should().BeEquivalentTo(new[] { _world.OrderId, rentLine });

        // Ein zweiter übernommener Entwurf derselben Zeit (z. B. aus einer späteren Übernahme), nie gespeichert.
        var second = await LegacyAsync(InvoiceStatus.Draft, RentLine(rentLine, October16, October31));
        var committed = _world.Numbers.Committed;

        var failed = await Finalizer().FinalizeAsync(second.Id.Value, null, None);

        RuleOf(failed).Should().Be(InvoiceLinks.RentPeriodBilledRule);
        failed.Errors[0].Message.Should().Contain(string.Create(CultureInfo.InvariantCulture, $"auf der Rechnung {finalized.Value.Number}"));
        _world.Numbers.Committed.Should().Be(committed, "keine Nummer verbraucht");
        var stored = _world.Repository.Stored[second.Id];
        stored.Status.Should().Be(InvoiceStatus.Draft);
        stored.IsLegacy.Should().BeTrue("nichts gespeichert");
        _world.Rent.Confirmations.Should().ContainSingle().Which.InvoiceId.Should().Be(first.Id.Value);
    }

    [Fact]
    public async Task Zwei_gleichzeitig_uebernommene_Entwuerfe_sperren_sich_bis_einer_geloescht_ist()
    {
        var rentLine = Guid.NewGuid();
        var first = await LegacyAsync(InvoiceStatus.Draft, RentLine(rentLine, October1, October31));
        var second = await LegacyAsync(InvoiceStatus.Draft, RentLine(rentLine, October16, October31));
        var committed = _world.Numbers.Committed;

        var blocked = await Finalizer().FinalizeAsync(first.Id.Value, null, None);

        RuleOf(blocked).Should().Be(InvoiceLinks.RentPeriodBilledRule, "der andere Entwurf hält die zweite Hälfte Oktober");
        blocked.Errors[0].Message.Should().Contain("auf einem Rechnungsentwurf");
        _world.Numbers.Committed.Should().Be(committed);
        _world.Transaction.Rollbacks.Should().Be(1);

        _world.Repository.Remove(second);
        var finalized = await Finalizer().FinalizeAsync(first.Id.Value, null, None);

        finalized.IsSuccess.Should().BeTrue(Messages(finalized));
        _world.Repository.Stored[first.Id].Status.Should().Be(InvoiceStatus.Final);
    }

    [Fact]
    public async Task Gegenprobe_ein_Entwurf_des_Nachbaus_wird_beim_Abschliessen_nicht_erneut_geprueft()
    {
        var saved = await Writer().SaveAsync(Request(RentLine(Guid.NewGuid(), October1, October31)), None);
        saved.IsSuccess.Should().BeTrue(Messages(saved));
        _guard.Events.Clear();

        var finalized = await Finalizer().FinalizeAsync(saved.Value.Id, null, None);

        finalized.IsSuccess.Should().BeTrue(Messages(finalized));
        _guard.Events.Should().BeEmpty("beim Speichern unter der Sperre geprüft; er hält seine Perioden seither");
    }

    [Fact]
    public async Task Ohne_Mietkonto_ist_die_Freigabe_ohne_Wirkung()
    {
        var released = await new UnavailableInvoiceRentSource().ReleaseCreditedAsync(
            Guid.NewGuid(),
            [new ReleasedRentPeriod(Guid.NewGuid(), October1, October31, Guid.NewGuid(), false)],
            None);

        released.IsSuccess.Should().BeTrue();
        released.Value.Should().Be(RentReleaseOutcome.None);
    }

    // ---- Hilfen ------------------------------------------------------------------------------------------------------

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

    private InvoiceFinalizer Finalizer(IInvoiceReadStore? readStore = null) =>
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
            readStore ?? _world.ReadStore,
            _guard);

    private InvoiceLineInput RentLine(Guid rentLine, DateOnly from, DateOnly to, bool isFinalInvoice = false) =>
        _world.ManualLine(_rentItem, 10m, 2m, factor: 1m) with
        {
            Origin = InvoiceLineOrigin.RentAccount,
            DateFrom = from,
            DateTo = to,
            IsFinalInvoice = isFinalInvoice,
            Periods = [new InvoiceLinePeriodInput(null, _world.OrderId, _rentItem, rentLine, 1m, 10m, from, to, isFinalInvoice)],
        };

    private InvoiceDraftRequest Request(params InvoiceLineInput[] lines) => new(null, null, _world.Header(), lines, []);

    private async Task<InvoiceDocument> FinalizeNewAsync(params InvoiceLineInput[] lines)
    {
        var saved = await Writer().SaveAsync(Request(lines), None);
        saved.IsSuccess.Should().BeTrue(Messages(saved));
        var finalized = await Finalizer().FinalizeAsync(saved.Value.Id, null, None);
        finalized.IsSuccess.Should().BeTrue(Messages(finalized));
        return _world.Repository.Stored[InvoiceDocumentId.From(saved.Value.Id)];
    }

    private async Task<InvoiceDto> ProposalAsync(InvoiceDocument source)
    {
        var proposal = await new GetCreditNoteProposalHandler(_world.Repository, _world.Composer, _world.Factory, _world.Settings, _world.User, _world.Clock)
            .Handle(new GetCreditNoteProposal(source.Id.Value), None);
        proposal.IsSuccess.Should().BeTrue(Messages(proposal));
        return proposal.Value;
    }

    /// <summary>Storno-Gutschrift über Vorschlag, Speichern und Abschliessen; wahlweise nur einzelne Positionen.</summary>
    private async Task<(InvoiceDocument Credit, InvoiceFinalizedDto Finalized)> CreditNoteAsync(
        InvoiceDocument source,
        Func<InvoiceLineInput, bool>? only = null,
        Func<InvoiceLinePeriodInput, InvoiceLinePeriodInput>? changePeriod = null)
    {
        var proposal = await ProposalAsync(source);
        IReadOnlyList<InvoiceLineInput> lines =
        [
            .. proposal.Lines
                .Where(line => only is null || only(line))
                .Select(line => changePeriod is null ? (InvoiceLineInput)line : line with { Periods = [.. line.Periods!.Select(changePeriod)] }),
        ];
        var saved = await Writer().SaveAsync(new InvoiceDraftRequest(null, null, proposal.Header, lines, []), None);
        saved.IsSuccess.Should().BeTrue(Messages(saved));
        var finalized = await Finalizer().FinalizeAsync(saved.Value.Id, null, None);
        finalized.IsSuccess.Should().BeTrue(Messages(finalized));
        return (_world.Repository.Stored[InvoiceDocumentId.From(saved.Value.Id)], finalized.Value);
    }

    /// <summary>
    /// Eine übernommene Rechnung (Status 35 oder 45) mit den Positionen eines gerechneten Entwurfs, wie nach «invoices»
    /// und «rent-links» (der Verweis auf die Mietkonto-Position ist gesetzt).
    /// </summary>
    private async Task<InvoiceDocument> LegacyAsync(int status, params InvoiceLineInput[] lines)
    {
        var saved = await _world.SaveAsync(null, lines);
        var stored = _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)];
        _legacyKey++;
        var legacy = InvoiceDocument.ImportLegacy(new InvoiceLegacyData
        {
            Id = InvoiceDocumentId.New(),
            LegacyId = _legacyKey,
            Number = status == InvoiceStatus.Final ? 260_000L + _legacyKey : null,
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

    private async Task<IReadOnlyList<RentLineBillingDto>> BillingsAsync(params Guid[] rentLines)
    {
        var result = await new ListRentLineBillingsHandler(_guard, _world.Repository, _world.User).Handle(new ListRentLineBillings(rentLines), None);
        result.IsSuccess.Should().BeTrue(Messages(result));
        return result.Value;
    }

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

    private static ReleasedRentPeriod Freed(Guid rentLine, DateOnly from, DateOnly to, InvoiceDocument source) =>
        new(rentLine, from, to, source.Id.Value, source.IsLegacy);
}
#endif
