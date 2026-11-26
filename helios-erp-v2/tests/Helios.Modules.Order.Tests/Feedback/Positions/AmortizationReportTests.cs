using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Application.Feedback.Positions;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Extras;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Tests.Feedback.Positions;

/// <summary>
/// Druck «Amortisation Packmaterial» (Entwurf Rückmeldung 5.5; RF-11, RF-12) samt der Berichtigung
/// F-Rm-15: Der gewählte Bereich wirkt, und gedruckt wird nur, was gewählt ist.
/// </summary>
public sealed class AmortizationReportTests
{
    private static readonly DateOnly From = new(2000, 1, 1);
    private static readonly DateOnly To = new(2026, 12, 31);

    private readonly PositionReportWorld _world = new();

    private static BuildAmortizationReport Query(
        decimal percent = 75m,
        Guid? departmentId = null,
        Guid? dossierId = null,
        int? orderNumber = null,
        int? taskNumber = null,
        DateOnly? from = null,
        DateOnly? to = null) =>
        new(departmentId, from ?? From, to ?? To, dossierId, orderNumber, taskNumber, percent);

    private Task<Result<FeedbackPdf>> PrintAsync(BuildAmortizationReport query) => _world.PrintHandler().Handle(query, default);

    private PrintTable Table() => _world.Renderer.Last!.Blocks.OfType<PrintTable>().Should().ContainSingle().Subject;

    private IReadOnlyList<string> Labels(PrintRowStyle style) =>
        Table().Rows.Where(row => row.Style == style).Select(row => row.Cells[0]).ToList();

    private static string? RuleOf(IResultBase result) =>
        result.Errors.OfType<BusinessRuleError>().Select(error => error.Metadata.GetValueOrDefault(BusinessRuleError.RuleMetadataKey) as string).FirstOrDefault();

    /// <summary>Ein Dossier, zwei Etappen, Verkauf und Miete: Summen 3.53 + 10.25 + 20.00 und 7.00.</summary>
    private (OrderEntry Order, OrderTask First, OrderTask Second) Sample()
    {
        var order = _world.AddOrder(30_000_001, PositionReportWorld.Dossier);
        var first = _world.AddTask(order, 1, new DateOnly(2026, 12, 1), PositionReportWorld.SchedulingDepartment);
        var second = _world.AddTask(order, 2, new DateOnly(2026, 12, 2));
        _world.AddReport(first, null, PositionReportWorld.Item("Karton", 1), 1.5m, 2.35m);
        _world.AddReport(first, null, PositionReportWorld.Item("Band", 1), 2.5m, 4.10m);
        _world.AddReport(first, null, PositionReportWorld.Item("Kleiderbox", 3), 4m, 5m);
        _world.AddReport(second, null, PositionReportWorld.Item("Seidenpapier", 1), 2m, 3.5m);
        return (order, first, second);
    }

    // ---- RF-11: Aufbau und Summen ---------------------------------------------------------------

    [Fact]
    public async Task RF11_Der_Druck_gliedert_nach_Dossier_Auftrag_Etappe_und_Art_mit_Summe_und_Betrag_zum_Prozentsatz()
    {
        Sample();

        var result = await PrintAsync(Query(75m));

        result.IsSuccess.Should().BeTrue();
        var table = Table();
        table.Columns.Select(column => column.Header).Should().Equal("Artikel", "Menge Amort.", "Preis", "Betrag", "Betrag 75 %");
        table.Columns.Skip(1).Should().OnlyContain(column => column.Alignment == PrintAlignment.Right);
        table.Rows.Select(row => (row.Style, string.Join(" | ", row.Cells))).Should().Equal(
            (PrintRowStyle.GroupHeader, "Dossier 300.26.11.01234 · Muster AG"),
            (PrintRowStyle.GroupHeader, "Auftrag 300-00001"),
            (PrintRowStyle.GroupHeader, "300-00001-M1 · DISPO"),
            (PrintRowStyle.Normal, "Band | 2.5 | 4.10 | 10.25 | "),
            (PrintRowStyle.Normal, "Karton | 1.5 | 2.35 | 3.53 | "),
            (PrintRowStyle.Subtotal, "Summe Verkauf |  |  | 13.78 | 10.34"),
            (PrintRowStyle.Normal, "Kleiderbox | 4 | 5.00 | 20.00 | "),
            (PrintRowStyle.Subtotal, "Summe Miete |  |  | 20.00 | 15.00"),
            (PrintRowStyle.Subtotal, "Summe 300-00001-M1 |  |  | 33.78 | 25.34"),
            (PrintRowStyle.GroupHeader, "300-00001-M2"),
            (PrintRowStyle.Normal, "Seidenpapier | 2 | 3.50 | 7.00 | "),
            (PrintRowStyle.Subtotal, "Summe Verkauf |  |  | 7.00 | 5.25"),
            (PrintRowStyle.Subtotal, "Summe 300-00001-M2 |  |  | 7.00 | 5.25"),
            (PrintRowStyle.Subtotal, "Summe Auftrag 300-00001 |  |  | 40.78 | 30.59"),
            (PrintRowStyle.Subtotal, "Summe Dossier 300.26.11.01234 |  |  | 40.78 | 30.59"));
    }

