using FluentAssertions;
using FluentValidation.TestHelper;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Accounts;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Tests.Rental.Domain;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Accounts;

/// <summary>Suche, Laden, Journal und Fähigkeiten der Maske «Mietkonto» (R-20 bis R-26, F-01, F-02, F-14).</summary>
public sealed class RentAccountQueryTests
{
    private readonly RentAccountTestKit _kit = new();

    [Fact]
    public async Task Suche_verlangt_das_Leserecht()
    {
        var handler = SearchHandler(RentAccountTestKit.User());

        var result = await handler.Handle(Search(RentBalanceFilter.Open), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Nicht_Administratoren_suchen_immer_im_eigenen_Bereich_R21()
    {
        var handler = SearchHandler(RentAccountTestKit.User(RentalPermissions.View));

        await handler.Handle(Search(RentBalanceFilter.Open, RentAccountTestKit.OtherDepartmentId), CancellationToken.None);

        _kit.Store.LastFilter!.DepartmentId.Should().Be(RentAccountTestKit.DepartmentId);
    }

    [Fact]
    public async Task Administratoren_waehlen_den_Bereich_frei_leer_ist_alle()
    {
        var handler = SearchHandler(RentAccountTestKit.User(RentalPermissions.View, RentalPermissions.Administrator));

        await handler.Handle(Search(RentBalanceFilter.All, RentAccountTestKit.OtherDepartmentId), CancellationToken.None);
        _kit.Store.LastFilter!.DepartmentId.Should().Be(RentAccountTestKit.OtherDepartmentId);

        await handler.Handle(Search(RentBalanceFilter.All), CancellationToken.None);
        _kit.Store.LastFilter!.DepartmentId.Should().BeNull();
    }

    [Fact]
    public async Task Trefferzeilen_tragen_Kunde_Artikel_und_Saldo_der_Summen()
    {
        var accountId = Guid.NewGuid();
        _kit.Store.SearchResult = new RentSearchPage(
            [new RentSearchRow(accountId, RentAccountTestKit.CustomerId, RentSamples.OrderId, 30_000_001, new DateOnly(2026, 11, 2), 20_260_001, RentAccountTestKit.RentItemId, 12m, 4.5m)],
            51,
            123.5m);
        var handler = SearchHandler(RentAccountTestKit.User(RentalPermissions.View));

        var result = await handler.Handle(Search(RentBalanceFilter.Open), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.TotalBalance.Should().Be(123.5m);
        result.Value.Rows.TotalCount.Should().Be(51);
        result.Value.Rows.TotalPages.Should().Be(2);
        var row = result.Value.Rows.Items.Should().ContainSingle().Subject;
        row.CustomerNumber.Should().Be(10_234);
        row.CustomerName.Should().Be("Muster AG");
        row.ItemNumber.Should().Be("M-100");
        row.ItemName.Should().Be("Absperrgitter");
        row.Balance.Should().Be(7.5m);
    }

    [Fact]
    public void Saldo_Status_ist_Pflicht_und_die_Seite_begrenzt_F01()
    {
        var validator = new SearchRentAccountsValidator();

        validator.TestValidate(Search((RentBalanceFilter)0)).ShouldHaveValidationErrorFor(query => query.Criteria.Balance);
        validator.TestValidate(Search(RentBalanceFilter.Open) with { PageSize = SearchRentAccounts.MaxPageSize + 1 }).ShouldHaveValidationErrorFor(query => query.PageSize);
        validator.TestValidate(Search(RentBalanceFilter.Open)).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task Laden_lehnt_mehr_als_MaxSelection_Zeilen_ab_R25()
    {
        var keys = Enumerable.Range(0, _kit.Settings.MaxSelection + 1).Select(_ => new RentSelectionKey(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())).ToList();

        var result = await _kit.LoadHandler(RentAccountTestKit.User(RentalPermissions.View)).Handle(new LoadRentAccounts(keys), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(RentalErrors.SelectionTooLargeRule);
        _kit.Store.ListLinesCalls.Should().Be(0);
    }

    [Fact]
    public async Task Laden_zeigt_Uebersicht_mit_allen_Positionen_von_Auftrag_und_Artikel_und_Kunde_im_Kopf_R25_R26()
    {
        var first = _kit.Line(delivered: 10m, taskNumber: 2);
        var second = _kit.Line(delivered: 5m, taskNumber: 1);
        RentSamples.Return(second, 5m);
        var otherItem = _kit.Line(delivered: 3m, itemId: Guid.NewGuid());

        var result = await _kit.LoadHandler(RentAccountTestKit.User(RentalPermissions.View)).Handle(
            new LoadRentAccounts([RentAccountTestKit.KeyOf(first)]),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var account = result.Value.Should().ContainSingle().Subject;
        account.CustomerName.Should().Be("Muster AG");
        account.CustomerNumber.Should().Be(10_234);
        account.Lines.Select(line => line.Id).Should().Equal(second.Id.Value, first.Id.Value);
        account.Lines.Should().NotContain(line => line.Id == otherItem.Id.Value);
        var overview = account.Overview.Should().ContainSingle().Subject;
        overview.Quantity.Should().Be(15m);
        overview.ReturnedQuantity.Should().Be(5m);
        overview.Balance.Should().Be(10m);
        overview.DossierNumber.Should().Be(20_260_001);
    }

    [Fact]
    public async Task Aktionen_folgen_Regel_und_Recht_R11_R12_R14()
    {
        var open = _kit.Line(delivered: 4m, taskNumber: 1);
        var settled = _kit.Line(delivered: 2m, taskNumber: 2);
        RentSamples.Return(settled, 2m);
        var closed = _kit.Line(delivered: 1m, taskNumber: 3);
        closed.Close(RentCloseReason.Manual, RentSamples.Now);
        var key = RentAccountTestKit.KeyOf(open);

        var manager = await _kit.LoadHandler(RentAccountTestKit.User(RentalPermissions.View, RentalPermissions.Manage, RentalPermissions.Edit))
            .Handle(new LoadRentAccounts([key]), CancellationToken.None);
        var reader = await _kit.LoadHandler(RentAccountTestKit.User(RentalPermissions.View)).Handle(new LoadRentAccounts([key]), CancellationToken.None);

        var lines = manager.Value.Single().Lines.ToDictionary(line => line.Id);
        lines[open.Id.Value].Should().Match<RentLineDto>(line => line.CanClose && line.CanSell && line.CanBook && !line.CanOpen);
        lines[settled.Id.Value].Should().Match<RentLineDto>(line => !line.CanClose && !line.CanSell && line.CanBook && !line.CanOpen);
        lines[closed.Id.Value].Should().Match<RentLineDto>(line => !line.CanClose && !line.CanSell && !line.CanBook && line.CanOpen);
        reader.Value.Single().Lines.Should().OnlyContain(line => !line.CanClose && !line.CanOpen && !line.CanSell && !line.CanBook);
    }

    [Fact]
    public async Task Verkauf_wird_nicht_angeboten_solange_der_Auftrag_nicht_angeschlossen_ist()
    {
        var line = _kit.Line();
        _kit.Orders.IsAvailable.Returns(false);

        var result = await _kit.LoadHandler(RentAccountTestKit.User(RentalPermissions.View, RentalPermissions.Edit))
            .Handle(new LoadRentAccounts([RentAccountTestKit.KeyOf(line)]), CancellationToken.None);

        result.Value.Single().Lines.Single().CanSell.Should().BeFalse();
    }

    [Fact]
    public async Task Laden_beachtet_den_Bereich_des_Benutzers_ueber_Auftrag_oder_Dispositionsbereich_R21()
    {
        var foreign = _kit.Line(orderId: Guid.NewGuid(), departmentId: RentAccountTestKit.OtherDepartmentId);
        var scheduled = _kit.Line(orderId: Guid.NewGuid(), departmentId: RentAccountTestKit.OtherDepartmentId, schedulingDepartmentId: RentAccountTestKit.DepartmentId);

        var result = await _kit.LoadHandler(RentAccountTestKit.User(RentalPermissions.View))
            .Handle(new LoadRentAccounts([RentAccountTestKit.KeyOf(foreign), RentAccountTestKit.KeyOf(scheduled)]), CancellationToken.None);

        result.Value.Single().Lines.Select(line => line.Id).Should().Equal(scheduled.Id.Value);
    }

    [Fact]
    public async Task Fakturiert_bis_kommt_aus_der_Rechnung_wenn_angeschlossen()
    {
        var line = _kit.Line();
        _kit.Invoiced.IsAvailable.Returns(true);
        _kit.Invoiced.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<RentLineBilling>>([new RentLineBilling(line.Id.Value, new DateOnly(2026, 11, 30), Guid.NewGuid(), false)]));

        var result = await _kit.LoadHandler(RentAccountTestKit.User(RentalPermissions.View)).Handle(new LoadRentAccounts([RentAccountTestKit.KeyOf(line)]), CancellationToken.None);

        result.Value.Single().Lines.Single().InvoicedThrough.Should().Be(new DateOnly(2026, 11, 30));
    }

    [Fact]
    public async Task Journal_zeigt_alle_Buchungen_nach_Valuta_und_Datum_absteigend_F02()
    {
        var line = _kit.Line(delivered: 10m);
        line.Return(RentJournalEntryId.New(), 2m, new DateOnly(2026, 11, 5), "Rücknahme", RentEntrySource.Manual, null, RentSamples.Now);
        line.Deliver(RentJournalEntryId.New(), 1m, new DateOnly(2026, 11, 4), "Lieferung", RentEntrySource.Manual, null, null, RentSamples.Now);
        // Artikel ohne Text im Artikelstamm: das Original liess solche Buchungen weg (F-02).
        _kit.Items.Items.Remove(RentAccountTestKit.RentItemId);

        var result = await JournalHandler(RentAccountTestKit.User(RentalPermissions.View)).Handle(new ListRentJournal(line.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(entry => entry.ValueDate).Should().Equal(new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 4), new DateOnly(2026, 11, 3));
        result.Value[0].MoveType.Should().Be(RentMoveType.Return);
        result.Value.Should().OnlyContain(entry => entry.ItemName == string.Empty);
    }

    [Fact]
    public async Task Journal_einer_unbekannten_oder_fremden_Position_ist_nicht_gefunden()
    {
        var foreign = _kit.Line(orderId: Guid.NewGuid(), departmentId: RentAccountTestKit.OtherDepartmentId);
        var handler = JournalHandler(RentAccountTestKit.User(RentalPermissions.View));

        (await handler.Handle(new ListRentJournal(Guid.NewGuid()), CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        (await handler.Handle(new ListRentJournal(foreign.Id.Value), CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Faehigkeiten_melden_Rechte_Ports_Bereich_des_Benutzers_und_die_Obergrenze_der_Auswahl_R25()
    {
        var handler = new GetRentalCapabilitiesHandler(
            _kit.Names,
            _kit.Items,
            _kit.Orders,
            _kit.Pricing,
            _kit.Invoiced,
            _kit.Serials,
            _kit.Settings with { MaxSelection = 120 },
            RentAccountTestKit.User(RentalPermissions.View, RentalPermissions.Manage));

        var result = await handler.Handle(new GetRentalCapabilities(), CancellationToken.None);

        // Die Maske nimmt die Obergrenze vom Server (Einstellung), nicht aus einer eigenen Zahl.
        result.Value.Should().Be(new RentalCapabilitiesDto(true, true, true, true, false, false, false, true, false, RentAccountTestKit.DepartmentId, 120));
    }

    [Fact]
    public async Task Journal_einer_Position_der_Art_Kundenlager_ist_nicht_gefunden_R20()
    {
        var line = _kit.Line(orderId: Guid.NewGuid(), account: _kit.StorageAccount());

        var result = await JournalHandler(RentAccountTestKit.User(RentalPermissions.View, RentalPermissions.Administrator))
            .Handle(new ListRentJournal(line.Id.Value), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    private static SearchRentAccounts Search(RentBalanceFilter balance, Guid? departmentId = null) =>
        new(new RentSearchCriteria(departmentId, null, null, null, null, null, balance), 1, SearchRentAccounts.DefaultPageSize);

    private SearchRentAccountsHandler SearchHandler(Helios.Shared.Domain.Abstractions.ICurrentUser user) =>
        new(_kit.Store, _kit.Names, _kit.Items, user);

    private ListRentJournalHandler JournalHandler(Helios.Shared.Domain.Abstractions.ICurrentUser user) =>
        new(_kit.Store, _kit.Names, _kit.Items, user);
}
