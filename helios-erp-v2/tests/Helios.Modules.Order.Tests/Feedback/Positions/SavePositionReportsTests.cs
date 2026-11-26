using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Application.Feedback.Positions;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Feedback.Positions;

/// <summary>
/// Speichern und Löschen im Reiter «Auftragsdetail» (Entwurf Rückmeldung 5.3, 5.4; RF-07 bis RF-10,
/// RF-13, RF-46 bis RF-48) samt den Berichtigungen F-Rm-12, F-Rm-13 und F-Rm-14.
/// </summary>
public sealed class SavePositionReportsTests
{
    private readonly PositionReportWorld _world = new();

    private static PositionReportInput New(OrderTask task, OrderPosition position, decimal quantity, decimal price) =>
        new(null, null, task.Id.Value, position.Id.Value, position.ItemId, quantity, price);

    private static PositionReportInput Extra(OrderTask task, Guid itemId, decimal quantity, decimal price) =>
        new(null, null, task.Id.Value, null, itemId, quantity, price);

    private static PositionReportInput Change(OrderPositionReport report, decimal quantity, decimal price, uint? version = null) =>
        new(report.Id.Value, version ?? report.Version, report.TaskId.Value, report.PositionId?.Value, report.ItemId, quantity, price);

    private static string? RuleOf(IResultBase result) =>
        result.Errors.OfType<BusinessRuleError>().Select(error => error.Metadata.GetValueOrDefault(BusinessRuleError.RuleMetadataKey) as string).FirstOrDefault();

    private ItemSnapshot CatalogItem(string name, int groupType, bool isWarehouseRent = false)
    {
        var snapshot = new ItemSnapshot(Guid.NewGuid(), "Z-9", name, groupType, isWarehouseRent, true, false, true, 3);
        _world.Catalog.Items[snapshot.Id] = snapshot;
        return snapshot;
    }

    // ---- Neue Zeile mit Position (RF-07, RF-09, RF-10) -------------------------------------------

    [Fact]
    public async Task Eine_angehakte_Vorschlagszeile_wird_eine_Amortisationszeile_mit_der_Momentaufnahme_der_Position()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton", number: "K-10"), quantity: 10m);

        var result = await _world.SaveAsync(New(task, position, 1.5m, 2.35m));

