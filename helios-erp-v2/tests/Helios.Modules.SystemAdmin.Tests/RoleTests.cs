using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.SystemAdmin.Tests;

public sealed class AccessRightsTests
{
    // Spalten: Berechtigt, Sichtbar, Nur Lesen, Löschen => Ansehen, Bearbeiten, Löschen.
    [Theory]
    [InlineData(true, true, false, true, true, true, true)]
    [InlineData(true, true, false, false, true, true, false)]
    [InlineData(true, true, true, true, true, false, false)]
    [InlineData(true, true, true, false, true, false, false)]
    [InlineData(true, false, false, true, true, true, true)]
    [InlineData(true, false, false, false, true, true, false)]
    [InlineData(true, false, true, true, true, false, false)]
    [InlineData(true, false, true, false, true, false, false)]
    [InlineData(false, true, false, true, false, false, false)]
    [InlineData(false, true, false, false, false, false, false)]
    [InlineData(false, true, true, true, false, false, false)]
    [InlineData(false, true, true, false, false, false, false)]
    [InlineData(false, false, false, true, false, false, false)]
    [InlineData(false, false, false, false, false, false, false)]
    [InlineData(false, false, true, true, false, false, false)]
    [InlineData(false, false, true, false, false, false, false)]
    public void Rechte_ergeben_sich_aus_den_vier_Schaltern(
        bool isEnabled,
        bool isVisible,
        bool isReadOnly,
        bool canDelete,
        bool mayView,
        bool mayEdit,
        bool mayDelete)
    {
        var rights = new AccessRights(isEnabled, isVisible, isReadOnly, canDelete);

        rights.MayView.Should().Be(mayView);
        rights.MayEdit.Should().Be(mayEdit);
        rights.MayDelete.Should().Be(mayDelete);
    }

    [Fact]
    public void Nur_Lesen_sperrt_Bearbeiten_und_Loeschen()
    {
        var rights = new AccessRights(IsEnabled: true, IsVisible: true, IsReadOnly: true, CanDelete: true);

        rights.MayView.Should().BeTrue();
        rights.MayEdit.Should().BeFalse();
        rights.MayDelete.Should().BeFalse("eine schreibgeschützte Maske löscht nichts, auch wenn «Löschen» gesetzt ist");
    }

    [Fact]
    public void Nicht_berechtigt_sperrt_alles()
    {
        var rights = new AccessRights(IsEnabled: false, IsVisible: true, IsReadOnly: false, CanDelete: true);

        rights.MayView.Should().BeFalse();
        rights.MayEdit.Should().BeFalse();
        rights.MayDelete.Should().BeFalse();
    }

    [Fact]
    public void None_gewaehrt_keinen_Zugriff()
    {
        var rights = AccessRights.None;

        rights.Should().Be(new AccessRights(false, false, false, false));
        rights.MayView.Should().BeFalse();
        rights.MayEdit.Should().BeFalse();
        rights.MayDelete.Should().BeFalse();
    }

    [Fact]
    public void Full_gewaehrt_vollen_Zugriff()
    {
        var rights = AccessRights.Full;

        rights.Should().Be(new AccessRights(IsEnabled: true, IsVisible: true, IsReadOnly: false, CanDelete: true));
        rights.MayView.Should().BeTrue();
        rights.MayEdit.Should().BeTrue();
        rights.MayDelete.Should().BeTrue();
    }
}

public sealed class RoleTests
{
    private static readonly AccessRights ReadOnly = new(IsEnabled: true, IsVisible: true, IsReadOnly: true, CanDelete: false);

    private static Role NewRole() => Role.Create(RoleId.New(), "Disponent", "Disposition und Auftragserfassung");

    [Fact]
    public void Create_normalisiert_Name_und_Beschreibung()
    {
        var id = RoleId.New();

        var role = Role.Create(id, "  Disponent ", "  Disposition ", legacyId: 7);

        role.Id.Should().Be(id);
        role.Name.Should().Be("Disponent");
        role.Description.Should().Be("Disposition");
        role.LegacyId.Should().Be(7);
        role.Access.Should().BeEmpty();
    }

