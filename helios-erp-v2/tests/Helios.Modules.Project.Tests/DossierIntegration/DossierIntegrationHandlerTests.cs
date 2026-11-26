using FluentAssertions;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Tests.DossierClosing;
using Helios.Modules.Project.Tests.Dossiers;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Project.Tests.DossierIntegration;

/// <summary>Was das Dossier anderen anbietet (Vertrag 2.3, 2.6, 2.9; Entwurf 6.5, Paket 4).</summary>
public sealed class DossierIntegrationHandlerTests
{
    private static readonly DateOnly Today = DossierClock.Today;

    private readonly InMemoryDossierRepository _repository = new();
    private readonly InMemoryDossierOrderRepository _orders = new();
    private readonly FakeDossierIntegrationReader _reader = new();
    private readonly DossierClock _clock = new();
    private readonly DossierCurrentUser _signedIn = DossierCurrentUser.WithoutPermissions();

    private async Task<Dossier> SeedAsync(int serial, DateOnly? closingDate = null, bool isActive = true, Guid? quotation = null)
    {
        var dossier = Dossier.Open(
            DossierId.New(),
            DossierNumber.Compose(DossierSample.Prefix, serial),
            DossierSample.Header(quotation: quotation, quotationNumber: quotation is null ? null : "QU26-1001"),
            Today);
        if (closingDate is not null)
        {
            dossier.SetClosingDate(closingDate);
        }

        dossier.SetActive(isActive);
        await _repository.AddAsync(dossier);
        return dossier;
    }

    // ---- Fähigkeiten -------------------------------------------------------------

    [Fact]
    public async Task Faehigkeiten_ohne_Adapter_ist_nichts_verfuegbar()
    {
        var handler = new GetDossierCapabilitiesHandler(
            new UnavailableDossierQuotationReader(),
            new UnavailableDossierOrderGateway(),
            new UnavailableDossierRelatedSearch(),
            _signedIn);

        var result = await handler.Handle(new GetDossierCapabilities(), default);

        result.Value.Should().Be(new DossierCapabilitiesDto(false, false, false, false, false, false));
    }

    [Fact]
    public async Task Faehigkeiten_melden_die_angeschlossenen_Ports()
    {
        var orders = Substitute.For<IDossierOrderGateway>();
        orders.IsAvailable.Returns(true);
        var handler = new GetDossierCapabilitiesHandler(new FakeDossierQuotationReader(), orders, new FakeDossierRelatedSearch(), _signedIn);

        var result = await handler.Handle(new GetDossierCapabilities(), default);

        result.Value.Should().Be(new DossierCapabilitiesDto(
            Quotations: true,
            Orders: true,
            RelatedSearch: true,
            Invoices: false,
            RentAccount: false,
            Documents: false));
    }

