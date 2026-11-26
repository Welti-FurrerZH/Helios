using FluentAssertions;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Tests.Application;

public sealed class SetUserPasswordHandlerTests
{
    private const string NewPassword = "Start-2026-Luzern";

    private static readonly string OldHash = FakePasswordHasher.Current(IdentityWorld.Password);

    private readonly IdentityWorld _world = new();

    /// <summary>Verwalter der Firma der Testwelt mit dem Recht, Benutzer zu ändern.</summary>
    private StubCurrentUser Administrator() =>
        new(_world.Company.Id, SystemAdminPermissions.Users.View, SystemAdminPermissions.Users.Edit, SystemAdminPermissions.Administrator);

    /// <summary>Darf Benutzer bearbeiten, trägt aber das Kennzeichen «Administrator» nicht.</summary>
    private StubCurrentUser Editor() =>
        new(_world.Company.Id, SystemAdminPermissions.Users.View, SystemAdminPermissions.Users.Edit);

    private SetUserPasswordHandler Handler(ICurrentUser currentUser) =>
        new(_world.Store, _world.Hasher, currentUser, _world.Clock, _world.Options);

    private SetUserPassword Command(string newPassword = NewPassword) => new(_world.User.Id.Value, newPassword);

    // ---- Berechtigung ----------------------------------------------------

