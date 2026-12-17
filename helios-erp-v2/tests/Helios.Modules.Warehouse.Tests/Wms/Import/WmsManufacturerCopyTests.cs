#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Domain.Primitives;
using static Helios.Modules.Warehouse.Tests.Wms.Import.WmsImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Wms.Import;

/// <summary>
/// Nachbesserung WU2, Befund 1: Kundenartikel mit dem Hersteller eines anderen Lagerkunden. WR-10 bleibt (kein Verweis über
/// die Grenze des Lagerkunden); statt ohne Hersteller erhält der Artikel den gleichnamigen Hersteller seines Lagerkunden oder
/// eine Kopie. Ohne Datenbank; alle Namen und Nummern frei erfunden.
/// </summary>
public sealed class WmsManufacturerCopyTests : IDisposable
{
    private static readonly WmsClientId Own = WmsClientId.From(Id(4));

    private static readonly WmsClientId Other = WmsClientId.From(Id(5));

    private readonly WmsImportTestFiles _files = new();

    public void Dispose() => _files.Dispose();

    [Fact]
    public void Schluessel_der_Kopie_aus_Lagerkunde_und_Hersteller()
    {
        WmsItemImportFlow.CopyKey(4, 10).Should().Be(-400_010);
        WmsItemImportFlow.CopyKey(4, WmsItemImportFlow.CopyKeyFactor).Should().BeNull("der Hersteller muss unter dem Faktor liegen");
        WmsItemImportFlow.CopyKey(int.MaxValue / WmsItemImportFlow.CopyKeyFactor, 1).Should().BeNull("sonst läuft der Schlüssel über");
        WmsItemImportFlow.CopyKey(0, 10).Should().BeNull();
    }

    [Fact]
    public async Task Kopie_einmal_angelegt_gleichnamiger_verwendet_Gruppe_bleibt_Befund_und_zweiter_Lauf_ohne_zweite_Kopie()
    {
        var items = _files.Write(WmsItemImport.ItemFile,
        [
            Item(1, "A-1", manufacturer: 10),
            Item(2, "A-2", manufacturer: 10),
            Item(3, "A-3", manufacturer: 11),
            Item(4, "A-4", manufacturer: 12),
            With(Item(5, "A-5", manufacturer: 0), ("intItemGrpID", 50)),
        ]);
        var (run, report) = NewRun(WmsItemImport.Command);
        var saved = new List<object>();
        var first = Flow(run, [], [], saved);

        await first.RunAsync(Groups(), Categories(), Manufacturers(), items, CancellationToken.None);

        var copyKey = WmsItemImportFlow.CopyKey(4, 10)!.Value;
        var copy = first.Manufacturers[copyKey];
        (copy.ClientId, copy.Company, copy.City, copy.LegacyId).Should().Be((Own, "Möbel AG", "Musterstadt", (int?)copyKey), "alle Felder wie das Original");
        first.Items[1].ManufacturerId.Should().Be(copy.Id);
        first.Items[2].ManufacturerId.Should().Be(copy.Id, "dieselbe Kopie, keine zweite");
        first.Items[3].ManufacturerId.Should().Be(first.Manufacturers[20].Id, "gleichnamig (Leerzeichen und Gross-/Kleinschreibung zählen nicht)");
        first.Items[4].ManufacturerId.Should().Be(first.Manufacturers[12].Id);
        first.Items[5].GroupId.Should().BeNull("Gruppen anderer Lagerkunden bleiben ein Befund");
        report.Counts[WmsItemImportFlow.ManufacturerCopied].Should().Be(1);
        report.Counts[WmsItemImportFlow.ManufacturerNamesake].Should().Be(1);
        run.Findings.CountOf(WmsItemImportFlow.ManufacturerCopyOrigin).Should().Be(1);
        run.Findings.CountOf(WmsItemImportFlow.ForeignMaster).Should().Be(1);
        saved.IndexOf(copy).Should().BeLessThan(saved.IndexOf(first.Items[1]), "die Kopie wird vor den Kundenartikeln gespeichert");

        // Zweiter Lauf: die Kopie aus dem ersten Lauf wird über ihren alten Schlüssel gefunden.
        var (second, secondReport) = NewRun(WmsItemImport.Command);
        var savedAgain = new List<object>();
        var again = Flow(second, first.Manufacturers, first.Items, savedAgain, first.Groups);

        await again.RunAsync(Groups(), Categories(), Manufacturers(), items, CancellationToken.None);

        savedAgain.OfType<WmsManufacturer>().Should().BeEmpty();
        secondReport.Counts.Should().NotContainKey(WmsItemImportFlow.ManufacturerCopied);
        secondReport.Counts[WmsItemImportFlow.ManufacturerCopyUsed].Should().Be(2);
        again.Items[1].ManufacturerId.Should().Be(copy.Id);
        again.Manufacturers.Values.Count(manufacturer => manufacturer.ClientId == Own && manufacturer.Company == "Möbel AG").Should().Be(1);
    }