        result.IsSuccess.Should().BeTrue();
        var report = _world.Reports.All.Should().ContainSingle().Subject;
        result.Value.Should().Equal(report.Id.Value);
        report.OrderId.Should().Be(order.Id);
        report.TaskId.Should().Be(task.Id);
        report.PositionId.Should().Be(position.Id);
        report.ItemId.Should().Be(position.ItemId);
        report.ItemNumber.Should().Be("K-10");
        report.ItemName.Should().Be("Karton");
        report.GroupTypeNumber.Should().Be(1);
        report.AmortizedQuantity.Should().Be(1.5m);
        report.UnitPrice.Should().Be(2.35m);
        report.Amount.Should().Be(3.53m, "RF-10: Gesamt = R2(Menge Amort. × Preis)");
    }

    [Fact]
    public async Task RF07_Gespeichert_werden_nur_die_uebergebenen_Zeilen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var chosen = _world.AddPosition(task, PositionReportWorld.Item("Karton"));
        var notChosen = _world.AddPosition(task, PositionReportWorld.Item("Band"));

        (await _world.SaveAsync(New(task, chosen, 2m, 1m))).IsSuccess.Should().BeTrue();

        _world.Reports.All.Should().ContainSingle().Which.PositionId.Should().Be(chosen.Id);
        notChosen.Status.Should().Be(OrderStatusRules.Captured);
        (await _world.ListAsync(null, order.Number)).Rows.Select(row => (row.ItemName, Saved: row.Id is not null))
            .Should().Equal(("Band", false), ("Karton", true));
    }

    [Fact]
    public async Task RF09_Die_Position_steigt_auf_30_Auftrag_und_Etappe_bleiben()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), status: 22);
        var orderStatus = order.Status;
        var taskStatus = task.Status;

        (await _world.SaveAsync(New(task, position, 2m, 1m))).IsSuccess.Should().BeTrue();

        position.Status.Should().Be(OrderStatusRules.Reported);
        _world.Positions.Updated.Should().Equal(position.Id);
        order.Status.Should().Be(orderStatus);
        task.Status.Should().Be(taskStatus);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(35)]
    [InlineData(45)]
    [InlineData(99)]
    public async Task RF09_Ein_hoeherer_Status_der_Position_sinkt_nicht(int status)
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), status: status);

        (await _world.SaveAsync(New(task, position, 2m, 1m))).IsSuccess.Should().BeTrue();

        position.Status.Should().Be(status);
        _world.Positions.Updated.Should().BeEmpty();
    }

    [Fact]
    public async Task RF09_Auch_das_Aendern_einer_gespeicherten_Zeile_hebt_die_Position_auf_30()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), status: 20);
        var report = _world.AddReport(task, position, 1m, 1m);

        (await _world.SaveAsync(Change(report, 2m, 1m))).IsSuccess.Should().BeTrue();

        position.Status.Should().Be(OrderStatusRules.Reported);
    }

    [Theory]
    [InlineData("1.5", "2.35", "3.53")]
    [InlineData("2.5", "4.10", "10.25")]
    [InlineData("0", "9.90", "0.00")]
    public async Task RF10_Gesamt_ist_Menge_mal_Preis_kaufmaennisch_gerundet(string quantity, string price, string amount)
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"));

        await _world.SaveAsync(New(task, position, decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture)));

        _world.Reports.All.Single().Amount.Should().Be(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Je_Position_gibt_es_hoechstens_eine_Amortisationszeile()
    {
        var order = _world.AddOrder(30_000_007);
        var task = _world.AddTask(order, 2);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), status: 30);
        _world.AddReport(task, position, 1m, 1m);

        var result = await _world.SaveAsync(New(task, position, 2m, 1m));

        RuleOf(result).Should().Be(FeedbackErrors.PositionAlreadyReportedRule);
        result.Errors[0].Message.Should().Contain("30000007").And.Contain("M2").And.Contain("Karton").And.Contain("bereits rückgemeldet");
        _world.Reports.Adds.Should().Be(0);
    }

    [Fact]
    public async Task Nach_dem_Loeschen_laesst_sich_die_Position_wieder_rueckmelden()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), status: 30);
        var old = _world.AddReport(task, position, 1m, 1m);
        _world.Reports.Remove(old);

        var result = await _world.SaveAsync(New(task, position, 2m, 1m));

        result.IsSuccess.Should().BeTrue();
        _world.Reports.Alive.Should().ContainSingle().Which.AmortizedQuantity.Should().Be(2m);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(9, false)]
    [InlineData(3, true)]
    public async Task RF02_Nur_Verkaufs_und_Mietmaterial_ohne_Lagermiete_laesst_sich_rueckmelden(int groupType, bool isWarehouseRent)
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Möbelpacker", groupType, isWarehouseRent));

        var result = await _world.SaveAsync(New(task, position, 1m, 1m));

        RuleOf(result).Should().Be(FeedbackErrors.PositionNotMaterialRule);
        _world.Reports.All.Should().BeEmpty();
        position.Status.Should().Be(OrderStatusRules.Captured);
    }

    [Fact]
    public async Task Die_Position_muss_zur_Etappe_gehoeren_und_es_muss_sie_geben()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, 1);
        var other = _world.AddTask(order, 2);
        var position = _world.AddPosition(other, PositionReportWorld.Item("Karton"));
        var deleted = _world.AddPosition(task, PositionReportWorld.Item("Band"));
        _world.Positions.Remove(deleted);

        var foreign = await _world.SaveAsync(New(task, position, 1m, 1m));
        var gone = await _world.SaveAsync(New(task, deleted, 1m, 1m));

        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>().Which.EntityType.Should().Be("Position");
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _world.Reports.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Eine_unbekannte_oder_geloeschte_Etappe_wird_abgelehnt()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"));
        _world.Tasks.Remove(task);

        var result = await _world.SaveAsync(New(task, position, 1m, 1m));

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>().Which.EntityType.Should().Be("Etappe");
    }

    // ---- Zusatzposition (RF-08) ----------------------------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task RF08_Eine_Zusatzposition_liest_Nummer_Bezeichnung_und_Art_auf_dem_Server(int groupType)
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var item = CatalogItem("Zusatzkarton", groupType);

        var result = await _world.SaveAsync(Extra(task, item.Id, 0m, 4.1m));

        result.IsSuccess.Should().BeTrue();
        var report = _world.Reports.All.Should().ContainSingle().Subject;
        report.PositionId.Should().BeNull();
        report.IsAdditional.Should().BeTrue();
        report.OrderId.Should().Be(order.Id);
        report.TaskId.Should().Be(task.Id);
        report.ItemId.Should().Be(item.Id);
        report.ItemNumber.Should().Be("Z-9");
        report.ItemName.Should().Be("Zusatzkarton");
        report.GroupTypeNumber.Should().Be(groupType);
        report.AmortizedQuantity.Should().Be(0m, "RF-08: Menge Amort. 0 ist erlaubt");
        report.Amount.Should().Be(0m);
        _world.Catalog.Languages.Should().Equal("de");
        _world.Positions.Updated.Should().BeEmpty();

        var row = (await _world.ListAsync(null, order.Number)).Rows.Should().ContainSingle().Subject;
        row.Status.Should().Be(OrderStatusRules.Reported);
        row.PositionId.Should().BeNull();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(9)]
    public async Task RF08_Andere_Arten_als_Verkauf_und_Miete_lehnt_der_Server_ab(int groupType)
    {
        var task = _world.AddTask(_world.AddOrder());
        var item = CatalogItem("Möbelpacker", groupType);

        var result = await _world.SaveAsync(Extra(task, item.Id, 1m, 1m));

        RuleOf(result).Should().Be(FeedbackErrors.ItemTypeInvalidRule);
        _world.Reports.All.Should().BeEmpty();
    }

    [Fact]
    public async Task RF08_Ein_unbekannter_Artikel_wird_abgelehnt()
    {
        var task = _world.AddTask(_world.AddOrder());

        var result = await _world.SaveAsync(Extra(task, Guid.NewGuid(), 1m, 1m));

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>().Which.EntityType.Should().Be("Artikel");
    }

    [Fact]
    public async Task RF08_Ohne_angeschlossenen_Artikelkatalog_gibt_es_keine_Zusatzposition_wohl_aber_Zeilen_mit_Position()
    {
        var task = _world.AddTask(_world.AddOrder());
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"));
        var item = CatalogItem("Zusatzkarton", 1);
        _world.Catalog.IsAvailable = false;

        var extra = await _world.SaveAsync(Extra(task, item.Id, 1m, 1m));
        var normal = await _world.SaveAsync(New(task, position, 1m, 1m));

        RuleOf(extra).Should().Be("integration.item_catalog.unavailable");
        normal.IsSuccess.Should().BeTrue();
    }

    // ---- Ändern (Versionsmarke je Zeile; F-Rm-14) -----------------------------------------------

    [Fact]
    public async Task F_Rm_14_Nach_einer_Preisaenderung_stimmt_der_Betrag()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), status: 30);
        var report = _world.AddReport(task, position, 2m, 3m);
        report.Amount.Should().Be(6m);

        var result = await _world.SaveAsync(Change(report, 2m, 4.55m));

        result.Value.Should().Equal(report.Id.Value);
        report.UnitPrice.Should().Be(4.55m);
        report.AmortizedQuantity.Should().Be(2m);
        report.Amount.Should().Be(9.10m, "das Original schrieb Menge und Preis, aber nicht den Betrag");
        _world.Reports.Updated.Should().Equal(report.Id);
        _world.Reports.Adds.Should().Be(0);
        (await _world.ListAsync(null, order.Number)).Rows.Single().Amount.Should().Be(9.10m);
    }

    [Fact]
    public async Task Eine_veraltete_Versionsmarke_meldet_einen_Konflikt_und_nennt_die_Zeile()
    {
        var order = _world.AddOrder(30_000_007);
        var task = _world.AddTask(order, 2);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), status: 30);
        var report = _world.AddReport(task, position, 2m, 3m);

        var result = await _world.SaveAsync(Change(report, 5m, 3m, report.Version + 1));

        var conflict = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Subject;
        conflict.Message.Should().Contain("30000007-M2").And.Contain("Karton");
        report.AmortizedQuantity.Should().Be(2m);
    }

    [Fact]
    public async Task Eine_unbekannte_oder_geloeschte_Zeile_wird_abgelehnt()
    {
        var task = _world.AddTask(_world.AddOrder());
        var report = _world.AddReport(task, null, PositionReportWorld.Item("Karton"), 1m, 1m);
        _world.Reports.Remove(report);

        var gone = await _world.SaveAsync(Change(report, 2m, 1m));
        var unknown = await _world.SaveAsync(new PositionReportInput(Guid.NewGuid(), 0, task.Id.Value, null, Guid.NewGuid(), 1m, 1m));

        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>().Which.EntityType.Should().Be("Amortisationszeile");
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Alles oder nichts ----------------------------------------------------------------------

    [Fact]
    public async Task Scheitert_eine_Zeile_wird_keine_gespeichert_und_kein_Status_geaendert()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var good = _world.AddPosition(task, PositionReportWorld.Item("Karton"));
        var saved = _world.AddPosition(task, PositionReportWorld.Item("Band"), status: 30);
        var existing = _world.AddReport(task, saved, 1m, 1m);
        var service = _world.AddPosition(task, PositionReportWorld.Item("Möbelpacker", 2));

        var result = await _world.SaveAsync(New(task, good, 2m, 1m), Change(existing, 9m, 9m), New(task, service, 1m, 1m));

        result.IsFailed.Should().BeTrue();
        _world.Reports.Adds.Should().Be(0);
        _world.Reports.Updated.Should().BeEmpty();
        _world.Positions.Updated.Should().BeEmpty();
        good.Status.Should().Be(OrderStatusRules.Captured);
        existing.AmortizedQuantity.Should().Be(1m);
        existing.Amount.Should().Be(1m);
    }

    [Fact]
    public async Task Mehrere_Zeilen_liefern_ihre_Ids_in_der_Reihenfolge_der_Eingabe()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var first = _world.AddPosition(task, PositionReportWorld.Item("Karton"));
        var existing = _world.AddReport(task, null, PositionReportWorld.Item("Zusatz"), 1m, 1m);
        var second = _world.AddPosition(task, PositionReportWorld.Item("Band"));

        var result = await _world.SaveAsync(New(task, first, 1m, 1m), Change(existing, 2m, 2m), New(task, second, 3m, 1m));

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(3);
        result.Value[1].Should().Be(existing.Id.Value);
        _world.Reports.All.Single(report => report.Id.Value == result.Value[0]).PositionId.Should().Be(first.Id);
        _world.Reports.All.Single(report => report.Id.Value == result.Value[2]).PositionId.Should().Be(second.Id);
        existing.Amount.Should().Be(4m);
    }

    // ---- RF-46, RF-47: keine Sperren aus Dossier, Kunde und Status ------------------------------

    [Theory]
    [InlineData(15)]
    [InlineData(30)]
    [InlineData(45)]
    public async Task RF47_Amortisationszeilen_sind_vom_Status_der_Etappe_unabhaengig(int taskStatus)
    {
        var order = _world.AddOrder(dossierId: PositionReportWorld.Dossier);
        var task = _world.Tasks.Seed(OrderTask.Create(
            OrderTaskId.New(),
            order.Id,
            1,
            new OrderTaskData { Name = "Umzug", DateFrom = PositionReportWorld.TaskDate },
            new OrderTaskState(taskStatus)));
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), status: taskStatus);

        // RF-46: Das Dossier ist abgeschlossen und nicht aktiv; die Rückmeldung fragt nicht danach.
        _world.Dossiers.Dossiers[PositionReportWorld.Dossier] =
            PositionReportWorld.DossierOf(PositionReportWorld.Dossier, 1234, PositionReportWorld.Customer) with { IsActive = false, IsOpen = false };

        var created = await _world.SaveAsync(New(task, position, 1m, 2m));
        var changed = await _world.SaveAsync(Change(_world.Reports.All.Single(), 3m, 2m));

        created.IsSuccess.Should().BeTrue();
        changed.IsSuccess.Should().BeTrue();
        _world.Reports.All.Single().Amount.Should().Be(6m);
        task.Status.Should().Be(taskStatus);
    }

    // ---- RF-48: Rechte -------------------------------------------------------------------------

    [Fact]
    public async Task RF48_Speichern_verlangt_das_Aenderungsrecht_der_Rueckmeldung()
    {
        var task = _world.AddTask(_world.AddOrder());
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"));

        _world.User = PositionReportWorld.Reader_();
        var reader = await _world.SaveAsync(New(task, position, 1m, 1m));
        _world.User = PositionReportWorld.OrderOnly();
        var orderOnly = await _world.SaveAsync(New(task, position, 1m, 1m));

        reader.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        orderOnly.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.Reports.All.Should().BeEmpty();
        position.Status.Should().Be(OrderStatusRules.Captured);
    }

    // ---- Löschen (RF-13, F-Rm-13) ---------------------------------------------------------------

    [Fact]
    public async Task F_Rm_13_Loeschen_wirkt_die_Position_erscheint_wieder_als_Vorschlag_ihr_Status_bleibt()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(task, PositionReportWorld.Item("Karton"), quantity: 4m, status: 30);
        var report = _world.AddReport(task, position, 2m, 3m);

        var result = await _world.DeleteHandler().Handle(new DeletePositionReport(report.Id.Value, report.Version), default);

        result.IsSuccess.Should().BeTrue();
        report.IsDeleted.Should().BeTrue("das Original schrieb die Zeile als geändert zurück, statt sie zu löschen");
        _world.Reports.Alive.Should().BeEmpty();
        position.Status.Should().Be(OrderStatusRules.Reported, "RF-13: Der Status der Position bleibt");
        _world.Positions.Updated.Should().BeEmpty();

        var row = (await _world.ListAsync(null, order.Number)).Rows.Should().ContainSingle().Subject;
        row.Id.Should().BeNull("RF-13: Die Position ist wieder ein Vorschlag");
        row.PositionId.Should().Be(position.Id.Value);
        row.AmortizedQuantity.Should().Be(4m);
    }

    [Fact]
    public async Task Loeschen_mit_veralteter_Versionsmarke_meldet_einen_Konflikt()
    {
        var task = _world.AddTask(_world.AddOrder());
        var report = _world.AddReport(task, null, PositionReportWorld.Item("Karton"), 1m, 1m);

        var result = await _world.DeleteHandler().Handle(new DeletePositionReport(report.Id.Value, report.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        report.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Loeschen_einer_unbekannten_Zeile_meldet_nicht_gefunden()
    {
        var result = await _world.DeleteHandler().Handle(new DeletePositionReport(Guid.NewGuid(), 0), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        new DeletePositionReportValidator().Validate(new DeletePositionReport(Guid.Empty, 0)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task RF48_Loeschen_verlangt_das_Loeschrecht_das_Aenderungsrecht_genuegt_nicht()
    {
        var task = _world.AddTask(_world.AddOrder());
        var report = _world.AddReport(task, null, PositionReportWorld.Item("Karton"), 1m, 1m);
        _world.User = new TaskTestUser(FeedbackPermissions.View, FeedbackPermissions.Edit);

        var result = await _world.DeleteHandler().Handle(new DeletePositionReport(report.Id.Value, report.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        report.IsDeleted.Should().BeFalse();
    }

    // ---- Eingaben (Entwurf 5.3, 8.3; F-Rm-12) ---------------------------------------------------

    private static readonly SavePositionReportsValidator Validator = new();

    private static PositionReportInput Row(decimal quantity = 1m, decimal price = 1m) =>
        new(null, null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), quantity, price);

    [Fact]
    public void Gespeichert_werden_1_bis_500_Zeilen()
    {
        Validator.Validate(new SavePositionReports([])).IsValid.Should().BeFalse();
        Validator.Validate(new SavePositionReports(null!)).IsValid.Should().BeFalse();
        Validator.Validate(new SavePositionReports([Row()])).IsValid.Should().BeTrue();
        Validator.Validate(new SavePositionReports(Enumerable.Range(0, 500).Select(_ => Row()).ToList())).IsValid.Should().BeTrue();
        Validator.Validate(new SavePositionReports(Enumerable.Range(0, 501).Select(_ => Row()).ToList())).IsValid.Should().BeFalse();
        SavePositionReports.MaxRows.Should().Be(500);
    }

    [Theory]
    [InlineData("0", "0", true)]
    [InlineData("99999999.99", "99999999.99", true)]
    [InlineData("-0.01", "1", false)]
    [InlineData("1", "-0.01", false)]
    [InlineData("100000000", "1", false)]
    [InlineData("1", "100000000", false)]
    [InlineData("1.005", "1", false)]
    [InlineData("1", "1.005", false)]
    public void Menge_und_Preis_liegen_zwischen_0_und_99999999_99_mit_zwei_Stellen(string quantity, string price, bool valid)
    {
        var row = Row(
            decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture),
            decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture));

        Validator.Validate(new SavePositionReports([row])).IsValid.Should().Be(valid);
    }

    [Fact]
    public void F_Rm_12_Eine_Zeile_ohne_Artikel_und_ohne_Position_laesst_sich_nicht_speichern()
    {
        var dummy = new PositionReportInput(null, null, Guid.NewGuid(), null, Guid.Empty, 0m, 0m);

        var result = Validator.Validate(new SavePositionReports([dummy]));

        result.IsValid.Should().BeFalse("das Original speicherte die Scheinzeile «nicht speichern» mit Artikel 0");
        result.Errors.Select(error => error.ErrorMessage).Should().Contain("Bitte einen Artikel wählen.");
    }

    [Fact]
    public void Eine_neue_Zeile_braucht_eine_Etappe_eine_geaenderte_ihre_Versionsmarke()
    {
        var withoutTask = new PositionReportInput(null, null, Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), 1m, 1m);
        var withoutVersion = new PositionReportInput(Guid.NewGuid(), null, Guid.NewGuid(), null, Guid.NewGuid(), 1m, 1m);
        var withVersion = withoutVersion with { ExpectedVersion = 0 };

        Validator.Validate(new SavePositionReports([withoutTask])).IsValid.Should().BeFalse();
        Validator.Validate(new SavePositionReports([withoutVersion])).IsValid.Should().BeFalse();
        Validator.Validate(new SavePositionReports([withVersion])).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Dieselbe_Zeile_oder_dieselbe_Position_darf_nur_einmal_enthalten_sein()
    {
        var id = Guid.NewGuid();
        var positionId = Guid.NewGuid();
        var twiceSaved = new PositionReportInput(id, 0, Guid.NewGuid(), null, Guid.NewGuid(), 1m, 1m);
        var twicePosition = new PositionReportInput(null, null, Guid.NewGuid(), positionId, Guid.NewGuid(), 1m, 1m);
        var extra = new PositionReportInput(null, null, Guid.NewGuid(), null, Guid.NewGuid(), 1m, 1m);

        Validator.Validate(new SavePositionReports([twiceSaved, twiceSaved])).IsValid.Should().BeFalse();
        Validator.Validate(new SavePositionReports([twicePosition, twicePosition])).IsValid.Should().BeFalse();
        Validator.Validate(new SavePositionReports([extra, extra])).IsValid.Should().BeTrue("derselbe Artikel darf mehrfach hinzugefügt werden");
    }
}
