using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Replacements;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Replacements;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Replacements;

/// <summary>
/// Die Welt dieser Tests: die eigene Firma mit dem angemeldeten Benutzer «a.admin», der
/// Gruppenleiterin «g.leiter» und den Mitarbeitern «m.eins» und «m.zwei»; dazu «f.fremd» in
/// einer anderen Firma und «o.ohne» ohne jede Zuordnung. «g.leiter» vertritt «m.eins».
/// </summary>
public sealed class ReplacementHandlerTests
{
    private readonly TenantId _company = TenantId.New();
    private readonly TenantId _otherCompany = TenantId.New();
    private readonly InMemoryReplacementRepository _repository;
    private readonly User _self;
    private readonly User _leader;
    private readonly User _first;
    private readonly User _second;
    private readonly User _foreign;
    private readonly User _unassigned;
    private readonly UserReplacement _leaderForFirst;

    public ReplacementHandlerTests()
    {
        _repository = new InMemoryReplacementRepository(_company);
        _self = AddUser("a.admin", "Anna", "Admin");
        _leader = AddUser("g.leiter", "Gina", "Leiter");
        _first = AddUser("m.eins", "Max", "Eins");
        _second = AddUser("m.zwei");
        _foreign = AddUser("f.fremd", company: _otherCompany);
        _unassigned = AddUser("o.ohne", company: null, assign: false);
        _leaderForFirst = SeedReplacement(_leader, _first);
    }

    // ---- Hilfen ----------------------------------------------------------

    private User AddUser(string userName, string? firstName = null, string? lastName = null, TenantId? company = null, bool assign = true)
    {
        var user = User.Create(UserId.New(), userName, firstName, lastName, email: null);
        _repository.Users.Add(user);
        if (assign)
        {
            AddMembership(user, company ?? _company);
        }

        return user;
    }

    private Membership AddMembership(User user, TenantId company)
    {
        var membership = Membership.Create(MembershipId.New(), user.Id, RoleId.New(), isAdministrator: false);
        membership.SetTenant(company);
        _repository.Memberships.Add(membership);
        return membership;
    }

    private UserReplacement SeedReplacement(User user, User represented, TenantId? company = null)
    {
        var replacement = UserReplacement.Create(UserReplacementId.New(), user.Id, represented.Id);
        replacement.SetTenant(company ?? _company);
        _repository.Replacements.Add(replacement);
        return replacement;
    }

    private static void Delete(User user) => user.MarkDeleted(InMemoryReplacementRepository.RemovedAt, "test");

    private void Unassign(User user)
    {
        foreach (var membership in _repository.Memberships.Where(entry => entry.UserId == user.Id))
        {
            membership.MarkDeleted(InMemoryReplacementRepository.RemovedAt, "test");
        }
    }

    /// <summary>Der angemeldete Benutzer «a.admin» in der eigenen Firma mit den genannten Berechtigungen.</summary>
    private ReplacementTestUser Caller(params string[] permissions) => new(_company, _self.Id, permissions);

    /// <summary>Darf ansehen, hinzufügen und entfernen.</summary>
    private ReplacementTestUser Editor() =>
        Caller(ReplacementPermissions.View, ReplacementPermissions.Edit, ReplacementPermissions.Delete);

    private ReplacementTestUser Viewer() => Caller(ReplacementPermissions.View);

    private ListReplacementUsersHandler ListHandler(ICurrentUser user) => new(_repository, user);

    private GetUserReplacementsHandler UserHandler(ICurrentUser user) => new(_repository, user);

    private GetReplacementHandler SingleHandler(ICurrentUser user) => new(_repository, user);

    private AddReplacementHandler AddHandler(ICurrentUser user) => new(_repository, user);

    private RemoveReplacementHandler RemoveHandler(ICurrentUser user) => new(_repository, user);

    private static AddReplacement AddCommand(User user, User represented) => new(user.Id.Value, represented.Id.Value);

    private static void ShouldBeForbidden(FluentResults.IResultBase result, string permission) =>
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(permission);

    private static void ShouldBeInvalid(FluentResults.IResultBase result, string property) =>
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(property);

    // ---- Abfragen: Berechtigung -------------------------------------------