    [Fact]
    public async Task Bisher_ohne_Hersteller_uebernommen_erhaelt_ihn_wenn_das_Feld_leer_ist()
    {
        var withoutManufacturer = _files.Write("first-" + WmsItemImport.ItemFile,
        [
            Item(1, "A-1", manufacturer: 0),
            Item(2, "A-2", manufacturer: 12),
            Item(3, "A-3", manufacturer: 0),
        ]);
        var (run, _) = NewRun(WmsItemImport.Command);
        var first = Flow(run, [], [], []);
        await first.RunAsync(Groups(), Categories(), Manufacturers(), withoutManufacturer, CancellationToken.None);
        ((IAuditStamp)first.Items[1]).SetModified(DateTimeOffset.UtcNow, "anna");
        ((IAuditStamp)first.Items[2]).SetModified(DateTimeOffset.UtcNow, "anna");

        var foreign = _files.Write("second-" + WmsItemImport.ItemFile,
        [
            Item(1, "A-1", manufacturer: 10),
            Item(2, "A-2", manufacturer: 10),
            Item(3, "A-3", manufacturer: 10),
        ]);
        var (second, report) = NewRun(WmsItemImport.Command);
        var calls = new List<string>();
        var filled = new List<WmsManufacturerFill>();
        var again = new WmsItemImportFlow
        {
            Run = second,
            Clients = Clients(),
            Countries = new Dictionary<int, Guid>(),
            ErpItems = new Dictionary<int, WmsErpItem>(),
            ErpKeys = new WmsKeyBook(WmsLegacyEntities.ErpItem, new Dictionary<int, Guid>()),
            Groups = first.Groups,
            Categories = first.Categories,
            Manufacturers = first.Manufacturers,
            Items = first.Items,
            Persist = (_, _) =>
            {
                calls.Add("speichern");
                return Task.CompletedTask;
            },
            FillManufacturersAsync = (fills, _) =>
            {
                calls.Add("nachtragen");
                filled.AddRange(fills);
                return Task.CompletedTask;
            },
        };

        await again.RunAsync(Groups(), Categories(), Manufacturers(), foreign, CancellationToken.None);

        var copy = again.Manufacturers[WmsItemImportFlow.CopyKey(4, 10)!.Value];
        filled.Should().Equal(new WmsManufacturerFill(first.Items[1].Id, copy.Id));
        calls.Should().Equal("speichern", "nachtragen");
        first.Items[1].ManufacturerId.Should().BeNull("nur das leere Feld, direkt in der Datenbank; die Änderungs-Angaben bleiben");
        first.Items[2].ManufacturerId.Should().Be(first.Manufacturers[12].Id, "in Helios geändert und nicht leer: bleibt");
        first.Items[3].ManufacturerId.Should().Be(copy.Id, "unberührt: wird nachgeführt");
        report.Counts[WmsItemImportFlow.ManufacturerFilled].Should().Be(2);
        (report.Updated, report.NotUpdatedChanged).Should().Be((1, 2));
    }

    private string Groups() =>
        _files.Write(WmsItemImport.GroupFile, [With(Row("intItemGrpID", 50), ("intCompDepID", 5), ("strNo", "G-5"), ("strNameDe", "Stühle"), ("intType", 1))]);

    private string Categories() => _files.Write(WmsItemImport.CategoryFile, []);

    private string Manufacturers() =>
        _files.Write(WmsItemImport.ManufacturerFile,
        [
            With(Row("intManufacturerID", 10), ("intCompDepID", 5), ("strCompany", "Möbel AG"), ("strCity", "Musterstadt")),
            With(Row("intManufacturerID", 11), ("intCompDepID", 5), ("strCompany", " Lampen GmbH ")),
            With(Row("intManufacturerID", 12), ("intCompDepID", 4), ("strCompany", "Eigene AG")),
            With(Row("intManufacturerID", 20), ("intCompDepID", 4), ("strCompany", "lampen gmbh")),
        ]);

    private static Dictionary<int, WmsClientId> Clients() => new() { [4] = Own, [5] = Other };

    private static WmsItemImportFlow Flow(
        OrderImportRun run,
        Dictionary<int, WmsManufacturer> manufacturers,
        Dictionary<int, WmsItem> items,
        List<object> saved,
        Dictionary<int, WmsItemGroup>? groups = null) =>
        new()
        {
            Run = run,
            Clients = Clients(),
            Countries = new Dictionary<int, Guid>(),
            ErpItems = new Dictionary<int, WmsErpItem>(),
            ErpKeys = new WmsKeyBook(WmsLegacyEntities.ErpItem, new Dictionary<int, Guid>()),
            Groups = groups ?? [],
            Categories = [],
            Manufacturers = manufacturers,
            Items = items,
            Persist = (added, _) =>
            {
                saved.AddRange(added);
                return Task.CompletedTask;
            },
        };

    private static Dictionary<string, object?> Item(int id, string number, int manufacturer) =>
        With(Row("intItemID", id), ("intCompDepID", 4), ("intGroupCompDepID", 4), ("intGroupType", 1), ("strItemNo", number), ("strNameDe", "Stuhl"),
            ("intManufacturerID", manufacturer), ("IsActive", 1));
}
#endif
