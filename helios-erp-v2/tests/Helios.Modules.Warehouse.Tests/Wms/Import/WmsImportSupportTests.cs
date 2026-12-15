#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using static Helios.Modules.Warehouse.Tests.Wms.Import.WmsImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Wms.Import;

/// <summary>
/// Die gemeinsamen Hilfen der WMS-Übernahme (Paket WU; Entwurf «WMS-Kern» 7, 8.8): Herkunft der Exporte,
/// Schalter, deterministische Ids und die reinen Regeln. Alle Werte sind frei erfunden.
/// </summary>
public sealed class WmsImportSupportTests : IDisposable
{
    private readonly WmsImportTestFiles _files = new();

    public void Dispose() => _files.Dispose();

    [Fact]
    public async Task Eine_leere_Hauptdatei_bricht_ab_weil_die_Abfrage_nur_gegen_ihre_Datenbank_Zeilen_liefert()
    {
        var path = _files.Write("WMS_tblItem.json", []);

        var act = () => WmsImportSource.RequireAsync(path, WmsImportSource.WmsDatabase, allowEmpty: false, CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidDataException>()).WithMessage("*WMS_tblItem.json ist leer*");
        (await WmsImportSource.RequireAsync(path, WmsImportSource.WmsDatabase, allowEmpty: true, CancellationToken.None)).Should().BeFalse();
    }

    [Fact]
    public async Task Ein_Export_aus_der_ERP_Datenbank_bricht_den_WMS_Befehl_ab()
    {
        var path = _files.Write("WMS_tblItem.json", [Row("intItemID", 1, source: WmsImportSource.ErpDatabase)]);

        var act = () => WmsImportSource.RequireAsync(path, WmsImportSource.WmsDatabase, allowEmpty: false, CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidDataException>()).WithMessage("WMS_tblItem.json stammt nicht aus der WMS-Datenbank*");
    }

