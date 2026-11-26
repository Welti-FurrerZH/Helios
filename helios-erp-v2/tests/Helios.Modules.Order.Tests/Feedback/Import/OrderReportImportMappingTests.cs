#if HELIOS_LEGACY_IMPORT
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Tests.Feedback.Import;

/// <summary>
/// Die reinen Abbildungen der Übernahme der Rückmeldung (Paket R5; Entwurf Rückmeldung, Abschnitt
/// 7): Zeilen der drei Exporte lesen, Status, Zeiten, Zeitraum, Rechnungsbezug, «der höchste
/// Schlüssel gilt» und die Zählung nicht übernommener Stunden. Braucht den Projektverweis auf
/// <c>tools/Helios.LegacyImport</c> und das Symbol <c>HELIOS_LEGACY_IMPORT</c> in der Projektdatei
/// (wie bei Offerte, Dossier und Disposition).
/// </summary>
public sealed class OrderReportImportMappingTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void Eine_Rueckmeldung_wird_aus_dem_Export_gelesen()
    {
        var row = LegacyOrderTaskReportRow.Parse(Json("""
            {
              "intPostOrderTaskID": 4711, "intOrderTaskID": 100, "intOrderID": 12, "intTaskOrderID": 12,
              "IsOrderDeleted": 0, "IsTaskDeleted": 1, "dtmTaskDateFrom": "2021-03-04 00:00:00", "intStatus": 35,
              "strDescription": "Umzug", "dtmDateFrom": "2021-03-04 00:00:00", "dtmDateTo": "1900-01-01 00:00:00",
              "dtmTimeFrom": "1900-01-01 07:30:00", "dtmTimeTo": "1900-01-01 16:45:00", "intCompanyID": 1, "dbStatus": "U",
              "intCreatedBy": 12, "strCreatedByName": "mst", "dtmCreatedDate": "2021-03-03 10:00:00",
              "intUpdatedBy": 17, "strUpdatedByName": "dora", "dtmUpdatedDate": "2021-03-05 08:00:00"
            }
            """));

        row.Id.Should().Be(4711);
        row.TaskId.Should().Be(100);
        row.OrderId.Should().Be(12);
        row.TaskOrderId.Should().Be(12);
        row.IsOrderDeleted.Should().BeFalse();
        row.IsTaskDeleted.Should().BeTrue();
        row.Status.Should().Be(35);
        row.Description.Should().Be("Umzug");
        row.DateFrom.Should().Be(new DateTime(2021, 3, 4));
        row.TimeFrom.Should().Be(new DateTime(1900, 1, 1, 7, 30, 0));
        row.CompanyId.Should().Be(1);
        row.IsDeleted.Should().BeFalse();
        row.Stamp.UpdatedBy.Should().Be("dora");
    }

    [Fact]
    public void Eine_Ist_Zeile_wird_aus_dem_Export_gelesen_Dezimalzahlen_kommen_als_Text()
    {
        var row = LegacyOrderTaskReportResourceRow.Parse(Json("""
            {
              "intPostTaskResourceID": 9001, "intPostOrderTaskID": 4711, "intOrderTaskID": 100,
              "IsReportDeleted": 0, "IsOrderDeleted": 0, "IsTaskDeleted": 0, "dtmTaskDateFrom": "2021-03-04 00:00:00",
              "intTaskResourceID": 900, "intInvoiceID": 999999, "intResourceType": 2, "intResourceID": 100007, "intFunctionID": 3,
              "dtmDateFrom": "2021-03-04 00:00:00", "dtmDateTo": "2021-03-04 00:00:00",
              "dtmTimeFrom": "1900-01-01 07:00:00", "dtmTimeTo": "1900-01-01 12:00:00",
              "decHoursWorked": "5.00", "decKm": "120.50", "decBreak": "0.50", "decExpenses": "12.50", "decAmount": null,
              "dtmAbacusTransferDate": "1900-01-01 00:00:00", "IsTransferred": 1, "intCompanyID": 1, "dbStatus": "D"
            }
            """));

        row.Id.Should().Be(9001);
        row.ReportId.Should().Be(4711);
        row.TaskId.Should().Be(100);
        row.AssignmentId.Should().Be(900);
        row.InvoiceId.Should().Be(999999);
        row.ResourceType.Should().Be(2);
        row.ResourceId.Should().Be(100007);
        row.FunctionId.Should().Be(3);
        row.HoursWorked.Should().Be(5m);
        row.Kilometres.Should().Be(120.5m);
        row.BreakHours.Should().Be(0.5m);
        row.Expenses.Should().Be(12.5m);
        row.Amount.Should().Be(0m);
        row.IsPayrollTransferred.Should().BeTrue();
        row.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public void Eine_Ist_Zeile_ohne_Rueckmeldung_hat_keine_Etappe()
    {
        var row = LegacyOrderTaskReportResourceRow.Parse(Json("""
            { "intPostTaskResourceID": 9002, "intPostOrderTaskID": 77, "intOrderTaskID": null, "IsReportDeleted": 0,
              "intResourceType": 1, "intResourceID": 5, "decHoursWorked": null, "decKm": null, "decBreak": null }
            """));

        row.TaskId.Should().Be(0);
        row.HoursWorked.Should().Be(0m);
        row.Kilometres.Should().Be(0m);
        row.BreakHours.Should().Be(0m);
    }

    [Fact]
    public void Eine_Amortisationszeile_wird_aus_dem_Export_gelesen()
    {
        var row = LegacyOrderPositionReportRow.Parse(Json("""
            { "intPostOrderDID": 31, "intOrderDID": 700, "intOrderID": 12, "intOrderTaskID": 100,
              "IsOrderDeleted": 0, "IsTaskDeleted": 0, "IsPositionDeleted": 1, "intItemID": 50,
              "decQtyPost": "3.00", "decPrice": "10.00", "decGrossAmount": "20.00", "intCompanyID": 1, "dbStatus": "I" }
            """));

        row.Id.Should().Be(31);
        row.PositionId.Should().Be(700);
        row.TaskId.Should().Be(100);
        row.IsPositionDeleted.Should().BeTrue();
        row.ItemId.Should().Be(50);
        row.AmortizedQuantity.Should().Be(3m);
        row.UnitPrice.Should().Be(10m);
        row.GrossAmount.Should().Be(20m);
    }

    [Theory]
    [InlineData(30, 30, true)]
    [InlineData(35, 35, true)]
    [InlineData(40, 40, true)]
    [InlineData(45, 45, true)]
    [InlineData(25, 30, false)]
    [InlineData(7, 30, false)]
    [InlineData(0, 30, false)]
    [InlineData(null, 30, false)]
    public void Der_Status_bleibt_oder_wird_als_unbekannt_zu_30(int? legacy, int expected, bool isKnown) =>
        OrderReportLegacyValues.Status(legacy).Should().Be((expected, isKnown));

    [Theory]
    [InlineData("automatisch rückgemeldet", false, true)]
    [InlineData("  Automatisch Rückgemeldet ", false, true)]
    [InlineData("automatisch rückgemeldet (ohne Auftrag)", false, true)]
    [InlineData("automatisch rückgemeldet", true, false)]
    [InlineData("Umzug Büro", false, false)]
    [InlineData("", false, false)]
    [InlineData(null, false, false)]
    public void Automatisch_ist_eine_Rueckmeldung_nur_mit_dem_Text_der_Rechnung_und_ohne_Ist_Zeile(string? description, bool hasRows, bool expected) =>
        OrderReportLegacyValues.IsAutomatic(description, hasRows).Should().Be(expected);

    [Fact]
    public void Zeiten_sind_der_Uhrzeitteil_beide_auf_Mitternacht_heisst_leer()
    {
        var day = new DateTime(1900, 1, 1);

        OrderReportLegacyValues.Times(day.AddHours(7.5), day.AddHours(16)).Should().Be(((TimeOnly?)new TimeOnly(7, 30), (TimeOnly?)new TimeOnly(16, 0)));
        OrderReportLegacyValues.Times(day, day).Should().Be(((TimeOnly?)null, (TimeOnly?)null));
        OrderReportLegacyValues.Times(null, null).Should().Be(((TimeOnly?)null, (TimeOnly?)null));
        OrderReportLegacyValues.Times(day, null).Should().Be(((TimeOnly?)null, (TimeOnly?)null));
        OrderReportLegacyValues.Times(day, day.AddHours(6)).Should().Be(((TimeOnly?)TimeOnly.MinValue, (TimeOnly?)new TimeOnly(6, 0)), "Beginn um Mitternacht");
        OrderReportLegacyValues.Times(day.AddHours(18), day).Should().Be(((TimeOnly?)new TimeOnly(18, 0), (TimeOnly?)TimeOnly.MinValue), "Ende um Mitternacht");
        OrderReportLegacyValues.Times(new DateTime(2021, 3, 4, 8, 15, 30), null).Should().Be(((TimeOnly?)new TimeOnly(8, 15, 30), (TimeOnly?)null));
    }

    [Fact]
    public void Zeitraum_der_Rueckmeldung_leeres_Datum_von_wird_das_Datum_der_Etappe_Datum_bis_bleibt()
    {
        var taskDate = new DateOnly(2021, 4, 1);

        OrderReportLegacyValues.ReportPeriod(new DateTime(2021, 3, 4), new DateTime(2021, 3, 5), taskDate)
            .Should().Be(new OrderReportPeriod(new DateOnly(2021, 3, 4), new DateOnly(2021, 3, 5), false, false));
        OrderReportLegacyValues.ReportPeriod(new DateTime(1900, 1, 1), null, taskDate)
            .Should().Be(new OrderReportPeriod(taskDate, null, true, false));

        // Die Rechnung überschreibt «Datum von» mit ihrem Leistungsdatum: «Datum bis» darf davor liegen.
        OrderReportLegacyValues.ReportPeriod(new DateTime(2021, 3, 31), new DateTime(2021, 3, 5), taskDate)
            .Should().Be(new OrderReportPeriod(new DateOnly(2021, 3, 31), new DateOnly(2021, 3, 5), false, false));
    }

    [Fact]
    public void Zeitraum_der_Ist_Zeile_Datum_bis_nie_vor_Datum_von()
    {
        var taskDate = new DateOnly(2021, 4, 1);

        OrderReportLegacyValues.ResourcePeriod(new DateTime(2021, 3, 4), new DateTime(2021, 3, 6), taskDate)
            .Should().Be(new OrderReportPeriod(new DateOnly(2021, 3, 4), new DateOnly(2021, 3, 6), false, false));
        OrderReportLegacyValues.ResourcePeriod(new DateTime(2021, 3, 4), new DateTime(2021, 3, 1), taskDate)
            .Should().Be(new OrderReportPeriod(new DateOnly(2021, 3, 4), new DateOnly(2021, 3, 4), false, true));
        OrderReportLegacyValues.ResourcePeriod(new DateTime(2021, 3, 4), new DateTime(1900, 1, 1), taskDate)
            .Should().Be(new OrderReportPeriod(new DateOnly(2021, 3, 4), new DateOnly(2021, 3, 4), false, false));
        OrderReportLegacyValues.ResourcePeriod(null, null, taskDate)
            .Should().Be(new OrderReportPeriod(taskDate, taskDate, true, false));
    }

    [Fact]
    public void Eine_negative_Pause_wird_null_und_gemeldet()
    {
        OrderReportLegacyValues.Break(0.5m).Should().Be((0.5m, false));
        OrderReportLegacyValues.Break(0m).Should().Be((0m, false));
        OrderReportLegacyValues.Break(-1.25m).Should().Be((0m, true));
        OrderReportLegacyValues.Break(0.125m).Should().Be((0.13m, false));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(999999, 0)]
    [InlineData(4711, 4711)]
    public void Kein_Rechnungsbezug_bei_0_und_beim_Platzhalter_999999(int legacy, int expected) =>
        OrderReportLegacyValues.InvoiceKey(legacy).Should().Be(expected);

    [Fact]
    public void Der_Verweis_auf_die_Rechnung_wird_aus_dem_Export_der_Ist_Zeilen_gelesen()
    {
        var placeholder = OrderReportLinkImport.ParseResource(Json("""{ "intPostTaskResourceID": 1, "intInvoiceID": 999999, "intCompanyID": 1, "dbStatus": "U" }"""));
        var invoiced = OrderReportLinkImport.ParseResource(Json("""{ "intPostTaskResourceID": 2, "intInvoiceID": 4711, "intCompanyID": 1, "dbStatus": "D" }"""));

        placeholder.TargetId.Should().Be(0);
        invoiced.Should().Be(new LegacyOrderLinkRow(2, 1, true, 4711, 0));
    }

    [Fact]
    public void Die_Uebertragung_an_den_Lohn_ist_leer_beim_Leerwert_1900()
    {
        OrderReportLegacyValues.PayrollTransferredAt(null).Should().BeNull();
        OrderReportLegacyValues.PayrollTransferredAt(new DateTime(1900, 1, 1)).Should().BeNull();
        OrderReportLegacyValues.PayrollTransferredAt(new DateTime(2021, 6, 1, 10, 0, 0)).Should().Be(new DateTime(2021, 6, 1, 10, 0, 0));
    }

    [Fact]
    public void Der_Schluessel_der_Eindeutigkeit_unterscheidet_Art_und_Agentur()
    {
        var day = new DateOnly(2021, 3, 4);

        OrderReportLegacyValues.ResourceDay(100, 1, 5, day).Should().Be(new LegacyResourceDay(100, OrderResourceKinds.Employee, 5, day));
        OrderReportLegacyValues.ResourceDay(100, 2, 5, day).Should().Be(new LegacyResourceDay(100, OrderResourceKinds.Vehicle, 5, day), "berichtigt F-Rm-07: Fahrzeug 5 ist nicht Mitarbeiter 5");
        OrderReportLegacyValues.ResourceDay(100, 1, 100005, day).Should().Be(new LegacyResourceDay(100, OrderResourceKinds.AgencyEmployee, 5, day));
        OrderReportLegacyValues.ResourceDay(100, 2, 100005, day).Should().Be(new LegacyResourceDay(100, OrderResourceKinds.AgencyVehicle, 5, day));
        OrderReportLegacyValues.ResourceDay(100, 1, 0, day).Should().BeNull();
        OrderReportLegacyValues.ResourceDay(100, 1, 100000, day).Should().BeNull();
        OrderReportLegacyValues.ResourceDay(100, 3, 5, day).Should().BeNull();
    }

    [Fact]
    public void Der_Betrag_des_Altsystems_weicht_ab_wenn_er_nicht_Menge_mal_Preis_ist()
    {
        OrderReportLegacyValues.AmountDiffers(3m, 10m, 30m).Should().BeFalse();
        OrderReportLegacyValues.AmountDiffers(3m, 10m, 20m).Should().BeTrue("F-Rm-14: Menge geändert, Betrag stehen geblieben");
        OrderReportLegacyValues.AmountDiffers(1.5m, 3.33m, 5.00m).Should().BeFalse("kaufmännisch auf zwei Stellen: 4.995 → 5.00");
        OrderReportLegacyValues.AmountDiffers(0m, 10m, 0m).Should().BeFalse();
    }

    [Fact]
    public void Der_hoechste_Schluessel_gilt_gleich_in_welcher_Reihenfolge_und_wie_oft()
    {
        var ascending = new LegacyKeyWinners<int>();
        var descending = new LegacyKeyWinners<int>();
        var repeated = new LegacyKeyWinners<int>();
        var losersAscending = new List<int>();
        var losersDescending = new List<int>();
        (int Group, int Id)[] rows = [(100, 1), (100, 2), (101, 3), (100, 7), (102, 4), (101, 9)];

        foreach (var (group, id) in rows)
        {
            if (ascending.Offer(group, id) is { } loser)
            {
                losersAscending.Add(loser);
            }
        }

        foreach (var (group, id) in Enumerable.Reverse(rows))
        {
            if (descending.Offer(group, id) is { } loser)
            {
                losersDescending.Add(loser);
            }
        }

        foreach (var (group, id) in rows.Concat(rows))
        {
            repeated.Offer(group, id);
        }

        foreach (var winners in new[] { ascending, descending, repeated })
        {
            winners.Count.Should().Be(3);
            winners.WinnerOf(100).Should().Be(7);
            winners.WinnerOf(101).Should().Be(9);
            winners.WinnerOf(102).Should().Be(4);
            winners.WinnerOf(103).Should().BeNull();
            winners.IsSuperseded(100, 1).Should().BeTrue();
            winners.IsSuperseded(100, 2).Should().BeTrue();
            winners.IsSuperseded(100, 7).Should().BeFalse();
            winners.IsSuperseded(102, 4).Should().BeFalse();
            winners.IsSuperseded(103, 5).Should().BeFalse("ohne angemeldete Zeile verdrängt niemand");
        }

        // Jede unterlegene Zeile wird genau einmal gemeldet.
        losersAscending.Should().BeEquivalentTo([1, 2, 3]);
        losersDescending.Should().BeEquivalentTo([1, 2, 3]);
    }

    [Fact]
    public void Die_gleiche_Zeile_zweimal_angemeldet_verdraengt_sich_nicht()
    {
        var winners = new LegacyKeyWinners<LegacyResourceDay>();
        var key = new LegacyResourceDay(100, OrderResourceKinds.Employee, 5, new DateOnly(2021, 3, 4));

        winners.Offer(key, 10).Should().BeNull();
        winners.Offer(key, 10).Should().BeNull();
        winners.Offer(key with { ResourceKind = OrderResourceKinds.Vehicle }, 11).Should().BeNull("andere Art, andere Gruppe");
        winners.Offer(key, 12).Should().Be(10);
        winners.Offer(key, 11).Should().Be(11);
    }

    [Fact]
    public void Nicht_uebernommene_Stunden_werden_je_Grund_gezaehlt_und_mit_Schluessel_genannt()
    {
        var dropped = new OrderReportDroppedHours();
        dropped.Add("Ressource nicht zuordenbar", 13, 3m, 0m);
        dropped.Add("Etappe fehlt", 20, 7m, 0m);
        dropped.Add("Etappe fehlt", 24, 5m, 12.5m);

        dropped.RowsOf("Etappe fehlt").Should().Be(2);
        dropped.HoursOf("Etappe fehlt").Should().Be(12m);
        dropped.KilometresOf("Etappe fehlt").Should().Be(12.5m);
        dropped.RowsOf("unbekannt").Should().Be(0);
        dropped.TotalHours.Should().Be(15m);

        var issues = dropped.ToIssues("intPostTaskResourceID").ToList();
        issues.Should().HaveCount(2);
        issues[0].Should().Be("1 Ist-Zeilen nicht übernommen (Ressource nicht zuordenbar): zusammen 3.00 Stunden und 0.00 km (intPostTaskResourceID: 13: 3.00 h / 0.00 km).");
        issues[1].Should().Be("2 Ist-Zeilen nicht übernommen (Etappe fehlt): zusammen 12.00 Stunden und 12.50 km (intPostTaskResourceID: 20: 7.00 h / 0.00 km, 24: 5.00 h / 12.50 km).");
    }

    [Fact]
    public void Bei_vielen_Zeilen_nennt_der_Bericht_die_ersten_und_zaehlt_den_Rest()
    {
        var dropped = new OrderReportDroppedHours();
        for (var id = 1; id <= OrderReportDroppedHours.MaxRowsPerReason + 25; id++)
        {
            dropped.Add("Grund", id, 1m, 0m);
        }

        var issue = dropped.ToIssues("intPostTaskResourceID").Single();

        dropped.HoursOf("Grund").Should().Be(OrderReportDroppedHours.MaxRowsPerReason + 25);
        issue.Should().StartWith("225 Ist-Zeilen nicht übernommen (Grund): zusammen 225.00 Stunden");
        issue.Should().Contain(" … und 25 weitere");
        issue.Should().NotContain("201: 1.00 h");
    }

    [Fact]
    public void Der_Bericht_haelt_je_Tabelle_fest_was_sie_beigetragen_hat()
    {
        var report = new OrderImportReport { Command = "order-task-reports" };
        report.SourceRows = 9;
        report.Imported = 3;
        report.SkippedDeleted = 3;
        var before = OrderReportCounters.Of(report);

        report.SourceRows += 15;
        report.Imported += 6;
        report.Failed += 2;
        before.WriteDifference(report, "tblPostOrderTaskResource");

        report.Counts.Should().BeEquivalentTo(new Dictionary<string, int>
        {
            ["tblPostOrderTaskResource: Quellzeilen"] = 15,
            ["tblPostOrderTaskResource: übernommen"] = 6,
            ["tblPostOrderTaskResource: fehlgeschlagen"] = 2,
        });
    }

    [Fact]
    public void Die_Befehle_heissen_wie_im_Entwurf_und_lesen_die_drei_Exporte()
    {
        OrderTaskReportImport.Command.Should().Be("order-task-reports");
        OrderTaskReportImport.ReportFileName.Should().Be("tblPostOrderTask.json");
        OrderTaskReportImport.ResourceFileName.Should().Be("tblPostOrderTaskResource.json");
        OrderTaskReportImport.ExtraFileName.Should().Be("tblPostOrderTaskExtra.json");
        OrderPositionReportImport.Command.Should().Be("order-position-reports");
        OrderPositionReportImport.SourceFileName.Should().Be("tblPostOrderDetail.json");
        OrderReportLinkImport.Command.Should().Be("order-report-links");
    }
}
#endif
