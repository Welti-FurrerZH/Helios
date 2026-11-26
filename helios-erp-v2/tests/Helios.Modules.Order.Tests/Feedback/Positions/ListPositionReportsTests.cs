using FluentAssertions;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Positions;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Feedback.Positions;

/// <summary>
/// «Anzeigen» im Reiter «Auftragsdetail» (Entwurf Rückmeldung 5.1; RF-01 bis RF-07, RF-14) samt den
/// Berichtigungen F-Rm-08, F-Rm-10, F-Rm-12 und F-Rm-16.
/// </summary>
public sealed class ListPositionReportsTests
{
    private readonly PositionReportWorld _world = new();

    // ---- RF-01: Auswahl -------------------------------------------------------------------------

    [Fact]
    public async Task RF01_Ohne_Dossier_und_ohne_Auftragsnummer_erscheint_nichts()
    {
        var order = _world.AddOrder(dossierId: PositionReportWorld.Dossier);
        _world.AddPosition(_world.AddTask(order), PositionReportWorld.Item("Karton"));

        var sheet = await _world.ListAsync(null, null, 1);

        sheet.Rows.Should().BeEmpty();
        sheet.Tasks.Should().BeEmpty();
        sheet.OrderId.Should().BeNull();
        sheet.IsTruncated.Should().BeFalse();
        _world.Prices.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task RF01_Eine_unbekannte_Auftragsnummer_ergibt_eine_leere_Liste()
    {
        var order = _world.AddOrder(30_000_001);
        _world.AddPosition(_world.AddTask(order), PositionReportWorld.Item("Karton"));

        var sheet = await _world.ListAsync(null, 30_000_999);

        sheet.Rows.Should().BeEmpty();
        sheet.OrderId.Should().BeNull();
        sheet.OrderNumber.Should().BeNull();
    }

    [Fact]
    public async Task RF01_Ein_unbekanntes_Dossier_ergibt_eine_leere_Liste()
    {
        var order = _world.AddOrder(dossierId: PositionReportWorld.Dossier);
        _world.AddPosition(_world.AddTask(order), PositionReportWorld.Item("Karton"));

        var sheet = await _world.ListAsync(PositionReportWorld.OtherDossier, null);

        sheet.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task RF01_Die_Etappennummer_wirkt_nur_zusammen_mit_der_Auftragsnummer()
    {
        var order = _world.AddOrder(dossierId: PositionReportWorld.Dossier);
        _world.AddPosition(_world.AddTask(order, 1), PositionReportWorld.Item("Karton"));
        _world.AddPosition(_world.AddTask(order, 2), PositionReportWorld.Item("Seidenpapier"));

        var withoutOrder = await _world.ListAsync(PositionReportWorld.Dossier, null, 2);
        var withOrder = await _world.ListAsync(null, order.Number, 2);

        withoutOrder.Rows.Select(row => row.TaskNumber).Should().Equal(1, 2);
        withOrder.Rows.Select(row => row.ItemName).Should().Equal("Seidenpapier");
    }

    [Fact]
    public async Task RF01_Dossier_und_Auftrag_wirken_zusammen()
    {
        var inDossier = _world.AddOrder(30_000_001, PositionReportWorld.Dossier);
        var elsewhere = _world.AddOrder(30_000_002, PositionReportWorld.OtherDossier);
        _world.AddPosition(_world.AddTask(inDossier), PositionReportWorld.Item("Karton"));
        _world.AddPosition(_world.AddTask(elsewhere), PositionReportWorld.Item("Kleiderbox"));

        var matching = await _world.ListAsync(PositionReportWorld.Dossier, inDossier.Number);
        var foreign = await _world.ListAsync(PositionReportWorld.Dossier, elsewhere.Number);

        matching.Rows.Should().ContainSingle().Which.ItemName.Should().Be("Karton");
        foreign.Rows.Should().BeEmpty();
        foreign.OrderId.Should().BeNull();
    }

    [Fact]
    public async Task RF01_Eine_unbekannte_Etappe_zeigt_keine_Zeilen_aber_den_Auftrag_fuer_Hinzufuegen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, 1);
        _world.AddPosition(task, PositionReportWorld.Item("Karton"));

        var sheet = await _world.ListAsync(null, order.Number, 7);

        sheet.Rows.Should().BeEmpty();
        sheet.OrderId.Should().Be(order.Id.Value);
        sheet.Tasks.Should().ContainSingle().Which.TaskId.Should().Be(task.Id.Value);
    }

