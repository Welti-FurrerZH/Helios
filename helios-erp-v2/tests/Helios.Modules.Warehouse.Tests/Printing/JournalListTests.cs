using FluentAssertions;
using FluentResults;
using FluentValidation.TestHelper;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Printing;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Tests.Printing;

/// <summary>«Lagerjournal» (Paket LD): Bereich, Summen, Auftrag, Text, Artikelgruppe, Grenzen.</summary>
public sealed class JournalListTests
{
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 31);

    private readonly PrintingFixture _fixture = new();

    private static WarehouseListFilter Period(Guid? department = null) => new(From: From, To: To, DepartmentId: department);

    [Fact]
    public async Task Summen_je_Artikel_sind_richtig_beschriftet_und_der_Saldo_ist_Ein_minus_Aus()
    {
        // Original: decQtyOut = Summe der Einlagerungen, Saldo = Aus − Ein (vertauscht).
        var (_, _, _, bin) = _fixture.Chain("Halle 1", PrintingFixture.DepartmentA);
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, bin, 10m, From.AddDays(1));
        _fixture.Outbound(item, bin, 3m, From.AddDays(2));

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period());

        result.IsSuccess.Should().BeTrue();
        var rows = _fixture.Renderer.Rows();
        rows[0].Style.Should().Be(PrintRowStyle.GroupHeader);
        rows[0].Cells[0].Should().Be("1001 Karton");
        rows[1].Cells[2].Should().Be("Einlagerung");
        rows[2].Cells[2].Should().Be("Auslagerung");
        rows[3].Style.Should().Be(PrintRowStyle.Subtotal);
        rows[3].Cells.Should().StartWith(["Total", string.Empty, "Saldo", "7", "Einlagerung 10", "Auslagerung 3"]);
        JournalList.Totals(_fixture.Journal.Movements).Should().Be((10m, 3m, 7m));
    }

    [Fact]
    public async Task Der_Bereich_filtert_die_Bewegungen()
    {
        // Original: Der Bereich leerte nur den Lagernamen anderer Bereiche; die Zeilen blieben.
        var (_, _, _, binA) = _fixture.Chain("Halle Zürich", PrintingFixture.DepartmentA);
        var (_, _, _, binB) = _fixture.Chain("Halle Basel", PrintingFixture.DepartmentB);
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, binA, 5m, From.AddDays(1), "in Zürich");
        _fixture.Inbound(item, binB, 7m, From.AddDays(1), "in Basel");
        _fixture.Transfer(item, binB, binA, 1m, From.AddDays(2), "Basel nach Zürich");

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period(PrintingFixture.DepartmentA));

        result.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("in Zürich", "Basel nach Zürich");
        _fixture.Renderer.Head().Should().Contain("Bereich: Zürich");
    }

    [Fact]
    public async Task Ohne_Administratorrecht_gilt_der_eigene_Bereich_und_ein_fremder_wird_abgelehnt()
    {
        var (_, _, _, binA) = _fixture.Chain("Halle Zürich", PrintingFixture.DepartmentA);
        var (_, _, _, binB) = _fixture.Chain("Halle Basel", PrintingFixture.DepartmentB);
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, binA, 5m, From.AddDays(1), "in Zürich");
        _fixture.Inbound(item, binB, 7m, From.AddDays(1), "in Basel");
        var viewer = _fixture.Viewer(PrintingFixture.DepartmentA);

        var own = await _fixture.Build(viewer, WarehouseListKind.Journal, Period());
        own.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("in Zürich");

        var other = await _fixture.Build(viewer, WarehouseListKind.Journal, Period(PrintingFixture.DepartmentB));
        other.ShouldFailWithListRule(WarehouseListRules.DepartmentNotAllowed);
    }

    [Fact]
    public async Task Ein_Bereich_mit_mehr_als_500_Orten_wird_in_Teilen_gelesen_ohne_Doppel()
    {
        var (_, _, rack, first) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var bins = Enumerable.Range(0, 600).Select(index => _fixture.Tree.Add(StorageLocationKind.Bin, rack, $"F{index:000}")).ToList();
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, first, 2m, From.AddDays(1), "erste");
        _fixture.Transfer(item, first, bins[^1], 1m, From.AddDays(2), "quer über die Teile");

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period(PrintingFixture.DepartmentA));

        result.IsSuccess.Should().BeTrue();
        _fixture.Journal.Searches.Should().OnlyContain(filter => filter.LocationIds != null && filter.LocationIds.Count <= 500);
        _fixture.Journal.Searches.Should().HaveCountGreaterThan(1);
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("erste", "quer über die Teile");
    }

    [Fact]
    public async Task Auftrag_und_Schein_die_es_nicht_gibt_ergeben_einen_Fehler_statt_aller_Bewegungen()
    {
        // Original: Eine unbekannte Auftrags-Nr. druckte alles, eine unbekannte Schein-Nr. alle Etappen.
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        _fixture.Inbound(_fixture.Item("1001", "Karton"), bin, 1m, From.AddDays(1));
        _fixture.Orders.AddTask(30000001, 1);

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { OrderNumber = 30000001, TaskNumber = 2 });

        result.ShouldFailWithListRule(WarehouseListRules.TaskNotFound);
        _fixture.Renderer.Last.Should().BeNull();
    }

    [Fact]
    public async Task Auftrag_und_Schein_filtern_die_Etappe_und_die_Spalte_zeigt_die_Nummer()
    {
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var item = _fixture.Item("1001", "Karton");
        var task = _fixture.Orders.AddTask(30000001, 2);
        var otherTask = _fixture.Orders.AddTask(30000001, 3);
        var position = _fixture.Orders.Position(task, item.Id);
        _fixture.Outbound(item, bin, 1m, From.AddDays(1), "zur Etappe", orderId: task.OrderId, taskId: task.TaskId, positionId: position.PositionId);
        _fixture.Inbound(item, bin, 5m, From.AddDays(1), "andere Etappe", orderId: otherTask.OrderId, taskId: otherTask.TaskId);

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { OrderNumber = 30000001, TaskNumber = 2 });

        result.IsSuccess.Should().BeTrue();
        var row = _fixture.Renderer.NormalRows().Should().ContainSingle().Subject;
        row.Cells[6].Should().Be("300-00001-M2");
        row.Cells[8].Should().Be("zur Etappe");
        _fixture.Renderer.Head().Should().Contain("Auftrag: 300-00001-M2");
    }

    [Fact]
    public async Task Ohne_Auftrag_im_Host_meldet_der_Filter_den_fehlenden_Port()
    {
        _fixture.Orders.IsAvailable = false;

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { OrderNumber = 30000001, TaskNumber = 1 });

        result.ShouldFailWithListRule($"integration.{UnavailableWarehouseOrderGateway.PortName}.unavailable");
    }

    [Fact]
    public async Task Der_Text_steht_immer_auch_bei_einer_Einlagerung()
    {
        // Original: Einlagerung + leere Seriennummer liess den Text verschwinden.
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        _fixture.Inbound(_fixture.Item("1001", "Karton"), bin, 1m, From.AddDays(1), "Lieferung Muster AG");

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period());

        result.IsSuccess.Should().BeTrue();
        var row = _fixture.Renderer.NormalRows().Should().ContainSingle().Subject;
        row.Cells[8].Should().Be("Lieferung Muster AG");
        row.Cells[5].Should().Be("Halle/EG/R1/F1");
    }

    [Fact]
    public async Task Mit_Artikel_gilt_die_Artikelgruppe_nicht_wie_im_Original()
    {
        // Original: Mit Artikel setzt die Prozedur die Artikelgruppe auf NULL (SET @intType = NULL).
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var group = Guid.NewGuid();
        var inGroup = _fixture.Item("1001", "Karton", groupId: group);
        var otherGroup = _fixture.Item("1002", "Decke", groupId: Guid.NewGuid());
        _fixture.Inbound(inGroup, bin, 1m, From.AddDays(1), "in der Gruppe");
        _fixture.Inbound(otherGroup, bin, 1m, From.AddDays(1), "andere Gruppe");

        var byGroup = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { ItemGroupId = group });
        byGroup.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("in der Gruppe");
        _fixture.Renderer.Head().Should().Contain("nur die gewählte Artikelgruppe");

        var both = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { ItemGroupId = group, ItemId = otherGroup.Id });
        both.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("andere Gruppe");
        _fixture.Renderer.Head().Should().NotContain("Artikelgruppe");
    }

    [Fact]
    public async Task Mit_Bereich_fehlt_eine_Bewegung_ohne_Ort_und_der_Kopf_sagt_es()
    {
        // Übernahme: Bewegungen an nicht übernommenen Fächern haben keinen Ort, nur den Pfad. Der Leser
        // sucht mit Bereich über die Orte; ohne Bereich erscheinen sie wie im Original.
        var (_, _, _, bin) = _fixture.Chain("Halle Zürich", PrintingFixture.DepartmentA);
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, bin, 2m, From.AddDays(1), "mit Ort");
        var imported = _fixture.Journal.RecordImported(StockMovementKind.Inbound, item.Id, 3m, string.Empty, "Halle Zürich/EG/R9", From.AddDays(2), "ohne Ort");

        var withDepartment = await _fixture.Build(_fixture.Viewer(PrintingFixture.DepartmentA), WarehouseListKind.Journal, Period());
        withDepartment.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("mit Ort");
        _fixture.Renderer.Head().Should().Contain("Bereich: Zürich").And.Contain(JournalList.DepartmentNote);

        var all = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period());
        all.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Select(row => row.Cells[8]).Should().Equal("mit Ort", "ohne Ort");
        _fixture.Renderer.NormalRows()[1].Cells[5].Should().Be("Halle Zürich/EG/R9");
        _fixture.Renderer.Head().Should().Contain("Bereich: alle Bereiche").And.NotContain(JournalList.DepartmentNote);

        // Liefert der Leser sie (Erweiterung des Filters), ordnet der Pfad sie dem Bereich zu.
        var zurich = new DepartmentLocations(_fixture.Tree.Build(), PrintingFixture.DepartmentA);
        zurich.Touches(imported).Should().BeTrue();
        new DepartmentLocations(_fixture.Tree.Build(), PrintingFixture.DepartmentB).Touches(imported).Should().BeFalse();
        zurich.Contains(null, "Halle Zürich 2/EG").Should().BeFalse();
    }

    [Fact]
    public async Task Eine_Bewegung_an_einem_ausgecheckten_Container_gehoert_ueber_den_Pfad_zum_Bereich()
    {
        // Der Container lag bei der Buchung in Zürich und steht heute ausserhalb des Lagers.
        var (_, floorA, _, _) = _fixture.Chain("Halle Zürich", PrintingFixture.DepartmentA);
        _fixture.Chain("Halle Basel", PrintingFixture.DepartmentB);
        var container = _fixture.Tree.Add(StorageLocationKind.Container, floorA, "Container", "C-12");
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, container, 4m, From.AddDays(1), "in den Container");
        _fixture.Tree.Move(container, null);

        var zurich = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period(PrintingFixture.DepartmentA));
        zurich.IsSuccess.Should().BeTrue();
        var row = _fixture.Renderer.NormalRows().Should().ContainSingle().Subject;
        row.Cells[5].Should().Be("Halle Zürich/EG/C-12");

        var basel = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period(PrintingFixture.DepartmentB));
        basel.IsSuccess.Should().BeTrue();
        _fixture.Renderer.NormalRows().Should().BeEmpty();
    }

    [Fact]
    public async Task Mit_Artikelgruppe_nennt_die_Meldung_die_gelesenen_Bewegungen_und_die_Grenze_der_Liste()
    {
        _fixture.Settings = WarehouseSettings.Default with { MaxListRows = 2 };
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var item = _fixture.Item("1001", "Karton", groupId: Guid.NewGuid());
        for (var index = 0; index < (2 * WarehouseListRules.GroupScanFactor) + 1; index++)
        {
            _fixture.Inbound(item, bin, 1m, From.AddDays(1));
        }

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period() with { ItemGroupId = Guid.NewGuid() });

        result.ShouldFailWithListRule(WarehouseRuleNames.ListTooManyRows);
        result.Errors.Single().Message.Should().Be("Im Zeitraum liegen mehr als 8 Bewegungen; die Liste hat höchstens 2 Zeilen. Bitte Zeitraum oder Filter einschränken.");
    }

    [Fact]
    public async Task Mehr_Zeilen_als_erlaubt_ergeben_die_Regel()
    {
        _fixture.Settings = WarehouseSettings.Default with { MaxListRows = 3 };
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var item = _fixture.Item("1001", "Karton");
        _fixture.Inbound(item, bin, 1m, From.AddDays(1));
        _fixture.Inbound(item, bin, 1m, From.AddDays(2));

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period());

        // Zwei Bewegungen + Gruppenkopf + Summe = 4 Zeilen > 3.
        result.ShouldFailWithListRule(WarehouseRuleNames.ListTooManyRows);
    }

    [Fact]
    public async Task Auftragsnummern_kommen_ueber_die_Positionen_in_Teilen_zu_200()
    {
        var (_, _, _, bin) = _fixture.Chain("Halle", PrintingFixture.DepartmentA);
        var item = _fixture.Item("1001", "Karton");
        var task = _fixture.Orders.AddTask(30000001, 1);
        for (var index = 0; index < 250; index++)
        {
            var position = _fixture.Orders.Position(task, item.Id);
            _fixture.Inbound(item, bin, 1m, From.AddDays(1), orderId: task.OrderId, taskId: task.TaskId, positionId: position.PositionId);
        }

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period());

        result.IsSuccess.Should().BeTrue();
        _fixture.Orders.MaxPositionsPerCall.Should().Be(200);
        _fixture.Renderer.NormalRows().Should().OnlyContain(row => row.Cells[6] == "300-00001-M1");
    }

    [Fact]
    public async Task Ohne_Leserecht_wird_nichts_gedruckt()
    {
        var result = await _fixture.Build(_fixture.User(PrintingFixture.DepartmentA), WarehouseListKind.Journal, Period());

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Ein_nicht_darstellbares_Dokument_wird_zur_Regel()
    {
        _fixture.Renderer.Throws = "Zu viele Zeilen.";

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period());

        result.ShouldFailWithListRule(WarehouseListRules.NotPrintable);
    }

    [Fact]
    public async Task Das_Drucklayout_des_Bereichs_gilt_und_die_Liste_bleibt_quer()
    {
        _fixture.Layouts.Layout = new WarehousePrintLayout(null, "Firma", "company", PrintPageSetup.A4Portrait, new PrintLetterhead { HeaderRichText = "Welti" });

        var result = await _fixture.Build(_fixture.Administrator(), WarehouseListKind.Journal, Period(PrintingFixture.DepartmentB));

        result.IsSuccess.Should().BeTrue();
        _fixture.Layouts.Requests.Should().Equal(PrintingFixture.DepartmentB);
        var document = _fixture.Renderer.Last!;
        document.Letterhead!.HeaderRichText.Should().Be("Welti");
        document.Page.WidthMm.Should().Be(297);
        document.Page.HeightMm.Should().Be(210);
        document.Page.MarginLeftMm.Should().Be(PrintPageSetup.A4Portrait.MarginLeftMm);
    }

    [Fact]
    public async Task Scheitert_das_Drucklayout_erscheint_die_Liste_ohne_Briefkopf()
    {
        _fixture.Layouts.Fails = true;

        var result = await _fixture.Build(_fixture.Administrator(PrintingFixture.DepartmentA), WarehouseListKind.Journal, Period());

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Lagerjournal-2026-12-01_2026-12-31.pdf");
        result.Value.ToString().Should().Be("WarehouseListPdf { Bytes = 4, Seiten = 2 }");
        _fixture.Layouts.Requests.Should().Equal(PrintingFixture.DepartmentA);
        _fixture.Renderer.Last!.Page.Should().Be(WarehouseListLayout.Landscape);
    }

    // ---- Prüfung --------------------------------------------------------------------------------

    [Fact]
    public void Die_Pruefung_verlangt_den_Zeitraum_von_hoechstens_MaxListRangeDays_Tagen()
    {
        var validator = new BuildWarehouseListValidator(WarehouseSettings.Default with { MaxListRangeDays = 31 });

        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, new WarehouseListFilter()))
            .ShouldHaveValidationErrorFor("Filter.From");
        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, new WarehouseListFilter(From: From, To: From.AddDays(31))))
            .ShouldHaveValidationErrorFor("Filter.To").WithErrorMessage("Der Zeitraum darf höchstens 31 Tage umfassen.");
        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, new WarehouseListFilter(From: From, To: From.AddDays(30))))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, new WarehouseListFilter(From: From, To: From.AddDays(-1))))
            .ShouldHaveValidationErrorFor("Filter.To").WithErrorMessage(BuildWarehouseListValidator.RangeOrderMessage);
    }

    [Fact]
    public void Die_Auftrags_Nr_verlangt_die_Schein_Nr()
    {
        var validator = new BuildWarehouseListValidator();

        validator.TestValidate(new BuildWarehouseList(WarehouseListKind.Journal, Period() with { OrderNumber = 30000001 }))
            .ShouldHaveValidationErrorFor("Filter.TaskNumber").WithErrorMessage(BuildWarehouseListValidator.TaskMissingMessage);
        validator.TestValidate(new BuildWarehouseList((WarehouseListKind)9, Period()))
            .ShouldHaveValidationErrorFor(query => query.Kind);
    }
}

/// <summary>Erwartungen an Ergebnisse der Drucklisten.</summary>
internal static class PrintingResults
{
    public static void ShouldFailWithListRule(this ResultBase result, string rule)
    {
        result.IsFailed.Should().BeTrue();
        result.Errors.OfType<BusinessRuleError>().Should().ContainSingle()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(rule);
    }
}
