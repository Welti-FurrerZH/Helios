using FluentAssertions;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;

namespace Helios.Modules.Item.Tests.Nachzug;

/// <summary>
/// Nachzug N2, Punkt 2 (R-82; Befund serie/B4; D-serie offen 3): Die Artikelauswahl für andere Masken
/// trägt die Mindestmenge, damit Serie und Einzelrechnung eine Mietposition auf sie anheben können.
/// </summary>
public sealed class ArtikelauswahlMindestmengeTests
{
    private static readonly IReadOnlyDictionary<ItemGroupId, ItemGroup> NoGroups = new Dictionary<ItemGroupId, ItemGroup>();

    [Fact]
    public void Die_Auswahl_traegt_die_Mindestmenge_des_Artikels()
    {
        var item = ItemDefinition.Create(ItemId.New(), new ItemValues { Number = "5000", Name = "Umzugsbox", MinQuantity = 10m });

        var option = item.ToOption(NoGroups);

        option.MinQuantity.Should().Be(10m);
    }

    [Fact]
    public void Ohne_Mindestmenge_ist_sie_null()
    {
        var item = ItemDefinition.Create(ItemId.New(), new ItemValues { Number = "5001", Name = "Kleiderbox" });

        item.ToOption(NoGroups).MinQuantity.Should().Be(0m);
    }
}
