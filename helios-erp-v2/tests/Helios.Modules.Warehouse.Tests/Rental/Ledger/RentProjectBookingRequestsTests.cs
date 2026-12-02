using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Ledger;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Ledger;

/// <summary>
/// Abfrage und Bestätigung der Projektbuchungen (Paket MU; Entwurf Mietkonto R-55, R-56): Rechte, Ports,
/// die Felder eines Satzes, kein Satz ohne Leistungsart oder Artikelnummer (mit Protokoll), Blättern ohne
/// Gesamtzahl und die Wiederholbarkeit der Bestätigung. Alle Nummern sind frei erfunden.
/// </summary>
public sealed class RentProjectBookingRequestsTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 2, 7, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly _runDate = new(2026, 12, 2);
    private static readonly Guid _item1 = Guid.Parse("00000000-0000-7000-8000-000000000101");
    private static readonly Guid _item2 = Guid.Parse("00000000-0000-7000-8000-000000000102");
    private static readonly Guid _department53 = Guid.Parse("00000000-0000-7000-8000-000000000053");
    private static readonly Guid _department99 = Guid.Parse("00000000-0000-7000-8000-000000000099");
    private static readonly Guid _departmentNew = Guid.Parse("00000000-0000-7000-8000-000000000098");
    private static readonly Guid _branch7 = Guid.Parse("00000000-0000-7000-8000-000000000007");

    private readonly IRentLedgerReadStore _store = Substitute.For<IRentLedgerReadStore>();
    private readonly IWarehouseItemCatalog _items = Substitute.For<IWarehouseItemCatalog>();
    private readonly IWarehouseNames _names = Substitute.For<IWarehouseNames>();
    private readonly IRentItemPricing _pricing = Substitute.For<IRentItemPricing>();
    private readonly IRentHistoryRepository _runs = Substitute.For<IRentHistoryRepository>();
    private readonly IDateTimeProvider _clock = Substitute.For<IDateTimeProvider>();
    private readonly RentLedgerTestLogger<ListRentProjectBookingsHandler> _logger = new();

    public RentProjectBookingRequestsTests()
    {
        _clock.UtcNow.Returns(_now);
        _items.IsAvailable.Returns(true);
        _names.IsAvailable.Returns(true);
        _pricing.IsAvailable.Returns(true);
        _names.GetDepartmentsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new WarehouseDepartment(_department53, 53, 53, "Lager", false, [new WarehouseBranch(_branch7, 7, 7, "Kunst")]),
            new WarehouseDepartment(_department99, 99, 99, "Ohne Leistungsart", false, []),
            new WarehouseDepartment(_departmentNew, null, 120, "Neu in Helios", false, []),
        ]);
        _store.CountWithoutServiceTypeAsync(default!, default, default, default).ReturnsForAnyArgs([]);
        _items.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), "de", Arg.Any<CancellationToken>())
            .Returns([Item(_item1, "M-100"), Item(_item2, "M-200")]);
        _pricing.GetRatesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), _runDate, 83, Arg.Any<CancellationToken>())
            .Returns([new RentItemRate(_item1, true, 30m), new RentItemRate(_item2, true, 45.5m)]);
    }

    // ----- Liste -----

    [Fact]
    public async Task Die_Liste_verlangt_den_Administrator()
    {
        var result = await ListHandler(RentalPermissions.Manage).Handle(new ListRentProjectBookings(true, 1, 50), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        await _store.DidNotReceiveWithAnyArgs().ListProjectBookingsAsync(default!, default, default, default);
    }

    [Theory]
    [InlineData("items", "integration.warehouse_item_catalog.unavailable")]
    [InlineData("names", "integration.warehouse_names.unavailable")]
    [InlineData("pricing", "integration.rent_item_pricing.unavailable")]
    public async Task Ohne_angeschlossenen_Port_entsteht_kein_Satz(string port, string rule)
    {
        switch (port)
        {
            case "items":
                _items.IsAvailable.Returns(false);
                break;
            case "names":
                _names.IsAvailable.Returns(false);
                break;
            default:
                _pricing.IsAvailable.Returns(false);
                break;
        }

        var result = await ListHandler(RentalPermissions.Administrator).Handle(new ListRentProjectBookings(true, 1, 50), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(rule);
        await _store.DidNotReceiveWithAnyArgs().ListProjectBookingsAsync(default!, default, default, default);
    }

    [Fact]
    public async Task Ein_Satz_enthaelt_Leistungsart_Kostenstelle_Ansatz_und_Anzahl()
    {
        var balance = Row(11, RentHistoryEntryKind.Balance, _item1, quantity: 10m, balance: 4m, _department53, _branch7);
        var sale = Row(12, RentHistoryEntryKind.Sale, _item2, quantity: 3m, balance: 0m, _department53, branch: null);
        StorePage(1, 50, hasMore: false, balance, sale);

        var result = await ListHandler(RentalPermissions.Administrator).Handle(new ListRentProjectBookings(true, 1, 50), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.TotalCount.Should().Be(2);
        result.Value.HasNextPage.Should().BeFalse();
        var first = result.Value.Items[0];
        first.ExportKey.Should().Be(11);
        first.BookingDate.Should().Be(new DateOnly(2026, 11, 16));
        first.ItemNumber.Should().Be("M-100");
        first.Quantity.Should().Be(4m);
        first.Rate.Should().Be(1m);
        first.ServiceType.Should().Be(3413);
        first.CostCenter.Should().Be("007");
        first.CompanyNumber.Should().Be(20);
        first.DossierNumber.Should().Be(250_011);
        first.OrderNumber.Should().Be(1_000_011);

        var second = result.Value.Items[1];
        second.Kind.Should().Be(RentHistoryEntryKind.Sale);
        second.Quantity.Should().Be(3m, "F-12: die Menge der Journalzeile");
        second.Rate.Should().Be(45.5m);
        second.ServiceType.Should().Be(3413);
        second.CostCenter.Should().BeEmpty("ohne Sparte");
    }

    [Fact]
    public async Task Bereiche_ohne_Leistungsart_liest_der_Lesespeicher_nicht_und_das_Protokoll_nennt_sie()
    {
        // R-55: «fehlt sie, entsteht kein Satz und das Protokoll nennt den Bereich». Vorher kam ein Satz mit
        // leerer Leistungsart, der nie bestätigt wurde und Seite 1 auf Dauer belegte.
        StorePage(1, 50, hasMore: false, Row(11, RentHistoryEntryKind.Balance, _item1, 10m, 4m, _department53, null));
        _store.CountWithoutServiceTypeAsync(Arg.Any<RentProjectBookingFilter>(), 500, null, Arg.Any<CancellationToken>())
            .Returns([new RentSkippedBookings(_department99, 3, 501, 509), new RentSkippedBookings(_departmentNew, 1, 507, 507)]);

        var result = await ListHandler(RentalPermissions.Administrator)
            .Handle(new ListRentProjectBookings(true, 1, 50, AfterKey: 500), CancellationToken.None);

        result.Value.Items.Should().ContainSingle().Which.ServiceType.Should().Be(3413);
        await _store.Received(1).ListProjectBookingsAsync(
            Arg.Is<RentProjectBookingFilter>(filter =>
                filter.OnlyPending && filter.AfterKey == 500 && filter.FirstDate == new DateOnly(2024, 7, 1)
                && filter.DepartmentIds.SequenceEqual(new[] { _department53 })),
            1,
            50,
            Arg.Any<CancellationToken>());
        _logger.Warnings.Should().HaveCount(2);
        _logger.Warnings[0].Should().Contain("3 Einträge").And.Contain("«Ohne Leistungsart» (Nr. 99, alter Schlüssel 99)").And.Contain("501 bis 509");
        _logger.Warnings[1].Should().Contain("«Neu in Helios» (Nr. 120, alter Schlüssel keiner)");
    }

    [Fact]
    public async Task Gezaehlt_werden_die_uebergangenen_Bereiche_bis_zum_letzten_Schluessel_der_Seite()
    {
        StorePage(1, 2, hasMore: true,
            Row(11, RentHistoryEntryKind.Balance, _item1, 10m, 4m, _department53, null),
            Row(15, RentHistoryEntryKind.Balance, _item1, 10m, 4m, _department53, null));

        var result = await ListHandler(RentalPermissions.Administrator).Handle(new ListRentProjectBookings(true, 1, 2), CancellationToken.None);

        result.Value.HasNextPage.Should().BeTrue("eine Zeile mehr gelesen: es folgt eine Seite");
        result.Value.TotalCount.Should().Be(3, "Untergrenze ohne Zählen");
        await _store.Received(1).CountWithoutServiceTypeAsync(Arg.Any<RentProjectBookingFilter>(), 0, 15, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ohne_Artikelnummer_entsteht_kein_Satz_und_das_Protokoll_nennt_den_Artikel()
    {
        // Gelöschte Artikel liefert der Artikelstamm nicht: kein Satz mit leerer Artikelnummer (wie R-55 beim Bereich).
        var missing = Guid.Parse("00000000-0000-7000-8000-000000000666");
        StorePage(1, 50, hasMore: false,
            Row(21, RentHistoryEntryKind.Balance, missing, 5m, 5m, _department53, null),
            Row(22, RentHistoryEntryKind.Balance, _item1, 5m, 5m, _department53, null));

        var result = await ListHandler(RentalPermissions.Administrator).Handle(new ListRentProjectBookings(true, 1, 50), CancellationToken.None);

        result.Value.Items.Should().ContainSingle().Which.ExportKey.Should().Be(22);
        _logger.Warnings.Should().ContainSingle().Which.Should().Contain(missing.ToString()).And.Contain("Schlüssel 21");
    }

    [Fact]
    public async Task Ohne_Preis_ist_der_Ansatz_null()
    {
        StorePage(1, 50, hasMore: false, Row(21, RentHistoryEntryKind.Balance, _item1, 5m, 5m, _department53, null));
        _pricing.GetRatesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<DateOnly>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns([new RentItemRate(_item1, false, 0m)]);

        var result = await ListHandler(RentalPermissions.Administrator).Handle(new ListRentProjectBookings(false, 1, 50), CancellationToken.None);

        var item = result.Value.Items.Should().ContainSingle().Subject;
        item.Rate.Should().Be(0m);
        item.ItemNumber.Should().Be("M-100");
        await _store.Received(1).ListProjectBookingsAsync(Arg.Is<RentProjectBookingFilter>(filter => !filter.OnlyPending), 1, 50, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Eine_leere_Seite_fragt_keinen_Port_und_zaehlt_nach_Seite_1_nicht()
    {
        StorePage(3, 200, hasMore: false);

        var result = await ListHandler(RentalPermissions.Administrator).Handle(new ListRentProjectBookings(true, 3, 200), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Items.Should().BeEmpty();
        result.Value.HasNextPage.Should().BeFalse();
        await _items.DidNotReceiveWithAnyArgs().GetManyAsync(default!, default!, default);
        await _pricing.DidNotReceiveWithAnyArgs().GetRatesAsync(default!, default, default, default);
        await _store.DidNotReceiveWithAnyArgs().CountWithoutServiceTypeAsync(default!, default, default, default);
    }

    [Theory]
    [InlineData(0, 50, 0L)]
    [InlineData(1, 0, 0L)]
    [InlineData(1, 201, 0L)]
    [InlineData(1, 50, -1L)]
    public void Seite_Seitengroesse_und_Schluessel_sind_begrenzt(int page, int pageSize, long afterKey)
    {
        new ListRentProjectBookingsValidator().Validate(new ListRentProjectBookings(true, page, pageSize, afterKey)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Zweihundert_Zeilen_je_Seite_sind_erlaubt()
    {
        new ListRentProjectBookingsValidator().Validate(new ListRentProjectBookings(true, 1, 200, 12_345)).IsValid.Should().BeTrue();
    }

    // ----- Bestätigung -----

    [Fact]
    public async Task Die_Bestaetigung_verlangt_den_Administrator()
    {
        var result = await ConfirmHandler(RentalPermissions.Manage).Handle(new ConfirmRentProjectBookings([1], "Lauf 1"), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        await _runs.DidNotReceiveWithAnyArgs().ListForExportAsync(default!, default);
    }

    [Fact]
    public async Task Unbekannte_Schluessel_lehnen_den_ganzen_Aufruf_ab()
    {
        var run = Run(keys: [1]);
        _runs.ListForExportAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>()).Returns([run]);

        var result = await ConfirmHandler(RentalPermissions.Administrator).Handle(new ConfirmRentProjectBookings([1, 2], "Lauf 1"), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>()
            .Which.Message.Should().Contain(": 2.").And.Contain("Nichts wurde bestätigt");
        run.Entries.Should().OnlyContain(entry => entry.ExportedAt == null);
    }

    [Fact]
    public async Task Ein_Eintrag_des_laufenden_Laufs_wird_nicht_bestaetigt_und_seine_Versionsmarke_bleibt()
    {
        // Sonst wechselte die Versionsmarke (Revision) und das nächste Speichern des Nachtlaufs scheiterte.
        var done = Run(keys: [1]);
        var running = Run(keys: [2], state: RunState.Running);
        var revision = running.Revision;
        _runs.ListForExportAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>()).Returns([done, running]);

        var result = await ConfirmHandler(RentalPermissions.Administrator).Handle(new ConfirmRentProjectBookings([1, 2], "Lauf 1"), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>().Which.Message.Should().Contain(": 2.");
        running.Revision.Should().Be(revision);
        done.Entries.Concat(running.Entries).Should().OnlyContain(entry => entry.ExportedAt == null, "nichts wird bestätigt");
    }

    [Fact]
    public async Task Ein_Eintrag_eines_gescheiterten_Laufs_wird_nicht_bestaetigt()
    {
        var failed = Run(keys: [3], state: RunState.Failed);
        _runs.ListForExportAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>()).Returns([failed]);

        var result = await ConfirmHandler(RentalPermissions.Administrator).Handle(new ConfirmRentProjectBookings([3], "Lauf 1"), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        failed.Entries.Should().OnlyContain(entry => entry.ExportedAt == null);
    }

    [Fact]
    public async Task Ein_Eintrag_vor_dem_Stichtag_wird_nicht_bestaetigt()
    {
        var old = Run(keys: [4], taskDateFrom: new DateOnly(2024, 6, 30));
        _runs.ListForExportAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>()).Returns([old]);

        var result = await ConfirmHandler(RentalPermissions.Administrator).Handle(new ConfirmRentProjectBookings([4], "Lauf 1"), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>().Which.Message.Should().Contain(": 4.");
        old.Entries.Should().OnlyContain(entry => entry.ExportedAt == null);
    }

    [Fact]
    public async Task Die_Bestaetigung_setzt_Zeitpunkt_und_Bezug_ueber_mehrere_Laeufe()
    {
        var first = Run(keys: [1, 2]);
        var second = Run(keys: [3]);
        _runs.ListForExportAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>()).Returns([first, second]);

        var result = await ConfirmHandler(RentalPermissions.Administrator)
            .Handle(new ConfirmRentProjectBookings([3, 1, 2, 1], "XSD-2026-12-02"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        first.Entries.Concat(second.Entries).Should().OnlyContain(entry => entry.ExportedAt == _now && entry.ExportReference == "XSD-2026-12-02");
        await _runs.Received(1).ListForExportAsync(
            Arg.Is<IReadOnlyCollection<long>>(keys => keys.SequenceEqual(new long[] { 1, 2, 3 })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Eine_wiederholte_Bestaetigung_behaelt_den_ersten_Bezug()
    {
        // Behebt den Doppelfehler des Originals: ein bestätigter Satz bleibt bestätigt und wird nie erneut offen geliefert.
        var run = Run(keys: [5]);
        _runs.ListForExportAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>()).Returns([run]);
        var handler = ConfirmHandler(RentalPermissions.Administrator);
        await handler.Handle(new ConfirmRentProjectBookings([5], "erster"), CancellationToken.None);
        _clock.UtcNow.Returns(_now.AddHours(1));

        var result = await handler.Handle(new ConfirmRentProjectBookings([5], "zweiter"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var entry = run.Entries.Should().ContainSingle().Subject;
        entry.ExportReference.Should().Be("erster");
        entry.ExportedAt.Should().Be(_now);
    }

    [Fact]
    public async Task Ein_leerer_Bezug_wird_auch_ohne_Pruefung_abgelehnt()
    {
        var run = Run(keys: [7]);
        _runs.ListForExportAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>()).Returns([run]);

        var result = await ConfirmHandler(RentalPermissions.Administrator).Handle(new ConfirmRentProjectBookings([7], "  "), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        run.Entries.Should().OnlyContain(entry => entry.ExportedAt == null);
    }

    [Fact]
    public void Die_Pruefung_der_Bestaetigung_verlangt_Schluessel_und_Bezug()
    {
        var validator = new ConfirmRentProjectBookingsValidator();

        validator.Validate(new ConfirmRentProjectBookings([], "Lauf")).IsValid.Should().BeFalse();
        validator.Validate(new ConfirmRentProjectBookings([0], "Lauf")).IsValid.Should().BeFalse();
        validator.Validate(new ConfirmRentProjectBookings([1], " ")).IsValid.Should().BeFalse();
        validator.Validate(new ConfirmRentProjectBookings([1], new string('x', 101))).IsValid.Should().BeFalse();
        validator.Validate(new ConfirmRentProjectBookings([.. Enumerable.Range(1, 1001).Select(key => (long)key)], "Lauf")).IsValid.Should().BeFalse();
        validator.Validate(new ConfirmRentProjectBookings([1, 2], new string('x', 100))).IsValid.Should().BeTrue();
    }

    // ----- Hilfen -----

    private enum RunState
    {
        Completed,
        Running,
        Failed,
    }

    private ListRentProjectBookingsHandler ListHandler(params string[] permissions) =>
        new(_store, RentalSettings.Default, new RentTestUser(permissions), _items, _names, _pricing, _logger);

    private ConfirmRentProjectBookingsHandler ConfirmHandler(params string[] permissions) =>
        new(_runs, RentalSettings.Default, _clock, new RentTestUser(permissions));

    private void StorePage(int page, int pageSize, bool hasMore, params RentProjectBookingRow[] rows) =>
        _store.ListProjectBookingsAsync(Arg.Any<RentProjectBookingFilter>(), page, pageSize, Arg.Any<CancellationToken>())
            .Returns(new RentProjectBookingPage(rows, hasMore));

    private static RentProjectBookingRow Row(
        long key,
        RentHistoryEntryKind kind,
        Guid item,
        decimal quantity,
        decimal balance,
        Guid department,
        Guid? branch) =>
        new(
            key,
            kind,
            _runDate,
            new DateOnly(2026, 11, 16),
            250_000 + key,
            1_000_000 + (int)key,
            item,
            kind == RentHistoryEntryKind.Sale ? "Verkauf Absperrgitter" : "Absperrgitter",
            quantity,
            balance,
            department,
            branch,
            _now.AddHours(-2),
            null);

    private static WarehouseItem Item(Guid id, string number) =>
        new(id, number, "Absperrgitter", 3, false, null, null, false, false, false, true);

    /// <summary>Ein Lauf mit je einem Eintrag «Bestand» je Schlüssel.</summary>
    private static RentHistoryRun Run(long[] keys, RunState state = RunState.Completed, DateOnly? taskDateFrom = null)
    {
        var run = RentHistoryRun.Start(_runDate);
        foreach (var key in keys)
        {
            run.Add(new RentHistoryEntryData(
                key,
                RentHistoryEntryKind.Balance,
                RentAccountLineId.New(),
                null,
                Guid.NewGuid(),
                1_000_000 + (int)key,
                null,
                null,
                Guid.NewGuid(),
                _item1,
                "Absperrgitter",
                10m,
                6m,
                4m,
                1m,
                taskDateFrom ?? new DateOnly(2026, 11, 16),
                null,
                _department53,
                null));
        }

        switch (state)
        {
            case RunState.Completed:
                run.Complete(_now.AddHours(-3));
                break;
            case RunState.Failed:
                run.Fail(_now.AddHours(-3));
                break;
            default:
                break;
        }

        return run;
    }
}

internal sealed class RentTestUser(params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _granted = [.. permissions];

    public UserId? Id { get; } = new UserId(Guid.Parse("00000000-0000-7000-8000-000000000012"));

    public string? UserName => "test";

    public TenantId? TenantId { get; } = new TenantId(Guid.Parse("00000000-0000-7000-8000-000000000001"));

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _granted;

    public bool HasPermission(string permission) => _granted.Contains(permission);
}

/// <summary>Hält die Meldungen ab «Warnung» fest.</summary>
internal sealed class RentLedgerTestLogger<T> : ILogger<T>
{
    public List<string> Warnings { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        if (logLevel >= LogLevel.Warning)
        {
            Warnings.Add(formatter(state, exception));
        }
    }
}
