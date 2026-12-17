#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;
using static Helios.Modules.Warehouse.Tests.Wms.Import.WmsImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Import;

/// <summary>
/// <c>wms-barcode-rules</c> ohne Datenbank (Paket S5, Entwurf «WMS-Scanner» 3.3, 7.2): die vier Kennungen des
/// Handscanners als allgemeine Regeln mit Umformung 1, nur bei leerer Tabelle.
/// </summary>
public sealed class WmsBarcodeRuleImportTests
{
    [Fact]
    public async Task Legt_die_vier_Regeln_fuer_alle_Lagerkunden_an_und_bildet_das_Original_ab()
    {
        var (run, report) = NewRun(WmsBarcodeRuleImport.Command);
        var saved = new List<BarcodeRule>();
        var flow = new WmsBarcodeRuleImportFlow { Run = run, ExistingRules = 0, Persist = (rules, _) => { saved.AddRange(rules); return Task.CompletedTask; } };

        await flow.RunAsync(CancellationToken.None);

        saved.Select(rule => (rule.MatchKind, rule.Pattern)).Should().Equal(
            (BarcodeMatchKind.Contains, "ima"),
            (BarcodeMatchKind.Contains, "uzh"),
            (BarcodeMatchKind.LastSegmentStartsWith, "87"),
            (BarcodeMatchKind.LastSegmentStartsWith, "71"));
        saved.Should().OnlyContain(rule => rule.ClientId == null && rule.IsActive && rule.Transform == BarcodeTransform.SecondSegmentAndTwo && rule.TenantId == Tenant);
        saved.Select(rule => rule.SortOrder).Should().BeInAscendingOrder();
        report.Imported.Should().Be(4);
        report.Failed.Should().Be(0);

        // Gleiches Verhalten wie AddViewModel.cs:297-341 (Testfälle des Entwurfs 4.7).
        var data = saved.Select(rule => rule.ToData()).ToList();
        ItemNumberRules.Match("ima_12345_87001", data).Should().Be("12345-87");
        ItemNumberRules.Match("uzh-4711-71x", data).Should().Be("4711-71");
        ItemNumberRules.Match("IMA99", data).Should().Be("IMA99");
        ItemNumberRules.Match("A-B-8700", data).Should().Be("B-87", "letzter Teil beginnt mit 87");
        ItemNumberRules.Match("0000045600000005", data).Should().BeNull("Seriennummer");
    }

    [Fact]
    public async Task Mit_bestehenden_Regeln_wird_nichts_angelegt()
    {
        var (run, report) = NewRun(WmsBarcodeRuleImport.Command);
        var persisted = false;
        var flow = new WmsBarcodeRuleImportFlow { Run = run, ExistingRules = 2, Persist = (_, _) => { persisted = true; return Task.CompletedTask; } };

        await flow.RunAsync(CancellationToken.None);

        persisted.Should().BeFalse();
        report.Imported.Should().Be(0);
        report.Unchanged.Should().Be(4);
        report.Counts["Regeln vorhanden (auch gelöschte); nichts angelegt"].Should().Be(2);
    }

    [Fact]
    public async Task Probelauf_speichert_nichts()
    {
        var (run, report) = NewRun(WmsBarcodeRuleImport.Command, dryRun: true);
        var persisted = false;
        var flow = new WmsBarcodeRuleImportFlow { Run = run, ExistingRules = 0, Persist = (_, _) => { persisted = true; return Task.CompletedTask; } };

        await flow.RunAsync(CancellationToken.None);

        persisted.Should().BeFalse();
        report.Imported.Should().Be(4, "der Bericht zählt, was ein echter Lauf anlegte");
    }
}
#endif
