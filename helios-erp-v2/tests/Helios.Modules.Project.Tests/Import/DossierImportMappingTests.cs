// Prüft die reinen Abbildungen des Werkzeugs (tools/Helios.LegacyImport, DossierLegacyMapping,
// DossierNumberBook, Zeilen der Exporte, DossierStepFiles). Das Testprojekt kennt das Werkzeug noch
// nicht; die Tests laufen, sobald die Projektdatei den Verweis und das Symbol HELIOS_LEGACY_IMPORT trägt
// (wie tests/Helios.Modules.Quotation.Tests):
//   <ProjectReference Include="..\..\tools\Helios.LegacyImport\Helios.LegacyImport.csproj" />
//   <DefineConstants>$(DefineConstants);HELIOS_LEGACY_IMPORT</DefineConstants>
#if HELIOS_LEGACY_IMPORT
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;

namespace Helios.Modules.Project.Tests.Import;

/// <summary>Reine Abbildungen und Entscheide der Übernahme des Dossiers (Entwurf Dossier 7).</summary>
public sealed class DossierImportMappingTests
{
    private static readonly Guid DossierA = Guid.Parse("0193a5c0-0000-7000-8000-00000000a001");
    private static readonly Guid DossierB = Guid.Parse("0193a5c0-0000-7000-8000-00000000a002");
    private static readonly Guid LinkA = Guid.Parse("0193a5c0-0000-7000-8000-00000000b001");
    private static readonly Guid LinkB = Guid.Parse("0193a5c0-0000-7000-8000-00000000b002");
    private static readonly Guid ChecklistA = Guid.Parse("0193a5c0-0000-7000-8000-00000000c001");
    private static readonly Guid ChecklistB = Guid.Parse("0193a5c0-0000-7000-8000-00000000c002");
    private static readonly Guid OrderX = Guid.Parse("0193a5c0-0000-7000-8000-00000000e001");

    [Theory]
    [InlineData(null, null)]
    [InlineData(0L, null)]
    [InlineData(-5L, null)]
    [InlineData(2_261_104_003L, 2_261_104_003L)]
    public void Dossiernummer_0_und_leer_ergeben_keine_Nummer(long? legacy, long? expected)
    {
        DossierLegacyMapping.Number(legacy).Should().Be(expected);
    }

    [Fact]
    public void Erstellungsdatum_aus_dtmDateFrom_sonst_Erfassungsdatum_sonst_Ersatz()
    {
        var fallback = new DateOnly(2026, 11, 25);

        DossierLegacyMapping.CreatedOn(new DateTime(2015, 3, 4, 10, 0, 0), new DateTime(2015, 3, 1), fallback)
            .Should().Be((new DateOnly(2015, 3, 4), false));
        DossierLegacyMapping.CreatedOn(new DateTime(1900, 1, 1), new DateTime(2015, 3, 1, 8, 0, 0), fallback)
            .Should().Be((new DateOnly(2015, 3, 1), true));
        DossierLegacyMapping.CreatedOn(null, null, fallback).Should().Be((fallback, true));
        DossierLegacyMapping.Date(new DateTime(1900, 1, 1)).Should().BeNull();
    }

    [Theory]
    [InlineData(15, DossierDetailKind.Order)]
    [InlineData(10, DossierDetailKind.Quotation)]
    [InlineData(0, DossierDetailKind.Other)]
    [InlineData(35, DossierDetailKind.Other)]
    public void Art_der_Verknuepfung_nach_intContextType(int contextType, DossierDetailKind expected)
    {
        DossierLegacyMapping.KindOf(contextType).Should().Be(expected);
    }

    [Fact]
    public void Abschlussart_ausser_3_bei_gesetztem_Abschlussdatum_ist_auffaellig_F03()
    {
        var date = new DateOnly(2019, 6, 30);

        DossierLegacyMapping.IsClosingTypeUnexpected(null, 1).Should().BeFalse();
        DossierLegacyMapping.IsClosingTypeUnexpected(date, 3).Should().BeFalse();
        DossierLegacyMapping.IsClosingTypeUnexpected(date, null).Should().BeTrue();
        DossierLegacyMapping.IsClosingTypeUnexpected(date, 0).Should().BeTrue();
    }

