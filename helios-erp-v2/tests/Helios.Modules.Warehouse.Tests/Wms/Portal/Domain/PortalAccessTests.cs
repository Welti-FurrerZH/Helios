using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Domain;

/// <summary>Rollen, Rechte, Einmal-Links, Sitzungen und Protokoll des Portals; alle Werte erfunden.</summary>
public sealed class PortalAccessTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid TenantId = Guid.Parse("0193e2a0-0000-7000-8000-0000000000f1");
    private static readonly Guid ClientId = Guid.Parse("0193e2a0-0000-7000-8000-000000000001");
    private static readonly PortalAccountId AccountId = PortalAccountId.From(Guid.Parse("0193e2a0-0000-7000-8000-0000000000b1"));
    private static readonly string HashA = new('a', 64);
    private static readonly string HashB = string.Concat(Enumerable.Repeat("0f", 32));

    [Fact]
    public void Rolle_braucht_Nummer_ab_1_und_einen_Namen()
    {
        var role = PortalRole.Create(1, " Admin ", "Alle Funktionen", legacyId: 3);

        role.Name.Should().Be("Admin");
        role.IsActive.Should().BeTrue();
        ((Action)(() => PortalRole.Create(0, "Admin", "", null))).Should().Throw<BusinessRuleViolationException>();
        ((Action)(() => PortalRole.Create(2, " ", "", null))).Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(PortalRuleNames.ValueRequired);
        ((Action)(() => role.Update(new string('r', PortalLimits.RoleNameMaxLength + 1), ""))).Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void Rolle_mit_aktiven_Konten_laesst_sich_nicht_deaktivieren_WR_P20()
    {
        var role = PortalRole.Create(4, "Leser", "", null);

        role.Deactivate(hasActiveAccounts: true).Code.Should().Be(PortalResultCodes.RoleInUse);
        role.IsActive.Should().BeTrue();
        role.Deactivate(hasActiveAccounts: false).IsSuccess.Should().BeTrue();
        role.IsActive.Should().BeFalse();
        role.Activate();
        role.IsActive.Should().BeTrue();
    }

    [Fact]
    public void Rechte_nur_aus_dem_Katalog_eine_Zeile_je_Rolle_und_Funktion_WR_P14_WR_P15()
    {
        var profile = PortalAccessProfile.Create(ClientId);
        var reader = PortalRoleId.New();
        var editor = PortalRoleId.New();

        profile.Set(reader, PortalFunctions.OrdersRead, true).IsSuccess.Should().BeTrue();
        profile.Set(reader, PortalFunctions.OrdersRead, true).IsSuccess.Should().BeTrue();
        profile.Set(reader, PortalFunctions.OrdersDelete, false).IsSuccess.Should().BeTrue();
        profile.Set(editor, PortalFunctions.OrdersEdit, true, legacyId: 77).IsSuccess.Should().BeTrue();
        profile.Set(reader, "GetItemSubCategory", true).Code.Should().Be(PortalResultCodes.FunctionUnknown);

        profile.Permissions.Should().HaveCount(2, "eine nicht berechtigte neue Zeile wird nicht angelegt");
        profile.EnabledFunctions(reader).Should().BeEquivalentTo([PortalFunctions.OrdersRead]);
        profile.EnabledFunctions(editor).Should().BeEquivalentTo([PortalFunctions.OrdersEdit]);

        profile.Set(reader, PortalFunctions.OrdersRead, false).IsSuccess.Should().BeTrue();
        profile.Permissions.Should().HaveCount(2);
        profile.EnabledFunctions(reader).Should().BeEmpty();
        profile.Permissions.Should().OnlyContain(permission => permission.AccessId == profile.Id);
    }

    [Fact]
    public void Jede_wirksame_Rechteaenderung_erhoeht_den_Zaehler_des_Kopfs_WR_P16()
    {
        var profile = PortalAccessProfile.Create(ClientId);
        var reader = PortalRoleId.New();
        profile.Revision.Should().Be(0);

        profile.Set(reader, PortalFunctions.OrdersRead, true);
        profile.Revision.Should().Be(1, "eine neue Zeile ist eine Änderung");

        profile.Set(reader, PortalFunctions.OrdersRead, true);
        profile.Set(reader, PortalFunctions.OrdersDelete, false);
        profile.Set(reader, "GetItemSubCategory", true);
        profile.Revision.Should().Be(1, "gleicher Wert, «nicht berechtigt» ohne Zeile und eine abgelehnte Funktion ändern nichts");

        profile.Set(reader, PortalFunctions.OrdersRead, false);
        profile.Revision.Should().Be(2, "Ausschalten einer bestehenden Zeile ist eine Änderung");

        profile.Set(reader, PortalFunctions.OrdersRead, false, legacyId: 91);
        profile.Revision.Should().Be(3, "der Altschlüssel der Übernahme ist eine Änderung");
        profile.Set(reader, PortalFunctions.OrdersRead, false, legacyId: 91);
        profile.Revision.Should().Be(3, "ein erneuter Übernahmelauf mit gleichen Werten ändert nichts");
    }

    [Fact]
    public void Funktion_Hersteller_lesen_ist_eigens_freigebbar_WR_P17()
    {
        var profile = PortalAccessProfile.Create(ClientId);
        var role = PortalRoleId.New();

        profile.Set(role, PortalFunctions.ManufacturersRead, true).IsSuccess.Should().BeTrue();

        profile.EnabledFunctions(role).Should().Contain(PortalFunctions.ManufacturersRead);
    }

    [Fact]
    public void Einmal_Link_ist_einmal_nutzbar_und_laeuft_ab_WR_P04()
    {
        var token = PortalCredentialToken.Issue(TenantId, AccountId, PortalTokenPurpose.PasswordReset, HashA, Now, PortalTokenLifetimes.Default, "portal:test");

        token.ExpiresAt.Should().Be(Now.AddMinutes(60));
        token.IsUsable(Now.AddMinutes(59)).Should().BeTrue();
        token.IsUsable(Now.AddMinutes(60)).Should().BeFalse();
        token.Use(Now.AddMinutes(1)).IsSuccess.Should().BeTrue();
        token.Use(Now.AddMinutes(2)).Code.Should().Be(PortalResultCodes.InvalidLink);

        var revoked = PortalCredentialToken.Issue(TenantId, AccountId, PortalTokenPurpose.Invitation, HashB, Now, PortalTokenLifetimes.Default, "portal:test");
        revoked.Revoke(Now);
        revoked.Use(Now).Code.Should().Be(PortalResultCodes.InvalidLink);
        revoked.Use(Now).Rule.Should().Be("WR-P04");
    }

    [Theory]
    [InlineData("")]
    [InlineData("klartext-token")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void Gespeichert_wird_nur_ein_Hash_in_der_Form_von_SessionTokens_Hash(string hash)
    {
        PortalTokenHash.IsValid(hash).Should().BeFalse();
        var issue = () => PortalCredentialToken.Issue(TenantId, AccountId, PortalTokenPurpose.Invitation, hash, Now, PortalTokenLifetimes.Default, "x");
        var start = () => PortalSession.Start(TenantId, AccountId, hash, Now, TimeSpan.FromHours(12), "", "");
        issue.Should().Throw<Exception>();
        start.Should().Throw<Exception>();
    }

    [Fact]
    public void Sitzung_endet_nach_Untaetigkeit_Hoechstdauer_oder_Abmelden_WR_P07()
    {
        var session = PortalSession.Start(TenantId, AccountId, HashA, Now, TimeSpan.FromHours(12), "203.0.113.7", new string('u', 400));
        var idle = TimeSpan.FromMinutes(60);

        session.UserAgent.Should().HaveLength(PortalLimits.UserAgentMaxLength);
        session.IsActive(Now.AddMinutes(59), idle).Should().BeTrue();
        session.IsActive(Now.AddMinutes(60), idle).Should().BeFalse();

        session.Touch(Now.AddMinutes(30), TimeSpan.FromMinutes(1)).Should().BeTrue();
        session.Touch(Now.AddMinutes(30).AddSeconds(30), TimeSpan.FromMinutes(1)).Should().BeFalse();
        session.IsActive(Now.AddMinutes(89), idle).Should().BeTrue();
        session.IsActive(Now.AddHours(12), idle).Should().BeFalse();

        session.End(Now.AddMinutes(40), PortalSessionEndReasons.SignedOut);
        session.End(Now.AddMinutes(50), PortalSessionEndReasons.Expired);
        session.EndedAt.Should().Be(Now.AddMinutes(40));
        session.EndReason.Should().Be(PortalSessionEndReasons.SignedOut);
        session.IsActive(Now.AddMinutes(41), idle).Should().BeFalse();
        session.Touch(Now.AddMinutes(45)).Should().BeFalse();
    }

    [Fact]
    public void Protokolleintrag_prueft_die_Art_und_kuerzt_Handelnden_und_Detail()
    {
        var entry = PortalEvent.Create(
            TenantId, Guid.Empty, AccountId, PortalEventKinds.All[0], Now, new string('a', 150), Guid.Empty, new string('d', 300));

        entry.WmsClientId.Should().BeNull();
        entry.SubjectId.Should().BeNull();
        entry.AccountId.Should().Be(AccountId.Value);
        entry.Actor.Should().HaveLength(PortalLimits.ActorMaxLength);
        entry.Detail.Should().HaveLength(PortalLimits.EventDetailMaxLength);
        PortalEvent.Create(TenantId, ClientId, null, PortalEventKinds.All[0], Now, " ", null, null).Actor.Should().Be("system:unbekannt");

        var badKind = () => PortalEvent.Create(TenantId, ClientId, null, "Sign In!", Now, "x", null, null);
        var noTenant = () => PortalEvent.Create(Guid.Empty, ClientId, null, PortalEventKinds.All[0], Now, "x", null, null);
        badKind.Should().Throw<ArgumentException>();
        noTenant.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Protokollarten_haben_die_Form_des_Katalogs()
    {
        PortalEventKinds.All.Should().HaveCount(15).And.OnlyHaveUniqueItems();
        PortalEventKinds.All.Should().OnlyContain(kind => PortalEventKinds.HasValidFormat(kind));
        PortalActors.ForAccount(AccountId).Should().Be("portal:" + AccountId.Value.ToString("D"));
    }
}