    [Fact]
    public async Task Faehigkeiten_verlangen_eine_Anmeldung()
    {
        var handler = new GetDossierCapabilitiesHandler(
            new FakeDossierQuotationReader(),
            new UnavailableDossierOrderGateway(),
            new FakeDossierRelatedSearch(),
            DossierCurrentUser.Anonymous());

        var result = await handler.Handle(new GetDossierCapabilities(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- Kurzangaben -------------------------------------------------------------

    [Fact]
    public async Task Kurzangaben_mit_Zustand_auch_inaktiver_und_geloeschter_in_der_Reihenfolge_der_Ids()
    {
        var open = await SeedAsync(1);
        var closed = await SeedAsync(2, closingDate: Today.AddDays(-1));
        var scheduled = await SeedAsync(3, closingDate: Today);
        var inactive = await SeedAsync(4, isActive: false);
        var deleted = await SeedAsync(5);
        deleted.MarkDeleted(DossierClock.Now, "anna");
        var handler = new GetDossierSummariesHandler(_repository, _signedIn, _clock);

        var result = await handler.Handle(
            new GetDossierSummaries([deleted.Id.Value, Guid.NewGuid(), inactive.Id.Value, scheduled.Id.Value, closed.Id.Value, open.Id.Value, open.Id.Value]),
            default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(summary => summary.Id).Should().Equal(
            deleted.Id.Value, inactive.Id.Value, scheduled.Id.Value, closed.Id.Value, open.Id.Value);
        result.Value.Select(summary => (summary.IsActive, summary.IsOpen, summary.IsLocked, summary.IsDeleted)).Should().Equal(
            (true, true, false, true),
            (false, true, true, false),
            (true, true, false, false),
            (true, false, true, false),
            (true, true, false, false));
    }

    [Fact]
    public async Task Kurzangabe_traegt_Ids_und_eigene_Felder_ohne_Anzeigekopien()
    {
        var dossier = await SeedAsync(9, closingDate: Today.AddDays(3), quotation: DossierSample.Quotation);

        var result = await new GetDossierSummariesHandler(_repository, _signedIn, _clock)
            .Handle(new GetDossierSummaries([dossier.Id.Value]), default);

        result.Value.Should().ContainSingle().Which.Should().Be(new DossierSummaryDto(
            dossier.Id.Value,
            DossierNumber.Compose(DossierSample.Prefix, 9),
            "Umzug",
            string.Empty,
            string.Empty,
            DossierSample.Department,
            DossierSample.Branch,
            DossierSample.Customer,
            new BusinessResponsibles(DossierSample.Anna, DossierSample.Vera, DossierSample.Beat),
            DossierSample.OrderDate,
            DossierSample.Quotation,
            IsActive: true,
            IsOpen: true,
            ClosingDate: Today.AddDays(3),
            IsLocked: false,
            IsDeleted: false));
    }

    [Fact]
    public async Task Kurzangaben_ohne_Ids_sind_leer_und_verlangen_eine_Anmeldung()
    {
        var empty = await new GetDossierSummariesHandler(_repository, _signedIn, _clock).Handle(new GetDossierSummaries([]), default);
        var anonymous = await new GetDossierSummariesHandler(_repository, DossierCurrentUser.Anonymous(), _clock)
            .Handle(new GetDossierSummaries([Guid.NewGuid()]), default);

        empty.Value.Should().BeEmpty();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public void Kurzangaben_hoechstens_200_Ids()
    {
        var validator = new GetDossierSummariesValidator();

        validator.Validate(new GetDossierSummaries(Enumerable.Range(0, 200).Select(_ => Guid.NewGuid()).ToList())).IsValid.Should().BeTrue();
        validator.Validate(new GetDossierSummaries(Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList())).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Dossiers_zur_Offerte_ohne_geloeschte()
    {
        var first = await SeedAsync(1, quotation: DossierSample.Quotation);
        var second = await SeedAsync(2, quotation: DossierSample.Quotation, closingDate: Today.AddDays(-5));
        var deleted = await SeedAsync(3, quotation: DossierSample.Quotation);
        deleted.MarkDeleted(DossierClock.Now, "anna");
        await SeedAsync(4);

        var result = await new FindDossiersByQuotationHandler(_repository, _signedIn, _clock)
            .Handle(new FindDossiersByQuotation(DossierSample.Quotation), default);

        result.Value.Select(summary => summary.Id).Should().BeEquivalentTo(new[] { first.Id.Value, second.Id.Value });
        result.Value.Single(summary => summary.Id == second.Id.Value).IsLocked.Should().BeTrue();
        new FindDossiersByQuotationValidator().Validate(new FindDossiersByQuotation(Guid.Empty)).IsValid.Should().BeFalse();
    }

    // ---- Kennzeichen der Auftrags-Checkliste ---------------------------------------

    [Fact]
    public async Task Kennzeichen_der_Auftrags_Checkliste_je_verknuepftem_Auftrag()
    {
        var dossier = await SeedAsync(1);
        var serialChecklist = Guid.NewGuid();
        var plainChecklist = Guid.NewGuid();
        _reader.Checklists[serialChecklist] = new ChecklistSerialInvoiceFlags(serialChecklist, IsSerialInvoice: true, IsPreliminaryPayment: true);
        _reader.Checklists[plainChecklist] = new ChecklistSerialInvoiceFlags(plainChecklist, IsSerialInvoice: false, IsPreliminaryPayment: false);
        var serialOrder = Guid.NewGuid();
        var plainOrder = Guid.NewGuid();
        var withoutChecklist = Guid.NewGuid();
        var unknownChecklistOrder = Guid.NewGuid();
        var notLinked = Guid.NewGuid();
        var unknownChecklist = Guid.NewGuid();
        _orders.Link(dossier.Id, serialOrder, serialChecklist);
        _orders.Link(dossier.Id, plainOrder, plainChecklist);
        _orders.Link(dossier.Id, withoutChecklist, null);
        _orders.Link(dossier.Id, unknownChecklistOrder, unknownChecklist);
        var handler = new GetOrderChecklistFlagsHandler(_orders, _reader, _signedIn);

        var result = await handler.Handle(
            new GetOrderChecklistFlags([notLinked, plainOrder, serialOrder, withoutChecklist, unknownChecklistOrder, serialOrder]),
            default);

        result.Value.Should().Equal(
            new OrderChecklistFlagsDto(plainOrder, dossier.Id.Value, plainChecklist, false, false),
            new OrderChecklistFlagsDto(serialOrder, dossier.Id.Value, serialChecklist, true, true),
            new OrderChecklistFlagsDto(withoutChecklist, dossier.Id.Value, null, false, false),
            new OrderChecklistFlagsDto(unknownChecklistOrder, dossier.Id.Value, unknownChecklist, false, false));
        _orders.RequestedOrders.Should().ContainSingle().Which.Should().HaveCount(5);
        _reader.RequestedChecklists.Should().ContainSingle().Which.Should().HaveCount(3);
    }

    [Fact]
    public async Task Kennzeichen_ohne_Auftraege_fragen_nichts_ab()
    {
        var result = await new GetOrderChecklistFlagsHandler(_orders, _reader, _signedIn).Handle(new GetOrderChecklistFlags([]), default);
        var anonymous = await new GetOrderChecklistFlagsHandler(_orders, _reader, DossierCurrentUser.Anonymous())
            .Handle(new GetOrderChecklistFlags([Guid.NewGuid()]), default);

        result.Value.Should().BeEmpty();
        _orders.RequestedOrders.Should().BeEmpty();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        new GetOrderChecklistFlagsValidator()
            .Validate(new GetOrderChecklistFlags(Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList()))
            .IsValid.Should().BeFalse();
    }

    // ---- Buchhaltung ---------------------------------------------------------------

    [Fact]
    public async Task Projektstamm_fuer_die_Buchhaltung_seitenweise_mit_Gesamtzahl()
    {
        var created = new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
        var modified = new DateTimeOffset(2026, 11, 24, 16, 0, 0, TimeSpan.Zero);
        var first = await SeedAsync(1);
        first.SetCreated(created, "anna");
        var second = await SeedAsync(2, closingDate: Today);
        second.SetCreated(created, "anna");
        second.SetModified(modified, "beat");
        var third = await SeedAsync(3);
        third.SetCreated(created, "anna");
        third.MarkDeleted(DossierClock.Now, "anna");
        _reader.ChangedCount = 3;
        var since = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
        var handler = new ListDossierLedgerRecordsHandler(_repository, _reader, _signedIn);

        var page1 = await handler.Handle(new ListDossierLedgerRecords(since, 1, 2), default);
        var page2 = await handler.Handle(new ListDossierLedgerRecords(since, 2, 2), default);

        _reader.CountedSince.Should().Be(since);
        page1.Value.TotalCount.Should().Be(3);
        page1.Value.Items.Should().HaveCount(2);
        page1.Value.Items[0].ChangedAt.Should().Be(created);
        page1.Value.Items[1].Should().Be(new DossierLedgerRecordDto(
            second.Id.Value,
            DossierNumber.Compose(DossierSample.Prefix, 2),
            "Umzug",
            string.Empty,
            string.Empty,
            DossierSample.Customer,
            Today,
            Today,
            new BusinessResponsibles(DossierSample.Anna, DossierSample.Vera, DossierSample.Beat),
            DossierSample.Department,
            DossierSample.Branch,
            IsActive: true,
            IsDeleted: false,
            CreatedAt: created,
            ChangedAt: modified));
        page2.Value.Items.Should().ContainSingle().Which.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Projektstamm_ohne_Aenderungen_und_mit_begrenzter_Seite()
    {
        await SeedAsync(1);
        var handler = new ListDossierLedgerRecordsHandler(_repository, _reader, _signedIn);

        var none = await handler.Handle(new ListDossierLedgerRecords(DateTimeOffset.UnixEpoch, 1, 50), default);
        _reader.ChangedCount = 1;
        var capped = await handler.Handle(new ListDossierLedgerRecords(DateTimeOffset.UnixEpoch, 0, 10_000), default);

        none.Value.Items.Should().BeEmpty();
        none.Value.TotalCount.Should().Be(0);
        capped.Value.Page.Should().Be(1);
        capped.Value.PageSize.Should().Be(DossierIntegrationLimits.MaxLedgerPageSize);
        capped.Value.Items.Should().HaveCount(1);
    }

    // ---- Alte Schlüssel ------------------------------------------------------------

    [Fact]
    public async Task Alte_Schluessel_werden_gebuendelt_aufgeloest()
    {
        var id = Guid.NewGuid();
        _reader.LegacyIds[4711] = id;
        var handler = new ResolveDossierLegacyIdsHandler(_reader, _signedIn);

        var result = await handler.Handle(new ResolveDossierLegacyIds([4711, 4711, 0, -3, 815]), default);
        var empty = await handler.Handle(new ResolveDossierLegacyIds([0]), default);

        result.Value.Should().Equal(new Dictionary<int, Guid> { [4711] = id });
        _reader.RequestedLegacyIds.Should().ContainSingle().Which.Should().BeEquivalentTo(new[] { 4711, 815 });
        empty.Value.Should().BeEmpty();
        new ResolveDossierLegacyIdsValidator()
            .Validate(new ResolveDossierLegacyIds(Enumerable.Range(1, 201).ToList()))
            .IsValid.Should().BeFalse();
    }
}
