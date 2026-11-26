using FluentAssertions;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierClosing;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Tests.Dossiers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Tests.DossierClosing;

/// <summary>Abschlussprüfung, Abschlussdatum und Sperrzustand (R-26 bis R-29, Entwurf 8.4 Paket 4).</summary>
public sealed class DossierClosingHandlerTests
{
    private static readonly DateOnly Today = DossierClock.Today;

    private readonly InMemoryDossierRepository _repository = new();
    private readonly InMemoryDossierOrderRepository _orders = new();
    private readonly FakeDossierClosingFacts _facts = new();
    private readonly FakeDossierUserReader _users = DossierSample.Users();
    private readonly DossierClock _clock = new();

    private async Task<Dossier> SeedAsync(DateOnly? closingDate = null, bool isActive = true)
    {
        var dossier = DossierSample.Open();
        if (closingDate is not null)
        {
            dossier.SetClosingDate(closingDate);
        }

        dossier.SetActive(isActive);
        await _repository.AddAsync(dossier);
        return dossier;
    }

    private static DossierCurrentUser User(params string[] permissions) => new(DossierSample.Anna, permissions);

    private static DossierCurrentUser Closer() => User(DossierPermissions.View, DossierPermissions.Close);

    private static DossierCurrentUser Changer() => User(DossierPermissions.View, DossierPermissions.ChangeClosing);

    private static DossierCurrentUser BothRights() => User(DossierPermissions.View, DossierPermissions.Close, DossierPermissions.ChangeClosing);

    private SetDossierClosingDateHandler Set(ICurrentUser user, IDossierUserReader? users = null) =>
        new(_repository, _orders, _facts, users ?? _users, user);

    private GetDossierClosingHandler Get(ICurrentUser user) => new(_repository, _facts, _users, user);

    private void AnnaCanLockCustomers() =>
        _users.Users[DossierSample.Anna] = _users.Users[DossierSample.Anna] with { CanLockCustomers = true };

    // ---- Abschlussprüfung lesen ------------------------------------------------