    [Fact]
    public async Task Abfragen_der_Maske_brauchen_Leserecht()
    {
        var withoutView = Caller(ReplacementPermissions.Edit, ReplacementPermissions.Delete);

        var list = await ListHandler(withoutView).Handle(new ListReplacementUsers(), default);
        var user = await UserHandler(withoutView).Handle(new GetUserReplacements(_leader.Id.Value), default);
        var single = await SingleHandler(withoutView).Handle(new GetReplacement(_leaderForFirst.Id.Value), default);

        ShouldBeForbidden(list, ReplacementPermissions.View);
        ShouldBeForbidden(user, ReplacementPermissions.View);
        ShouldBeForbidden(single, ReplacementPermissions.View);
    }

    [Fact]
    public async Task Ohne_Firma_der_Anfrage_wird_alles_abgelehnt()
    {
        var withoutCompany = new ReplacementTestUser(
            null,
            _self.Id,
            ReplacementPermissions.View,
            ReplacementPermissions.Edit,
            ReplacementPermissions.Delete);

        var list = await ListHandler(withoutCompany).Handle(new ListReplacementUsers(), default);
        var add = await AddHandler(withoutCompany).Handle(AddCommand(_leader, _second), default);
        var remove = await RemoveHandler(withoutCompany).Handle(new RemoveReplacement(_leaderForFirst.Id.Value), default);
        var lookup = await new GetRepresentedUserIdsHandler(_repository, withoutCompany)
            .Handle(new GetRepresentedUserIds(_self.Id), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        add.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        remove.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        lookup.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Replacements.Should().ContainSingle("nur die Stellvertretung der Testwelt");
        _leaderForFirst.IsDeleted.Should().BeFalse();
    }

    // ---- Liste der Benutzer -----------------------------------------------

    [Fact]
    public async Task Die_Liste_zeigt_die_Benutzer_der_eigenen_Firma_nach_Anmeldename_mit_Anzahl()
    {
        SeedReplacement(_leader, _second);

        var result = await ListHandler(Viewer()).Handle(new ListReplacementUsers(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(user => user.UserName).Should().Equal("a.admin", "g.leiter", "m.eins", "m.zwei");
        result.Value.Single(user => user.UserName == "g.leiter").RepresentedCount.Should().Be(2);
        result.Value.Single(user => user.UserName == "m.eins").RepresentedCount.Should().Be(0);
        result.Value.Single(user => user.UserName == "g.leiter").DisplayName.Should().Be("Gina Leiter");
        result.Value.Single(user => user.UserName == "m.zwei").DisplayName.Should().Be("m.zwei", "ohne Namen gilt der Anmeldename");
        result.Value.Should().OnlyContain(user => user.IsMember && user.CanBeAdded);
    }

    [Fact]
    public async Task Stellvertretungen_anderer_Firmen_und_geloeschte_zaehlen_nicht()
    {
        SeedReplacement(_leader, _second, _otherCompany);
        SeedReplacement(_leader, _second).MarkDeleted(InMemoryReplacementRepository.RemovedAt, "test");

        var result = await ListHandler(Viewer()).Handle(new ListReplacementUsers(), default);

        result.Value.Single(user => user.UserName == "g.leiter").RepresentedCount.Should().Be(1);
    }

    [Fact]
    public async Task Gesperrte_Benutzer_bleiben_in_der_Liste_sind_aber_nicht_hinzufuegbar()
    {
        _second.Lock();

        var result = await ListHandler(Viewer()).Handle(new ListReplacementUsers(), default);

        var locked = result.Value.Single(user => user.UserName == "m.zwei");
        locked.IsLocked.Should().BeTrue();
        locked.CanBeAdded.Should().BeFalse();
    }

    [Fact]
    public async Task Geloeschte_und_nicht_mehr_zugeordnete_Benutzer_erscheinen_nur_solange_sie_jemanden_vertreten()
    {
        Delete(_second);
        Delete(_leader);
        var former = AddUser("e.ehemalig");
        SeedReplacement(former, _first);
        Unassign(former);

        var result = await ListHandler(Viewer()).Handle(new ListReplacementUsers(), default);

        result.Value.Select(user => user.UserName).Should().Equal("a.admin", "e.ehemalig", "g.leiter", "m.eins");

        var deleted = result.Value.Single(user => user.UserName == "g.leiter");
        deleted.IsDeleted.Should().BeTrue();
        deleted.CanBeAdded.Should().BeFalse();
        deleted.RepresentedCount.Should().Be(1);

        var unassigned = result.Value.Single(user => user.UserName == "e.ehemalig");
        unassigned.IsMember.Should().BeFalse();
        unassigned.CanBeAdded.Should().BeFalse();
    }

    // ---- Frühere Benutzer (aus dem Altsystem übernommene Stellvertretungen) ----

    [Fact]
    public async Task Ein_frueherer_Benutzer_als_Stellvertreter_ist_als_solcher_erkennbar_und_bleibt_lesbar()
    {
        // Wie nach der Übernahme: «o.ohne» war nie dieser Firma zugeordnet, vertritt aber «m.eins».
        var taken = SeedReplacement(_unassigned, _first);

        var list = await ListHandler(Viewer()).Handle(new ListReplacementUsers(), default);
        var detail = await UserHandler(Viewer()).Handle(new GetUserReplacements(_unassigned.Id.Value), default);
        var single = await SingleHandler(Viewer()).Handle(new GetReplacement(taken.Id.Value), default);

        var former = list.Value.Single(user => user.UserName == "o.ohne");
        former.IsFormerUser.Should().BeTrue();
        former.IsMember.Should().BeFalse();
        former.IsDeleted.Should().BeFalse();
        former.CanBeAdded.Should().BeFalse();
        former.RepresentedCount.Should().Be(1);

        detail.IsSuccess.Should().BeTrue();
        detail.Value.User.IsFormerUser.Should().BeTrue();
        detail.Value.Replacements.Should().ContainSingle().Which.RepresentedUserId.Should().Be(_first.Id.Value);
        single.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Ein_frueherer_Benutzer_als_Vertretener_bleibt_fuer_seinen_Stellvertreter_sichtbar()
    {
        SeedReplacement(_leader, _unassigned);

        var detail = await UserHandler(Viewer()).Handle(new GetUserReplacements(_leader.Id.Value), default);
        var lookup = await new GetRepresentedUserIdsHandler(_repository, Viewer())
            .Handle(new GetRepresentedUserIds(_leader.Id), default);

        var former = detail.Value.Replacements.Single(entry => entry.UserName == "o.ohne");
        former.IsFormerUser.Should().BeTrue();
        former.IsMember.Should().BeFalse();
        detail.Value.Replacements.Single(entry => entry.UserName == "m.eins").IsFormerUser.Should().BeFalse();
        lookup.Value.Should().BeEquivalentTo([_first.Id, _unassigned.Id], "die Vorgänge früherer Mitarbeitender bleiben sichtbar");
    }

    [Fact]
    public async Task Benutzer_der_Firma_und_geloeschte_Benutzer_gelten_nicht_als_fruehere_Benutzer()
    {
        var gone = AddUser("w.weg");
        SeedReplacement(gone, _first);
        Unassign(gone);
        Delete(gone);

        var list = await ListHandler(Viewer()).Handle(new ListReplacementUsers(), default);

        list.Value.Single(user => user.UserName == "g.leiter").IsFormerUser.Should().BeFalse("er ist der Firma zugeordnet");
        var deleted = list.Value.Single(user => user.UserName == "w.weg");
        deleted.IsDeleted.Should().BeTrue();
        deleted.IsFormerUser.Should().BeFalse("gelöscht geht vor");
    }

    [Fact]
    public async Task Fuer_fruehere_Benutzer_laesst_sich_keine_Stellvertretung_neu_anlegen()
    {
        // Auch wenn er aus der Übernahme bereits Einträge hat.
        SeedReplacement(_unassigned, _first);

        var asRepresentative = await AddHandler(Editor()).Handle(AddCommand(_unassigned, _second), default);
        var asRepresented = await AddHandler(Editor()).Handle(AddCommand(_leader, _unassigned), default);

        ShouldBeInvalid(asRepresentative, nameof(AddReplacement.UserId));
        ShouldBeInvalid(asRepresented, nameof(AddReplacement.RepresentedUserId));
        _repository.Replacements.Should().HaveCount(2, "die Stellvertretung der Testwelt und die übernommene");
    }

    [Fact]
    public async Task Die_uebernommene_Stellvertretung_eines_frueheren_Benutzers_laesst_sich_entfernen()
    {
        var taken = SeedReplacement(_unassigned, _first);

        var result = await RemoveHandler(Editor()).Handle(new RemoveReplacement(taken.Id.Value), default);
        var list = await ListHandler(Viewer()).Handle(new ListReplacementUsers(), default);

        result.IsSuccess.Should().BeTrue();
        taken.IsDeleted.Should().BeTrue();
        list.Value.Should().NotContain(user => user.UserName == "o.ohne", "ohne Eintrag steht ein früherer Benutzer nicht mehr in der Liste");
    }

    // ---- Stellvertretungen eines Benutzers --------------------------------

    [Fact]
    public async Task Die_Stellvertretungen_eines_Benutzers_kommen_nach_Anmeldename_und_mit_Zustand()
    {
        var third = AddUser("b.drei", "Berta", "Drei");
        SeedReplacement(_leader, _second);
        SeedReplacement(_leader, third);
        SeedReplacement(_first, _second);
        _second.Lock();
        Delete(third);

        var result = await UserHandler(Viewer()).Handle(new GetUserReplacements(_leader.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.User.Id.Should().Be(_leader.Id.Value);
        result.Value.User.RepresentedCount.Should().Be(3);
        result.Value.Replacements.Select(entry => entry.UserName).Should().Equal("b.drei", "m.eins", "m.zwei");
        result.Value.Replacements.Should().OnlyContain(entry => entry.UserId == _leader.Id.Value);

        var deleted = result.Value.Replacements[0];
        deleted.IsDeleted.Should().BeTrue();
        deleted.DisplayName.Should().Be("Berta Drei");
        deleted.RepresentedUserId.Should().Be(third.Id.Value);

        result.Value.Replacements[1].Id.Should().Be(_leaderForFirst.Id.Value);
        result.Value.Replacements[1].IsLocked.Should().BeFalse();
        result.Value.Replacements[2].IsLocked.Should().BeTrue();
    }

    [Fact]
    public async Task Ein_Benutzer_ohne_Stellvertretungen_liefert_eine_leere_Liste()
    {
        var result = await UserHandler(Viewer()).Handle(new GetUserReplacements(_second.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Replacements.Should().BeEmpty();
    }

    [Fact]
    public async Task Benutzer_anderer_Firmen_ohne_Zuordnung_und_unbekannte_gelten_als_nicht_vorhanden()
    {
        SeedReplacement(_foreign, _first, _otherCompany);

        var foreign = await UserHandler(Viewer()).Handle(new GetUserReplacements(_foreign.Id.Value), default);
        var unassigned = await UserHandler(Viewer()).Handle(new GetUserReplacements(_unassigned.Id.Value), default);
        var unknown = await UserHandler(Viewer()).Handle(new GetUserReplacements(Guid.NewGuid()), default);

        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unassigned.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Eine_einzelne_Stellvertretung_wird_nur_in_der_eigenen_Firma_gefunden()
    {
        var elsewhere = SeedReplacement(_leader, _second, _otherCompany);

        var own = await SingleHandler(Viewer()).Handle(new GetReplacement(_leaderForFirst.Id.Value), default);
        var foreign = await SingleHandler(Viewer()).Handle(new GetReplacement(elsewhere.Id.Value), default);

        own.IsSuccess.Should().BeTrue();
        own.Value.RepresentedUserId.Should().Be(_first.Id.Value);
        own.Value.UserName.Should().Be("m.eins");
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Hinzufügen -------------------------------------------------------

    [Fact]
    public async Task Hinzufuegen_braucht_Aenderungsrecht()
    {
        var result = await AddHandler(Caller(ReplacementPermissions.View, ReplacementPermissions.Delete))
            .Handle(AddCommand(_leader, _second), default);

        ShouldBeForbidden(result, ReplacementPermissions.Edit);
        _repository.Active.Should().ContainSingle();
    }

    [Fact]
    public async Task Hinzufuegen_legt_die_Stellvertretung_in_der_eigenen_Firma_an()
    {
        var result = await AddHandler(Editor()).Handle(AddCommand(_leader, _second), default);

        result.IsSuccess.Should().BeTrue();
        var added = _repository.Active.Single(entry => entry.Id.Value == result.Value);
        added.UserId.Should().Be(_leader.Id);
        added.RepresentedUserId.Should().Be(_second.Id);
        added.TenantId.Should().Be(_company.Value);
        added.LegacyId.Should().BeNull();

        var read = await SingleHandler(Editor()).Handle(new GetReplacement(result.Value), default);
        read.Value.UserName.Should().Be("m.zwei");
    }

    [Fact]
    public async Task Niemand_wird_sein_eigener_Stellvertreter()
    {
        var result = await AddHandler(Editor()).Handle(AddCommand(_leader, _leader), default);

        ShouldBeInvalid(result, nameof(AddReplacement.RepresentedUserId));
        _repository.Active.Should().ContainSingle();
    }

    [Fact]
    public async Task Dasselbe_Paar_gibt_es_nur_einmal()
    {
        var result = await AddHandler(Editor()).Handle(AddCommand(_leader, _first), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        _repository.Active.Should().ContainSingle();
    }

    [Fact]
    public async Task Die_Gegenrichtung_ist_erlaubt()
    {
        var result = await AddHandler(Editor()).Handle(AddCommand(_first, _leader), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Active.Should().HaveCount(2);
    }

    [Fact]
    public async Task Ein_entferntes_oder_in_einer_anderen_Firma_vorhandenes_Paar_laesst_sich_anlegen()
    {
        SeedReplacement(_leader, _second, _otherCompany);
        await RemoveHandler(Editor()).Handle(new RemoveReplacement(_leaderForFirst.Id.Value), default);

        var again = await AddHandler(Editor()).Handle(AddCommand(_leader, _first), default);
        var here = await AddHandler(Editor()).Handle(AddCommand(_leader, _second), default);

        again.IsSuccess.Should().BeTrue();
        here.IsSuccess.Should().BeTrue();
        again.Value.Should().NotBe(_leaderForFirst.Id.Value);
        _repository.Active.Should().HaveCount(2);
    }

    [Fact]
    public async Task Benutzer_anderer_Firmen_lassen_sich_auf_keiner_Seite_waehlen()
    {
        var left = await AddHandler(Editor()).Handle(AddCommand(_foreign, _first), default);
        var right = await AddHandler(Editor()).Handle(AddCommand(_leader, _foreign), default);
        var leftUnassigned = await AddHandler(Editor()).Handle(AddCommand(_unassigned, _first), default);
        var rightUnassigned = await AddHandler(Editor()).Handle(AddCommand(_leader, _unassigned), default);

        ShouldBeInvalid(left, nameof(AddReplacement.UserId));
        ShouldBeInvalid(right, nameof(AddReplacement.RepresentedUserId));
        ShouldBeInvalid(leftUnassigned, nameof(AddReplacement.UserId));
        ShouldBeInvalid(rightUnassigned, nameof(AddReplacement.RepresentedUserId));
        _repository.Active.Should().ContainSingle();
    }

    [Fact]
    public async Task Unbekannte_und_leere_Benutzer_werden_abgelehnt()
    {
        var unknownLeft = await AddHandler(Editor()).Handle(new AddReplacement(Guid.NewGuid(), _first.Id.Value), default);
        var unknownRight = await AddHandler(Editor()).Handle(new AddReplacement(_leader.Id.Value, Guid.NewGuid()), default);
        var emptyLeft = await AddHandler(Editor()).Handle(new AddReplacement(Guid.Empty, _first.Id.Value), default);
        var emptyRight = await AddHandler(Editor()).Handle(new AddReplacement(_leader.Id.Value, Guid.Empty), default);

        ShouldBeInvalid(unknownLeft, nameof(AddReplacement.UserId));
        ShouldBeInvalid(unknownRight, nameof(AddReplacement.RepresentedUserId));
        ShouldBeInvalid(emptyLeft, nameof(AddReplacement.UserId));
        ShouldBeInvalid(emptyRight, nameof(AddReplacement.RepresentedUserId));
    }

    [Fact]
    public async Task Geloeschte_gesperrte_und_nicht_mehr_zugeordnete_Benutzer_lassen_sich_nicht_hinzufuegen()
    {
        var deleted = AddUser("x.geloescht");
        Delete(deleted);
        var locked = AddUser("x.gesperrt");
        locked.Lock();
        var former = AddUser("x.ehemalig");
        Unassign(former);

        var addDeleted = await AddHandler(Editor()).Handle(AddCommand(_leader, deleted), default);
        var addLocked = await AddHandler(Editor()).Handle(AddCommand(_leader, locked), default);
        var addFormer = await AddHandler(Editor()).Handle(AddCommand(_leader, former), default);

        ShouldBeInvalid(addDeleted, nameof(AddReplacement.RepresentedUserId));
        ShouldBeInvalid(addLocked, nameof(AddReplacement.RepresentedUserId));
        ShouldBeInvalid(addFormer, nameof(AddReplacement.RepresentedUserId));
        _repository.Active.Should().ContainSingle();
    }

    [Fact]
    public async Task Ein_geloeschter_Benutzer_erhaelt_keine_neuen_Stellvertretungen_ein_gesperrter_schon()
    {
        var deleted = AddUser("x.geloescht");
        Delete(deleted);
        var locked = AddUser("x.gesperrt");
        locked.Lock();

        var forDeleted = await AddHandler(Editor()).Handle(AddCommand(deleted, _first), default);
        var forLocked = await AddHandler(Editor()).Handle(AddCommand(locked, _first), default);

        ShouldBeInvalid(forDeleted, nameof(AddReplacement.UserId));
        forLocked.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Der_Validator_verlangt_beide_Benutzer_und_lehnt_den_Benutzer_selbst_ab()
    {
        var validator = new AddReplacementValidator();
        var id = Guid.NewGuid();

        validator.Validate(new AddReplacement(id, Guid.NewGuid())).IsValid.Should().BeTrue();
        validator.Validate(new AddReplacement(Guid.Empty, Guid.NewGuid())).Errors
            .Should().ContainSingle().Which.PropertyName.Should().Be(nameof(AddReplacement.UserId));
        validator.Validate(new AddReplacement(id, Guid.Empty)).Errors
            .Should().ContainSingle().Which.PropertyName.Should().Be(nameof(AddReplacement.RepresentedUserId));
        validator.Validate(new AddReplacement(id, id)).Errors
            .Should().ContainSingle().Which.ErrorMessage.Should().Be(UserReplacement.SelfReplacementMessage);
        new RemoveReplacementValidator().Validate(new RemoveReplacement(Guid.Empty)).IsValid.Should().BeFalse();
    }

    // ---- Entfernen --------------------------------------------------------

    [Fact]
    public async Task Entfernen_braucht_Loeschrecht()
    {
        var result = await RemoveHandler(Caller(ReplacementPermissions.View, ReplacementPermissions.Edit))
            .Handle(new RemoveReplacement(_leaderForFirst.Id.Value), default);

        ShouldBeForbidden(result, ReplacementPermissions.Delete);
        _leaderForFirst.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Entfernen_loescht_logisch_und_ein_zweites_Mal_findet_nichts_mehr()
    {
        var first = await RemoveHandler(Editor()).Handle(new RemoveReplacement(_leaderForFirst.Id.Value), default);
        var second = await RemoveHandler(Editor()).Handle(new RemoveReplacement(_leaderForFirst.Id.Value), default);

        first.IsSuccess.Should().BeTrue();
        _leaderForFirst.IsDeleted.Should().BeTrue();
        _leaderForFirst.DeletedBy.Should().Be(InMemoryReplacementRepository.RemovedBy);
        _repository.Replacements.Should().Contain(_leaderForFirst, "die Zeile bleibt als Historie erhalten");
        _repository.Removed.Should().ContainSingle();
        second.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Entfernen_geht_auch_wenn_die_Benutzer_geloescht_gesperrt_oder_nicht_mehr_zugeordnet_sind()
    {
        var toDeleted = SeedReplacement(_leader, _second);
        Delete(_second);
        _first.Lock();
        Delete(_leader);
        Unassign(_leader);

        var removeLocked = await RemoveHandler(Editor()).Handle(new RemoveReplacement(_leaderForFirst.Id.Value), default);
        var removeDeleted = await RemoveHandler(Editor()).Handle(new RemoveReplacement(toDeleted.Id.Value), default);

        removeLocked.IsSuccess.Should().BeTrue();
        removeDeleted.IsSuccess.Should().BeTrue();
        _repository.Active.Should().BeEmpty();
    }

    [Fact]
    public async Task Stellvertretungen_anderer_Firmen_und_unbekannte_lassen_sich_nicht_entfernen()
    {
        var elsewhere = SeedReplacement(_leader, _second, _otherCompany);

        var foreign = await RemoveHandler(Editor()).Handle(new RemoveReplacement(elsewhere.Id.Value), default);
        var unknown = await RemoveHandler(Editor()).Handle(new RemoveReplacement(Guid.NewGuid()), default);

        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        elsewhere.IsDeleted.Should().BeFalse();
    }

    // ---- Abfragen für andere Module ---------------------------------------

    [Fact]
    public async Task Jeder_liest_ohne_Recht_auf_der_Maske_fuer_wen_er_selbst_handeln_darf()
    {
        SeedReplacement(_self, _first);
        SeedReplacement(_self, _second);
        SeedReplacement(_leader, _self);

        var represented = await new GetRepresentedUserIdsHandler(_repository, Caller())
            .Handle(new GetRepresentedUserIds(_self.Id), default);
        var representing = await new GetRepresentingUserIdsHandler(_repository, Caller())
            .Handle(new GetRepresentingUserIds(_self.Id), default);

        represented.IsSuccess.Should().BeTrue();
        represented.Value.Should().BeEquivalentTo(new[] { _first.Id, _second.Id });
        representing.IsSuccess.Should().BeTrue();
        representing.Value.Should().BeEquivalentTo(new[] { _leader.Id });
    }

    [Fact]
    public async Task Die_Stellvertretungen_anderer_Benutzer_liest_nur_wer_die_Maske_ansehen_darf()
    {
        var denied = await new GetRepresentedUserIdsHandler(_repository, Caller(ReplacementPermissions.Edit))
            .Handle(new GetRepresentedUserIds(_leader.Id), default);
        var deniedReverse = await new GetRepresentingUserIdsHandler(_repository, Caller())
            .Handle(new GetRepresentingUserIds(_first.Id), default);
        var allowed = await new GetRepresentedUserIdsHandler(_repository, Viewer())
            .Handle(new GetRepresentedUserIds(_leader.Id), default);
        var allowedReverse = await new GetRepresentingUserIdsHandler(_repository, Viewer())
            .Handle(new GetRepresentingUserIds(_first.Id), default);

        ShouldBeForbidden(denied, ReplacementPermissions.View);
        ShouldBeForbidden(deniedReverse, ReplacementPermissions.View);
        allowed.Value.Should().Equal(_first.Id);
        allowedReverse.Value.Should().Equal(_leader.Id);
    }

    [Fact]
    public async Task Die_Abfragen_fuer_andere_Module_sehen_nur_bestehende_Stellvertretungen_der_eigenen_Firma()
    {
        SeedReplacement(_leader, _second, _otherCompany);
        SeedReplacement(_leader, _second).MarkDeleted(InMemoryReplacementRepository.RemovedAt, "test");
        var third = AddUser("b.drei");
        SeedReplacement(_leader, third);
        Delete(third);

        var result = await new GetRepresentedUserIdsHandler(_repository, Viewer())
            .Handle(new GetRepresentedUserIds(_leader.Id), default);

        result.Value.Should().BeEquivalentTo(
            new[] { _first.Id, third.Id },
            "gelöschte Benutzer bleiben enthalten, solange die Stellvertretung besteht");
    }

    [Fact]
    public async Task Wer_niemanden_vertritt_erhaelt_eine_leere_Liste()
    {
        var result = await new GetRepresentedUserIdsHandler(_repository, Caller())
            .Handle(new GetRepresentedUserIds(_self.Id), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Anmeldung_und_fuer_die_leere_Id_gibt_es_keine_Auskunft()
    {
        var anonymous = new ReplacementTestUser(_company, null, ReplacementPermissions.View);

        var notSignedIn = await new GetRepresentedUserIdsHandler(_repository, anonymous)
            .Handle(new GetRepresentedUserIds(_leader.Id), default);
        var empty = await new GetRepresentingUserIdsHandler(_repository, Viewer())
            .Handle(new GetRepresentingUserIds(UserId.Empty), default);

        notSignedIn.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        empty.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }
}