    [Fact]
    public void Gekennzeichnet_nur_bei_erledigt_oder_nicht_benoetigt_aus_Aenderer_sonst_Erfasser()
    {
        // Sommerzeit: 10:00 in Zürich ist 08:00 UTC.
        var stamp = new LegacyStamp(new DateTime(2015, 7, 1, 9, 0, 0), "erfasser", new DateTime(2015, 7, 1, 10, 0, 0), "aenderer");
        var onlyCreated = stamp with { UpdatedAt = null, UpdatedBy = "altsystem:" };

        DossierLegacyMapping.StepMark(false, false, stamp).Should().Be(((DateTimeOffset?)null, (string?)null));
        DossierLegacyMapping.StepMark(true, false, stamp)
            .Should().Be(((DateTimeOffset?)new DateTimeOffset(2015, 7, 1, 8, 0, 0, TimeSpan.Zero), (string?)"aenderer"));
        DossierLegacyMapping.StepMark(false, true, onlyCreated)
            .Should().Be(((DateTimeOffset?)new DateTimeOffset(2015, 7, 1, 7, 0, 0, TimeSpan.Zero), (string?)"erfasser"));
        DossierLegacyMapping.StepMark(true, false, stamp with { UpdatedBy = "altsystem:" }).By.Should().BeNull();
        DossierLegacyMapping.StepMark(true, false, stamp with { UpdatedBy = "altsystem:17" }).By.Should().Be("altsystem:17");
        DossierLegacyMapping.StepMark(true, true, new LegacyStamp(null, "altsystem:", null, "altsystem:")).Should().Be(((DateTimeOffset?)null, (string?)null));
    }

    [Fact]
    public void Gekennzeichnet_von_wird_zum_Anmeldenamen_des_uebernommenen_Benutzers()
    {
        var userNames = new Dictionary<int, string> { [17] = " mkonrad " };
        var stamp = new LegacyStamp(new DateTime(2015, 1, 5, 9, 0, 0), "altsystem:18", new DateTime(2015, 1, 6, 9, 0, 0), "altsystem:17");

        DossierLegacyMapping.StepMark(true, false, stamp, userNames).By.Should().Be("mkonrad");
        DossierLegacyMapping.StepMark(true, false, stamp with { UpdatedAt = null }, userNames).By.Should().Be("altsystem:18", "nicht übernommene Benutzer bleiben als alte Nummer");
        DossierLegacyMapping.StepMark(true, false, stamp with { UpdatedBy = "altsystem:chef" }, userNames).By.Should().Be("chef");
        DossierLegacyMapping.StepMark(true, false, stamp with { UpdatedBy = "chef" }, userNames).By.Should().Be("chef");
    }

    [Fact]
    public void Aenderer_der_Pruefangaben_traegt_immer_den_Vorsatz_des_Altsystems()
    {
        var withName = new LegacyStamp(new DateTime(2015, 1, 5), "mkonrad", new DateTime(2015, 1, 6), "chef");
        var withNumber = withName with { UpdatedBy = "altsystem:17" };

        DossierLegacyMapping.ImportStamp(withName).Should().Be(withName with { UpdatedBy = "altsystem:chef" });
        DossierLegacyMapping.ImportStamp(withNumber).Should().Be(withNumber);
        DossierLegacyMapping.ImportStamp(withName).CreatedBy.Should().Be("mkonrad", "der Erfasser bleibt lesbar");
    }

    [Fact]
    public void Ebene_Schritt_des_Dossiers_nach_intProjectID()
    {
        var level = Resolve(projectId: 100, projectDetailId: 0);

        level.Kind.Should().Be(DossierStepLevelKind.Dossier);
        level.DossierId.Should().Be(DossierA);
        level.LinkId.Should().BeNull();
        level.ChecklistId.Should().Be(ChecklistA);
        level.CanImport.Should().BeTrue();
    }

