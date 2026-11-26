#if HELIOS_LEGACY_IMPORT
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Disposition.Domain.AgencyOrders;
using Helios.Modules.Disposition.Domain.Rules;

namespace Helios.Modules.Disposition.Tests.AgencyOrders.Import;

/// <summary>
/// Die reinen Abbildungen der Übernahme «agency-orders» (Entwurf Disposition, Abschnitt 7): Zeilen
/// lesen, Status, Versandvermerk, Versandzeitpunkt, doppelte Bestellungen und doppelte Arbeitspapiere.
/// Braucht den Projektverweis auf <c>tools/Helios.LegacyImport</c> und das Symbol
/// <c>HELIOS_LEGACY_IMPORT</c> in der Projektdatei (wie bei Offerte und Dossier).
/// </summary>
public sealed class AgencyOrderImportMappingTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static LegacyAgencyOrderRow Row(int id, int agency = 5, int department = 4, string date = "2021-03-04T00:00:00", string? updated = null, bool deleted = false) =>
        new()
        {
            Id = id,
            AgencyId = agency,
            DepartmentId = department,
            Date = DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture),
            IsDeleted = deleted,
            Stamp = new LegacyStamp(
                new DateTime(2021, 3, 1),
                "altsystem:1",
                updated is null ? null : DateTime.Parse(updated, System.Globalization.CultureInfo.InvariantCulture),
                "altsystem:1"),
        };

    [Fact]
    public void Eine_Bestellung_wird_aus_dem_Export_gelesen()
    {
        var row = LegacyAgencyOrderRow.Parse(Json("""
            {
              "intOrderTaskResourceGroupID": 4711, "intTempResourceGroupID": 5, "intStatus": 54,
              "dtmDateFrom": "2021-03-04T00:00:00", "strDateSend": "Versendet am\r\n04.03.2021  15:30",
              "strRemarks": "Bitte anrufen", "intCompDepID": 4, "intCompanyID": 1, "dbStatus": "U",
              "intCreatedBy": 12, "strCreatedByName": "mst", "dtmCreatedDate": "2021-03-03T10:00:00",
              "intUpdatedBy": 17, "strUpdatedByName": "dora", "dtmUpdatedDate": "2021-03-04T15:30:10"
            }
            """));

        row.Id.Should().Be(4711);
        row.AgencyId.Should().Be(5);
        row.DepartmentId.Should().Be(4);
        row.Status.Should().Be(54);
        row.Date.Should().Be(new DateTime(2021, 3, 4));
        row.SendNote.Should().StartWith("Versendet am");
        row.Remarks.Should().Be("Bitte anrufen");
        row.UpdatedByUserId.Should().Be(17);
        row.CompanyId.Should().Be(1);
        row.IsDeleted.Should().BeFalse();
        row.Stamp.UpdatedBy.Should().Be("dora");
    }

    [Fact]
    public void Leere_Verweise_und_ein_leerer_Status_bleiben_erkennbar()
    {
        var row = LegacyAgencyOrderRow.Parse(Json("""
            { "intOrderTaskResourceGroupID": 1, "intTempResourceGroupID": null, "intStatus": null,
              "dtmDateFrom": null, "strDateSend": null, "strRemarks": null, "intCompDepID": 0, "dbStatus": "D" }
            """));

        row.AgencyId.Should().Be(0);
        row.DepartmentId.Should().Be(0);
        row.Status.Should().BeNull();
        row.Date.Should().BeNull();
        row.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public void Ein_Arbeitspapier_wird_aus_dem_Export_gelesen()
    {
        var row = LegacyAgencyOrderPaperRow.Parse(Json("""
            { "intOrderTaskResourceGroupDocumentID": 9, "intOrderTaskResourceGroupID": 4711, "intOrderID": 100,
              "intOrderTaskID": 200, "strOrderNo": "300-00012-A1", "IsChecked": 1, "intCompanyID": 1, "dbStatus": "I" }
            """));

        row.Id.Should().Be(9);
        row.AgencyOrderId.Should().Be(4711);
        row.OrderId.Should().Be(100);
        row.TaskId.Should().Be(200);
        row.Label.Should().Be("300-00012-A1");
        row.IsIncluded.Should().BeTrue();
    }

    [Theory]
    [InlineData(null, AgencyOrderRules.Ready, true)]
    [InlineData(1, AgencyOrderRules.Ready, true)]
    [InlineData(9, AgencyOrderRules.Failed, true)]
    [InlineData(54, AgencyOrderRules.Sent, true)]
    [InlineData(0, AgencyOrderRules.Ready, false)]
    [InlineData(25, AgencyOrderRules.Ready, false)]
    public void Der_Status_bleibt_oder_wird_als_unbekannt_zu_bereit(int? legacy, int expected, bool isKnown) =>
        AgencyOrderLegacyValues.Status(legacy).Should().Be((expected, isKnown));

    [Fact]
    public void Der_Versandvermerk_bleibt_im_Wortlaut_mit_einheitlichen_Zeilenenden()
    {
        AgencyOrderLegacyValues.SendNote("Versendet am\r\n04.03.2021  15:30", out var shortened).Should().Be("Versendet am\n04.03.2021  15:30");
        shortened.Should().BeFalse();
        AgencyOrderLegacyValues.SendNote("noch nicht gesendet ", out _).Should().Be("noch nicht gesendet");
        AgencyOrderLegacyValues.SendNote(null, out _).Should().BeEmpty();
        AgencyOrderLegacyValues.SendNote("Fehler:\r\n" + new string('x', 5000), out var cut).Length.Should().Be(AgencyOrder.SendNoteMaxLength);
        cut.Should().BeTrue();
    }

    [Fact]
    public void Der_Versandzeitpunkt_wird_aus_dem_Vermerk_gelesen_in_Schweizer_Zeit()
    {
        AgencyOrderLegacyValues.SentAt("Versendet am\r\n04.03.2021  15:30").Should().Be(new DateTimeOffset(2021, 3, 4, 14, 30, 0, TimeSpan.Zero), "Winterzeit: UTC+1");
        AgencyOrderLegacyValues.SentAt("Versendet am 14.07.2022 08:05").Should().Be(new DateTimeOffset(2022, 7, 14, 6, 5, 0, TimeSpan.Zero), "Sommerzeit: UTC+2");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("noch nicht gesendet ")]
    [InlineData("Fehler:\r\nSMTP Error")]
    [InlineData("Versendet am 31.02.2021 10:00")]
    [InlineData("Versendet am 04.03.2021 25:00")]
    public void Ohne_lesbaren_Vermerk_gibt_es_keinen_Versandzeitpunkt(string? note) =>
        AgencyOrderLegacyValues.SentAt(note).Should().BeNull();

    [Fact]
    public void Bei_gleicher_Agentur_gleichem_Tag_und_Bereich_gilt_die_juengste_Zeile()
    {
        var rows = new[]
        {
            Row(10, updated: "2021-03-04T09:00:00"),
            Row(11, updated: "2021-03-04T15:00:00"),
            Row(12),                                               // nie geändert: zählt mit dem Erstelldatum
            Row(13, department: 58, updated: "2021-03-04T08:00:00"),   // anderer Bereich
            Row(14, date: "2021-03-05T00:00:00"),                  // anderer Tag
            Row(15, agency: 6),                                    // andere Agentur
            Row(16, updated: "2021-03-09T00:00:00", deleted: true),    // gelöscht: zählt nicht
        };

        var superseded = AgencyOrderLegacyValues.Superseded(rows);

        superseded.Should().BeEquivalentTo(new Dictionary<int, int> { [10] = 11, [12] = 11 });
    }

    [Fact]
    public void Bei_gleichem_Aenderungszeitpunkt_gilt_der_hoehere_Schluessel_und_Zeilen_ohne_Schluesselteile_zaehlen_nicht()
    {
        var rows = new[]
        {
            Row(20, updated: "2021-03-04T09:00:00"),
            Row(21, updated: "2021-03-04T09:00:00"),
            Row(22, agency: 0),
            Row(23, agency: 0),
            Row(24, date: "1900-01-01T00:00:00"),
            Row(25, date: "1900-01-01T00:00:00"),
        };

        AgencyOrderLegacyValues.Superseded(rows).Should().BeEquivalentTo(new Dictionary<int, int> { [20] = 21 });
    }

    [Fact]
    public void Je_Etappe_gilt_ein_Arbeitspapier_das_angekreuzte_zuerst()
    {
        var rows = new[]
        {
            new LegacyAgencyOrderPaperRow { Id = 1, TaskId = 200, IsIncluded = false },
            new LegacyAgencyOrderPaperRow { Id = 2, TaskId = 200, IsIncluded = true },
            new LegacyAgencyOrderPaperRow { Id = 3, TaskId = 201, IsIncluded = false },
            new LegacyAgencyOrderPaperRow { Id = 4, TaskId = 201, IsIncluded = false },
        };

        AgencyOrderLegacyValues.OnePerTask(rows).Select(row => row.Id).Should().Equal(2, 3);
    }

    [Fact]
    public void Der_Befehl_heisst_agency_orders_und_liest_die_beiden_Exporte()
    {
        AgencyOrderImport.Command.Should().Be("agency-orders");
        AgencyOrderImport.OrderFileName.Should().Be("tblOrderTaskResourceGroup.json");
        AgencyOrderImport.PaperFileName.Should().Be("tblOrderTaskResourceGroupDocument.json");
    }
}
#endif