    [Fact]
    public async Task RF11_Prozent_0_gilt_als_100()
    {
        Sample();

        (await PrintAsync(Query(0m))).IsSuccess.Should().BeTrue();

        Table().Columns[^1].Header.Should().Be("Betrag 100 %");
        Table().Rows[^1].Cells.Should().Equal("Summe Dossier 300.26.11.01234", string.Empty, string.Empty, "40.78", "40.78");
        _world.Renderer.Last!.Blocks.OfType<PrintKeyValues>().Single().Lines.Should().Contain(new PrintInfoLine("Prozentsatz", "100 %"));
    }

    [Fact]
    public async Task RF11_Mehrere_Dossiers_und_Auftraege_ohne_Dossier_erhalten_je_eine_Stufe_und_eine_Gesamtsumme()
    {
        Sample();
        var second = _world.AddOrder(30_000_005, PositionReportWorld.OtherDossier);
        _world.AddReport(_world.AddTask(second), null, PositionReportWorld.Item("Karton", 1), 10m, 1m);
        var loose = _world.AddOrder(30_000_009);
        _world.AddReport(_world.AddTask(loose), null, PositionReportWorld.Item("Karton", 1), 1m, 1m);
        _world.Dossiers.Dossiers[PositionReportWorld.OtherDossier] = PositionReportWorld.DossierOf(PositionReportWorld.OtherDossier, 4711, null);

        (await PrintAsync(Query(50m))).IsSuccess.Should().BeTrue();

        Labels(PrintRowStyle.GroupHeader).Where(label => label.StartsWith("Dossier", StringComparison.Ordinal) || label.StartsWith("Ohne", StringComparison.Ordinal))
            .Should().Equal("Dossier 300.26.11.01234 · Muster AG", "Dossier 4711", "Ohne Dossier");
        Labels(PrintRowStyle.Subtotal).Should().Contain(new[] { "Summe Dossier 4711", "Summe Ohne Dossier" });
        var total = Table().Rows.Should().ContainSingle(row => row.Style == PrintRowStyle.Total).Subject;
        total.Cells.Should().Equal("Gesamt", string.Empty, string.Empty, "51.78", "25.89");
    }

    [Fact]
    public async Task Der_Kopf_nennt_die_Auswahl_und_das_Druckdatum()
    {
        var (order, _, _) = Sample();

        (await PrintAsync(Query(62.5m, PositionReportWorld.Department, PositionReportWorld.Dossier, order.Number, 2))).IsSuccess.Should().BeTrue();

        var document = _world.Renderer.Last!;
        document.Title.Should().Be("Amortisation Packmaterial 300-00001-M2");
        document.Language.Should().Be("de");
        document.Blocks[0].Should().Be(new PrintHeading("Amortisation Packmaterial"));
        document.Blocks.OfType<PrintKeyValues>().Single().Lines.Should().Equal(
            new PrintInfoLine("Datum von – bis", "01.01.2000 – 31.12.2026"),
            new PrintInfoLine("Bereich", "UMZ"),
            new PrintInfoLine("Dossier", "300.26.11.01234"),
            new PrintInfoLine("Auftrag", "300-00001-M2"),
            new PrintInfoLine("Prozentsatz", "62.5 %"),
            new PrintInfoLine("Gedruckt am", "25.11.2026"));
        Table().Columns[^1].Header.Should().Be("Betrag 62.5 %");
    }

    [Fact]
    public async Task Ohne_Zeilen_entsteht_ein_Dokument_mit_Hinweis_statt_einer_Tabelle()
    {
        _world.AddTask(_world.AddOrder());

        var result = await PrintAsync(Query());

        result.IsSuccess.Should().BeTrue();
        _world.Renderer.Last!.Blocks.OfType<PrintTable>().Should().BeEmpty();
        _world.Renderer.Last.Blocks.Should().Contain(new PrintHeading("Keine Amortisationszeilen für diese Auswahl.", 3));
        _world.Renderer.Last.Blocks.OfType<PrintKeyValues>().Single().Lines.Should().Contain(new PrintInfoLine("Bereich", "alle"));
    }