    [Fact]
    public void Ebene_Schritt_eines_Auftrags_liegt_im_Dossier_der_Verknuepfung()
    {
        var level = Resolve(projectId: 100, projectDetailId: 501);
        var mismatch = Resolve(projectId: 100, projectDetailId: 502);

        level.Kind.Should().Be(DossierStepLevelKind.Order);
        level.DossierId.Should().Be(DossierA);
        level.LinkId.Should().Be(LinkA);
        level.ChecklistId.Should().Be(ChecklistB);
        level.IsProjectMismatch.Should().BeFalse();
        mismatch.Kind.Should().Be(DossierStepLevelKind.Order);
        mismatch.DossierId.Should().Be(DossierB, "massgebend ist die Verknüpfung, nicht intProjectID");
        mismatch.IsProjectMismatch.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, 0, DossierStepLevelKind.DossierMissing)]
    [InlineData(999, 0, DossierStepLevelKind.DossierMissing)]
    [InlineData(300, 0, DossierStepLevelKind.DossierDeleted)]
    [InlineData(100, 999, DossierStepLevelKind.LinkMissing)]
    [InlineData(100, 503, DossierStepLevelKind.LinkDeleted)]
    [InlineData(300, 504, DossierStepLevelKind.DossierDeleted)]
    public void Ebene_verwaister_Schritte(int projectId, int projectDetailId, DossierStepLevelKind expected)
    {
        var level = Resolve(projectId, projectDetailId);

        level.Kind.Should().Be(expected);
        level.CanImport.Should().BeFalse();
    }

    [Fact]
    public void Schluessel_je_Punkt_und_Ebene_wie_die_eindeutigen_Indizes()
    {
        var point = Guid.NewGuid();

        DossierStepKey.Of(DossierA, null, point).Should().Be(DossierStepKey.Of(DossierA, null, point));
        DossierStepKey.Of(DossierA, null, point).Should().NotBe(DossierStepKey.Of(DossierB, null, point));
        DossierStepKey.Of(DossierA, LinkA, point).Should().Be(DossierStepKey.Of(DossierB, LinkA, point), "beim Auftrag zählt nur die Verknüpfung");
        DossierStepKey.Of(DossierA, LinkA, point).Should().NotBe(DossierStepKey.Of(DossierA, null, point));
    }

    [Fact]
    public void Verknuepfung_erhaelt_den_lebenden_Auftrag_ausser_er_ist_schon_verknuepft()
    {
        var order = new DossierOrderTarget(OrderX, false, DossierA);

        DossierLegacyMapping.DecideOrderLink(order, LegacyRecordState.Active, false).Should().Be(DossierOrderLinkAction.Link);
        DossierLegacyMapping.DecideOrderLink(order, LegacyRecordState.Unknown, true).Should().Be(DossierOrderLinkAction.DeleteDuplicate);
        DossierLegacyMapping.DecideOrderLink(order with { IsDeleted = true }, LegacyRecordState.Active, false)
            .Should().Be(DossierOrderLinkAction.DeleteOrderDeleted);
    }

    [Theory]
    [InlineData(LegacyRecordState.Deleted, DossierOrderLinkAction.DeleteOrderMissing)]
    [InlineData(LegacyRecordState.Absent, DossierOrderLinkAction.DeleteOrderMissing)]
    [InlineData(LegacyRecordState.Active, DossierOrderLinkAction.KeepOpen)]
    [InlineData(LegacyRecordState.OtherCompany, DossierOrderLinkAction.KeepOpen)]
    [InlineData(LegacyRecordState.Unknown, DossierOrderLinkAction.KeepOpen)]
    public void Ohne_uebernommenen_Auftrag_wird_nur_bei_sicherem_Befund_geloescht_F04(LegacyRecordState state, DossierOrderLinkAction expected)
    {
        DossierLegacyMapping.DecideOrderLink(null, state, false).Should().Be(expected);
    }

    [Fact]
    public void Von_mehreren_Verknuepfungen_eines_Auftrags_gewinnt_die_im_Dossier_des_Auftrags()
    {
        var first = new DossierLinkCandidate(LinkA, 10, DossierA);
        var second = new DossierLinkCandidate(LinkB, 20, DossierB);

        DossierLegacyMapping.ChooseLink([first, second], DossierB).Should().Be(second);
        DossierLegacyMapping.ChooseLink([second, first], null).Should().Be(first);
        DossierLegacyMapping.ChooseLink([second, first], Guid.NewGuid()).Should().Be(first);
        var none = () => DossierLegacyMapping.ChooseLink([], DossierA);
        none.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(true, LegacyRecordState.Unknown, DossierQuotationLinkAction.Link)]
    [InlineData(false, LegacyRecordState.Active, DossierQuotationLinkAction.KeepOpen)]
    [InlineData(false, LegacyRecordState.Unknown, DossierQuotationLinkAction.KeepOpen)]
    [InlineData(false, LegacyRecordState.Deleted, DossierQuotationLinkAction.LegacyDeleted)]
    [InlineData(false, LegacyRecordState.Absent, DossierQuotationLinkAction.LegacyMissing)]
    [InlineData(false, LegacyRecordState.OtherCompany, DossierQuotationLinkAction.LegacyMissing)]
    public void Offerte_des_Dossiers_nachtragen_oder_begruenden(bool imported, LegacyRecordState state, DossierQuotationLinkAction expected)
    {
        DossierLegacyMapping.DecideQuotationLink(imported, state).Should().Be(expected);
    }

    [Fact]
    public void Zustand_eines_alten_Schluessels_im_fremden_Export()
    {
        var rows = new Dictionary<int, LegacyKeyRow>
        {
            [1] = new(1, 1, false),
            [2] = new(2, 1, true),
            [3] = new(3, 2, false),
            [4] = new(4, 0, false),
        };

        DossierLegacyMapping.StateOf(null, 1, 1).Should().Be(LegacyRecordState.Unknown);
        DossierLegacyMapping.StateOf(rows, 1, 1).Should().Be(LegacyRecordState.Active);
        DossierLegacyMapping.StateOf(rows, 2, 1).Should().Be(LegacyRecordState.Deleted);
        DossierLegacyMapping.StateOf(rows, 3, 1).Should().Be(LegacyRecordState.OtherCompany);
        DossierLegacyMapping.StateOf(rows, 4, 1).Should().Be(LegacyRecordState.Active, "ohne Firma gehört die Zeile dazu");
        DossierLegacyMapping.StateOf(rows, 5, 1).Should().Be(LegacyRecordState.Absent);
    }

    [Fact]
    public void Doppelte_Nummer_behaelt_das_Dossier_mit_dem_kleinsten_Schluessel()
    {
        var book = new DossierNumberBook([]);
        book.NoteExport(30, 2_151_104_001);
        book.NoteExport(10, 2_151_104_001);
        book.NoteExport(20, 2_151_104_001);
        book.NoteExport(40, 2_151_104_002);

        book.UseOf(10, 2_151_104_001).Should().Be(DossierNumberUse.Regular);
        book.UseOf(20, 2_151_104_001).Should().Be(DossierNumberUse.Duplicate);
        book.UseOf(30, 2_151_104_001).Should().Be(DossierNumberUse.Duplicate);
        book.UseOf(40, 2_151_104_002).Should().Be(DossierNumberUse.Regular);
        book.Duplicates().Should().ContainSingle().Which.LegacyIds.Should().Equal(10, 20, 30);
    }

    [Fact]
    public void Im_neuen_System_belegte_Nummer_geht_vor()
    {
        var book = new DossierNumberBook([(2_151_104_001, null), (2_151_104_002, 50)]);
        book.NoteExport(10, 2_151_104_001);
        book.NoteExport(11, 2_151_104_002);
        book.NoteExport(50, 2_151_104_002);

        book.UseOf(10, 2_151_104_001).Should().Be(DossierNumberUse.TakenInNewSystem);
        book.UseOf(11, 2_151_104_002).Should().Be(DossierNumberUse.Duplicate, "Dossier 50 ist schon regulär übernommen");
        book.UseOf(50, 2_151_104_002).Should().Be(DossierNumberUse.Regular);
    }

    [Fact]
    public void Regulaer_vergebene_Nummer_gilt_fuer_die_folgenden_Zeilen()
    {
        var book = new DossierNumberBook([]);

        book.UseOf(10, 2_151_104_001).Should().Be(DossierNumberUse.Regular);
        book.UseRegular(10, 2_151_104_001);

        book.UseOf(11, 2_151_104_001).Should().Be(DossierNumberUse.Duplicate);
    }

    [Fact]
    public void Zeile_tblProject_mit_zehnstelliger_Nummer_als_Zahl_oder_Text()
    {
        var asNumber = LegacyDossierRow.Parse(Json("""
            {"intProjectID": 815, "intrProjectNo": 2261104003, "intQuotationID": 4711, "intChecklistID": null,
             "intCustomerID": 12, "strProjectName": "Umzug", "dtmDateFrom": "2015-03-04 10:00:00",
             "dtmDateTo": "2015-03-14 00:00:00", "dtmFirstWorkingDate": "1900-01-01 00:00:00",
             "intProjectUserID": 7, "intExternalUserID": 0, "intAccountManagerUserID": null,
             "intOrderStatus": 10, "IsActive": null, "IsTransfered": 1, "intClosingType": 3, "IsWMS": 0,
             "intCompDepID": 3, "intCompDepBraID": 9, "intCompanyID": 1, "dbStatus": "U",
             "strCreatedByName": "mkonrad", "dtmCreatedDate": "2015-03-04 10:00:00.123",
             "strUpdatedByName": "chef", "dtmUpdatedDate": "2015-04-01 08:00:00"}
            """));
        var asText = LegacyDossierRow.Parse(Json("""{"intProjectID": "816", "intrProjectNo": "2261104004", "dbStatus": "D"}"""));

        asNumber.Id.Should().Be(815);
        asNumber.Number.Should().Be(2_261_104_003);
        asNumber.QuotationId.Should().Be(4711);
        asNumber.ChecklistId.Should().Be(0);
        asNumber.ConsultantUserId.Should().Be(0);
        asNumber.SalesUserId.Should().Be(0);
        asNumber.IsActive.Should().BeFalse("leer gilt wie im Original als nicht aktiv");
        asNumber.IsTransferred.Should().BeTrue();
        asNumber.ClosingType.Should().Be(3);
        DossierLegacyMapping.Date(asNumber.ClosingDate).Should().BeNull();
        asNumber.IsDeleted.Should().BeFalse();
        asNumber.Stamp.CreatedBy.Should().Be("mkonrad");
        asNumber.Stamp.UpdatedBy.Should().Be("altsystem:chef");
        asText.Id.Should().Be(816);
        asText.Number.Should().Be(2_261_104_004);
        asText.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public void Zeilen_tblProjectDetail_tblProjectDetailStep_und_fremde_Schluessel()
    {
        var detail = LegacyDossierDetailRow.Parse(Json("""
            {"intProjectDID": 501, "intProjectID": 100, "intChecklistID": 6, "intContextType": 15, "intDataID": 15000123, "intCompanyID": 1, "dbStatus": null}
            """));
        var step = LegacyDossierStepRow.Parse(Json("""
            {"intProjectStepID": 9001, "intProjectID": 100, "intProjectDID": 501, "intChecklistDID": 44, "IsDone": 1, "IsNotNeeded": 0, "intCompanyID": 1, "dbStatus": "U", "intUpdatedBy": 17}
            """));
        var order = LegacyKeyRow.ParseOrder(Json("""{"intOrderID": 15000123, "intCompanyID": 2, "dbStatus": "D", "strText1": "x"}"""));
        var quotation = LegacyKeyRow.ParseQuotation(Json("""{"intQuotationID": 4711, "intCompanyID": null, "dbStatus": "U"}"""));

        detail.ContextType.Should().Be(15);
        detail.DataId.Should().Be(15_000_123);
        detail.ChecklistId.Should().Be(6);
        detail.IsDeleted.Should().BeFalse();
        step.ProjectDetailId.Should().Be(501);
        step.ChecklistStepId.Should().Be(44);
        step.IsDone.Should().BeTrue();
        step.IsNotNeeded.Should().BeFalse();
        step.Stamp.UpdatedBy.Should().Be("altsystem:17");
        order.Should().Be(new LegacyKeyRow(15_000_123, 2, true));
        quotation.Should().Be(new LegacyKeyRow(4711, 0, false));
    }

    [Fact]
    public void Nummer_die_keine_ganze_Zahl_ist_bricht_die_Zeile_ab()
    {
        var parse = () => LegacyDossierRow.Parse(Json("""{"intProjectID": 1, "intrProjectNo": "22611x"}"""));

        parse.Should().Throw<FormatException>();
    }

    [Fact]
    public void Export_der_Schritte_als_ganze_Datei_oder_in_Scheiben()
    {
        var directory = Directory.CreateTempSubdirectory("d7-steps-");
        try
        {
            var whole = Path.Combine(directory.FullName, "tblProjectDetailStep.json");
            var missing = () => DossierStepFiles.Find(directory.FullName, "tblProjectDetailStep.json");
            missing.Should().Throw<InvalidDataException>();

            File.WriteAllText(whole, "[]");
            DossierStepFiles.Find(directory.FullName, "tblProjectDetailStep.json").Should().Equal(whole);

            File.Delete(whole);
            foreach (var number in new[] { 10, 2, 1 })
            {
                File.WriteAllText(Path.Combine(directory.FullName, $"tblProjectDetailStep.{number}.json"), "[]");
            }

            File.WriteAllText(Path.Combine(directory.FullName, "tblProjectDetailStep.alt.json"), "[]");
            DossierStepFiles.Find(directory.FullName, "tblProjectDetailStep.json")
                .Select(path => Path.GetFileName(path))
                .Should().Equal("tblProjectDetailStep.1.json", "tblProjectDetailStep.2.json", "tblProjectDetailStep.10.json");

            File.WriteAllText(whole, "[]");
            var both = () => DossierStepFiles.Find(directory.FullName, "tblProjectDetailStep.json");
            both.Should().Throw<InvalidDataException>();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static DossierStepLevel Resolve(int projectId, int projectDetailId)
    {
        var dossierA = new DossierTarget(DossierA, 100, false, ChecklistA);
        var dossierB = new DossierTarget(DossierB, 200, false, null);
        var deleted = new DossierTarget(Guid.Parse("0193a5c0-0000-7000-8000-00000000a003"), 300, true, null);
        var byLegacyId = new Dictionary<int, DossierTarget> { [100] = dossierA, [200] = dossierB, [300] = deleted };
        var byId = byLegacyId.Values.ToDictionary(dossier => dossier.Id);
        var links = new Dictionary<int, DossierLinkTarget>
        {
            [501] = new(LinkA, DossierA, ChecklistB, false),
            [502] = new(LinkB, DossierB, null, false),
            [503] = new(Guid.NewGuid(), DossierA, null, true),
            [504] = new(Guid.NewGuid(), deleted.Id, null, false),
        };

        return DossierLegacyMapping.ResolveStepLevel(projectId, projectDetailId, byLegacyId, byId, links);
    }

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
}
#endif
