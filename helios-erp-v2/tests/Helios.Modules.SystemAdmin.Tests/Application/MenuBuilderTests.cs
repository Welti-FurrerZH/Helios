using System.Text;
using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Modules.SystemAdmin.Domain.Identity;

namespace Helios.Modules.SystemAdmin.Tests.Application;

/// <summary>
/// Die Tests arbeiten mit kleinen, von Hand gebauten Menübäumen und nicht mit dem
/// ausgelieferten Katalog; so bleibt jede Regel für sich lesbar.
/// </summary>
public sealed class MenuBuilderTests
{
    /// <summary>«Sichtbar» und «Berechtigt».</summary>
    private static readonly AccessRights Open = new(IsEnabled: true, IsVisible: true, IsReadOnly: false, CanDelete: false);

    /// <summary>«Sichtbar», aber nicht «Berechtigt»: der Menüpunkt erscheint grau.</summary>
    private static readonly AccessRights Greyed = new(IsEnabled: false, IsVisible: true, IsReadOnly: false, CanDelete: false);

    /// <summary>«Berechtigt», aber nicht «Sichtbar».</summary>
    private static readonly AccessRights Hidden = new(IsEnabled: true, IsVisible: false, IsReadOnly: false, CanDelete: false);

    private static MenuNode Item(string screenKey) => new("Maske " + screenKey, screenKey, false, []);

    private static MenuNode Separator() => new(string.Empty, null, true, []);

    private static MenuNode Submenu(string title, params MenuNode[] children) => new(title, null, false, children);

    private static Dictionary<string, AccessRights> Access(params (string ScreenKey, AccessRights Rights)[] entries) =>
        entries.ToDictionary(entry => entry.ScreenKey, entry => entry.Rights, StringComparer.Ordinal);

    /// <summary>
    /// Kurzschrift für ein Menü: Masken mit ihrem Schlüssel, graue Einträge in runden Klammern,
    /// Trennlinien als «|», Untermenüs als <c>Titel[...]</c>.
    /// </summary>
    private static string Shape(IReadOnlyList<MenuNodeDto> nodes)
    {
        var text = new StringBuilder();
        foreach (var node in nodes)
        {
            if (text.Length > 0)
            {
                text.Append(' ');
            }

            if (node.Separator)
            {
                text.Append('|');
                continue;
            }

            var label = node.ScreenKey ?? $"{node.Title}[{Shape(node.Children)}]";
            text.Append(node.Enabled ? label : $"({label})");
        }

        return text.ToString();
    }

    // ---- Einzelne Menüpunkte ---------------------------------------------

    [Fact]
    public void Build_laesst_Menuepunkt_ohne_Rechte_Eintrag_weg()
    {
        var menu = MenuBuilder.Build([Item("A"), Item("B")], Access(("A", Open)));

        menu.Should().ContainSingle().Which.ScreenKey.Should().Be("A");
    }

    [Fact]
    public void Build_ohne_jeden_Rechte_Eintrag_liefert_ein_leeres_Menue()
    {
        var menu = MenuBuilder.Build([Item("A"), Separator(), Submenu("Stammdaten", Item("B"), Item("C"))], Access());

        menu.Should().BeEmpty("ohne Eintrag gibt es keinen Zugriff");
    }

    [Fact]
    public void Build_zeigt_sichtbaren_und_berechtigten_Menuepunkt_waehlbar()
    {
        var menu = MenuBuilder.Build([Item("A")], Access(("A", Open)));

        var node = menu.Should().ContainSingle().Subject;
        node.Title.Should().Be("Maske A");
        node.ScreenKey.Should().Be("A");
        node.Enabled.Should().BeTrue();
        node.Separator.Should().BeFalse();
        node.Children.Should().BeEmpty();
    }

    [Fact]
    public void Build_zeigt_sichtbaren_aber_nicht_berechtigten_Menuepunkt_grau()
    {
        var menu = MenuBuilder.Build([Item("A")], Access(("A", Greyed)));

        var node = menu.Should().ContainSingle().Subject;
        node.ScreenKey.Should().Be("A");
        node.Enabled.Should().BeFalse();
    }

    [Fact]
    public void Build_laesst_berechtigten_aber_nicht_sichtbaren_Menuepunkt_weg()
    {
        var menu = MenuBuilder.Build([Item("A"), Item("B")], Access(("A", Hidden), ("B", Open)));

        Shape(menu).Should().Be("B");
    }

    [Fact]
    public void Build_richtet_sich_nur_nach_Sichtbar_und_Berechtigt()
    {
        var readOnly = new AccessRights(IsEnabled: true, IsVisible: true, IsReadOnly: true, CanDelete: false);

        var menu = MenuBuilder.Build([Item("A"), Item("B")], Access(("A", readOnly), ("B", AccessRights.Full)));

        Shape(menu).Should().Be("A B", "«Nur Lesen» und «Löschen» ändern am Menü nichts");
    }

    [Fact]
    public void Build_behaelt_die_Reihenfolge_des_Katalogs()
    {
        var menu = MenuBuilder.Build(
            [Item("C"), Item("A"), Item("B")],
            Access(("A", Open), ("B", Greyed), ("C", Open)));

        Shape(menu).Should().Be("C A (B)");
    }

    [Fact]
    public void Build_unterscheidet_bei_Schluesseln_Gross_und_Kleinschreibung()
    {
        var menu = MenuBuilder.Build([Item("Currency")], Access(("currency", Open)));

        menu.Should().BeEmpty();
    }

    // ---- Untermenüs ------------------------------------------------------

    [Fact]
    public void Build_laesst_Untermenue_weg_dessen_Eintraege_alle_ausgeblendet_sind()
    {
        var menu = MenuBuilder.Build(
            [Item("A"), Submenu("Stammdaten", Item("B"), Item("C"))],
            Access(("A", Open), ("B", Hidden)));

        Shape(menu).Should().Be("A");
    }