    [Fact]
    public async Task Jede_Zeile_wird_geprueft_nicht_nur_die_erste()
    {
        var path = _files.Write("WMS_tblCompanyDepartment.json",
        [
            Row(WmsClientRow.IdColumn, 1),
            Row(WmsClientRow.IdColumn, 2, source: "XS_ANDERE"),
        ]);

        var act = () => WmsImportSource.ReadAllAsync(path, WmsClientRow.Parse, WmsImportSource.WmsDatabase, allowEmpty: false, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*stammt nicht aus der WMS-Datenbank*");
    }

    [Fact]
    public async Task Der_ERP_Export_der_Seriennummern_wird_gegen_die_ERP_Datenbank_geprueft()
    {
        var path = _files.Write("tblItemSerialNo.json", [Row(WmsSerialRow.IdColumn, 1, source: WmsImportSource.ErpDatabase)]);

        var rows = await WmsImportSource.ReadAllAsync(path, WmsSerialRow.Parse, WmsImportSource.ErpDatabase, allowEmpty: false, CancellationToken.None);

        rows.Should().ContainSingle();
        var act = () => WmsImportSource.RequireAsync(path, WmsImportSource.WmsDatabase, allowEmpty: false, CancellationToken.None);
        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*nicht aus der WMS-Datenbank*");
    }

    [Fact]
    public void Schalter_haben_die_Vorgaben_des_Entwurfs()
    {
        var options = WmsImportOptions.Parse(["wms-clients", "--dir", "x"]);

        options.Should().Be(new WmsImportOptions(301, 3, 2020, false, false));
    }

    [Fact]
    public void Schalter_werden_gelesen_und_ungueltige_abgelehnt()
    {
        WmsImportOptions.Parse(["--department-number", "302", "--branch-number", "4", "--from-year", "2018", "--create-missing", "--with-lines"])
            .Should().Be(new WmsImportOptions(302, 4, 2018, true, true));

        var act = () => WmsImportOptions.Parse(["--department-number", "abc"]);
        act.Should().Throw<ArgumentException>().WithMessage("*--department-number*");
        var missing = () => WmsImportOptions.Parse(["--from-year"]);
        missing.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Vorgaenge_sind_deterministisch_je_Scanner_Vorgang_und_ohne_Vorgang_je_Zeile()
    {
        var first = WmsImportIds.QueueBooking(Tenant, 77, 1);
        WmsImportIds.QueueBooking(Tenant, 77, 2).Should().Be(first, "dieselbe intQueueID ist derselbe Vorgang");
        WmsImportIds.QueueBooking(Tenant, 0, 1).Should().NotBe(WmsImportIds.QueueBooking(Tenant, 0, 2), "ohne Vorgang je Zeile");
        WmsImportIds.QueueBooking(Id(2), 77, 1).Should().NotBe(first, "je Mandant");
        WmsImportIds.SerialBooking(Tenant, DataOrigin.Wms, 77).Should().Be(first, "das Seriennummer-Journal zeigt auf denselben Vorgang");
        WmsImportIds.SerialBooking(Tenant, DataOrigin.Wms, 0).Should().BeNull();
        WmsImportIds.OrderRequest(Tenant, 5).Should().Be(WmsImportIds.OrderRequest(Tenant, 5));
    }

    [Theory]
    [InlineData(15, WmsProcessingState.Open)]
    [InlineData(0, WmsProcessingState.Open)]
    [InlineData(20, WmsProcessingState.Open)]
    [InlineData(21, WmsProcessingState.InProgress)]
    [InlineData(25, WmsProcessingState.Completed)]
    [InlineData(30, WmsProcessingState.Completed)]
    public void Stand_der_Kundenartikel_Zeile(int status, WmsProcessingState expected) =>
        WmsLegacyValues.ProcessingState(status).Should().Be(expected);

    [Fact]
    public void Umlagerung_mit_nur_einer_Seite_wird_Ausgang_oder_Eingang_mit_Text()
    {
        // Berichtigung A-WK-05: Das Original schreibt je Seite einer Umlagerung eine Zeile der Art 3; als Umbuchung
        // übernommen fehlte die andere Seite.
        WmsLegacyValues.JournalMovement(3, hasSource: true, hasTarget: false, "Kunde X")
            .Should().Be(new WmsJournalMovement(StockMovementKind.Outbound, "Umlagerung Ausgang: Kunde X"));
        WmsLegacyValues.JournalMovement(3, hasSource: false, hasTarget: true, null)
            .Should().Be(new WmsJournalMovement(StockMovementKind.Inbound, "Umlagerung Eingang"));
        WmsLegacyValues.JournalMovement(3, hasSource: true, hasTarget: true, " ")
            .Should().Be(new WmsJournalMovement(StockMovementKind.Transfer, string.Empty));
        WmsLegacyValues.JournalMovement(1, hasSource: false, hasTarget: true, "ein")!.Value.Kind.Should().Be(StockMovementKind.Inbound);
        WmsLegacyValues.JournalMovement(2, hasSource: true, hasTarget: false, "aus")!.Value.Kind.Should().Be(StockMovementKind.Outbound);
        WmsLegacyValues.JournalMovement(1, hasSource: true, hasTarget: false, null).Should().BeNull("Einlagern ohne Ziel");
        WmsLegacyValues.JournalMovement(4, hasSource: true, hasTarget: true, null).Should().BeNull();
    }

    [Fact]
    public void Fach_einer_WMS_Seriennummer_kommt_aus_der_Bestandszeile_und_die_Ursache_wird_getrennt()
    {
        int? Bin(int mapping) => mapping == 40 ? 4000 : null;

        WmsLegacyValues.WmsBin(70, 7, 40, false, Bin).Should().Be(((int?)4000, WmsSerialBinCause.Resolved));
        WmsLegacyValues.WmsBin(null, null, null, false, Bin).Cause.Should().Be(WmsSerialBinCause.Empty);
        WmsLegacyValues.WmsBin(0, null, null, false, Bin).Cause.Should().Be(WmsSerialBinCause.Zero);
        WmsLegacyValues.WmsBin(71, null, null, false, Bin).Cause.Should().Be(WmsSerialBinCause.NoStockLine, "Zuordnung fehlt");
        WmsLegacyValues.WmsBin(72, 7, 40, true, Bin).Cause.Should().Be(WmsSerialBinCause.NoStockLine, "Zuordnung gelöscht");
        WmsLegacyValues.WmsBin(73, 4, 40, false, Bin).Cause.Should().Be(WmsSerialBinCause.NoStockLine, "keine Bestandszeile");
        WmsLegacyValues.WmsBin(74, 7, 41, false, Bin).Cause.Should().Be(WmsSerialBinCause.NoStockLine, "Fach nicht übernommen");
    }

    [Fact]
    public void Doppelte_Seriennummern_die_erste_behaelt_die_Nummer()
    {
        var duplicates = WmsLegacyValues.Duplicates(
        [
            (12, "A-1", false, SerialKind.Serial),
            (10, "a-1", false, SerialKind.Serial),
            (11, "A-1", true, SerialKind.Serial),
            (13, "A-1", false, SerialKind.ItemCode),
            (14, "B-2", false, SerialKind.Serial),
        ]);

        duplicates.Should().BeEquivalentTo(new Dictionary<int, int> { [12] = 10 }, "gelöschte und Artikelcodes zählen nicht");
    }

    [Fact]
    public void Etikettennummer_und_Zaehler_des_Lagerkunden()
    {
        WmsLegacyValues.LabelCounter("0000045600000123", 456).Should().Be(123);
        WmsLegacyValues.LabelCounter("00000456-00000124", 456).Should().Be(124);
        WmsLegacyValues.LabelCounter("0000045700000123", 456).Should().BeNull("anderer Lagerkunde");
        WmsLegacyValues.LabelCounter("SN-1", 456).Should().BeNull();
        WmsLegacyValues.ClientNumberOfLegacyCounter("ITEMSERIAL_456").Should().Be(456);
        WmsLegacyValues.ClientNumberOfLegacyCounter("GOODS_UNo").Should().BeNull();
        WmsLegacyValues.LabelCounterKey(456).Should().Be("wms-serial-label:456");
    }

    [Fact]
    public void Seriennummern_ohne_Leerzeichen()
    {
        WmsLegacyValues.SerialNumberText(" AB 12\t3 ").Should().Be("AB123");
        WmsLegacyValues.SerialNumberText(null).Should().BeEmpty();
    }

    [Fact]
    public void ERP_Journal_ab_Stichjahr_mit_offenen_Mietzeilen_und_letzter_Zeile()
    {
        static WmsSerialJournalRow Line(int id, int year, int rentLine = 0) => new()
        {
            Id = id,
            SerialId = 1,
            RentAccountLineId = rentLine,
            CreatedAt = new DateTime(year, 6, 1, 8, 0, 0),
        };

        var rows = new[] { Line(1, 2015), Line(2, 2016, rentLine: 9), Line(3, 2017, rentLine: 8), Line(4, 2021), Line(5, 2018) };

        WmsLegacyValues.SelectErpJournal(rows, 2020, new HashSet<int> { 9 })
            .Select(row => row.Id)
            .Should().Equal(2, 4, 5);
    }

    [Fact]
    public void Texte_Deutsch_mit_Ersatz_und_nur_abweichende_Uebersetzungen()
    {
        var (main, translations, fallback) = WmsLegacyValues.Texts(new WmsLegacyTexts("Stuhl", "Chaise", "Stuhl", null));
        main.Should().Be("Stuhl");
        translations.Should().BeEquivalentTo(new Dictionary<string, string> { ["fr"] = "Chaise" });
        fallback.Should().BeFalse();

        var withoutGerman = WmsLegacyValues.Texts(new WmsLegacyTexts(" ", "Chaise", null, "Chair"));
        withoutGerman.Main.Should().Be("Chair");
        withoutGerman.UsedFallback.Should().BeTrue();
        withoutGerman.Translations.Keys.Should().BeEquivalentTo("fr");
    }

    [Fact]
    public void Hex_des_Exportskripts()
    {
        WmsLegacyValues.FromHex("0a0B").Should().Equal(10, 11);
        WmsLegacyValues.FromHex("0xFF").Should().Equal(255);
        WmsLegacyValues.FromHex(null).Should().BeEmpty();
    }

    [Fact]
    public void Benutzer_ueber_Personal_Nr_sonst_ueber_den_Namen_mehrdeutige_Namen_nicht()
    {
        var matcher = new WmsUserMatcher(
        [
            (Id(1), 4711, "mmuster"),
            (Id(2), null, "BBeispiel"),
            (Id(3), null, "doppelt"),
            (Id(4), null, "Doppelt"),
        ]);

        matcher.Match(4711, "irgendwer").Should().Be((Id(1), "Personal-Nr."));
        matcher.Match(0, "bbeispiel").Should().Be((Id(2), "Benutzername"));
        matcher.Match(0, "doppelt").Should().BeNull();
        matcher.Match(9999, "niemand").Should().BeNull();
    }

    [Fact]
    public async Task Zeilen_lesen_die_Spalten_der_Exporte()
    {
        var path = _files.Write("tblItemSerialNo.json",
        [
            With(Row(WmsSerialRow.IdColumn, 5, source: WmsImportSource.ErpDatabase), ("intItemID", 9), ("strSerialNo", "X 1"), ("intStatus", 2), ("intMappingID", null), ("IsItemSerialNo", 0)),
        ]);
        var serial = (await WmsImportSource.ReadAllAsync(path, WmsSerialRow.Parse, WmsImportSource.ErpDatabase, false, CancellationToken.None)).Single();

        serial.ItemId.Should().Be(9);
        serial.MappingId.Should().BeNull("NULL bleibt leer und wird von 0 unterschieden");
        serial.ItemHasSerialNumbers.Should().BeFalse();

        var picture = WmsPictureRow.Parse(System.Text.Json.JsonSerializer.SerializeToElement(
            With(Row(WmsPictureRow.IdColumn, 3), ("intItemID", 9), ("picItem", "ffd8"), ("strDataType", "image/jpeg"))));
        picture.Content.Should().Equal(0xff, 0xd8);

        var client = WmsClientRow.Parse(System.Text.Json.JsonSerializer.SerializeToElement(
            With(Row(WmsClientRow.IdColumn, 4), ("intDepNumber", 456), ("intText4_tx_key", 77), ("intCustomerID", 12))));
        client.TextKeys.Should().Equal(0, 0, 0, 77, 0, 0);
        client.Number.Should().Be(456);
    }
}
#endif