    // ---- RF-12: Filter; F-Rm-15 ------------------------------------------------------------------

    [Fact]
    public async Task F_Rm_15_Der_gewaehlte_Bereich_wirkt()
    {
        var (order, _, _) = Sample();
        var other = _world.AddOrder(31_000_001, PositionReportWorld.Dossier, PositionReportWorld.OtherDepartment);
        _world.AddReport(_world.AddTask(other), null, PositionReportWorld.Item("Fremdkarton", 1), 9m, 9m);

        (await PrintAsync(Query(departmentId: PositionReportWorld.OtherDepartment))).IsSuccess.Should().BeTrue();

        _world.Reader.Filters.Should().ContainSingle().Which.DepartmentId.Should().Be(PositionReportWorld.OtherDepartment, "das Original verwarf den Bereich des Dialogs");
        Table().Rows.Where(row => row.Style == PrintRowStyle.Normal).Select(row => row.Cells[0]).Should().Equal("Fremdkarton");
        Labels(PrintRowStyle.GroupHeader).Should().NotContain("Auftrag " + OrderNumbering.Format(order.Number));
    }

    [Fact]
    public async Task RF12_Zeitraum_Dossier_Auftrag_und_Etappe_gehen_als_Filter_an_die_Lesesicht()
    {
        var (order, _, second) = Sample();

        (await PrintAsync(Query(75m, null, PositionReportWorld.Dossier, order.Number, 2, new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 31)))).IsSuccess.Should().BeTrue();

