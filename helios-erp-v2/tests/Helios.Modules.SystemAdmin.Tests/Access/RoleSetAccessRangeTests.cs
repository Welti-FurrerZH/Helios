using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.SystemAdmin.Tests.Access;

public sealed class RoleSetAccessRangeTests
{
    private static readonly AccessRights ReadOnly = new(IsEnabled: true, IsVisible: true, IsReadOnly: true, CanDelete: false);

    private static Role RoleWith(params (string ScreenKey, AccessRights Rights)[] access)
    {
        var role = Role.Create(RoleId.New(), "Test", null);
        foreach (var (screenKey, rights) in access)
        {
            role.SetAccess(screenKey, rights);
        }

        return role;
    }

    [Fact]
    public void SetAccessRange_aendert_bestehende_Eintraege_und_legt_fehlende_an()
    {
        var role = RoleWith(("Currency", ReadOnly));
        var existing = role.Access.Single();

        var changed = role.SetAccessRange([("Currency", AccessRights.Full), ("Customer", ReadOnly)]);

        changed.Should().Equal("Currency", "Customer");
        role.AccessFor("Currency").Should().Be(AccessRights.Full);
        role.AccessFor("Customer").Should().Be(ReadOnly);
        role.Access.Should().HaveCount(2);
        role.Access.Should().Contain(existing);
    }

    [Fact]
    public void SetAccessRange_meldet_nur_Masken_deren_Rechte_sich_aendern()
    {
        var role = RoleWith(("Currency", ReadOnly), ("Customer", AccessRights.Full));

        var changed = role.SetAccessRange([("Currency", ReadOnly), ("Customer", AccessRights.None)]);

        changed.Should().Equal("Customer");
        role.AccessFor("Customer").Should().Be(AccessRights.None);
    }

    [Fact]
    public void SetAccessRange_legt_fuer_kein_Zugriff_keinen_leeren_Eintrag_an()
    {
        var role = RoleWith();

        var changed = role.SetAccessRange([("Currency", AccessRights.None)]);

        changed.Should().BeEmpty();
        role.Access.Should().BeEmpty();
    }

    [Fact]
    public void SetAccessRange_mit_ungueltigem_Schluessel_laesst_die_Rolle_unveraendert()
    {
        var role = RoleWith(("Currency", ReadOnly));

        var act = () => role.SetAccessRange([("Currency", AccessRights.Full), (" ", AccessRights.Full)]);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.role.screen_key_invalid");
        role.AccessFor("Currency").Should().Be(ReadOnly);
        role.Access.Should().ContainSingle();
    }

    [Fact]
    public void SetAccessRange_lehnt_eine_doppelt_genannte_Maske_ab()
    {
        var role = RoleWith(("Currency", ReadOnly));

        var act = () => role.SetAccessRange([("Currency", AccessRights.Full), (" Currency ", AccessRights.None)]);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.role.screen_key_duplicate");
        role.AccessFor("Currency").Should().Be(ReadOnly);
    }

    [Fact]
    public void SetAccessRange_lehnt_fehlende_Angaben_ab()
    {
        var role = RoleWith();

        var act = () => role.SetAccessRange(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
