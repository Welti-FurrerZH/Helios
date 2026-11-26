using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests;

public sealed class SessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan AbsoluteLifetime = TimeSpan.FromDays(7);
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromHours(12);
    private static readonly TimeSpan TouchInterval = TimeSpan.FromMinutes(1);
    private static readonly string TokenHash = new('a', Session.TokenHashLength);

    private static Session StartSession(string? clientAddress = "10.0.0.1", string? userAgent = "Testbrowser") =>
        Session.Start(SessionId.New(), UserId.New(), TenantId.New(), TokenHash, Now, AbsoluteLifetime, clientAddress, userAgent);

    [Fact]
    public void Start_uebernimmt_die_Angaben()
    {
        var id = SessionId.New();
        var userId = UserId.New();
        var tenantId = TenantId.New();

        var session = Session.Start(id, userId, tenantId, TokenHash, Now, AbsoluteLifetime, " 10.0.0.1 ", " Testbrowser ");

        session.Id.Should().Be(id);
        session.UserId.Should().Be(userId);
        session.TenantId.Should().Be(tenantId.Value);
        session.TokenHash.Should().Be(TokenHash);
        session.CreatedAt.Should().Be(Now);
        session.LastSeenAt.Should().Be(Now);
        session.ExpiresAt.Should().Be(Now.Add(AbsoluteLifetime));
        session.EndedAt.Should().BeNull();
        session.EndReason.Should().BeNull();
        session.ClientAddress.Should().Be("10.0.0.1");
        session.UserAgent.Should().Be("Testbrowser");
        session.IsActive(Now, IdleTimeout).Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(63)]
    [InlineData(65)]
    public void Start_lehnt_Token_Hash_falscher_Laenge_ab(int length)
    {
        var tokenHash = new string('a', length);

        var act = () => Session.Start(SessionId.New(), UserId.New(), TenantId.New(), tokenHash, Now, AbsoluteLifetime, null, null);

        act.Should().Throw<ArgumentException>()
            .Which.ParamName.Should().Be("tokenHash");
    }

    [Fact]
    public void Start_lehnt_fehlenden_Token_Hash_ab()
    {
        var act = () => Session.Start(SessionId.New(), UserId.New(), TenantId.New(), null!, Now, AbsoluteLifetime, null, null);

        act.Should().Throw<ArgumentException>()
            .Which.ParamName.Should().Be("tokenHash");
    }

    [Fact]
    public void Start_lehnt_leere_Ids_ab()
    {
        var withoutSession = () => Session.Start(SessionId.Empty, UserId.New(), TenantId.New(), TokenHash, Now, AbsoluteLifetime, null, null);
        var withoutUser = () => Session.Start(SessionId.New(), UserId.Empty, TenantId.New(), TokenHash, Now, AbsoluteLifetime, null, null);
        var withoutCompany = () => Session.Start(SessionId.New(), UserId.New(), TenantId.Empty, TokenHash, Now, AbsoluteLifetime, null, null);

        withoutSession.Should().Throw<ArgumentException>();
        withoutUser.Should().Throw<ArgumentException>();
        withoutCompany.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Start_kuerzt_langen_User_Agent_auf_die_Hoechstlaenge()
    {
        var userAgent = "Mozilla/5.0-" + new string('x', Session.UserAgentMaxLength);

        var session = StartSession(userAgent: userAgent);

        session.UserAgent.Should().HaveLength(Session.UserAgentMaxLength);
        session.UserAgent.Should().Be(userAgent[..Session.UserAgentMaxLength], "der Anfang bleibt erhalten");
    }

    [Fact]
    public void Start_kuerzt_lange_Client_Adresse_auf_die_Hoechstlaenge()
    {
        var clientAddress = new string('1', Session.ClientAddressMaxLength + 10);

        var session = StartSession(clientAddress: clientAddress);

        session.ClientAddress.Should().HaveLength(Session.ClientAddressMaxLength);
    }

    [Fact]
    public void Start_erlaubt_fehlende_Angaben_zum_Client()
    {
        var session = StartSession(clientAddress: null, userAgent: null);

        session.ClientAddress.Should().BeEmpty();
        session.UserAgent.Should().BeEmpty();
    }

    [Fact]
    public void IsActive_ist_falsch_nach_Ablauf_der_Untaetigkeit()
    {
        var session = StartSession();
        var idleEnd = Now.Add(IdleTimeout);

        session.IsActive(idleEnd.AddSeconds(-1), IdleTimeout).Should().BeTrue();
        session.IsActive(idleEnd, IdleTimeout).Should().BeFalse("die Frist ist mit ihrem Ende abgelaufen");
        session.IsActive(idleEnd.AddSeconds(1), IdleTimeout).Should().BeFalse();
    }

    [Fact]
    public void IsActive_ist_falsch_nach_dem_absoluten_Ende_auch_bei_Aktivitaet()
    {
        var session = StartSession();
        var expiresAt = Now.Add(AbsoluteLifetime);
        session.Touch(expiresAt.AddMinutes(-5), TouchInterval).Should().BeTrue();

        session.IsActive(expiresAt.AddSeconds(-1), IdleTimeout).Should().BeTrue();
        session.IsActive(expiresAt, IdleTimeout).Should().BeFalse("das späteste Ende gilt unabhängig von der Aktivität");
        session.IsActive(expiresAt.AddSeconds(1), IdleTimeout).Should().BeFalse();
    }

    [Fact]
    public void IsActive_ist_falsch_nach_End()
    {
        var session = StartSession();

        session.End(Now.AddMinutes(1), SessionEndReason.SignedOut);

        session.EndedAt.Should().Be(Now.AddMinutes(1));
        session.EndReason.Should().Be("signed_out");
        session.IsActive(Now.AddMinutes(2), IdleTimeout).Should().BeFalse();
    }

    [Fact]
    public void Touch_fuehrt_den_Zeitpunkt_erst_nach_dem_Mindestabstand_nach()
    {
        var session = StartSession();

        session.Touch(Now.AddSeconds(59), TouchInterval).Should().BeFalse();
        session.LastSeenAt.Should().Be(Now);

        session.Touch(Now.AddSeconds(60), TouchInterval).Should().BeTrue();
        session.LastSeenAt.Should().Be(Now.AddSeconds(60));

        session.Touch(Now.AddSeconds(90), TouchInterval).Should().BeFalse("der Abstand zählt ab dem letzten Vermerk");
        session.LastSeenAt.Should().Be(Now.AddSeconds(60));
    }

    [Fact]
    public void Touch_verlaengert_die_Frist_der_Untaetigkeit()
    {
        var session = StartSession();

        session.Touch(Now.AddHours(6), TouchInterval).Should().BeTrue();

        session.IsActive(Now.AddHours(13), IdleTimeout).Should().BeTrue();
        session.IsActive(Now.AddHours(18), IdleTimeout).Should().BeFalse();
    }

    [Fact]
    public void Touch_aendert_eine_beendete_Sitzung_nie()
    {
        var session = StartSession();
        session.End(Now.AddMinutes(1), SessionEndReason.SignedOut);

        var touched = session.Touch(Now.AddHours(1), TouchInterval);

        touched.Should().BeFalse();
        session.LastSeenAt.Should().Be(Now);
        session.IsActive(Now.AddHours(1), IdleTimeout).Should().BeFalse();
    }

    [Fact]
    public void End_behaelt_beim_zweiten_Aufruf_Zeitpunkt_und_Grund_des_ersten()
    {
        var session = StartSession();
        session.End(Now.AddMinutes(1), SessionEndReason.SignedOut);

        session.End(Now.AddMinutes(5), SessionEndReason.Expired);

        session.EndedAt.Should().Be(Now.AddMinutes(1));
        session.EndReason.Should().Be(SessionEndReason.SignedOut);
    }

    [Fact]
    public void End_kuerzt_langen_Grund_auf_die_Hoechstlaenge()
    {
        var session = StartSession();

        session.End(Now, new string('g', Session.EndReasonMaxLength + 10));

        session.EndReason.Should().HaveLength(Session.EndReasonMaxLength);
    }
}
