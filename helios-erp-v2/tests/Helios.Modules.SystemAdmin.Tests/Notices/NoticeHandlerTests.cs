using FluentAssertions;
using FluentValidation.TestHelper;
using Helios.Modules.SystemAdmin.Application.Notices;
using Helios.Modules.SystemAdmin.Domain.Notices;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Notices;

public sealed class NoticeHandlerTests
{
    // 12.11.2026, 10:00 Uhr in der Schweiz.
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 12);

    private readonly TenantId _company = TenantId.New();
    private readonly FixedClock _clock = new(Now);
    private readonly InMemoryNoticeRepository _repository;

    public NoticeHandlerTests()
    {
        _repository = new InMemoryNoticeRepository(_company, _clock);
    }

    private StubCurrentUser UserWith(params string[] permissions) => new(_company, permissions);

    private StubCurrentUser Editor() =>
        UserWith(NoticePermissions.View, NoticePermissions.Edit, NoticePermissions.Delete);

    // ---- Berechtigungen ----------------------------------------------------

    [Fact]
    public void Berechtigungen_tragen_das_Praefix_der_Maske()
    {
        NoticePermissions.Prefix.Should().Be("systemadmin.notices");
        NoticePermissions.View.Should().Be("systemadmin.notices.view");
        NoticePermissions.Edit.Should().Be("systemadmin.notices.edit");
        NoticePermissions.Delete.Should().Be("systemadmin.notices.delete");
    }

    // ---- Abfragen der Pflege -------------------------------------------------

    [Fact]
    public async Task List_zeigt_alle_Mitteilungen_der_Firma_die_neuste_zuerst()
    {
        var older = _repository.Seed("Älter", Today.AddDays(-10), sortOrder: 1);
        var inactive = _repository.Seed("Inaktiv", Today.AddDays(-1), isActive: false);
        var future = _repository.Seed("Künftig", Today.AddDays(5));
        var sameDayLater = _repository.Seed("b gleicher Tag", Today.AddDays(-10), sortOrder: 2);
        var sameDaySameSort = _repository.Seed("A gleicher Tag", Today.AddDays(-10), sortOrder: 2);
        _repository.Seed("Gelöscht", Today).MarkDeleted(Now, "test");
        _repository.Seed("Andere Firma", Today, inCompany: TenantId.New());
        var handler = new ListNoticesHandler(_repository, Editor());

        var result = await handler.Handle(new ListNotices(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(notice => notice.Id).Should().Equal(
            future.Id.Value, inactive.Id.Value, older.Id.Value, sameDaySameSort.Id.Value, sameDayLater.Id.Value);
        result.Value[1].Should().Be(new NoticeDto(inactive.Id.Value, Today.AddDays(-1), "Inaktiv", string.Empty, 0, false, inactive.Version));
    }

    [Fact]
    public async Task Get_liefert_Mitteilung_oder_nicht_gefunden()
    {
        var notice = _repository.Seed("Betriebsferien", Today, sortOrder: 3, text: "Zeile 1\nZeile 2");
        var foreign = _repository.Seed("Andere Firma", Today, inCompany: TenantId.New());
        var deleted = _repository.Seed("Gelöscht", Today);
        deleted.MarkDeleted(Now, "test");
        var handler = new GetNoticeHandler(_repository, Editor());

        var found = await handler.Handle(new GetNotice(notice.Id.Value), default);
        var missing = await handler.Handle(new GetNotice(Guid.NewGuid()), default);
        var otherCompany = await handler.Handle(new GetNotice(foreign.Id.Value), default);
        var removed = await handler.Handle(new GetNotice(deleted.Id.Value), default);

        found.Value.Should().Be(new NoticeDto(notice.Id.Value, Today, "Betriebsferien", "Zeile 1\nZeile 2", 3, true, notice.Version));
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        otherCompany.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        removed.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Abfragen_der_Pflege_brauchen_Leserecht()
    {
        var notice = _repository.Seed("Betriebsferien", Today);
        var withoutView = UserWith(NoticePermissions.Edit, NoticePermissions.Delete);

        var list = await new ListNoticesHandler(_repository, withoutView).Handle(new ListNotices(), default);
        var single = await new GetNoticeHandler(_repository, withoutView).Handle(new GetNotice(notice.Id.Value), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        single.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Reads.Should().Be(0, "ohne Recht wird nichts gelesen");
    }

    // ---- Startseite ----------------------------------------------------------

    [Fact]
    public async Task Current_zeigt_alle_aktiven_Mitteilungen_in_der_Reihenfolge_der_Sortierung()
    {
        var third = _repository.Seed("Dritte", Today.AddDays(-30), sortOrder: 30, text: "Text 3");
        var first = _repository.Seed("Erste", Today, sortOrder: 10, text: "Text 1");
        var secondOlder = _repository.Seed("Zweite, älter", Today.AddDays(-5), sortOrder: 20);
        var secondNewer = _repository.Seed("Zweite, neuer", Today.AddDays(-1), sortOrder: 20);
        _repository.Seed("Inaktiv", Today.AddDays(-1), sortOrder: 1, isActive: false);
        var datedTomorrow = _repository.Seed("Datum morgen", Today.AddDays(1), sortOrder: 1);
        _repository.Seed("Gelöscht", Today, sortOrder: 1).MarkDeleted(Now, "test");
        _repository.Seed("Andere Firma", Today, sortOrder: 1, inCompany: TenantId.New());
        var handler = new ListCurrentNoticesHandler(_repository, UserWith(), _clock);

        var result = await handler.Handle(new ListCurrentNotices(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(notice => notice.Id).Should().Equal(
            datedTomorrow.Id.Value, first.Id.Value, secondNewer.Id.Value, secondOlder.Id.Value, third.Id.Value);
        result.Value[1].Should().Be(new CurrentNoticeDto(first.Id.Value, Today, "Erste", "Text 1"));
    }

    [Fact]
    public async Task Current_braucht_keine_Berechtigung_auf_die_Maske_aber_eine_Anmeldung()
    {
        _repository.Seed("Betriebsferien", Today);

        var signedIn = await new ListCurrentNoticesHandler(_repository, UserWith(), _clock)
            .Handle(new ListCurrentNotices(), default);
        var readsAfterSignedIn = _repository.Reads;
        var anonymous = await new ListCurrentNoticesHandler(_repository, new AnonymousUser(), _clock)
            .Handle(new ListCurrentNotices(), default);

        signedIn.IsSuccess.Should().BeTrue();
        signedIn.Value.Should().ContainSingle();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        _repository.Reads.Should().Be(readsAfterSignedIn, "ohne Anmeldung wird nichts gelesen");
    }

    [Fact]
    public async Task Current_rechnet_mit_dem_Tag_in_der_Schweiz()
    {
        // 23:30 Uhr UTC am 12.11. ist in der Schweiz bereits der 13.11., 00:30 Uhr.
        _clock.UtcNow = new DateTimeOffset(2026, 11, 12, 23, 30, 0, TimeSpan.Zero);
        var tomorrow = _repository.Seed("Ab dem 13.", Today.AddDays(1));
        var handler = new ListCurrentNoticesHandler(_repository, UserWith(), _clock);

        var result = await handler.Handle(new ListCurrentNotices(), default);

        result.Value.Select(notice => notice.Id).Should().Equal(tomorrow.Id.Value);
    }

    // ---- Anlegen ---------------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateNoticeHandler(_repository, UserWith(NoticePermissions.View, NoticePermissions.Delete));

        var result = await handler.Handle(new CreateNotice(Today, "Betriebsferien", null, 0, true), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Mitteilung_in_der_Firma_der_Anfrage_an()
    {
        var handler = new CreateNoticeHandler(_repository, Editor());

        var result = await handler.Handle(
            new CreateNotice(Today, "  Betriebsferien ", "Zeile 1\r\nZeile 2 <b>fett</b>", 15, true), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.Rows.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.TenantId.Should().Be(_company.Value);
        created.IssueDate.Should().Be(Today);
        created.Title.Should().Be("Betriebsferien");
        created.Text.Should().Be("Zeile 1\nZeile 2 <b>fett</b>", "der Text bleibt reiner Text; Markup wird nicht ausgewertet");
        created.SortOrder.Should().Be(15);
        created.IsActive.Should().BeTrue();
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_meldet_verletzte_Regel_der_Domaene_als_Geschaeftsregel()
    {
        var handler = new CreateNoticeHandler(_repository, Editor());

        var result = await handler.Handle(new CreateNotice(Today, "   ", null, 0, true), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>();
        _repository.Rows.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var notice = _repository.Seed("Betriebsferien", Today);
        var handler = new UpdateNoticeHandler(_repository, UserWith(NoticePermissions.View, NoticePermissions.Delete));

        var result = await handler.Handle(
            new UpdateNotice(notice.Id.Value, notice.Version, Today, "Geändert", null, 0, true), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        notice.Title.Should().Be("Betriebsferien");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_alle_Angaben()
    {
        var notice = _repository.Seed("Betriebsferien", Today, sortOrder: 1, text: "Alt");
        var handler = new UpdateNoticeHandler(_repository, Editor());

        var result = await handler.Handle(
            new UpdateNotice(notice.Id.Value, notice.Version, Today.AddDays(2), "Betriebsferien 2026", "Neu", 7, false), default);

        result.IsSuccess.Should().BeTrue();
        notice.IssueDate.Should().Be(Today.AddDays(2));
        notice.Title.Should().Be("Betriebsferien 2026");
        notice.Text.Should().Be("Neu");
        notice.SortOrder.Should().Be(7);
        notice.IsActive.Should().BeFalse();
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_ist_ein_Konflikt()
    {
        var notice = _repository.Seed("Betriebsferien", Today);
        var handler = new UpdateNoticeHandler(_repository, Editor());

        var result = await handler.Handle(
            new UpdateNotice(notice.Id.Value, notice.Version + 1, Today, "Geändert", null, 0, true), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        notice.Title.Should().Be("Betriebsferien");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_findet_keine_geloeschte_und_keine_Mitteilung_einer_anderen_Firma()
    {
        var deleted = _repository.Seed("Gelöscht", Today);
        deleted.MarkDeleted(Now, "test");
        var foreign = _repository.Seed("Andere Firma", Today, inCompany: TenantId.New());
        var handler = new UpdateNoticeHandler(_repository, Editor());

        var onDeleted = await handler.Handle(new UpdateNotice(deleted.Id.Value, deleted.Version, Today, "Geändert", null, 0, true), default);
        var onForeign = await handler.Handle(new UpdateNotice(foreign.Id.Value, foreign.Version, Today, "Geändert", null, 0, true), default);
        var onUnknown = await handler.Handle(new UpdateNotice(Guid.NewGuid(), 0, Today, "Geändert", null, 0, true), default);

        onDeleted.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        onForeign.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        onUnknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        foreign.Title.Should().Be("Andere Firma");
    }

    [Fact]
    public async Task Update_meldet_verletzte_Regel_der_Domaene_und_laesst_die_Mitteilung_unveraendert()
    {
        var notice = _repository.Seed("Betriebsferien", Today, text: "Alt");
        var handler = new UpdateNoticeHandler(_repository, Editor());

        var result = await handler.Handle(
            new UpdateNotice(notice.Id.Value, notice.Version, Today, "Geändert", new string('x', Notice.TextMaxLength + 1), 0, true), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>();
        notice.Title.Should().Be("Betriebsferien");
        notice.Text.Should().Be("Alt");
        _repository.Updates.Should().Be(0);
    }

    // ---- Löschen ---------------------------------------------------------------

    [Fact]
    public async Task Delete_ohne_Loeschrecht_wird_abgelehnt()
    {
        var notice = _repository.Seed("Betriebsferien", Today);
        var handler = new DeleteNoticeHandler(_repository, UserWith(NoticePermissions.View, NoticePermissions.Edit));

        var result = await handler.Handle(new DeleteNotice(notice.Id.Value, notice.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        notice.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_markiert_die_Mitteilung_als_geloescht_und_sie_verschwindet_von_der_Startseite()
    {
        var notice = _repository.Seed("Betriebsferien", Today);
        var handler = new DeleteNoticeHandler(_repository, Editor());

        var result = await handler.Handle(new DeleteNotice(notice.Id.Value, notice.Version), default);
        var current = await new ListCurrentNoticesHandler(_repository, UserWith(), _clock).Handle(new ListCurrentNotices(), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Rows.Should().ContainSingle("die Zeile bleibt als Historie erhalten");
        notice.IsDeleted.Should().BeTrue();
        notice.DeletedAt.Should().Be(Now);
        notice.DeletedBy.Should().Be(InMemoryNoticeRepository.Actor);
        current.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_mit_veralteter_Version_ist_ein_Konflikt()
    {
        var notice = _repository.Seed("Betriebsferien", Today);
        var handler = new DeleteNoticeHandler(_repository, Editor());

        var result = await handler.Handle(new DeleteNotice(notice.Id.Value, notice.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        notice.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_findet_keine_Mitteilung_einer_anderen_Firma()
    {
        var foreign = _repository.Seed("Andere Firma", Today, inCompany: TenantId.New());
        var handler = new DeleteNoticeHandler(_repository, Editor());

        var result = await handler.Handle(new DeleteNotice(foreign.Id.Value, foreign.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        foreign.IsDeleted.Should().BeFalse();
    }

    // ---- Eingabeprüfung --------------------------------------------------------

    [Fact]
    public void Validatoren_verlangen_Titel_und_Datum_und_begrenzen_die_Laengen()
    {
        var create = new CreateNoticeValidator().TestValidate(
            new CreateNotice(default, " ", new string('x', Notice.TextMaxLength + 1), 0, true));
        var update = new UpdateNoticeValidator().TestValidate(
            new UpdateNotice(Guid.Empty, 0, default, new string('t', Notice.TitleMaxLength + 1), null, 0, true));
        var delete = new DeleteNoticeValidator().TestValidate(new DeleteNotice(Guid.Empty, 0));

        create.ShouldHaveValidationErrorFor(command => command.IssueDate).WithErrorMessage(NoticeRules.IssueDateRequiredMessage);
        create.ShouldHaveValidationErrorFor(command => command.Title).WithErrorMessage(NoticeRules.TitleRequiredMessage);
        create.ShouldHaveValidationErrorFor(command => command.Text);
        update.ShouldHaveValidationErrorFor(command => command.Id);
        update.ShouldHaveValidationErrorFor(command => command.IssueDate);
        update.ShouldHaveValidationErrorFor(command => command.Title);
        update.ShouldNotHaveValidationErrorFor(command => command.Text);
        delete.ShouldHaveValidationErrorFor(command => command.Id);
    }

    [Fact]
    public void Validatoren_lassen_gueltige_Eingaben_durch()
    {
        var create = new CreateNoticeValidator().TestValidate(new CreateNotice(Today, "Betriebsferien", null, -3, false));
        var update = new UpdateNoticeValidator().TestValidate(
            new UpdateNotice(Guid.NewGuid(), 5, Today, new string('t', Notice.TitleMaxLength), new string('x', Notice.TextMaxLength), 0, true));

        create.ShouldNotHaveAnyValidationErrors();
        update.ShouldNotHaveAnyValidationErrors();
    }
}