    [Fact]
    public async Task Pruefung_liefert_fruehestes_Datum_Mietkonto_und_Versionsmarke()
    {
        var dossier = await SeedAsync();
        _facts.Facts = FakeDossierClosingFacts.Complete(latestTask: new DateOnly(2026, 11, 20), latestInvoice: new DateOnly(2026, 11, 28), openRentItems: true);

        var result = await Get(BothRights()).Handle(new GetDossierClosing(dossier.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new DossierClosingDto(
            ClosingDate: null,
            EarliestClosingDate: new DateOnly(2026, 11, 28),
            HasOpenRentItems: true,
            FactsComplete: true,
            CanSet: true,
            CanChange: true,
            Version: dossier.Version));
    }

    [Fact]
    public async Task Pruefung_ohne_angeschlossene_Module_meldet_unvollstaendige_Fakten()
    {
        var dossier = await SeedAsync();

        var result = await Get(Closer()).Handle(new GetDossierClosing(dossier.Id.Value), default);

        result.Value.FactsComplete.Should().BeFalse();
        result.Value.EarliestClosingDate.Should().BeNull();
        result.Value.HasOpenRentItems.Should().BeFalse();
        result.Value.CanSet.Should().BeTrue();
        result.Value.CanChange.Should().BeFalse();
    }

    [Fact]
    public async Task Pruefung_Kennzeichen_Kann_Kunde_sperren_erlaubt_beides()
    {
        var dossier = await SeedAsync();
        AnnaCanLockCustomers();

        var result = await Get(User(DossierPermissions.View)).Handle(new GetDossierClosing(dossier.Id.Value), default);

        result.Value.CanSet.Should().BeTrue();
        result.Value.CanChange.Should().BeTrue();
    }

    [Fact]
    public async Task Pruefung_inaktives_Dossier_ist_nur_lesbar()
    {
        var dossier = await SeedAsync(closingDate: Today.AddDays(-3), isActive: false);

        var result = await Get(BothRights()).Handle(new GetDossierClosing(dossier.Id.Value), default);

        result.Value.ClosingDate.Should().Be(Today.AddDays(-3));
        result.Value.CanSet.Should().BeFalse();
        result.Value.CanChange.Should().BeFalse();
    }

    [Fact]
    public async Task Pruefung_verlangt_das_Leserecht_und_ein_vorhandenes_Dossier()
    {
        var dossier = await SeedAsync();
        var deleted = await SeedAsync();
        deleted.MarkDeleted(DossierClock.Now, "anna");

        var forbidden = await Get(User(DossierPermissions.Close)).Handle(new GetDossierClosing(dossier.Id.Value), default);
        var unknown = await Get(BothRights()).Handle(new GetDossierClosing(Guid.NewGuid()), default);
        var gone = await Get(BothRights()).Handle(new GetDossierClosing(deleted.Id.Value), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(DossierPermissions.View);
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Abschlussdatum setzen, ändern, entfernen --------------------------------

    [Fact]
    public async Task Erstes_Datum_setzt_wer_close_hat()
    {
        var dossier = await SeedAsync();
        var date = Today.AddDays(5);

        var result = await Set(Closer()).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, date), default);

        result.IsSuccess.Should().BeTrue();
        dossier.ClosingDate.Should().Be(date);
        dossier.StateOn(Today).Should().Be(DossierState.ClosingScheduled);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Erstes_Datum_ohne_close_wird_abgelehnt()
    {
        var dossier = await SeedAsync();

        var result = await Set(Changer()).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(DossierPermissions.Close);
        dossier.ClosingDate.Should().BeNull();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Bestehendes_Datum_aendert_nur_wer_changeclosing_hat()
    {
        var dossier = await SeedAsync(closingDate: Today.AddDays(-10));
        var command = new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today.AddDays(1));

        var denied = await Set(Closer()).Handle(command, default);
        var allowed = await Set(Changer()).Handle(command, default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(DossierPermissions.ChangeClosing);
        allowed.IsSuccess.Should().BeTrue();
        dossier.ClosingDate.Should().Be(Today.AddDays(1));
    }

    [Fact]
    public async Task Leeres_Datum_oeffnet_wieder_ohne_Pruefung_der_Fakten()
    {
        var dossier = await SeedAsync(closingDate: Today.AddDays(-10));
        _orders.Link(dossier.Id, Guid.NewGuid(), null);

        var result = await Set(Changer()).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, null), default);

        result.IsSuccess.Should().BeTrue();
        dossier.ClosingDate.Should().BeNull();
        dossier.IsLockedOn(Today).Should().BeFalse();
        _facts.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Kennzeichen_Kann_Kunde_sperren_erlaubt_setzen_und_aendern()
    {
        var dossier = await SeedAsync();
        AnnaCanLockCustomers();
        var viewer = User(DossierPermissions.View);

        var first = await Set(viewer).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today), default);
        var changed = await Set(viewer).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today.AddDays(2)), default);

        first.IsSuccess.Should().BeTrue();
        changed.IsSuccess.Should().BeTrue();
        dossier.ClosingDate.Should().Be(Today.AddDays(2));
    }

    [Fact]
    public async Task Kennzeichen_zaehlt_nicht_ohne_angeschlossenen_Benutzer_Port()
    {
        var dossier = await SeedAsync();
        var users = new FakeDossierUserReader { IsAvailable = false };
        users.Users[DossierSample.Anna] = DossierSample.User(DossierSample.Anna, "Anna", DossierSample.Department) with { CanLockCustomers = true };

        var result = await Set(User(DossierPermissions.View), users).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Gesperrter_Benutzer_mit_Kennzeichen_erhaelt_kein_Recht()
    {
        var dossier = await SeedAsync();
        _users.Users[DossierSample.Anna] = _users.Users[DossierSample.Anna] with { CanLockCustomers = true, IsLocked = true };

        var result = await Set(User(DossierPermissions.View)).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Ohne_Leserecht_nichts()
    {
        var dossier = await SeedAsync();

        var result = await Set(User(DossierPermissions.Close, DossierPermissions.ChangeClosing))
            .Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(DossierPermissions.View);
    }

    [Fact]
    public async Task Fremde_Aenderung_ergibt_einen_Konflikt()
    {
        var dossier = await SeedAsync();

        var result = await Set(BothRights()).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version + 1, Today), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        dossier.ClosingDate.Should().BeNull();
    }

    [Fact]
    public async Task Unbekanntes_Dossier_gibt_es_nicht()
    {
        var result = await Set(BothRights()).Handle(new SetDossierClosingDate(Guid.NewGuid(), 0, Today), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Dasselbe_Datum_noch_einmal_aendert_nichts()
    {
        var dossier = await SeedAsync(closingDate: Today);

        var result = await Set(Closer()).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Updates.Should().Be(0);
        _facts.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Inaktives_Dossier_laesst_sich_nicht_abschliessen()
    {
        var dossier = await SeedAsync(isActive: false);

        var result = await Set(BothRights()).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("project.dossier.closing_inactive");
        dossier.ClosingDate.Should().BeNull();
    }

    [Fact]
    public async Task Ohne_angeschlossene_Module_laesst_sich_ein_Dossier_ohne_Auftraege_abschliessen()
    {
        var dossier = await SeedAsync();

        var result = await Set(Closer()).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today.AddDays(-1)), default);

        result.IsSuccess.Should().BeTrue();
        dossier.ClosingDate.Should().Be(Today.AddDays(-1));
        dossier.IsLockedOn(Today).Should().BeTrue();
        _facts.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Ohne_angeschlossene_Module_verhindert_eine_eigene_Verknuepfung_den_Abschluss()
    {
        var dossier = await SeedAsync();
        _orders.Link(dossier.Id, Guid.NewGuid(), null);

        var result = await Set(Closer()).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("project.dossier.closing_facts_incomplete");
        dossier.ClosingDate.Should().BeNull();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Auftraege_bekannt_aber_Rechnung_nicht_verhindert_den_Abschluss_eines_Dossiers_mit_Auftraegen()
    {
        var dossier = await SeedAsync();
        _facts.Facts = new DossierClosingFacts(new DateOnly(2026, 11, 1), null, false, 2, OrdersKnown: true, InvoicesKnown: false, RentAccountKnown: false);
        var other = await SeedAsync();

        var withOrders = await Set(Closer()).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today), default);
        _facts.Facts = _facts.Facts with { OrderCount = 0, LatestOrderTaskDate = null };
        var withoutOrders = await Set(Closer()).Handle(new SetDossierClosingDate(other.Id.Value, other.Version, Today), default);

        withOrders.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("project.dossier.closing_facts_incomplete");
        withoutOrders.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Offenes_Mietartikelkonto_verhindert_den_Abschluss()
    {
        var dossier = await SeedAsync();
        _facts.Facts = FakeDossierClosingFacts.Complete(openRentItems: true);

        var result = await Set(Closer()).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, Today), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("project.dossier.closing_open_rent_items");
        error.Message.Should().Contain("Offenes Mietartikelkonto");
    }

    [Fact]
    public async Task Datum_vor_dem_fruehesten_ist_ein_Feldfehler_mit_dem_fruehesten_Datum()
    {
        var dossier = await SeedAsync();
        _facts.Facts = FakeDossierClosingFacts.Complete(latestTask: new DateOnly(2026, 12, 3), latestInvoice: new DateOnly(2026, 11, 30));

        var tooEarly = await Set(Closer()).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, new DateOnly(2026, 12, 2)), default);
        var exactly = await Set(Closer()).Handle(new SetDossierClosingDate(dossier.Id.Value, dossier.Version, new DateOnly(2026, 12, 3)), default);

        var error = tooEarly.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Subject;
        error.PropertyName.Should().Be(nameof(SetDossierClosingDate.ClosingDate));
        error.Message.Should().EndWith("Frühestes Abschlussdatum ist: 03.12.2026.");
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("project.dossier.closing_before_earliest");
        exactly.IsSuccess.Should().BeTrue();
        dossier.ClosingDate.Should().Be(new DateOnly(2026, 12, 3));
    }

    [Fact]
    public void Validierung_lehnt_das_leere_Datum_des_Altsystems_ab()
    {
        var validator = new SetDossierClosingDateValidator();

        validator.Validate(new SetDossierClosingDate(Guid.NewGuid(), 1, new DateOnly(1900, 1, 1))).IsValid.Should().BeFalse();
        validator.Validate(new SetDossierClosingDate(Guid.NewGuid(), 1, default(DateOnly))).IsValid.Should().BeFalse();
        validator.Validate(new SetDossierClosingDate(Guid.Empty, 1, Today)).IsValid.Should().BeFalse();
        validator.Validate(new SetDossierClosingDate(Guid.NewGuid(), 1, null)).IsValid.Should().BeTrue();
        validator.Validate(new SetDossierClosingDate(Guid.NewGuid(), 1, Today)).IsValid.Should().BeTrue();
    }

    // ---- Sperrzustand ------------------------------------------------------------

    [Fact]
    public async Task Sperrzustand_ab_dem_Tag_nach_dem_Abschlussdatum_und_bei_inaktiv()
    {
        var closedYesterday = await SeedAsync(closingDate: Today.AddDays(-1));
        var closingToday = await SeedAsync(closingDate: Today);
        var inactive = await SeedAsync(isActive: false);
        var handler = new GetDossierLockStateHandler(_repository, DossierCurrentUser.WithoutPermissions(), _clock);

        var yesterday = await handler.Handle(new GetDossierLockState(closedYesterday.Id.Value), default);
        var today = await handler.Handle(new GetDossierLockState(closingToday.Id.Value), default);
        var off = await handler.Handle(new GetDossierLockState(inactive.Id.Value), default);

        yesterday.Value.Should().Be(new DossierLockStateDto(closedYesterday.Id.Value, IsLocked: true, IsActive: true, Today.AddDays(-1)));
        today.Value.Should().Be(new DossierLockStateDto(closingToday.Id.Value, IsLocked: false, IsActive: true, Today));
        off.Value.Should().Be(new DossierLockStateDto(inactive.Id.Value, IsLocked: true, IsActive: false, null));
    }

    [Fact]
    public async Task Sperrzustand_verlangt_eine_Anmeldung_und_kennt_geloeschte_nicht()
    {
        var deleted = await SeedAsync();
        deleted.MarkDeleted(DossierClock.Now, "anna");

        var anonymous = await new GetDossierLockStateHandler(_repository, DossierCurrentUser.Anonymous(), _clock)
            .Handle(new GetDossierLockState(deleted.Id.Value), default);
        var gone = await new GetDossierLockStateHandler(_repository, DossierCurrentUser.WithoutPermissions(), _clock)
            .Handle(new GetDossierLockState(deleted.Id.Value), default);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }
}
