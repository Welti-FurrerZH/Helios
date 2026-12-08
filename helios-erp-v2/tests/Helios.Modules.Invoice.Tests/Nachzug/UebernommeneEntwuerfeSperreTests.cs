#if HELIOS_INVOICE_INFRASTRUCTURE
using FluentAssertions;
using FluentResults;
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

namespace Helios.Modules.Invoice.Tests.Nachzug;

/// <summary>
/// Bericht Mietperioden 08.12.2026, Fehler C, Teil Sperre: Die Sperre gegen Doppelfaktura
/// (<see cref="InvoiceSaveGuard"/>) zählt übernommene Entwürfe mit, übernommene verbuchte Rechnungen nicht.
/// Geprüft an den Aufrufern: Speichern einer Einzelrechnung und einer Rechnung des Serienlaufs
/// (<see cref="InvoiceDraftWriter"/>, wie <c>SeriesInvoiceActions.SaveDraftAsync</c> mit Lauf) und
/// «fakturiert bis» je Mietkonto-Position (<see cref="ListRentLineBillingsHandler"/>). Jeder Test scheitert
/// ohne die Berichtigung, ausser den Gegenproben. Alle Werte sind erfunden.
/// </summary>
/// <remarks>
/// «Abschliessen» eines übernommenen Entwurfs ohne vorheriges Speichern (<see cref="InvoiceFinalizer"/>) sperrt und
/// prüft seit dem Paket ST gleich (Nachprüfung RU, offen 1); geprüft in <c>StStornoMietperiodenTests</c>.
/// Überschneidungen mit verbuchten Altrechnungen meldet die Übernahme
/// (<c>InvoiceImportFlowTests.FehlerC_Entwurfsperioden_ueber_einer_verbuchten_oder_einer_anderen_Entwurfsperiode_stehen_im_Bericht</c>).
/// </remarks>
public sealed class UebernommeneEntwuerfeSperreTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Guid Tenant = Guid.Parse("7e000000-0000-0000-0000-0000000000c3");
    private static readonly Func<InvoiceDocument, bool> Holds = InvoiceSaveGuard.HoldsRentPeriods.Compile();
    private static readonly DateOnly October1 = new(2026, 10, 1);
    private static readonly DateOnly October31 = new(2026, 10, 31);

    private readonly InvoiceWorld _world = new();
    private int _legacyKey = 910_000;

    // ---- Merkmal des übernommenen Entwurfs ------------------------------------------------------------

    [Fact]
    public void Ein_uebernommener_Entwurf_haelt_seine_Perioden_uebernommene_verbuchte_Rechnungen_nicht()
    {
        var (item, rentLine) = RentSetup();

        Holds(Legacy(InvoiceStatus.Draft, null, item, rentLine, October1, October31)).Should().BeTrue("Status 35 ist im Altsystem nicht verbucht");
        Holds(Legacy(InvoiceStatus.Final, 1_200_001, item, rentLine, October1, October31)).Should().BeFalse("die Zeit trägt «fakturiert bis» am Mietkonto");
        Holds(Legacy(InvoiceStatus.LegacyClosed, 1_200_002, item, rentLine, October1, October31)).Should().BeFalse();
        Holds(Legacy(InvoiceStatus.Draft, null, item, rentLine, October1, October31, InvoiceKind.CreditNote)).Should().BeFalse("eine Gutschrift trägt Abschriften");
    }

    [Fact]
    public void Die_Abfrage_waehlt_Rechnungen_des_Nachbaus_und_uebernommene_Entwuerfe()
    {
        using var context = InvoiceModelTests.CreateContext(Tenant);

        var sql = new InvoiceSaveGuard(context).BilledPeriodsQuery([Guid.NewGuid()], InvoiceDocumentId.New()).ToQueryString();

        sql.Should().Contain("is_legacy").And.Contain("status = 35", "übernommene Entwürfe zählen (bisher nur NOT is_legacy)");
        sql.Should().Contain("kind").And.Contain("is_deleted").And.Contain("tenant_id");
    }

    // ---- Einzelrechnung und Serienlauf (InvoiceDraftWriter) -------------------------------------------

    [Fact]
    public async Task Einzelrechnung_lehnt_eine_Periode_ab_die_ein_uebernommener_Entwurf_traegt()
    {
        var (item, rentLine) = RentSetup();
        Store(Legacy(InvoiceStatus.Draft, null, item, rentLine, October1, October31));

        var result = await Writer().SaveAsync(Request(RentLine(item, rentLine, new DateOnly(2026, 10, 15), new DateOnly(2026, 11, 14))), None);

        RuleOf(result).Should().Be(InvoiceLinks.RentPeriodBilledRule);
        result.Errors[0].Message.Should().Contain("auf einem Rechnungsentwurf");
        _world.Repository.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task Rechnung_des_Serienlaufs_lehnt_eine_Periode_ab_die_ein_uebernommener_Entwurf_traegt()
    {
        var (item, rentLine) = RentSetup();
        Store(Legacy(InvoiceStatus.Draft, null, item, rentLine, October1, October31));

        // Wie SeriesInvoiceActions.SaveDraftAsync: vorgegebene Id, ohne Versionsmarke, mit Lauf.
        var request = new InvoiceDraftRequest(Guid.NewGuid(), null, _world.Header(), [RentLine(item, rentLine, October1, October31)], [])
        {
            SeriesRunId = Guid.NewGuid(),
        };
        var result = await Writer().SaveAsync(request, None);

        RuleOf(result).Should().Be(InvoiceLinks.RentPeriodBilledRule);
        _world.Repository.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task Gegenprobe_eine_uebernommene_verbuchte_Rechnung_sperrt_nicht()
    {
        var (item, rentLine) = RentSetup();
        Store(Legacy(InvoiceStatus.Final, 1_200_003, item, rentLine, October1, October31));

        var result = await Writer().SaveAsync(Request(RentLine(item, rentLine, October1, October31)), None);

        result.IsSuccess.Should().BeTrue(Messages(result) + " (die Zeit trägt «fakturiert bis» am Mietkonto, nicht die Sperre)");
    }

    [Fact]
    public async Task Der_uebernommene_Entwurf_bleibt_mit_seinen_Perioden_speicherbar_und_sperrt_danach_weiter()
    {
        var (item, rentLine) = RentSetup();
        var legacy = Store(Legacy(InvoiceStatus.Draft, null, item, rentLine, October1, October31));
        var line = RentLine(item, rentLine, October1, October31);

        var saved = await Writer().SaveAsync(new InvoiceDraftRequest(legacy.Id.Value, legacy.Version, _world.Header(), [line], []), None);

        saved.IsSuccess.Should().BeTrue(Messages(saved));
        _world.Repository.Stored[legacy.Id].IsLegacy.Should().BeFalse("das erste Speichern macht ihn zu einer Rechnung des Nachbaus");
        var other = await Writer().SaveAsync(Request(line), None);
        RuleOf(other).Should().Be(InvoiceLinks.RentPeriodBilledRule);
    }

    [Fact]
    public async Task Speichern_eines_uebernommenen_Entwurfs_scheitert_an_einem_zweiten_uebernommenen_Entwurf_derselben_Periode()
    {
        var (item, rentLine) = RentSetup();
        var first = Store(Legacy(InvoiceStatus.Draft, null, item, rentLine, October1, October31));
        Store(Legacy(InvoiceStatus.Draft, null, item, rentLine, new DateOnly(2026, 10, 16), October31));

        var result = await Writer().SaveAsync(
            new InvoiceDraftRequest(first.Id.Value, first.Version, _world.Header(), [RentLine(item, rentLine, October1, October31)], []),
            None);

        RuleOf(result).Should().Be(InvoiceLinks.RentPeriodBilledRule, "sonst entstünde die zweite Hälfte Oktober doppelt, sobald beide gespeichert und verbucht sind");
        _world.Repository.Stored[first.Id].IsLegacy.Should().BeTrue("nichts gespeichert");
    }

    [Fact]
    public async Task Ein_geloeschter_uebernommener_Entwurf_gibt_die_Periode_frei()
    {
        var (item, rentLine) = RentSetup();
        var legacy = Store(Legacy(InvoiceStatus.Draft, null, item, rentLine, October1, October31));
        _world.Repository.Remove(legacy);

        var result = await Writer().SaveAsync(Request(RentLine(item, rentLine, October1, October31)), None);

        result.IsSuccess.Should().BeTrue(Messages(result));
    }

    // ---- «Fakturiert bis» je Mietkonto-Position (ListRentLineBillings) ---------------------------------

    [Fact]
    public async Task Fakturiert_bis_zaehlt_den_uebernommenen_Entwurf_nicht_die_uebernommene_verbuchte_Rechnung()
    {
        var (item, draftLine) = RentSetup();
        var finalLine = Guid.NewGuid();
        var draft = Store(Legacy(InvoiceStatus.Draft, null, item, draftLine, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31)));
        Store(Legacy(InvoiceStatus.Final, 1_200_004, item, finalLine, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30)));
        var handler = new ListRentLineBillingsHandler(new FakeSaveGuard(_world.Repository), _world.Repository, new FakeUser(Guid.NewGuid()));

        var result = await handler.Handle(new ListRentLineBillings([draftLine, finalLine]), None);

        result.IsSuccess.Should().BeTrue(Messages(result));
        result.Value.Should().Equal(new RentLineBillingDto(draftLine, new DateOnly(2026, 7, 31), draft.Id.Value, false));
    }

    // ---- Hilfen ------------------------------------------------------------------------------------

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
            new FakeSaveGuard(_world.Repository));

    private (Guid Item, Guid RentLine) RentSetup()
    {
        var rentItem = Guid.NewGuid();
        _world.Items.Items.Add(new InvoiceItem(rentItem, "5000", "Miete Kiste", 1, PriceLineKind.Rent, _world.AccountId, true, false, false, false, true));
        return (rentItem, Guid.NewGuid());
    }

    private InvoiceLineInput RentLine(Guid rentItem, Guid rentLine, DateOnly from, DateOnly to) =>
        _world.ManualLine(rentItem, 10m, 2m, factor: 1m) with
        {
            Origin = InvoiceLineOrigin.RentAccount,
            DateFrom = from,
            DateTo = to,
            Periods = [new InvoiceLinePeriodInput(null, _world.OrderId, rentItem, rentLine, 1m, 10m, from, to, false)],
        };

    private InvoiceDraftRequest Request(InvoiceLineInput line) => new(null, null, _world.Header(), [line], []);

    /// <summary>
    /// Eine übernommene Rechnung mit einer Mietperiode, wie nach «invoices» und «rent-links» (der Verweis auf
    /// die Mietkonto-Position ist gesetzt).
    /// </summary>
    private InvoiceDocument Legacy(int status, long? number, Guid rentItem, Guid rentLine, DateOnly from, DateOnly to, InvoiceKind kind = InvoiceKind.Invoice)
    {
        _legacyKey++;
        return InvoiceDocument.ImportLegacy(new InvoiceLegacyData
        {
            Id = InvoiceDocumentId.New(),
            LegacyId = _legacyKey,
            Number = number,
            Status = status,
            Header = new InvoiceHeaderData { Kind = kind, InvoiceDate = from, PeriodEndDate = to },
            Lines =
            [
                new InvoiceLegacyLineData
                {
                    LegacyId = _legacyKey,
                    Line = new InvoiceLineData
                    {
                        Id = InvoiceLineId.New(),
                        Sequence = 1,
                        Origin = InvoiceLineOrigin.RentAccount,
                        OrderId = _world.OrderId,
                        ItemId = rentItem,
                        Kind = PriceLineKind.Rent,
                        Quantity = 10m,
                        Factor = 1m,
                        UnitPrice = 2m,
                        DateFrom = from,
                        DateTo = to,
                        Periods =
                        [
                            new InvoiceLinePeriodData
                            {
                                OrderId = _world.OrderId,
                                ItemId = rentItem,
                                RentAccountLineId = rentLine,
                                Period = 1m,
                                Quantity = 10m,
                                DateFrom = from,
                                DateTo = to,
                                LegacyId = _legacyKey,
                            },
                        ],
                    },
                },
            ],
        });
    }

    private InvoiceDocument Store(InvoiceDocument invoice)
    {
        _world.Repository.Stored[invoice.Id] = invoice;
        return invoice;
    }

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Count > 0 && result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;

    private static string Messages(IResultBase result) => string.Join("; ", result.Errors.Select(error => error.Message));
}
#endif