    [Fact]
    public async Task SetUserPassword_ohne_Recht_Benutzer_zu_aendern_wird_abgelehnt()
    {
        var reader = new StubCurrentUser(
            _world.Company.Id,
            SystemAdminPermissions.Users.View,
            SystemAdminPermissions.Users.Delete,
            SystemAdminPermissions.Administrator);
        var (session, _) = _world.OpenSession();

        var result = await Handler(reader).Handle(Command(), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(SystemAdminPermissions.Users.Edit);
        _world.User.PasswordHash.Should().Be(OldHash);
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task SetUserPassword_ohne_Firma_wird_abgelehnt()
    {
        var withoutCompany = new StubCurrentUser(null, SystemAdminPermissions.Users.Edit);

        var result = await Handler(withoutCompany).Handle(Command(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.User.PasswordHash.Should().Be(OldHash);
    }

    // ---- Benutzer der eigenen Firma --------------------------------------

    [Fact]
    public async Task SetUserPassword_fuer_Benutzer_ausserhalb_der_eigenen_Firma_meldet_nicht_gefunden()
    {
        var otherCompany = _world.AddCompany("Fremde Spedition AG");
        var otherRole = _world.AddRole(otherCompany, "Disposition", (IdentityWorld.UserScreen, AccessRights.Full));
        var stranger = _world.AddUser("f.fremd");
        _world.AddMembership(stranger, otherCompany, otherRole);
        var (session, _) = _world.OpenSession(stranger, otherCompany);

        var result = await Handler(Administrator()).Handle(new SetUserPassword(stranger.Id.Value, NewPassword), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        stranger.PasswordHash.Should().Be(OldHash);
        stranger.MustChangePassword.Should().BeFalse();
        session.EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task SetUserPassword_fuer_Benutzer_ohne_jede_Zuordnung_meldet_nicht_gefunden()
    {
        var unassigned = _world.AddUser("o.zuordnung");

        var result = await Handler(Administrator()).Handle(new SetUserPassword(unassigned.Id.Value, NewPassword), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unassigned.PasswordHash.Should().Be(OldHash);
    }

    [Fact]
    public async Task SetUserPassword_fuer_unbekannten_Benutzer_meldet_nicht_gefunden()
    {
        var result = await Handler(Administrator()).Handle(new SetUserPassword(Guid.NewGuid(), NewPassword), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Regeln für das Passwort -----------------------------------------

    [Theory]
    [InlineData("kurz")]
    [InlineData("Start-M.Muster-2026")]
    public async Task SetUserPassword_lehnt_ein_Passwort_ab_das_die_Regeln_verletzt(string newPassword)
    {
        var (session, _) = _world.OpenSession();

        var result = await Handler(Administrator()).Handle(Command(newPassword), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(SetUserPassword.NewPassword));
        _world.User.PasswordHash.Should().Be(OldHash);
        _world.User.MustChangePassword.Should().BeFalse();
        session.EndedAt.Should().BeNull();
    }

    // ---- Erfolg ----------------------------------------------------------

    [Fact]
    public async Task SetUserPassword_setzt_den_Hash_und_verlangt_standardmaessig_den_Wechsel()
    {
        _world.Clock.Advance(TimeSpan.FromHours(1));

        var result = await Handler(Administrator()).Handle(Command(), default);

        result.IsSuccess.Should().BeTrue();
        _world.User.PasswordHash.Should().Be(FakePasswordHasher.Current(NewPassword));
        _world.User.MustChangePassword.Should().BeTrue();
        _world.User.PasswordChangedAt.Should().Be(_world.Clock.UtcNow);
    }

    [Fact]
    public async Task SetUserPassword_auf_das_eigene_Konto_wird_abgelehnt()
    {
        var own = _world.AddUser("a.admin");
        _world.AddMembership(own, _world.Company, _world.Role);
        var self = new SelfUser(Administrator(), own.Id);

        var result = await Handler(self).Handle(new SetUserPassword(own.Id.Value, NewPassword), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        own.PasswordHash.Should().Be(OldHash);
    }

    [Fact]
    public async Task SetUserPassword_fuer_Benutzer_mit_Zuordnung_in_einer_weiteren_Firma_wird_abgelehnt()
    {
        var otherCompany = _world.AddCompany("Fremde Spedition AG");
        var otherRole = _world.AddRole(otherCompany, "Leitung", (IdentityWorld.UserScreen, AccessRights.Full));
        _world.AddMembership(_world.User, otherCompany, otherRole);

        var result = await Handler(Administrator()).Handle(Command(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.User.PasswordHash.Should().Be(OldHash);
        _world.User.MustChangePassword.Should().BeFalse();
    }

    [Fact]
    public async Task SetUserPassword_verlangt_das_Kennzeichen_Administrator()
    {
        var refused = await Handler(Editor()).Handle(Command(), default);

        var error = refused.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(SystemAdminPermissions.Administrator);
        _world.User.PasswordHash.Should().Be(OldHash);

        var allowed = await Handler(Administrator()).Handle(Command(), default);

        allowed.IsSuccess.Should().BeTrue();
        _world.User.MustChangePassword.Should().BeTrue();
    }

    [Fact]
    public async Task SetUserPassword_hebt_eine_Sperre_nach_Fehlversuchen_auf()
    {
        for (var attempt = 1; attempt <= _world.Options.MaxFailedSignIns; attempt++)
        {
            _world.User.RegisterFailedSignIn(_world.Clock.UtcNow, _world.Options.MaxFailedSignIns, _world.Options.LockoutDuration);
        }

        _world.User.RegisterFailedSignIn(_world.Clock.UtcNow, _world.Options.MaxFailedSignIns, _world.Options.LockoutDuration);
        _world.User.IsLockedOut(_world.Clock.UtcNow).Should().BeTrue();
        _world.User.FailedSignInCount.Should().Be(1);

        var result = await Handler(Administrator()).Handle(Command(), default);

        result.IsSuccess.Should().BeTrue();
        _world.User.LockoutEnd.Should().BeNull();
        _world.User.FailedSignInCount.Should().Be(0);
        _world.User.MaySignIn(_world.Clock.UtcNow).Should().BeTrue();
    }

    [Fact]
    public async Task SetUserPassword_beendet_alle_offenen_Sitzungen_des_Benutzers()
    {
        var (first, _) = _world.OpenSession();
        var (second, _) = _world.OpenSession();
        var (alreadyEnded, _) = _world.OpenSession();
        alreadyEnded.End(IdentityWorld.Start.AddMinutes(1), SessionEndReason.SignedOut);
        var colleague = _world.AddUser("a.kollege");
        _world.AddMembership(colleague, _world.Company, _world.Role);
        var (foreign, _) = _world.OpenSession(colleague);
        _world.Clock.Advance(TimeSpan.FromMinutes(10));

        var result = await Handler(Administrator()).Handle(Command(), default);

        result.IsSuccess.Should().BeTrue();
        first.EndedAt.Should().Be(_world.Clock.UtcNow);
        first.EndReason.Should().Be(SessionEndReason.PasswordChanged);
        second.EndedAt.Should().Be(_world.Clock.UtcNow);
        second.EndReason.Should().Be(SessionEndReason.PasswordChanged);
        alreadyEnded.EndReason.Should().Be(SessionEndReason.SignedOut, "eine beendete Sitzung behält ihren Grund");
        foreign.EndedAt.Should().BeNull("Sitzungen anderer Benutzer sind nicht betroffen");
    }

    [Fact]
    public async Task Nach_SetUserPassword_meldet_sich_der_Benutzer_mit_dem_neuen_Passwort_an_und_muss_es_ersetzen()
    {
        await Handler(Administrator()).Handle(Command(), default);
        var signIn = _world.CreateSignInHandler();

        var withOld = await signIn.Handle(_world.SignInCommand(), default);
        var withNew = await signIn.Handle(_world.SignInCommand(password: NewPassword), default);

        withOld.IsFailed.Should().BeTrue();
        withNew.IsSuccess.Should().BeTrue();
        withNew.Value.Session.MustChangePassword.Should().BeTrue();
        withNew.Value.Session.Permissions.Should().BeEmpty();
    }

    // ---- Validierung -----------------------------------------------------

    [Fact]
    public void Validator_verlangt_Benutzer_und_Passwort_und_begrenzt_dessen_Laenge()
    {
        var validator = new SetUserPasswordValidator();
        var user = Guid.NewGuid();

        validator.Validate(new SetUserPassword(user, "neu")).IsValid.Should().BeTrue();
        validator.Validate(new SetUserPassword(Guid.Empty, "neu"))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(SetUserPassword.UserId));
        validator.Validate(new SetUserPassword(user, string.Empty))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(SetUserPassword.NewPassword));
        validator.Validate(new SetUserPassword(user, new string('x', PasswordPolicy.MaxLength + 1)))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(SetUserPassword.NewPassword));
    }
}

/// <summary>Angemeldeter Benutzer mit vorgegebener Id; alles andere wie der umhüllte Benutzer.</summary>
internal sealed class SelfUser(ICurrentUser inner, Helios.Shared.Domain.Primitives.UserId id) : ICurrentUser
{
    public Helios.Shared.Domain.Primitives.UserId? Id => id;

    public string? UserName => inner.UserName;

    public Helios.Shared.Domain.Primitives.TenantId? TenantId => inner.TenantId;

    public bool IsAuthenticated => inner.IsAuthenticated;

    public IReadOnlyCollection<string> Permissions => inner.Permissions;

    public bool HasPermission(string permission) => inner.HasPermission(permission);
}
