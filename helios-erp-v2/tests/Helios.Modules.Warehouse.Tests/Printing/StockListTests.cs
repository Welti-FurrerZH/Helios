using FluentAssertions;
using FluentValidation.TestHelper;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Printing;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Tests.Printing;

/// <summary>«Artikel Kontoblatt» (R-L52) und «Artikel Lagerbestand» (R-L50).</summary>
public sealed class StockListTests
{
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 31);

    private readonly PrintingFixture _fixture = new();

    // ---- Kontoblatt ---------------------------------------------------------------------------

    [Fact]
    public async Task Kontoblatt_beginnt_mit_dem_Bestand_am_Vortag_und_fuehrt_den_Saldo()
    {
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var item = _fixture.Item("2001", "Decke");
        _fixture.Inbound(item, bin, 10m, From.AddDays(-5), "vor dem Zeitraum");
        _fixture.Inbound(item, bin, 4m, From.AddDays(1), "Lieferung");
        _fixture.Outbound(item, bin, 6m, From.AddDays(2), "Auftrag");
        _fixture.Inbound(item, bin, 1m, To.AddDays(1), "nach dem Zeitraum");
        _fixture.Balance(item, bin, 9m);

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.ItemAccount, new WarehouseListFilter(From: From, To: To, ItemId: item.Id));

        result.IsSuccess.Should().BeTrue();
        var rows = _fixture.Renderer.Rows();
        rows.Should().HaveCount(4);
        rows[0].Cells.Should().StartWith(["30.11.2026", string.Empty, "Saldovortrag", string.Empty, string.Empty, "10"]);
        rows[1].Cells.Should().StartWith(["02.12.2026", "08:02", "Einlagerung", "4", string.Empty, "14", string.Empty, "Halle/EG/R1/F1"]);
        rows[2].Cells.Should().StartWith(["03.12.2026", "08:03", "Auslagerung", string.Empty, "6", "8", "Halle/EG/R1/F1", string.Empty]);
        rows[3].Style.Should().Be(PrintRowStyle.Total);
        rows[3].Cells.Should().StartWith(["Bestand 31.12.2026", string.Empty, "Total", "4", "6", "8"]);
        _fixture.Renderer.Head().Should().Contain("Artikel: 2001 Decke");
    }

    [Fact]
    public async Task Kontoblatt_druckt_auch_Lagermiete_Artikel()
    {
        // Original: Artikel mit Lagermiete fehlten.
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var item = _fixture.Item("3001", "Lagermiete m3", isWarehouseRent: true);
        _fixture.Inbound(item, bin, 2m, From.AddDays(1));
        _fixture.Balance(item, bin, 2m);

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.ItemAccount, new WarehouseListFilter(From: From, To: To, ItemId: item.Id));

        result.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Should().HaveCount(2);
        _fixture.Renderer.Rows()[^1].Cells[5].Should().Be("2");
    }

    [Fact]
    public async Task Kontoblatt_ist_firmenweit_und_Umlagerungen_zaehlen_weder_als_Ein_noch_als_Aus()
    {
        // Original: firmenweit (clsWarehouse übergibt Bereich 0); decQty nur Art 1, decQtyOut nur Art 2.
        var (_, _, _, binA) = _fixture.Chain("Halle Zürich", PrintingFixture.DepartmentA);
        var (_, _, _, binB) = _fixture.Chain("Halle Basel", PrintingFixture.DepartmentB);
        var item = _fixture.Item("2001", "Decke");
        _fixture.Inbound(item, binA, 5m, From.AddDays(-3));
        _fixture.Inbound(item, binB, 7m, From.AddDays(-3));
        _fixture.Transfer(item, binA, binB, 2m, From.AddDays(1), "nach Basel");
        _fixture.Inbound(item, binB, 1m, From.AddDays(2), "nur Basel");
        _fixture.Balance(item, binA, 3m);
        _fixture.Balance(item, binB, 10m);

        // Ein Bereich in den Angaben ändert nichts: Das Kontoblatt hat keinen.
        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.ItemAccount, new WarehouseListFilter(From: From, To: To, ItemId: item.Id, DepartmentId: PrintingFixture.DepartmentA));

        result.IsSuccess.Should().BeTrue();
        var rows = _fixture.Renderer.Rows();
        rows.Should().HaveCount(4);
        rows[0].Cells[5].Should().Be("12");
        rows[1].Cells.Should().StartWith(["02.12.2026", "08:03", "Umlagerung", string.Empty, string.Empty, "12", "Halle Zürich/EG/R1/F1", "Halle Basel/EG/R1/F1"]);
        rows[2].Cells.Should().StartWith(["03.12.2026", "08:04", "Einlagerung", "1", string.Empty, "13"]);
        rows[3].Cells.Should().StartWith(["Bestand 31.12.2026", string.Empty, "Total", "1", "0", "13"]);
        _fixture.Renderer.Head().Should().Contain("Bereich: alle").And.NotContain(ItemAccountList.MaskedNote);
        var transfer = ItemAccountList.Lines(_fixture.Journal.Movements).Single(entry => entry.Movement.Text == "nach Basel");
        transfer.In.Should().Be(0m);
        transfer.Out.Should().Be(0m);
        _fixture.Layouts.Requests.Should().ContainSingle().Which.Should().BeNull();
    }

    [Fact]
    public async Task Kontoblatt_ohne_Administratorrecht_zeigt_alle_Bewegungen_aber_nur_die_eigenen_Pfade()
    {
        // R-L05: Zeilen und Saldo firmenweit wie im Original, Pfade fremder Bereiche verborgen; eine
        // übernommene Bewegung ohne Ort gehört über ihren Pfad zum Lagerhaus.
        var (_, _, _, binA) = _fixture.Chain("Halle Zürich", PrintingFixture.DepartmentA);
        var (_, _, _, binB) = _fixture.Chain("Halle Basel", PrintingFixture.DepartmentB);
        var item = _fixture.Item("2001", "Decke");
        _fixture.Inbound(item, binA, 5m, From.AddDays(1), "Zürich");
        _fixture.Inbound(item, binB, 7m, From.AddDays(2), "Basel");
        _fixture.Journal.RecordImported(StockMovementKind.Outbound, item.Id, 1m, "Halle Zürich/EG/R9", string.Empty, From.AddDays(3), "alt Zürich");
        _fixture.Journal.RecordImported(StockMovementKind.Outbound, item.Id, 2m, "Halle Basel/EG/R9", string.Empty, From.AddDays(4), "alt Basel");
        _fixture.Balance(item, binA, 4m);
        _fixture.Balance(item, binB, 5m);

        var result = await _fixture.Build(_fixture.Viewer(PrintingFixture.DepartmentA), WarehouseListKind.ItemAccount, new WarehouseListFilter(From: From, To: To, ItemId: item.Id, DepartmentId: PrintingFixture.DepartmentB));

        result.IsSuccess.Should().BeTrue();
        var rows = _fixture.Renderer.Rows().Skip(1).SkipLast(1).ToList();
        rows.Select(row => row.Cells[9]).Should().Equal("Zürich", "Basel", "alt Zürich", "alt Basel");
        rows.Select(row => row.Cells[6] + "|" + row.Cells[7]).Should().Equal(
            "|Halle Zürich/EG/R1/F1",
            $"|{ItemAccountList.OtherDepartment}",
            "Halle Zürich/EG/R9|",
            $"{ItemAccountList.OtherDepartment}|");
        rows[0].Cells[5].Should().Be("5");
        _fixture.Renderer.Rows()[0].Cells[5].Should().Be("0");
        _fixture.Renderer.Rows()[^1].Cells.Should().StartWith(["Bestand 31.12.2026", string.Empty, "Total", "12", "3", "9"]);
        _fixture.Renderer.Head().Should().Contain(ItemAccountList.MaskedNote);
    }

    [Fact]
    public void Kontoblatt_verlangt_einen_Artikel()
    {
        // Original: Ohne Artikel lief der Saldo über alle Artikel gemischt.
        new BuildWarehouseListValidator()
            .TestValidate(new BuildWarehouseList(WarehouseListKind.ItemAccount, new WarehouseListFilter(From: From, To: To)))
            .ShouldHaveValidationErrorFor("Filter.ItemId");
    }

    // ---- Lagerbestand -------------------------------------------------------------------------

    [Fact]
    public async Task Lagerbestand_ohne_Stichtag_zeigt_Bestand_und_Journal_der_aktiven_Artikel_unter_der_Grenze()
    {
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var sale = _fixture.Item("1001", "Karton", groupType: 1);
        var rent = _fixture.Item("2001", "Decke", groupType: 3);
        var rentB = _fixture.Item("2002", "Bügel", groupType: 3);
        var tooHigh = _fixture.Item("4001", "Palette", groupType: 3);
        var inactive = _fixture.Item("2003", "Alt", groupType: 3, isActive: false);
        var helper = _fixture.Item("2004", "Klebeband", groupType: 9);
        foreach (var item in new[] { sale, rent, rentB, tooHigh, inactive, helper })
        {
            _fixture.Balance(item, bin, 5m);
        }

        _fixture.Inbound(rent, bin, 4m, From);

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.ItemStock, new WarehouseListFilter());

        result.IsSuccess.Should().BeTrue();
        _fixture.Renderer.Rows().Select(row => string.Join("|", row.Cells)).Should().Equal(
            "1001|Karton (V)|5|0",
            "2002|Bügel (M)|5|0",
            "2001|Decke (M)|5|4");
        result.Value.FileName.Should().Be("Artikel-Lagerbestand-heute.pdf");
        _fixture.Renderer.Head().Should().Contain(ItemStockList.JournalNote);
    }

    [Fact]
    public async Task Lagerbestand_mit_Stichtag_rechnet_vom_heutigen_Bestand_zurueck_und_Umlagerungen_sind_neutral()
    {
        // Original: mit Stichtag das Journal ohne Filter der Art; Umlagerungen zählten als Abgang (F-L34).
        var (_, _, rack, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var other = _fixture.Tree.Add(StorageLocationKind.Bin, rack, "F2");
        var item = _fixture.Item("2001", "Decke");
        var gone = _fixture.Item("2005", "Kiste");
        _fixture.Inbound(item, bin, 10m, From);
        _fixture.Transfer(item, bin, other, 3m, From.AddDays(3));
        _fixture.Outbound(item, other, 1m, From.AddDays(3));
        _fixture.Inbound(gone, bin, 2m, From);
        _fixture.Outbound(gone, bin, 2m, From.AddDays(3));
        _fixture.Balance(item, bin, 7m);
        _fixture.Balance(item, other, 2m);

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.ItemStock, new WarehouseListFilter(ValueDate: From.AddDays(2)));

        result.IsSuccess.Should().BeTrue();
        _fixture.Renderer.Rows().Select(row => string.Join("|", row.Cells)).Should().Equal(
            "2001|Decke (M)|10",
            "2005|Kiste (M)|2");
        _fixture.Renderer.Last!.Blocks.OfType<PrintTable>().Single().Columns[2].Header.Should().Be("Bestand per 03.12.2026");
        _fixture.Renderer.Head().Should().NotContain(ItemStockList.JournalNote);
    }

    [Fact]
    public void Die_Nummerngrenze_ist_ein_Textvergleich_und_leer_gilt_fuer_alle()
    {
        var item = new Application.Common.Ports.WarehouseItem(Guid.NewGuid(), "10000", "Lang", 1, false, null, null, false, false, false, true);

        ItemStockList.IsListed(item, "4000").Should().BeTrue();
        ItemStockList.IsListed(item with { Number = "4000" }, "4000").Should().BeFalse();
        ItemStockList.IsListed(item with { Number = "A100" }, "4000").Should().BeFalse();
        ItemStockList.IsListed(item with { Number = "A100" }, string.Empty).Should().BeTrue();
        ItemStockList.IsListed(item with { GroupTypeNumber = 9 }, string.Empty).Should().BeFalse();
    }

    [Fact]
    public async Task Lagerbestand_ohne_Artikelstamm_meldet_den_fehlenden_Artikel()
    {
        _fixture.Items.IsAvailable = false;

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.ItemStock, new WarehouseListFilter());

        result.ShouldFailWithListRule(WarehouseRuleNames.BookingItemUnavailable);
    }

    [Fact]
    public async Task Lagerbestand_liest_den_Artikelstamm_in_Teilen_zu_500()
    {
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        for (var index = 0; index < 620; index++)
        {
            _fixture.Balance(_fixture.Item($"{1000 + index}", $"Artikel {index}", groupType: 1), bin, 1m);
        }

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.ItemStock, new WarehouseListFilter());

        result.IsSuccess.Should().BeTrue();
        _fixture.Items.MaxIdsPerCall.Should().Be(500);
        _fixture.Renderer.Rows().Should().HaveCount(620);
    }

    [Fact]
    public void Der_Zeitraum_der_Pruefung_gleicht_dem_des_Lesers()
    {
        var settings = WarehouseSettings.Default;
        var validator = new BuildWarehouseListValidator(settings);
        var to = From.AddDays(settings.MaxListRangeDays - 1);

        ListRange.IsValid(From, to, settings.MaxListRangeDays).Should().BeTrue();
        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.ItemAccount, new WarehouseListFilter(From: From, To: to, ItemId: Guid.NewGuid())))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.ItemAccount, new WarehouseListFilter(From: From, To: to.AddDays(1), ItemId: Guid.NewGuid())))
            .ShouldHaveValidationErrorFor("Filter.To");
    }
}