    [Fact]
    public void Create_erlaubt_fehlende_Beschreibung()
    {
        var role = Role.Create(RoleId.New(), "Disponent", null);

        role.Description.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_lehnt_leeren_Namen_ab(string? name)
    {
        var act = () => Role.Create(RoleId.New(), name, null);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.role.name_invalid");
    }

    [Fact]
    public void Create_lehnt_zu_langen_Namen_ab()
    {
        var act = () => Role.Create(RoleId.New(), new string('a', Role.NameMaxLength + 1), null);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.role.name_invalid");
    }

    [Fact]
    public void Create_lehnt_zu_lange_Beschreibung_ab()
    {
        var act = () => Role.Create(RoleId.New(), "Disponent", new string('a', Role.DescriptionMaxLength + 1));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.role.description_too_long");
    }

    [Fact]
    public void Create_lehnt_leere_Id_ab()
    {
        var act = () => Role.Create(RoleId.Empty, "Disponent", null);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Change_lehnt_leeren_Namen_ab_und_laesst_die_Rolle_unveraendert()
    {
        var role = NewRole();

        var act = () => role.Change(" ", "neu");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.role.name_invalid");
        role.Name.Should().Be("Disponent");
        role.Description.Should().Be("Disposition und Auftragserfassung");
    }

    [Fact]
    public void AccessFor_liefert_ohne_Eintrag_keinen_Zugriff()
    {
        var role = NewRole();
        role.SetAccess("Currency", AccessRights.Full);

        var rights = role.AccessFor("Customer");

        rights.Should().Be(AccessRights.None, "eine Maske ohne Eintrag ist gesperrt");
        rights.MayView.Should().BeFalse();
    }

    [Fact]
    public void AccessFor_liefert_fuer_neue_Rolle_keinen_Zugriff()
    {
        var role = NewRole();

        role.AccessFor("Currency").Should().Be(AccessRights.None);
    }

    [Fact]
    public void AccessFor_unterscheidet_Gross_und_Kleinschreibung()
    {
        var role = NewRole();
        role.SetAccess("Currency", AccessRights.Full);

        role.AccessFor("currency").Should().Be(AccessRights.None, "Schlüssel der Masken werden buchstabengetreu verglichen");
    }

    [Fact]
    public void SetAccess_fuegt_Eintrag_hinzu()
    {
        var role = NewRole();

        role.SetAccess("Currency", AccessRights.Full);

        var entry = role.Access.Should().ContainSingle().Which;
        entry.ScreenKey.Should().Be("Currency");
        entry.Id.IsEmpty.Should().BeFalse();
        entry.Rights.Should().Be(AccessRights.Full);
        role.AccessFor("Currency").Should().Be(AccessRights.Full);
    }

    [Fact]
    public void SetAccess_aendert_bestehenden_Eintrag_statt_einen_zweiten_anzulegen()
    {
        var role = NewRole();
        role.SetAccess("Currency", AccessRights.Full);
        var first = role.Access.Single();

        role.SetAccess("Currency", ReadOnly);

        role.Access.Should().ContainSingle().Which.Should().BeSameAs(first);
        first.IsEnabled.Should().BeTrue();
        first.IsVisible.Should().BeTrue();
        first.IsReadOnly.Should().BeTrue();
        first.CanDelete.Should().BeFalse();
        role.AccessFor("Currency").Should().Be(ReadOnly);
    }

    [Fact]
    public void SetAccess_fuehrt_je_Maske_einen_eigenen_Eintrag()
    {
        var role = NewRole();

        role.SetAccess("Currency", AccessRights.Full);
        role.SetAccess("Customer", ReadOnly);

        role.Access.Should().HaveCount(2);
        role.AccessFor("Currency").Should().Be(AccessRights.Full);
        role.AccessFor("Customer").Should().Be(ReadOnly);
    }

    [Fact]
    public void SetAccess_entfernt_Leerraum_am_Schluessel()
    {
        var role = NewRole();

        role.SetAccess(" Currency ", AccessRights.Full);
        role.SetAccess("Currency", ReadOnly);

        role.Access.Should().ContainSingle().Which.ScreenKey.Should().Be("Currency");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SetAccess_lehnt_leeren_Schluessel_ab(string screenKey)
    {
        var role = NewRole();

        var act = () => role.SetAccess(screenKey, AccessRights.Full);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.role.screen_key_invalid");
        role.Access.Should().BeEmpty();
    }

    [Fact]
    public void RemoveAllAccess_entfernt_jeden_Eintrag_und_nennt_die_Masken()
    {
        var role = NewRole();
        role.SetAccess("Currency", AccessRights.Full);
        role.SetAccess("Customer", ReadOnly);

        var removed = role.RemoveAllAccess();

        removed.Should().Equal("Currency", "Customer");
        role.Access.Should().BeEmpty();
        role.AccessFor("Currency").Should().Be(AccessRights.None, "ohne Eintrag gibt es keinen Zugriff");
        role.AccessFor("Customer").Should().Be(AccessRights.None);
    }

    [Fact]
    public void RemoveAllAccess_ist_wiederholbar_und_laesst_die_Rolle_sonst_unveraendert()
    {
        var role = NewRole();
        role.SetAccess("Currency", AccessRights.Full);
        role.RemoveAllAccess();

        var again = role.RemoveAllAccess();

        again.Should().BeEmpty();
        role.Name.Should().Be("Disponent");
        role.Description.Should().Be("Disposition und Auftragserfassung");
    }

    [Fact]
    public void Nach_RemoveAllAccess_lassen_sich_Rechte_wieder_setzen()
    {
        var role = NewRole();
        role.SetAccess("Currency", AccessRights.Full);
        role.RemoveAllAccess();

        role.SetAccess("Currency", ReadOnly);

        role.Access.Should().ContainSingle().Which.Rights.Should().Be(ReadOnly);
    }

    [Fact]
    public void SetAccess_lehnt_zu_langen_Schluessel_ab()
    {
        var role = NewRole();

        var act = () => role.SetAccess(new string('a', ScreenAccess.ScreenKeyMaxLength + 1), AccessRights.Full);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.role.screen_key_invalid");
    }
}