    [Fact]
    public void Build_laesst_Untermenue_weg_von_dem_nur_Trennlinien_uebrig_blieben()
    {
        var menu = MenuBuilder.Build(
            [Item("A"), Submenu("Stammdaten", Item("B"), Separator(), Item("C"))],
            Access(("A", Open)));

        Shape(menu).Should().Be("A");
    }

    [Fact]
    public void Build_zeigt_Untermenue_mit_nur_grauen_Eintraegen_selbst_grau()
    {
        var menu = MenuBuilder.Build(
            [Submenu("Stammdaten", Item("A"), Item("B"))],
            Access(("A", Greyed), ("B", Greyed)));

        var submenu = menu.Should().ContainSingle().Subject;
        submenu.Title.Should().Be("Stammdaten");
        submenu.ScreenKey.Should().BeNull();
        submenu.Separator.Should().BeFalse();
        submenu.Enabled.Should().BeFalse();
        submenu.Children.Should().HaveCount(2).And.OnlyContain(child => !child.Enabled);
        Shape(menu).Should().Be("(Stammdaten[(A) (B)])");
    }

    [Fact]
    public void Build_zeigt_Untermenue_waehlbar_sobald_ein_Eintrag_waehlbar_ist()
    {
        var menu = MenuBuilder.Build(
            [Submenu("Stammdaten", Item("A"), Item("B"), Item("C"))],
            Access(("A", Greyed), ("B", Open), ("C", Hidden)));

        Shape(menu).Should().Be("Stammdaten[(A) B]");
        menu.Should().ContainSingle().Which.Enabled.Should().BeTrue();
    }

    [Fact]
    public void Build_wendet_die_Regeln_auch_auf_verschachtelte_Untermenues_an()
    {
        var tree = new[]
        {
            Submenu(
                "Stammdaten",
                Item("A"),
                Submenu("Offerte", Item("B"), Item("C")),
                Submenu("Lager", Item("D")),
                Submenu("Leer", Item("E"))),
        };

        var menu = MenuBuilder.Build(tree, Access(("A", Greyed), ("B", Open), ("D", Greyed)));

        Shape(menu).Should().Be("Stammdaten[(A) Offerte[B] (Lager[(D)])]");
    }

    [Fact]
    public void Build_laesst_aeusseres_Untermenue_weg_wenn_alle_inneren_entfallen()
    {
        var tree = new[]
        {
            Item("A"),
            Submenu("Stammdaten", Submenu("Offerte", Item("B")), Separator(), Submenu("Lager", Item("C"))),
        };

        var menu = MenuBuilder.Build(tree, Access(("A", Open), ("B", Hidden)));

        Shape(menu).Should().Be("A");
    }

    // ---- Trennlinien -----------------------------------------------------

    [Fact]
    public void Build_gibt_Trennlinie_zwischen_zwei_Eintraegen_als_eigenen_Knoten_aus()
    {
        var menu = MenuBuilder.Build([Item("A"), Separator(), Item("B")], Access(("A", Open), ("B", Open)));

        menu.Should().HaveCount(3);
        var separator = menu[1];
        separator.Separator.Should().BeTrue();
        separator.Enabled.Should().BeFalse();
        separator.ScreenKey.Should().BeNull();
        separator.Title.Should().BeEmpty();
        separator.Children.Should().BeEmpty();
    }

    [Fact]
    public void Build_entfernt_Trennlinien_am_Anfang_und_am_Ende_und_fasst_doppelte_zusammen()
    {
        var menu = MenuBuilder.Build(
            [Separator(), Item("A"), Separator(), Separator(), Item("B"), Separator()],
            Access(("A", Open), ("B", Open)));

        Shape(menu).Should().Be("A | B");
    }

    [Fact]
    public void Build_entfernt_Trennlinien_die_durch_ausgeblendete_Eintraege_an_den_Rand_oder_nebeneinander_geraten()
    {
        var access = Access(("A", Open), ("B", Open));

        var between = MenuBuilder.Build([Item("A"), Separator(), Item("X"), Separator(), Item("B")], access);
        var leading = MenuBuilder.Build([Item("X"), Separator(), Item("A")], access);
        var trailing = MenuBuilder.Build([Item("A"), Separator(), Item("X")], access);
        var hiddenSubmenu = MenuBuilder.Build([Item("A"), Separator(), Submenu("Leer", Item("X")), Separator(), Item("B")], access);

        Shape(between).Should().Be("A | B");
        Shape(leading).Should().Be("A");
        Shape(trailing).Should().Be("A");
        Shape(hiddenSubmenu).Should().Be("A | B");
    }

    [Fact]
    public void Build_bereinigt_Trennlinien_auch_innerhalb_von_Untermenues()
    {
        var menu = MenuBuilder.Build(
            [Submenu("Stammdaten", Separator(), Item("A"), Separator(), Item("X"), Separator(), Item("B"), Separator())],
            Access(("A", Open), ("B", Greyed)));

        Shape(menu).Should().Be("Stammdaten[A | (B)]");
    }

    [Fact]
    public void Build_liefert_fuer_ein_Menue_nur_aus_Trennlinien_nichts()
    {
        var menu = MenuBuilder.Build([Separator(), Separator(), Separator()], Access());

        menu.Should().BeEmpty();
    }

    [Fact]
    public void Build_zaehlt_graue_Eintraege_beim_Bereinigen_der_Trennlinien_als_vorhanden()
    {
        var menu = MenuBuilder.Build([Item("A"), Separator(), Item("B")], Access(("A", Open), ("B", Greyed)));

        Shape(menu).Should().Be("A | (B)");
    }
}