    // ---- RF-02 bis RF-04: Vorschläge ------------------------------------------------------------

    [Fact]
    public async Task RF02_Vorschlaege_sind_Verkauf_und_Miete_ohne_Lagermiete_und_ohne_Amortisationszeile()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.AddPosition(task, PositionReportWorld.Item("Karton", 1));
        _world.AddPosition(task, PositionReportWorld.Item("Kleiderbox", 3));
        _world.AddPosition(task, PositionReportWorld.Item("Möbelpacker", 2));
        _world.AddPosition(task, PositionReportWorld.Item("Lagerbox", 3, isWarehouseRent: true));
        var reported = _world.AddPosition(task, PositionReportWorld.Item("Seidenpapier", 1), status: 30);
        _world.AddReport(task, reported, 4m, 1.5m);

        var sheet = await _world.ListAsync(null, order.Number);

        sheet.Rows.Where(row => row.Id is null).Select(row => row.ItemName).Should().Equal("Karton", "Kleiderbox");
        sheet.Rows.Where(row => row.Id is not null).Select(row => row.ItemName).Should().Equal("Seidenpapier");
    }

    [Fact]
    public async Task RF02_Positionen_geloeschter_Etappen_und_geloeschte_Positionen_fehlen()
    {
        var order = _world.AddOrder();
        var alive = _world.AddTask(order, 1);
        var deletedTask = _world.AddTask(order, 2);
        _world.AddPosition(alive, PositionReportWorld.Item("Karton"));
        var deletedPosition = _world.AddPosition(alive, PositionReportWorld.Item("Kleiderbox", 3));
        _world.AddPosition(deletedTask, PositionReportWorld.Item("Seidenpapier"));
        var savedOfDeletedTask = _world.AddPosition(deletedTask, PositionReportWorld.Item("Luftpolsterfolie"));
        _world.AddReport(deletedTask, savedOfDeletedTask, 1m, 1m);
        _world.Positions.Remove(deletedPosition);
        _world.Tasks.Remove(deletedTask);

        var sheet = await _world.ListAsync(null, order.Number);

        sheet.Rows.Should().ContainSingle().Which.ItemName.Should().Be("Karton");
        sheet.Tasks.Select(entry => entry.TaskNumber).Should().Equal(1);
    }

    [Theory]
    [InlineData(3, 5, 5, 0)]
    [InlineData(1, 10, 0, 10)]
    [InlineData(1, 10, 8, 8)]
    public async Task RF03_Vorgabe_der_Menge_Amort(int groupType, int positionQuantity, int positionDelivered, int expectedQuantity)
    {
        decimal quantity = positionQuantity;
        decimal delivered = positionDelivered;
        decimal expected = expectedQuantity;
        var order = _world.AddOrder();
        var item = PositionReportWorld.Item("Karton", groupType);
        _world.AddPosition(_world.AddTask(order), item, quantity, delivered);
        _world.Prices.Prices[item.ItemId] = 2.35m;

        var row = (await _world.ListAsync(null, order.Number)).Rows.Should().ContainSingle().Subject;

        row.Quantity.Should().Be(quantity);
        row.DeliveredQuantity.Should().Be(delivered);
        row.AmortizedQuantity.Should().Be(expected);
        row.Amount.Should().Be(Math.Round(expected * 2.35m, 2, MidpointRounding.AwayFromZero));
    }

    [Fact]
    public async Task RF04_Der_Preis_kommt_aus_der_internen_Preisliste_am_heutigen_Tag_in_einem_Aufruf()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var karton = PositionReportWorld.Item("Karton");
        var box = PositionReportWorld.Item("Kleiderbox", 3);
        _world.AddPosition(task, karton, 1.5m);
        _world.AddPosition(task, karton, 2m);
        _world.AddPosition(task, box, 1m);
        _world.Prices.Prices[karton.ItemId] = 2.35m;

        var sheet = await _world.ListAsync(null, order.Number);

        sheet.PriceSourceAvailable.Should().BeTrue();
        sheet.Warnings.Should().BeEmpty();
        var call = _world.Prices.Calls.Should().ContainSingle().Subject;
        call.Date.Should().Be(_world.Clock.Today);
        call.ItemIds.Should().BeEquivalentTo([karton.ItemId, box.ItemId]);
        sheet.Rows.Where(row => row.ItemId == karton.ItemId).Select(row => row.UnitPrice).Should().AllBeEquivalentTo(2.35m);
        sheet.Rows.First(row => row.ItemId == karton.ItemId && row.Quantity == 1.5m).Amount.Should().Be(3.53m);

        // Ohne Preis 0.
        var rent = sheet.Rows.Single(row => row.ItemId == box.ItemId);
        rent.UnitPrice.Should().Be(0m);
        rent.Amount.Should().Be(0m);
    }

    [Fact]
    public async Task RF04_Ohne_angeschlossene_Preisfindung_ist_der_Preis_0_und_die_Maske_erfaehrt_es()
    {
        var order = _world.AddOrder();
        var item = PositionReportWorld.Item("Karton");
        _world.AddPosition(_world.AddTask(order), item, 3m);
        _world.Prices.Prices[item.ItemId] = 2.35m;
        _world.Prices.IsAvailable = false;

        var sheet = await _world.ListAsync(null, order.Number);

        sheet.PriceSourceAvailable.Should().BeFalse();
        sheet.Rows.Should().ContainSingle().Which.UnitPrice.Should().Be(0m);
        _world.Prices.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task RF04_Uebergang_Mehr_als_200_verschiedene_Artikel_erhalten_keinen_Preis_und_einen_Hinweis()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        for (var index = 0; index < AmortizationPriceLimits.MaxItemsPerCall + 5; index++)
        {
            var item = PositionReportWorld.Item($"Artikel {index:000}", number: $"A-{index:000}");
            _world.AddPosition(task, item);
            _world.Prices.Prices[item.ItemId] = 1m;
        }

        var sheet = await _world.ListAsync(null, order.Number);

        _world.Prices.Calls.Should().ContainSingle().Which.ItemIds.Should().HaveCount(AmortizationPriceLimits.MaxItemsPerCall);
        sheet.Rows.Count(row => row.UnitPrice == 1m).Should().Be(AmortizationPriceLimits.MaxItemsPerCall);
        sheet.Rows.Count(row => row.UnitPrice == 0m).Should().Be(5);
        sheet.Warnings.Should().ContainSingle().Which.Should().Contain("200").And.Contain("205");
    }

    // ---- RF-05 bis RF-07: gespeicherte Zeilen, Sortierung, Häkchen --------------------------------

    [Fact]
    public async Task RF05_Gespeicherte_Zeilen_erscheinen_mit_Menge_Preis_Betrag_und_Versionsmarke()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, 2, new DateOnly(2026, 12, 3));
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), quantity: 10m, delivered: 8m, status: 30);
        var report = _world.AddReport(task, position, 2.5m, 4.10m);
        _world.Prices.Prices[position.ItemId] = 99m;

        var row = (await _world.ListAsync(null, order.Number)).Rows.Should().ContainSingle().Subject;

        row.Id.Should().Be(report.Id.Value);
        row.Version.Should().Be(report.Version);
        row.OrderId.Should().Be(order.Id.Value);
        row.OrderNumber.Should().Be(order.Number);
        row.TaskId.Should().Be(task.Id.Value);
        row.TaskNumber.Should().Be(2);
        row.TaskDateFrom.Should().Be(new DateOnly(2026, 12, 3));
        row.PositionId.Should().Be(position.Id.Value);
        row.ItemNumber.Should().Be("A-1");
        row.ItemName.Should().Be("Karton");
        row.GroupTypeNumber.Should().Be(1);
        row.Quantity.Should().Be(10m);
        row.DeliveredQuantity.Should().Be(8m);
        row.AmortizedQuantity.Should().Be(2.5m);
        row.UnitPrice.Should().Be(4.10m, "der gespeicherte Preis gilt, nicht der heutige der Preisliste");
        row.Amount.Should().Be(10.25m);
        row.Status.Should().Be(30);
        _world.Prices.Calls.Should().BeEmpty("gespeicherte Zeilen brauchen keinen Preisvorschlag");
    }

    [Fact]
    public async Task RF05_Zusatzpositionen_und_Artikel_mit_Lagermiete_erscheinen_als_gespeicherte_Zeilen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var extra = _world.AddReport(task, null, PositionReportWorld.Item("Zusatzkarton"), 3m, 2m);
        var warehouse = _world.AddPosition(task, PositionReportWorld.Item("Lagerbox", 3, isWarehouseRent: true), quantity: 4m, status: 20);
        _world.AddReport(task, warehouse, 1m, 5m);

        var sheet = await _world.ListAsync(null, order.Number);

        sheet.Rows.Select(row => row.ItemName).Should().Equal("Lagerbox", "Zusatzkarton");
        var additional = sheet.Rows.Single(row => row.Id == extra.Id.Value);
        additional.PositionId.Should().BeNull();
        additional.Quantity.Should().Be(0m);
        additional.DeliveredQuantity.Should().Be(0m);
        additional.Status.Should().Be(OrderStatusRules.Reported);
        additional.Amount.Should().Be(6m);
        sheet.Rows.Single(row => row.PositionId == warehouse.Id.Value).Status.Should().Be(20);
    }

    [Fact]
    public async Task RF05_Die_Positionen_der_gespeicherten_Zeilen_kommen_in_zwei_Abfragen_statt_einer_je_Zeile()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        for (var index = 0; index < 30; index++)
        {
            var position = _world.AddPosition(task, PositionReportWorld.Item($"Karton {index:00}", index % 2 == 0 ? 1 : 3));
            _world.AddReport(task, position, 1m, 1m);
        }

        var sheet = await _world.ListAsync(null, order.Number);

        sheet.Rows.Should().HaveCount(30);
        _world.Positions.ListCalls.Should().Be(2);
    }

    [Fact]
    public async Task RF06_Sortiert_nach_Auftragsnummer_Etappennummer_und_Artikeltext()
    {
        var second = _world.AddOrder(30_000_002, PositionReportWorld.Dossier);
        var first = _world.AddOrder(30_000_001, PositionReportWorld.Dossier);
        var secondTask = _world.AddTask(second, 1);
        var firstTask2 = _world.AddTask(first, 2);
        var firstTask1 = _world.AddTask(first, 1);
        _world.AddPosition(secondTask, PositionReportWorld.Item("Abdeckvlies"));
        _world.AddPosition(firstTask2, PositionReportWorld.Item("Abdeckvlies"));
        _world.AddPosition(firstTask1, PositionReportWorld.Item("Öse"));
        _world.AddPosition(firstTask1, PositionReportWorld.Item("zange"));
        var saved = _world.AddPosition(firstTask1, PositionReportWorld.Item("Karton"), status: 30);
        _world.AddReport(firstTask1, saved, 1m, 1m);
        _world.AddPosition(firstTask1, PositionReportWorld.Item("Band"));

        var sheet = await _world.ListAsync(PositionReportWorld.Dossier, null);

        sheet.Rows.Select(row => (row.OrderNumber, row.TaskNumber, row.ItemName)).Should().Equal(
            (30_000_001, 1, "Band"),
            (30_000_001, 1, "Karton"),
            (30_000_001, 1, "Öse"),
            (30_000_001, 1, "zange"),
            (30_000_001, 2, "Abdeckvlies"),
            (30_000_002, 1, "Abdeckvlies"));
        sheet.Tasks.Should().BeEmpty("ohne Auftragsnummer gibt es keine Etappen für «Hinzufügen»");
        sheet.OrderId.Should().BeNull();
    }

    [Fact]
    public async Task RF07_Vorschlaege_kommen_ohne_Id_gespeicherte_Zeilen_mit_Id()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.AddPosition(task, PositionReportWorld.Item("Band"));
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), status: 30);
        var report = _world.AddReport(task, position, 1m, 1m);

        var sheet = await _world.ListAsync(null, order.Number);

        sheet.Rows.Select(row => row.Id).Should().Equal(null, report.Id.Value);
        sheet.Rows[0].Version.Should().Be(0u);
    }

    [Fact]
    public async Task Die_Etappen_des_Auftrags_stehen_fuer_den_Dialog_Neue_Position_nach_Nummer()
    {
        var order = _world.AddOrder();
        var late = _world.AddTask(order, 2, new DateOnly(2026, 12, 1));
        var early = _world.AddTask(order, 1, new DateOnly(2026, 12, 5));

        var sheet = await _world.ListAsync(null, order.Number);

        sheet.OrderId.Should().Be(order.Id.Value);
        sheet.OrderNumber.Should().Be(order.Number);
        sheet.Tasks.Should().Equal(
            new PositionReportTaskDto(early.Id.Value, 1, new DateOnly(2026, 12, 5)),
            new PositionReportTaskDto(late.Id.Value, 2, new DateOnly(2026, 12, 1)));
    }

    // ---- RF-14: Grenze -------------------------------------------------------------------------

    [Fact]
    public async Task RF14_Hoechstens_2000_Zeilen_darueber_meldet_die_Antwort_es()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var item = PositionReportWorld.Item("Karton");
        for (var index = 0; index < ListPositionReports.MaxRows + 3; index++)
        {
            _world.AddPosition(task, item);
        }

        var sheet = await _world.ListAsync(null, order.Number);

        ListPositionReports.MaxRows.Should().Be(2000);
        sheet.IsTruncated.Should().BeTrue();
        sheet.Rows.Should().HaveCount(ListPositionReports.MaxRows);
    }

    [Fact]
    public async Task RF14_Gespeicherte_und_vorgeschlagene_Zeilen_zaehlen_zusammen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var item = PositionReportWorld.Item("Karton");
        for (var index = 0; index < 1200; index++)
        {
            _world.AddPosition(task, item);
            _world.AddReport(task, null, item, 1m, 1m);
        }

        var sheet = await _world.ListAsync(null, order.Number);

        sheet.IsTruncated.Should().BeTrue();
        sheet.Rows.Should().HaveCount(ListPositionReports.MaxRows);
    }

    // ---- RF-48: Rechte -------------------------------------------------------------------------

    [Fact]
    public async Task RF48_Ohne_Leserecht_der_Rueckmeldung_gibt_es_nichts_auch_nicht_mit_den_Rechten_des_Auftrags()
    {
        var order = _world.AddOrder();
        _world.AddPosition(_world.AddTask(order), PositionReportWorld.Item("Karton"));
        _world.User = PositionReportWorld.OrderOnly();

        var list = await _world.ListHandler().Handle(new ListPositionReports(null, order.Number, null), default);
        var price = await _world.PriceHandler().Handle(new GetAmortizationPrice(Guid.NewGuid()), default);
        var settings = await _world.SettingsHandler().Handle(new GetAmortizationSettings(), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        price.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        settings.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.Prices.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task RF48_Das_Leserecht_genuegt_zum_Anzeigen()
    {
        var order = _world.AddOrder();
        _world.AddPosition(_world.AddTask(order), PositionReportWorld.Item("Karton"));
        _world.User = PositionReportWorld.Reader_();

        (await _world.ListAsync(null, order.Number)).Rows.Should().ContainSingle();
    }

    // ---- Berichtigte Fehler des Originals -------------------------------------------------------

    [Fact]
    public async Task F_Rm_08_und_16_Anzeigen_speichert_nichts_reserviert_nichts_und_aendert_keine_Zeile()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.AddPosition(task, PositionReportWorld.Item("Band"));
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), status: 20);
        var report = _world.AddReport(task, position, 2m, 3m);

        await _world.ListAsync(null, order.Number);
        await _world.ListAsync(null, order.Number);

        _world.Reports.Adds.Should().Be(0, "ein Vorschlag wird erst mit dem Speichern eine Zeile");
        _world.Reports.Updated.Should().BeEmpty("das Original kennzeichnete bei jedem Zeilenwechsel alle Zeilen als geändert");
        _world.Positions.Updated.Should().BeEmpty();
        _world.Reports.All.Should().ContainSingle().Which.Should().BeSameAs(report);
        position.Status.Should().Be(20);
        report.Amount.Should().Be(6m);
    }

    [Fact]
    public async Task F_Rm_10_Zwei_gleichzeitige_Anzeigen_stoeren_sich_nicht()
    {
        var first = _world.AddOrder(30_000_001);
        var second = _world.AddOrder(30_000_002);
        _world.AddPosition(_world.AddTask(first), PositionReportWorld.Item("Karton"));
        _world.AddPosition(_world.AddTask(second), PositionReportWorld.Item("Kleiderbox", 3));
        _world.AddPosition(_world.Tasks.All[1], PositionReportWorld.Item("Seidenpapier"));

        var sheets = await Task.WhenAll(
            Enumerable.Range(0, 20).Select(index => _world.ListAsync(null, index % 2 == 0 ? first.Number : second.Number)));

        for (var index = 0; index < sheets.Length; index++)
        {
            var expected = index % 2 == 0 ? new[] { "Karton" } : ["Kleiderbox", "Seidenpapier"];
            sheets[index].Rows.Select(row => row.ItemName).Should().Equal(expected);
            sheets[index].Rows.Should().OnlyContain(row => row.OrderNumber == (index % 2 == 0 ? first.Number : second.Number));
        }
    }

    [Fact]
    public async Task F_Rm_12_Ohne_Zeilen_gibt_es_keine_Scheinzeile_der_Auftrag_steht_trotzdem_fuer_Hinzufuegen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.AddPosition(task, PositionReportWorld.Item("Möbelpacker", 2));

        var sheet = await _world.ListAsync(null, order.Number);

        sheet.Rows.Should().BeEmpty("das Original lieferte eine Zeile «nicht speichern» mit Artikel 0 und Status 30");
        sheet.OrderId.Should().Be(order.Id.Value);
        sheet.Tasks.Should().ContainSingle().Which.TaskNumber.Should().Be(1);
    }

    // ---- Preis für «Hinzufügen», Einstellungen ---------------------------------------------------

    [Fact]
    public async Task Der_Preis_fuer_Hinzufuegen_ist_der_interne_Preis_von_heute_ohne_Preis_0()
    {
        var itemId = Guid.NewGuid();
        _world.Prices.Prices[itemId] = 4.1m;
        _world.User = PositionReportWorld.Reader_();

        var known = await _world.PriceHandler().Handle(new GetAmortizationPrice(itemId), default);
        var unknown = await _world.PriceHandler().Handle(new GetAmortizationPrice(Guid.NewGuid()), default);

        known.Value.Should().Be(4.1m);
        unknown.Value.Should().Be(0m);
        _world.Prices.Calls.Should().OnlyContain(call => call.Date == _world.Clock.Today);
    }

    [Fact]
    public async Task Der_Preis_fuer_Hinzufuegen_ist_ohne_Preisfindung_0()
    {
        var itemId = Guid.NewGuid();
        _world.Prices.Prices[itemId] = 4.1m;
        _world.Prices.IsAvailable = false;

        var price = await _world.PriceHandler().Handle(new GetAmortizationPrice(itemId), default);

        price.Value.Should().Be(0m);
        _world.Prices.Calls.Should().BeEmpty();
        new GetAmortizationPriceValidator().Validate(new GetAmortizationPrice(Guid.Empty)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task C063_Die_Einstellungen_liefern_den_Prozentsatz_der_Firma_vorbelegt_mit_75()
    {
        var original = await _world.SettingsHandler().Handle(new GetAmortizationSettings(), default);
        _world.Settings = new AmortizationSettings(60m);
        _world.Prices.IsAvailable = false;
        var changed = await _world.SettingsHandler().Handle(new GetAmortizationSettings(), default);

        original.Value.Should().Be(new AmortizationSettingsDto(75m, true));
        changed.Value.Should().Be(new AmortizationSettingsDto(60m, false));
    }

    [Theory]
    [InlineData(0, null, false)]
    [InlineData(-5, null, false)]
    [InlineData(30_000_001, 0, false)]
    [InlineData(30_000_001, 2, true)]
    [InlineData(null, null, true)]
    public void Die_Anfrage_prueft_die_Nummern(int? orderNumber, int? taskNumber, bool valid)
    {
        new ListPositionReportsValidator().Validate(new ListPositionReports(null, orderNumber, taskNumber)).IsValid.Should().Be(valid);
    }

    [Fact]
    public async Task Eine_Position_ohne_gefundene_Position_zeigt_Menge_0_und_Status_rueckgemeldet()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), quantity: 5m, status: 22);
        _world.AddReport(task, position, 2m, 1m);
        _world.Positions.Remove(position);

        var row = (await _world.ListAsync(null, order.Number)).Rows.Should().ContainSingle().Subject;

        row.PositionId.Should().Be(position.Id.Value);
        row.Quantity.Should().Be(0m);
        row.Status.Should().Be(OrderStatusRules.Reported);
        row.AmortizedQuantity.Should().Be(2m);
        OrderPositionId.From(row.PositionId!.Value).Should().Be(position.Id);
    }
}
