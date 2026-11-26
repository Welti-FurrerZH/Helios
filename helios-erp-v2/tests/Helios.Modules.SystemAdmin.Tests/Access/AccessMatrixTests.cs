using FluentAssertions;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Access;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Access;

public sealed class AccessMatrixTests
{
    private readonly AccessWorld _world = new();

    private GetAccessMatrixHandler Handler(ICurrentUser currentUser) =>
        new(_world.Repository, currentUser, _world.SessionContext);

    private async Task<AccessMatrixDto> MatrixAsync()
    {
        var result = await Handler(_world.SignInAsEditor()).Handle(new GetAccessMatrix(), default);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    /// <summary>Schlüssel aller Masken des Menüs in der Reihenfolge, in der das Menü sie zeigt.</summary>
    private static IEnumerable<string> MenuOrder(IEnumerable<MenuNode> nodes)
    {
        foreach (var node in nodes)
        {
            if (node.ScreenKey is { } key)
            {
                yield return key;
                continue;
            }

            foreach (var child in MenuOrder(node.Children))
            {
                yield return child;
            }
        }
    }

    // ---- Berechtigung ----------------------------------------------------

    [Fact]
    public async Task Matrix_ohne_Recht_die_Maske_anzusehen_wird_abgelehnt()
    {
        var stranger = _world.SignIn(SystemAdminPermissions.Access.Edit, SystemAdminPermissions.Administrator);

        var result = await Handler(stranger).Handle(new GetAccessMatrix(), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Metadata["permission"].Should().Be(SystemAdminPermissions.Access.View);
    }

    [Fact]
    public async Task Matrix_ist_mit_dem_Recht_zum_Ansehen_allein_lesbar()
    {
        var reader = _world.SignIn(SystemAdminPermissions.Access.View);

        var result = await Handler(reader).Handle(new GetAccessMatrix(), default);

        result.IsSuccess.Should().BeTrue();
    }

    // ---- Masken ----------------------------------------------------------

    [Fact]
    public async Task Matrix_enthaelt_jede_Maske_des_Katalogs_genau_einmal()
    {
        var matrix = await MatrixAsync();

        var keys = matrix.Screens.Select(screen => screen.Key).ToList();
        keys.Should().OnlyHaveUniqueItems();
        keys.Should().BeEquivalentTo(MenuCatalog.Default.Screens.Select(screen => screen.Key));
        keys.Should().HaveCount(67);
    }

    [Fact]
    public async Task Matrix_zeigt_die_Masken_in_der_Reihenfolge_des_Menues()
    {
        var matrix = await MatrixAsync();

        var expected = MenuOrder(MenuCatalog.Default.Menu).Distinct().ToList();
        matrix.Screens.Select(screen => screen.Key).Take(expected.Count).Should().Equal(expected);
    }

    [Fact]
    public async Task Matrix_nennt_zu_jeder_Maske_den_Menuepfad()
    {
        var matrix = await MatrixAsync();

        var currency = matrix.Screens.Single(screen => screen.Key == AccessWorld.Currency);
        currency.Title.Should().Be("Währung");
        currency.MenuPath.Should().Equal("Stammdaten", "Finanzen");
        currency.Path.Should().Be("Stammdaten › Finanzen › Währung");

        var access = matrix.Screens.Single(screen => screen.Key == AccessWorld.AccessScreen);
        access.MenuPath.Should().Equal("Extra");
        access.Path.Should().Be("Extra › Zugriffsberechtigung");

        matrix.Screens.Should().OnlyContain(screen => screen.Path.EndsWith(screen.Title, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Matrix_kennzeichnet_die_Masken_der_Benutzer_und_Rechteverwaltung()
    {
        var matrix = await MatrixAsync();

        matrix.Screens.Where(screen => screen.RequiresAdministrator).Select(screen => screen.Key)
            .Should().BeEquivalentTo(new[] { "User", "Role", "UserCompany", "ContextAccess" });
    }

    [Fact]
    public void Geschuetzte_Masken_stehen_alle_im_Katalog()
    {
        AccessRules.AdministratorOnlyScreens.Should().Contain(AccessRules.AccessScreenKey);
        AccessRules.AdministratorOnlyScreens.Where(key => MenuCatalog.Default.Find(key) is null)
            .Should().BeEmpty("ein Schutz für eine Maske, die es nicht gibt, schützt nichts");
    }

    // ---- Rollen ----------------------------------------------------------

    [Fact]
    public async Task Matrix_enthaelt_die_Rollen_der_Firma_nach_Name_sortiert_mit_Versionsmarke()
    {
        _world.AddRole("Buchhaltung");
        FakeAccessAdminRepository.SetVersion(_world.OtherRole, 7);

        var matrix = await MatrixAsync();

        matrix.Roles.Select(role => role.Name).Should().Equal("Buchhaltung", "Disposition", "Verwaltung");
        var disposition = matrix.Roles.Single(role => role.Id == _world.OtherRole.Id.Value);
        disposition.Version.Should().Be(7);
    }

    [Fact]
    public async Task Matrix_zeigt_weder_geloeschte_Rollen_noch_Rollen_anderer_Firmen()
    {
        var deleted = _world.AddRole("Aufgehoben");
        deleted.MarkDeleted(IdentityWorld.Start, "test");
        var foreign = _world.AddRole(TenantId.New(), "Fremde Rolle", (AccessWorld.Currency, AccessRights.Full));

        var matrix = await MatrixAsync();

        matrix.Roles.Select(role => role.Id).Should().NotContain(new[] { deleted.Id.Value, foreign.Id.Value });
        matrix.Roles.Should().HaveCount(2);
    }

    [Fact]
    public async Task Matrix_nennt_die_Rolle_des_Aufrufers()
    {
        var matrix = await MatrixAsync();

        matrix.OwnRoleId.Should().Be(_world.OwnRole.Id.Value);
    }

    // ---- Rechte ----------------------------------------------------------

    [Fact]
    public async Task Matrix_hat_je_Rolle_und_Maske_genau_einen_Eintrag_in_der_Reihenfolge_der_Masken()
    {
        var matrix = await MatrixAsync();

        var screenKeys = matrix.Screens.Select(screen => screen.Key).ToList();
        matrix.Roles.Should().OnlyContain(role => role.Entries.Select(entry => entry.ScreenKey).SequenceEqual(screenKeys));
    }

    [Fact]
    public async Task Matrix_zeigt_gespeicherte_Rechte_und_fehlende_Eintraege_als_vier_leere_Schalter()
    {
        var matrix = await MatrixAsync();

        var disposition = matrix.Roles.Single(role => role.Id == _world.OtherRole.Id.Value);
        disposition.Entries.Single(entry => entry.ScreenKey == AccessWorld.Currency)
            .Should().Be(new AccessEntryDto(AccessWorld.Currency, IsEnabled: true, IsVisible: true, IsReadOnly: true, CanDelete: false));

        var withoutEntry = disposition.Entries.Where(entry => entry.ScreenKey != AccessWorld.Currency).ToList();
        withoutEntry.Should().HaveCount(66);
        withoutEntry.Should().OnlyContain(
            entry => !entry.IsEnabled && !entry.IsVisible && !entry.IsReadOnly && !entry.CanDelete,
            "ohne Eintrag hat eine Rolle keinen Zugriff (Abweichung A-012)");
    }

    [Fact]
    public async Task Matrix_legt_beim_Lesen_keine_Eintraege_an()
    {
        await MatrixAsync();

        _world.OtherRole.Access.Should().ContainSingle("das Altsystem legte beim Öffnen der Maske fehlende Einträge mit vollem Zugriff an");
        _world.Repository.Changed.Should().BeEmpty();
    }

    [Fact]
    public async Task Matrix_uebergeht_Eintraege_fuer_Masken_die_es_im_Katalog_nicht_gibt()
    {
        _world.OtherRole.SetAccess("GibtEsNicht", AccessRights.Full);

        var matrix = await MatrixAsync();

        matrix.Roles.SelectMany(role => role.Entries).Should().NotContain(entry => entry.ScreenKey == "GibtEsNicht");
    }

    // ---- Einzelne Rolle --------------------------------------------------

    [Fact]
    public async Task GetRoleAccess_liefert_die_Rolle_mit_allen_Masken()
    {
        var handler = new GetRoleAccessHandler(_world.Repository, _world.SignInAsEditor());

        var result = await handler.Handle(new GetRoleAccess(_world.OwnRole.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.Should().Be("Verwaltung");
        result.Value.Entries.Should().HaveCount(67);
        result.Value.Entries.Single(entry => entry.ScreenKey == AccessWorld.AccessScreen)
            .Should().Be(AccessEntryDto.From(AccessWorld.AccessScreen, AccessRights.Full));
    }

    [Fact]
    public async Task GetRoleAccess_prueft_Recht_und_Firma()
    {
        var foreign = _world.AddRole(TenantId.New(), "Fremde Rolle");

        var forbidden = await new GetRoleAccessHandler(_world.Repository, _world.SignIn())
            .Handle(new GetRoleAccess(_world.OwnRole.Id.Value), default);
        var notFound = await new GetRoleAccessHandler(_world.Repository, _world.SignInAsEditor())
            .Handle(new GetRoleAccess(foreign.Id.Value), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        notFound.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }
}
