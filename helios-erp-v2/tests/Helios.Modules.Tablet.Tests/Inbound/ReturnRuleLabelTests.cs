using FluentAssertions;
using Helios.Modules.Tablet.Application.Monitoring;
using Helios.Modules.Tablet.Domain.Returns;

namespace Helios.Modules.Tablet.Tests.Inbound;

/// <summary>
/// Nachprüfung Welle 8, offen 1: Die Warnung des Planners zu zusammengezählten Doppeln (Befund 4) erscheint
/// in der Maske «Rückmeldungen» und im Ereignis mit deutschem Text statt mit dem rohen Regelnamen, und der
/// Text sagt nicht mehr «nur die erste Zeile gilt».
/// </summary>
public sealed class ReturnRuleLabelTests
{
    [Fact]
    public void ResourceMerged_hat_einen_deutschen_Text()
    {
        var text = TabletLabels.Rule(TabletReturnRules.ResourceMerged);

        text.Should().NotBe(TabletReturnRules.ResourceMerged).And.NotBeEmpty();
        text.Should().Contain("zusammengezählt").And.NotContain("nur die erste");
    }

    [Fact]
    public void Jeder_Regelname_der_Buchung_hat_einen_deutschen_Text()
    {
        var rules = typeof(TabletReturnRules).GetFields().Where(field => field.IsLiteral).Select(field => (string)field.GetValue(null)!).ToList();

        rules.Should().NotBeEmpty();
        rules.Should().OnlyContain(rule => TabletLabels.Rule(rule) != rule && TabletLabels.Rule(rule).Length > 0);
    }

    [Fact]
    public void Feld_Warnungen_einer_Rueckmeldung_zeigt_den_Text()
    {
        var rules = TabletLabels.SplitRules(TabletReturnRules.ResourceMerged + "," + TabletReturnRules.ResourceMerged);

        rules.Should().Equal(TabletReturnRules.ResourceMerged);
        rules.Select(TabletLabels.Rule).Should().Equal("Dieselbe Ressource kam am selben Tag mehrfach; zusammengezählt.");
    }
}
