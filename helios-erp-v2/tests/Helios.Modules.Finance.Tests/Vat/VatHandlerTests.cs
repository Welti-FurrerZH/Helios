using FluentAssertions;
using Helios.Modules.Finance.Application.Vat;
using Helios.Modules.Finance.Domain.Vat;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Finance.Tests.Vat;

public sealed class VatHandlerTests
{
    private static readonly DateOnly Today = new(2026, 11, 12);
    private static readonly DateOnly Jan2018 = new(2018, 1, 1);
    private static readonly DateOnly Dec2023 = new(2023, 12, 31);
    private static readonly DateOnly Jan2024 = new(2024, 1, 1);
    private static readonly DateOnly Dec2099 = new(2099, 12, 31);
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryVatCodeRepository _repository = new();
    private readonly IDateTimeProvider _clock = Substitute.For<IDateTimeProvider>();

    public VatHandlerTests()
    {
        _clock.Today.Returns(Today);
        _clock.UtcNow.Returns(Now);
    }

    private static ICurrentUser UserWith(params string[] permissions)
    {
        var user = Substitute.For<ICurrentUser>();
        user.UserName.Returns("anna");
        user.IsAuthenticated.Returns(true);
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        return user;
    }

    private static ICurrentUser Anonymous()
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(false);
        user.HasPermission(Arg.Any<string>()).Returns(false);
        return user;
    }

    private static ICurrentUser Editor() =>
        UserWith(VatPermissions.View, VatPermissions.Edit, VatPermissions.Delete);

    private async Task<VatCode> SeedAsync(string name, string vatKey, params (decimal Percentage, DateOnly From, DateOnly To)[] rates)
    {
        var code = VatCode.Create(VatCodeId.New(), name, vatKey);
        foreach (var (percentage, from, to) in rates)
        {
            code.AddRate(VatRateId.New(), name, vatKey + "-S", percentage, from, to);
        }

        await _repository.AddAsync(code);
        return code;
    }

    private Task<VatCode> SeedNormalAsync() =>
        SeedAsync("Normalsatz", "N", (7.7m, Jan2018, Dec2023), (8.1m, Jan2024, Dec2099));

    // ---- Berechtigungen --------------------------------------------------

    [Fact]
    public void Berechtigungen_tragen_das_Praefix_der_Maske()
    {
        VatPermissions.View.Should().Be("finance.vat.view");
        VatPermissions.Edit.Should().Be("finance.vat.edit");
        VatPermissions.Delete.Should().Be("finance.vat.delete");
    }

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Berechtigung_wird_abgelehnt()
    {
        var handler = new CreateVatCodeHandler(_repository, UserWith(VatPermissions.View));

        var result = await handler.Handle(new CreateVatCode("Normalsatz", "N"), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Code_an_und_gibt_die_Id_zurueck()
    {
        var handler = new CreateVatCodeHandler(_repository, Editor());

        var result = await handler.Handle(new CreateVatCode(" Normalsatz ", " N "), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Normalsatz");
        created.VatKey.Should().Be("N");
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateVatCodeHandler(_repository, Editor());

        var result = await handler.Handle(new CreateVatCode("Normalsatz", new string('x', 21)), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("finance.vat.vat_key_too_long");
        _repository.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_Code()
    {
        var code = await SeedNormalAsync();
        var handler = new UpdateVatCodeHandler(_repository, Editor());

        var result = await handler.Handle(new UpdateVatCode(code.Id.Value, code.Version, "Normalsatz Inland", "N81"), default);

        result.IsSuccess.Should().BeTrue();
        code.Name.Should().Be("Normalsatz Inland");
        code.VatKey.Should().Be("N81");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_ohne_Berechtigung_wird_abgelehnt()
    {
        var code = await SeedNormalAsync();
        var handler = new UpdateVatCodeHandler(_repository, UserWith(VatPermissions.View, VatPermissions.Delete));

        var result = await handler.Handle(new UpdateVatCode(code.Id.Value, code.Version, "Anders", "X"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        code.Name.Should().Be("Normalsatz");
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var code = await SeedNormalAsync();
        var handler = new UpdateVatCodeHandler(_repository, Editor());

        var result = await handler.Handle(new UpdateVatCode(code.Id.Value, code.Version + 5, "Anders", "X"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        code.Name.Should().Be("Normalsatz", "der Code bleibt unverändert");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_unbekannten_Codes_meldet_nicht_gefunden()
    {
        var handler = new UpdateVatCodeHandler(_repository, Editor());

        var result = await handler.Handle(new UpdateVatCode(Guid.NewGuid(), 0, "Normalsatz", "N"), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Sätze -----------------------------------------------------------

    [Fact]
    public async Task AddVatRate_fuegt_Satz_hinzu_und_gibt_die_Id_zurueck()
    {
        var code = await SeedAsync("Normalsatz", "N");
        var handler = new AddVatRateHandler(_repository, Editor());

        var result = await handler.Handle(new AddVatRate(code.Id.Value, "8.1 %", "N81", 8.1m, Jan2024, Dec2099), default);

        result.IsSuccess.Should().BeTrue();
        var rate = code.ActiveRates.Should().ContainSingle().Subject;
        rate.Id.Value.Should().Be(result.Value);
        rate.Percentage.Should().Be(8.1m);
        rate.VatKey.Should().Be("N81");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task AddVatRate_prueft_Berechtigung_und_Existenz_des_Codes()
    {
        var code = await SeedAsync("Normalsatz", "N");

        var denied = await new AddVatRateHandler(_repository, UserWith(VatPermissions.View))
            .Handle(new AddVatRate(code.Id.Value, null, null, 8.1m, Jan2024, Dec2099), default);
        var unknown = await new AddVatRateHandler(_repository, Editor())
            .Handle(new AddVatRate(Guid.NewGuid(), null, null, 8.1m, Jan2024, Dec2099), default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        code.ActiveRates.Should().BeEmpty();
    }

    [Fact]
    public async Task AddVatRate_lehnt_Ueberschneidung_mit_Regelname_ab()
    {
        var code = await SeedNormalAsync();
        var handler = new AddVatRateHandler(_repository, Editor());

        var result = await handler.Handle(
            new AddVatRate(code.Id.Value, null, null, 8.5m, new DateOnly(2023, 7, 1), new DateOnly(2024, 6, 30)), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("finance.vat.rate_period_overlap");
        code.ActiveRates.Should().HaveCount(2);
    }

    [Fact]
    public async Task UpdateVatRate_prueft_Version_und_Existenz()
    {
        var code = await SeedAsync("Normalsatz", "N", (8.1m, Jan2024, Dec2099));
        var rate = code.ActiveRates.Single();
        var handler = new UpdateVatRateHandler(_repository, Editor());

        var stale = await handler.Handle(
            new UpdateVatRate(code.Id.Value, rate.Id.Value, rate.Version + 1, "x", "K", 8.2m, Jan2024, Dec2099), default);
        var unknownRate = await handler.Handle(
            new UpdateVatRate(code.Id.Value, Guid.NewGuid(), 0, "x", "K", 8.2m, Jan2024, Dec2099), default);
        var unknownCode = await handler.Handle(
            new UpdateVatRate(Guid.NewGuid(), rate.Id.Value, rate.Version, "x", "K", 8.2m, Jan2024, Dec2099), default);
        var ok = await handler.Handle(
            new UpdateVatRate(code.Id.Value, rate.Id.Value, rate.Version, "x", "K", 8.2m, Jan2024, Dec2099), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        unknownRate.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknownCode.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        ok.IsSuccess.Should().BeTrue();
        rate.Percentage.Should().Be(8.2m);
        rate.Label.Should().Be("x");
        rate.VatKey.Should().Be("K");
    }

    [Fact]
    public async Task UpdateVatRate_ohne_Berechtigung_oder_mit_Ueberschneidung_wird_abgelehnt()
    {
        var code = await SeedNormalAsync();
        var current = code.ActiveRates.Single(rate => rate.ValidFrom == Jan2024);
        var command = new UpdateVatRate(code.Id.Value, current.Id.Value, current.Version, "x", "K", 8.1m, Dec2023, Dec2099);

        var denied = await new UpdateVatRateHandler(_repository, UserWith(VatPermissions.View)).Handle(command, default);
        var overlap = await new UpdateVatRateHandler(_repository, Editor()).Handle(command, default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        overlap.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("finance.vat.rate_period_overlap");
        current.ValidFrom.Should().Be(Jan2024);
    }

    [Fact]
    public async Task DeleteVatRate_braucht_Loeschrecht_und_behaelt_die_Historie()
    {
        var code = await SeedAsync("Normalsatz", "N", (8.1m, Jan2024, Dec2099));
        var rate = code.ActiveRates.Single();
        var command = new DeleteVatRate(code.Id.Value, rate.Id.Value, rate.Version);

        var denied = await new DeleteVatRateHandler(_repository, UserWith(VatPermissions.Edit), _clock).Handle(command, default);
        var done = await new DeleteVatRateHandler(_repository, Editor(), _clock).Handle(command, default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        done.IsSuccess.Should().BeTrue();
        code.ActiveRates.Should().BeEmpty();
        var deleted = code.Rates.Should().ContainSingle().Subject;
        deleted.DeletedBy.Should().Be("anna");
        deleted.DeletedAt.Should().Be(Now);
    }

    [Fact]
    public async Task DeleteVatRate_prueft_Version_und_Existenz()
    {
        var code = await SeedAsync("Normalsatz", "N", (8.1m, Jan2024, Dec2099));
        var rate = code.ActiveRates.Single();
        var handler = new DeleteVatRateHandler(_repository, Editor(), _clock);

        var stale = await handler.Handle(new DeleteVatRate(code.Id.Value, rate.Id.Value, rate.Version + 1), default);
        var unknownRate = await handler.Handle(new DeleteVatRate(code.Id.Value, Guid.NewGuid(), 0), default);
        var unknownCode = await handler.Handle(new DeleteVatRate(Guid.NewGuid(), rate.Id.Value, rate.Version), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        unknownRate.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknownCode.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        code.ActiveRates.Should().ContainSingle();
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task DeleteVatCode_entfernt_Code_und_loescht_seine_Saetze()
    {
        var code = await SeedNormalAsync();
        var handler = new DeleteVatCodeHandler(_repository, Editor(), _clock);

        var result = await handler.Handle(new DeleteVatCode(code.Id.Value, code.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(code);
        code.ActiveRates.Should().BeEmpty();
        code.Rates.Should().HaveCount(2);
    }

    [Fact]
    public async Task DeleteVatCode_prueft_Loeschrecht_Version_und_Existenz()
    {
        var code = await SeedNormalAsync();

        var denied = await new DeleteVatCodeHandler(_repository, UserWith(VatPermissions.Edit), _clock)
            .Handle(new DeleteVatCode(code.Id.Value, code.Version), default);
        var stale = await new DeleteVatCodeHandler(_repository, Editor(), _clock)
            .Handle(new DeleteVatCode(code.Id.Value, code.Version + 1), default);
        var unknown = await new DeleteVatCodeHandler(_repository, Editor(), _clock)
            .Handle(new DeleteVatCode(Guid.NewGuid(), 0), default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.All.Should().ContainSingle();
        code.ActiveRates.Should().HaveCount(2);
    }

    // ---- Abfragen der Maske ----------------------------------------------

    [Fact]
    public async Task List_sortiert_nach_Bezeichnung_und_liefert_den_Satz_am_Stichtag()
    {
        await SeedAsync("Reduzierter Satz", "R", (2.6m, Jan2024, Dec2099));
        await SeedNormalAsync();
        await SeedAsync("Export", "Exp0");
        var handler = new ListVatCodesHandler(_repository, Editor(), _clock);

        var today = await handler.Handle(new ListVatCodes(), default);
        var earlier = await handler.Handle(new ListVatCodes(new DateOnly(2023, 12, 31)), default);

        today.Value.Select(code => code.Name).Should().Equal("Export", "Normalsatz", "Reduzierter Satz");
        today.Value[0].CurrentPercentage.Should().BeNull("ohne gültigen Satz gibt es keinen Prozentwert");
        today.Value[0].Rates.Should().BeEmpty();
        today.Value[1].CurrentPercentage.Should().Be(8.1m, "ohne Stichtag gilt das heutige Datum");
        today.Value[1].Rates.Select(rate => rate.Percentage).Should().Equal(7.7m, 8.1m);
        earlier.Value[1].CurrentPercentage.Should().Be(7.7m, "der letzte Tag einer Gültigkeit zählt mit");
        earlier.Value[2].CurrentPercentage.Should().BeNull();
    }

    [Fact]
    public async Task List_zeigt_geloeschte_Saetze_nicht()
    {
        var code = await SeedNormalAsync();
        code.RemoveRate(code.ActiveRates.First(rate => rate.ValidFrom == Jan2018).Id, Now, "anna");
        var handler = new ListVatCodesHandler(_repository, Editor(), _clock);

        var result = await handler.Handle(new ListVatCodes(), default);

        result.Value.Should().ContainSingle().Which.Rates.Should().ContainSingle().Which.Percentage.Should().Be(8.1m);
    }

    [Fact]
    public async Task Abfragen_der_Maske_brauchen_Leserecht()
    {
        var code = await SeedNormalAsync();
        var nobody = UserWith();

        var list = await new ListVatCodesHandler(_repository, nobody, _clock).Handle(new ListVatCodes(), default);
        var single = await new GetVatCodeHandler(_repository, nobody, _clock).Handle(new GetVatCode(code.Id.Value), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        single.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_liefert_Code_oder_nicht_gefunden()
    {
        var code = await SeedNormalAsync();
        var handler = new GetVatCodeHandler(_repository, Editor(), _clock);

        var found = await handler.Handle(new GetVatCode(code.Id.Value), default);
        var earlier = await handler.Handle(new GetVatCode(code.Id.Value, new DateOnly(2020, 5, 5)), default);
        var missing = await handler.Handle(new GetVatCode(Guid.NewGuid()), default);

        found.Value.Name.Should().Be("Normalsatz");
        found.Value.VatKey.Should().Be("N");
        found.Value.CurrentPercentage.Should().Be(8.1m);
        earlier.Value.CurrentPercentage.Should().Be(7.7m);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Gemeinsame Leseabfragen für andere Module -------------------------

    [Fact]
    public async Task GetVatRateOn_liefert_den_am_Stichtag_gueltigen_Satz_ohne_Leserecht_der_Maske()
    {
        var code = await SeedNormalAsync();
        var handler = new GetVatRateOnHandler(_repository, UserWith(), _clock);

        var today = await handler.Handle(new GetVatRateOn(code.Id.Value), default);
        var lastDayOfOldRate = await handler.Handle(new GetVatRateOn(code.Id.Value, Dec2023), default);
        var firstDayOfNewRate = await handler.Handle(new GetVatRateOn(code.Id.Value, Jan2024), default);

        today.IsSuccess.Should().BeTrue();
        today.Value.Date.Should().Be(Today);
        today.Value.HasRate.Should().BeTrue();
        today.Value.Percentage.Should().Be(8.1m);
        today.Value.VatCodeId.Should().Be(code.Id.Value);
        today.Value.Name.Should().Be("Normalsatz");
        today.Value.VatKey.Should().Be("N", "an die Buchhaltung geht der Schlüssel des Codes");
        today.Value.RateVatKey.Should().Be("N-S");
        today.Value.RateId.Should().Be(code.ActiveRates.Single(rate => rate.ValidFrom == Jan2024).Id.Value);
        today.Value.ValidFrom.Should().Be(Jan2024);
        today.Value.ValidTo.Should().Be(Dec2099);
        lastDayOfOldRate.Value.Percentage.Should().Be(7.7m);
        firstDayOfNewRate.Value.Percentage.Should().Be(8.1m);
    }

    [Fact]
    public async Task GetVatRateOn_ohne_gueltigen_Satz_liefert_keinen_Prozentwert_statt_null_Prozent()
    {
        var code = await SeedNormalAsync();
        var handler = new GetVatRateOnHandler(_repository, UserWith(), _clock);

        var result = await handler.Handle(new GetVatRateOn(code.Id.Value, new DateOnly(2017, 12, 31)), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.HasRate.Should().BeFalse();
        result.Value.Percentage.Should().BeNull();
        result.Value.RateId.Should().BeNull();
        result.Value.RateVatKey.Should().BeEmpty();
        result.Value.ValidFrom.Should().BeNull();
        result.Value.VatKey.Should().Be("N");
    }

    [Fact]
    public async Task GetVatRateOn_meldet_unbekannten_Code_und_verlangt_eine_Anmeldung()
    {
        var code = await SeedNormalAsync();

        var missing = await new GetVatRateOnHandler(_repository, UserWith(), _clock)
            .Handle(new GetVatRateOn(Guid.NewGuid()), default);
        var anonymous = await new GetVatRateOnHandler(_repository, Anonymous(), _clock)
            .Handle(new GetVatRateOn(code.Id.Value), default);

        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task ListVatRatesOn_liefert_alle_Codes_mit_dem_Satz_am_Stichtag()
    {
        await SeedAsync("Reduzierter Satz", "R", (2.6m, Jan2024, Dec2099));
        await SeedNormalAsync();
        await SeedAsync("Export", "Exp0");
        var handler = new ListVatRatesOnHandler(_repository, UserWith(), _clock);

        var all = await handler.Handle(new ListVatRatesOn(), default);
        var onlyValid = await handler.Handle(new ListVatRatesOn(OnlyWithRate: true), default);
        var earlier = await handler.Handle(new ListVatRatesOn(new DateOnly(2020, 1, 1), OnlyWithRate: true), default);
        var anonymous = await new ListVatRatesOnHandler(_repository, Anonymous(), _clock).Handle(new ListVatRatesOn(), default);

        all.Value.Select(entry => entry.Name).Should().Equal("Export", "Normalsatz", "Reduzierter Satz");
        all.Value.Select(entry => entry.Percentage).Should().Equal(null, 8.1m, 2.6m);
        all.Value.Should().OnlyContain(entry => entry.Date == Today);
        onlyValid.Value.Select(entry => entry.Name).Should().Equal("Normalsatz", "Reduzierter Satz");
        earlier.Value.Should().ContainSingle().Which.Percentage.Should().Be(7.7m);
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- Validierung -----------------------------------------------------

    [Fact]
    public void Validator_fuer_Codes_verlangt_Bezeichnung_und_begrenzt_die_Laengen()
    {
        var create = new CreateVatCodeValidator();
        var update = new UpdateVatCodeValidator();

        create.Validate(new CreateVatCode("Normalsatz", "N")).IsValid.Should().BeTrue();
        create.Validate(new CreateVatCode("Normalsatz", null)).IsValid.Should().BeTrue();
        create.Validate(new CreateVatCode(" ", "N"))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(CreateVatCode.Name));
        create.Validate(new CreateVatCode(new string('x', 101), "N"))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(CreateVatCode.Name));
        create.Validate(new CreateVatCode("Normalsatz", new string('x', 21)))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(CreateVatCode.VatKey));

        update.Validate(new UpdateVatCode(Guid.NewGuid(), 1, "Normalsatz", "N")).IsValid.Should().BeTrue();
        update.Validate(new UpdateVatCode(Guid.Empty, 1, "Normalsatz", "N")).IsValid.Should().BeFalse();
        update.Validate(new UpdateVatCode(Guid.NewGuid(), 1, "", "N")).IsValid.Should().BeFalse();
        new DeleteVatCodeValidator().Validate(new DeleteVatCode(Guid.Empty, 1)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validator_fuer_Saetze_prueft_Satz_und_Zeitraum()
    {
        var add = new AddVatRateValidator();
        var update = new UpdateVatRateValidator();

        add.Validate(new AddVatRate(Guid.NewGuid(), null, null, 0m, Jan2024, Jan2024)).IsValid.Should().BeTrue();
        add.Validate(new AddVatRate(Guid.NewGuid(), "8.1 %", "N81", 100m, Jan2024, Dec2099)).IsValid.Should().BeTrue();
        add.Validate(new AddVatRate(Guid.NewGuid(), null, null, -0.01m, Jan2024, Dec2099))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(AddVatRate.Percentage))
            .Which.ErrorMessage.Should().Be(VatRules.PercentageMessage);
        add.Validate(new AddVatRate(Guid.NewGuid(), null, null, 100.01m, Jan2024, Dec2099)).IsValid.Should().BeFalse();
        add.Validate(new AddVatRate(Guid.Empty, null, null, 8.1m, Jan2024, Dec2099)).IsValid.Should().BeFalse();
        add.Validate(new AddVatRate(Guid.NewGuid(), null, null, 8.1m, Dec2099, Jan2024))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(AddVatRate.ValidTo))
            .Which.ErrorMessage.Should().Be(VatRules.ValidityMessage);

        update.Validate(new UpdateVatRate(Guid.NewGuid(), Guid.NewGuid(), 1, null, null, 8.1m, Jan2024, Dec2099)).IsValid.Should().BeTrue();
        update.Validate(new UpdateVatRate(Guid.NewGuid(), Guid.Empty, 1, null, null, 8.1m, Jan2024, Dec2099)).IsValid.Should().BeFalse();
        update.Validate(new UpdateVatRate(Guid.NewGuid(), Guid.NewGuid(), 1, null, new string('x', 21), 8.1m, Jan2024, Dec2099)).IsValid.Should().BeFalse();
        new DeleteVatRateValidator().Validate(new DeleteVatRate(Guid.NewGuid(), Guid.Empty, 1)).IsValid.Should().BeFalse();
    }

    private sealed class InMemoryVatCodeRepository : IVatCodeRepository
    {
        private readonly List<VatCode> _items = [];

        public IReadOnlyList<VatCode> All => _items;

        public List<VatCode> Removed { get; } = [];

        public int Updates { get; private set; }

        public Task<VatCode?> GetByIdAsync(VatCodeId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_items.FirstOrDefault(code => code.Id == id));

        public Task AddAsync(VatCode entity, CancellationToken cancellationToken = default)
        {
            _items.Add(entity);
            return Task.CompletedTask;
        }

        public void Update(VatCode entity) => Updates++;

        public void Remove(VatCode entity)
        {
            _items.Remove(entity);
            Removed.Add(entity);
        }

        public Task<bool> ExistsAsync(VatCodeId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_items.Any(code => code.Id == id));

        public Task<IReadOnlyList<VatCode>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VatCode>>(_items.ToList());
    }
}