        _world.Reader.Filters.Should().ContainSingle().Which.Should().Be(new AmortizationFilter(
            null,
            new DateOnly(2026, 12, 2),
            new DateOnly(2026, 12, 31),
            PositionReportWorld.Dossier,
            order.Id.Value,
            second.Id.Value));
        Table().Rows.Where(row => row.Style == PrintRowStyle.Normal).Select(row => row.Cells[0]).Should().Equal("Seidenpapier");
    }

    [Fact]
    public async Task RF12_Das_Datum_von_der_Etappe_entscheidet()
    {
        Sample();

        (await PrintAsync(Query(from: new DateOnly(2026, 12, 2), to: new DateOnly(2026, 12, 2)))).IsSuccess.Should().BeTrue();

        Labels(PrintRowStyle.GroupHeader).Should().Contain("300-00001-M2").And.NotContain("300-00001-M1 · DISPO");
    }

    [Fact]
    public async Task RF12_Die_Etappennummer_wirkt_nur_zusammen_mit_der_Auftragsnummer_und_fehlende_Daten_gelten_wie_im_Original()
    {
        Sample();

        (await PrintAsync(new BuildAmortizationReport(null, default, default, null, null, 2, 75m))).IsSuccess.Should().BeTrue();

        _world.Reader.Filters.Should().ContainSingle().Which.Should().Be(
            new AmortizationFilter(null, new DateOnly(2000, 1, 1), new DateOnly(2050, 12, 31), null, null, null));
        Labels(PrintRowStyle.GroupHeader).Should().Contain(new[] { "300-00001-M1 · DISPO", "300-00001-M2" });
    }

    [Fact]
    public async Task Eine_unbekannte_Auftrags_oder_Etappennummer_druckt_nicht_alles_sondern_meldet_einen_Fehler()
    {
        var (order, _, _) = Sample();

        var unknownOrder = await PrintAsync(Query(orderNumber: 30_000_999));
        var unknownTask = await PrintAsync(Query(orderNumber: order.Number, taskNumber: 9));

        unknownOrder.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>().Which.EntityType.Should().Be("Auftrag");
        unknownTask.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>().Which.EntityType.Should().Be("Etappe");
        _world.Reader.Filters.Should().BeEmpty();
        _world.Renderer.Last.Should().BeNull("das Original liesse den Filter fallen und druckte über alle Aufträge");
    }

    [Fact]
    public async Task Hoechstens_5000_Zeilen_sonst_Bitte_eingrenzen()
    {
        var task = _world.AddTask(_world.AddOrder());
        var item = PositionReportWorld.Item("Karton", 1);
        for (var index = 0; index < BuildAmortizationReport.MaxLines + 1; index++)
        {
            _world.AddReport(task, null, item, 1m, 1m);
        }

        var result = await PrintAsync(Query());

        BuildAmortizationReport.MaxLines.Should().Be(5000);
        RuleOf(result).Should().Be(FeedbackErrors.TooManyPrintRowsRule);
        result.Errors[0].Message.Should().Contain("eingrenzen");
        _world.Reader.Takes.Should().Equal(BuildAmortizationReport.MaxLines + 1);
        _world.Renderer.Last.Should().BeNull();
    }

    [Fact]
    public async Task Auch_Titel_und_Summen_zaehlen_zu_den_5000_Tabellenzeilen_des_Drucks()
    {
        // 1'300 Etappen mit je einer Zeile: 1'300 Zeilen, aber über 5'000 Tabellenzeilen mit Titeln und Summen.
        var order = _world.AddOrder();
        var item = PositionReportWorld.Item("Karton", 1);
        for (var number = 1; number <= 1300; number++)
        {
            _world.AddReport(_world.AddTask(order, number), null, item, 1m, 1m);
        }

        var result = await PrintAsync(Query());

        RuleOf(result).Should().Be(FeedbackErrors.TooManyPrintRowsRule);
        _world.Renderer.Last.Should().BeNull();
    }

    // ---- Namen aus den anderen Modulen ----------------------------------------------------------

    [Fact]
    public async Task Dossiers_kommen_in_einem_Aufruf_Kunden_je_verschiedenem_Kunden_einmal()
    {
        Sample();
        var second = _world.AddOrder(30_000_005, PositionReportWorld.OtherDossier);
        _world.AddReport(_world.AddTask(second), null, PositionReportWorld.Item("Karton", 1), 1m, 1m);
        _world.Dossiers.Dossiers[PositionReportWorld.OtherDossier] = PositionReportWorld.DossierOf(PositionReportWorld.OtherDossier, 4711, PositionReportWorld.Customer);

        (await PrintAsync(Query())).IsSuccess.Should().BeTrue();

        _world.Dossiers.ManyCalls.Should().Be(1);
        _world.Customers.Calls.Should().Be(1);
        Labels(PrintRowStyle.GroupHeader).Should().Contain(new[] { "Dossier 300.26.11.01234 · Muster AG", "Dossier 4711 · Muster AG" });
    }

    [Fact]
    public async Task Ohne_angeschlossene_Module_entsteht_der_Druck_ohne_Namen()
    {
        Sample();
        _world.Dossiers.IsAvailable = false;
        _world.Customers.IsAvailable = false;
        _world.Departments.IsAvailable = false;

        (await PrintAsync(Query(departmentId: PositionReportWorld.Department))).IsSuccess.Should().BeTrue();

        Labels(PrintRowStyle.GroupHeader).Should().Equal("Dossier", "Auftrag 300-00001", "300-00001-M1", "300-00001-M2");
        _world.Dossiers.ManyCalls.Should().Be(0);
        _world.Customers.Calls.Should().Be(0);
        _world.Renderer.Last!.Blocks.OfType<PrintKeyValues>().Single().Lines.Should().Contain(new PrintInfoLine("Bereich", "gewählter Bereich"));
    }

    // ---- Drucklayout und PDF --------------------------------------------------------------------

    [Fact]
    public async Task Das_Drucklayout_ist_das_des_gewaehlten_Bereichs_sonst_des_Auftrags_sonst_der_Firma()
    {
        var (order, _, _) = Sample();

        await PrintAsync(Query(departmentId: PositionReportWorld.OtherDepartment, orderNumber: order.Number));
        await PrintAsync(Query(orderNumber: order.Number));
        await PrintAsync(Query());

        _world.Layouts.Departments.Should().Equal(PositionReportWorld.OtherDepartment, PositionReportWorld.Department, Guid.Empty);
        _world.Renderer.Last!.Letterhead.Should().BeSameAs(TestPrintLayoutSource.Letterhead);
        _world.Renderer.Last.Page.Should().Be(PrintPageSetup.A4Portrait);
    }

    [Fact]
    public async Task Ohne_Drucklayout_entsteht_das_PDF_ohne_Briefkopf()
    {
        Sample();
        _world.Layouts.IsAvailable = false;

        var result = await PrintAsync(Query());

        result.IsSuccess.Should().BeTrue();
        _world.Renderer.Last!.Letterhead.Should().BeNull();
    }

    [Fact]
    public async Task Das_Ergebnis_traegt_PDF_Seitenzahl_und_Dateinamen()
    {
        var (order, _, _) = Sample();

        var all = await PrintAsync(Query());
        var dossier = await PrintAsync(Query(dossierId: PositionReportWorld.Dossier));
        var task = await PrintAsync(Query(orderNumber: order.Number, taskNumber: 1));

        all.Value.Content.Should().Equal(0x25, 0x50, 0x44, 0x46);
        all.Value.PageCount.Should().Be(2);
        all.Value.FileName.Should().Be("Amortisation-Packmaterial-2000-01-01_2026-12-31.pdf");
        dossier.Value.FileName.Should().Be("Amortisation-Packmaterial-Dossier-300.26.11.01234.pdf");
        task.Value.FileName.Should().Be("Amortisation-Packmaterial-300-00001-M1.pdf");
    }

    [Fact]
    public async Task Laesst_sich_das_Dokument_nicht_darstellen_gibt_es_eine_Meldung_statt_einer_Ausnahme()
    {
        Sample();
        _world.Renderer.FailWith = "Die Schrift fehlt.";

        var result = await PrintAsync(Query());

        RuleOf(result).Should().Be("order.feedback.amortization_report_not_printable");
        result.Errors[0].Message.Should().Contain("Die Schrift fehlt.");
    }

    [Fact]
    public async Task Der_Druck_aendert_nichts()
    {
        Sample();

        await PrintAsync(Query());

        _world.Reports.Adds.Should().Be(0);
        _world.Reports.Updated.Should().BeEmpty();
        _world.Positions.Updated.Should().BeEmpty();
    }

    // ---- RF-48: Rechte; Eingaben ----------------------------------------------------------------

    [Fact]
    public async Task RF48_Drucken_verlangt_das_Leserecht_der_Rueckmeldung()
    {
        Sample();

        _world.User = PositionReportWorld.OrderOnly();
        var denied = await PrintAsync(Query());
        _world.User = PositionReportWorld.Reader_();
        var allowed = await PrintAsync(Query());

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        allowed.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("75", true)]
    [InlineData("62.5", true)]
    [InlineData("100", true)]
    [InlineData("100.01", false)]
    [InlineData("-1", false)]
    [InlineData("33.333", false)]
    public void Der_Prozentsatz_liegt_zwischen_0_und_100(string percent, bool valid)
    {
        var query = Query(decimal.Parse(percent, System.Globalization.CultureInfo.InvariantCulture));

        new BuildAmortizationReportValidator().Validate(query).IsValid.Should().Be(valid);
    }

    [Fact]
    public void Datum_bis_liegt_nicht_vor_Datum_von_und_die_Nummern_sind_positiv()
    {
        var validator = new BuildAmortizationReportValidator();

        validator.Validate(Query(from: new DateOnly(2026, 12, 2), to: new DateOnly(2026, 12, 1))).IsValid.Should().BeFalse();
        validator.Validate(Query(from: new DateOnly(2026, 12, 2), to: new DateOnly(2026, 12, 2))).IsValid.Should().BeTrue();
        validator.Validate(new BuildAmortizationReport(null, default, default, null, null, null, 75m)).IsValid.Should().BeTrue();
        validator.Validate(Query(orderNumber: 0)).IsValid.Should().BeFalse();
        validator.Validate(Query(orderNumber: 30_000_001, taskNumber: -1)).IsValid.Should().BeFalse();
    }

    // ---- Registrierung --------------------------------------------------------------------------

    [Fact]
    public void Die_Registrierung_traegt_Ersatz_Umsetzung_und_Vorgaben_ein_und_laesst_Vorhandenes_stehen()
    {
        var fresh = new ServiceCollection();
        fresh.AddOrderPositionReports();
        fresh.AddOrderPositionReports();

        var custom = new ServiceCollection();
        custom.AddScoped<IAmortizationPriceSource>(_ => _world.Prices);
        custom.AddSingleton(new AmortizationSettings(60m));
        custom.AddOrderPositionReports();

        fresh.Should().HaveCount(2);
        fresh.Single(descriptor => descriptor.ServiceType == typeof(IAmortizationPriceSource)).ImplementationType.Should().Be(typeof(UnavailableAmortizationPriceSource));
        fresh.Single(descriptor => descriptor.ServiceType == typeof(AmortizationSettings)).ImplementationInstance.Should().Be(new AmortizationSettings(75m));
        custom.Should().HaveCount(2);
        custom.Single(descriptor => descriptor.ServiceType == typeof(AmortizationSettings)).ImplementationInstance.Should().Be(new AmortizationSettings(60m));
    }

    [Fact]
    public async Task Die_Ersatz_Umsetzung_der_Preisfindung_ist_nicht_verfuegbar_und_liefert_nichts()
    {
        var source = new UnavailableAmortizationPriceSource();

        source.IsAvailable.Should().BeFalse();
        (await source.FindAsync([Guid.NewGuid()], new DateOnly(2026, 11, 26), default)).Should().BeEmpty();
        AmortizationPriceLimits.MaxItemsPerCall.Should().Be(200);
    }
}
