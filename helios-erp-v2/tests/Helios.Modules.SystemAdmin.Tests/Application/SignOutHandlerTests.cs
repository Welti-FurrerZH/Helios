using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity;

namespace Helios.Modules.SystemAdmin.Tests.Application;

public sealed class SignOutHandlerTests
{
    private readonly IdentityWorld _world = new();

    private SignOutHandler Handler() => new(_world.Store, _world.SessionContext, _world.Clock);

    [Fact]
    public async Task SignOut_beendet_die_laufende_Sitzung_mit_Grund_signed_out()
    {
        var (current, _) = await _world.EnterSessionAsync();
        _world.Clock.Advance(TimeSpan.FromMinutes(5));

        var result = await Handler().Handle(new SignOut(), default);

        result.IsSuccess.Should().BeTrue();
        current.EndedAt.Should().Be(_world.Clock.UtcNow);
        current.EndReason.Should().Be(SessionEndReason.SignedOut);
    }

    [Fact]
    public async Task SignOut_laesst_andere_Sitzungen_desselben_Benutzers_offen()
    {
        var (other, otherToken) = _world.OpenSession();
        await _world.EnterSessionAsync();

        var result = await Handler().Handle(new SignOut(), default);

        result.IsSuccess.Should().BeTrue();
        other.EndedAt.Should().BeNull("abgemeldet wird nur die Sitzung der Anfrage");
        (await _world.CreateAuthenticator().AuthenticateAsync(otherToken, default)).Should().NotBeNull();
    }

    [Fact]
    public async Task SignOut_macht_das_Token_der_Sitzung_ungueltig()
    {
        var (_, token) = await _world.EnterSessionAsync();
        await Handler().Handle(new SignOut(), default);

        var principal = await _world.CreateAuthenticator().AuthenticateAsync(token, default);

        principal.Should().BeNull();
    }

    [Fact]
    public async Task SignOut_ohne_Sitzung_ist_kein_Fehler()
    {
        var (open, _) = _world.OpenSession();

        var result = await Handler().Handle(new SignOut(), default);

        result.IsSuccess.Should().BeTrue();
        open.EndedAt.Should().BeNull();
        _world.Store.Calls.Should().Be(0);
    }

    [Fact]
    public async Task SignOut_einer_bereits_beendeten_Sitzung_behaelt_Zeitpunkt_und_Grund_des_ersten_Endes()
    {
        var (current, _) = await _world.EnterSessionAsync();
        current.End(IdentityWorld.Start.AddMinutes(1), SessionEndReason.PasswordChanged);
        _world.Clock.Advance(TimeSpan.FromMinutes(5));

        var result = await Handler().Handle(new SignOut(), default);

        result.IsSuccess.Should().BeTrue();
        current.EndedAt.Should().Be(IdentityWorld.Start.AddMinutes(1));
        current.EndReason.Should().Be(SessionEndReason.PasswordChanged);
    }
}
