#if HELIOS_LEGACY_IMPORT
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>
/// Die reinen Teile der Übernahme des Mietkontos (Paket MU; Entwurf Mietkonto, Abschnitt 7): Zeilen der
/// Exporte, Umsetzung der Altwerte, Zusammenlegen doppelter Konten, Zuordnung der Rechnungsperioden,
/// Zähler der Projektbuchungen und der Vergleich der Perioden. Alle Werte sind frei erfunden.
/// </summary>
public sealed class RentImportSupportTests : IDisposable
{
    private static readonly Guid _customer1 = Guid.Parse("00000000-0000-7000-8000-000000000301");
    private static readonly Guid _customer2 = Guid.Parse("00000000-0000-7000-8000-000000000302");
    private static readonly DateTimeOffset _fallback = new(2026, 12, 2, 6, 0, 0, TimeSpan.Zero);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "helios-rent-mu-" + Guid.NewGuid().ToString("N"));

    public RentImportSupportTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    // ----- Zeilen -----

    [Fact]
    public void Eine_Position_mit_leeren_Mengen_wird_als_0_mit_Merker_gelesen()
    {
        using var json = JsonDocument.Parse("""
            {"intRentAccountDID": 9001, "intCompanyID": 1, "intRentAccountID": 77, "intItemID": 50, "intOrderID": 700,
             "intOrderTaskID": 800, "intOrderDID": null, "decQty": null, "decQtyReturned": "2.5", "IsClosed": 1,
             "intrProjectNo": 25000123456, "intItemGroupType": 4, "decQtyIn": 3, "decQtyOut": 2.5, "dbStatus": "A"}
            """);

        var row = LegacyRentAccountLineRow.Parse(json.RootElement);

        row.Id.Should().Be(9001);
        row.AccountId.Should().Be(77);
        row.PositionId.Should().Be(0);
        row.Quantity.Should().Be(0m);
        row.IsQuantityMissing.Should().BeTrue();
        row.ReturnedQuantity.Should().Be(2.5m);
        row.IsReturnedQuantityMissing.Should().BeFalse();
        row.Balance.Should().Be(-2.5m);
        row.IsClosed.Should().BeTrue();
        row.DossierNumber.Should().Be(25_000_123_456L, "Dossiernummern sind grösser als 32 Bit");
        row.ItemGroupType.Should().Be(4);
        row.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Eine_Journalzeile_liest_Valuta_Zeit_und_Verweis_der_Periode()
    {
        using var json = JsonDocument.Parse("""
            {"intRAJournalID": 5, "intRentAccountDID": 9001, "intMoveType": 2, "decQty": "1", "strText": "Rücknahme",
             "dtmValDate": "2025-03-04T00:00:00", "dtmMoveDate": "2025-03-05T00:00:00", "dtmMoveTime": "1900-01-01T14:30:00",
             "intInvoiceItemPeriodID": 999999999, "dbStatus": "D"}
            """);

        var row = LegacyRentJournalRow.Parse(json.RootElement);

        row.LineId.Should().Be(9001);
        row.MoveType.Should().Be(2);
        row.ValueDate.Should().Be(new DateTime(2025, 3, 4));
        row.MoveTime!.Value.TimeOfDay.Should().Be(new TimeSpan(14, 30, 0));
        row.InvoicePeriodId.Should().Be(999_999_999);
        row.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Der_Zaehler_des_Altsystems_wird_aus_xst_AutoId_gelesen()
    {
        var path = Path.Combine(_directory, RentHistoryCounterImport.CounterFile);
        await File.WriteAllTextAsync(path, """
            [{"strTableName": "tblOrder", "intTableId": 12},
             {"strTableName": " xst_trtCustRentHistoryDetail ", "intTableId": 3456789012}]
            """);

        var value = await RentHistoryCounterImport.ReadLegacyCounterAsync(path, CancellationToken.None);

        value.Should().Be(3_456_789_012L);
    }

    [Fact]
    public async Task Fehlt_der_Zaehler_im_Export_ist_der_Stand_leer()
    {
        var path = Path.Combine(_directory, RentHistoryCounterImport.CounterFile);
        await File.WriteAllTextAsync(path, """[{"strTableName": "tblOrder", "intTableId": 12}]""");

        (await RentHistoryCounterImport.ReadLegacyCounterAsync(path, CancellationToken.None)).Should().BeNull();
    }

    // ----- Altwerte -----

    [Theory]
    [InlineData(1, RentAccountKind.Rent)]
    [InlineData(2, RentAccountKind.CustomerStorage)]
    public void Die_Art_1_und_2_wird_uebernommen(int type, RentAccountKind expected)
    {
        RentLegacyValues.AccountKind(type).Should().Be(expected);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Andere_Arten_werden_nicht_uebernommen(int type)
    {
        RentLegacyValues.AccountKind(type).Should().BeNull();
    }

    [Fact]
    public void Ein_leerer_Eingang_nimmt_das_Erstelldatum_sonst_den_Ersatz()
    {
        var created = new DateTime(2025, 1, 15, 10, 0, 0);

        RentLegacyValues.EnteredAt(new DateTime(2025, 1, 10, 9, 0, 0), created, _fallback)
            .Should().Be(new DateTimeOffset(2025, 1, 10, 9, 0, 0, TimeSpan.FromHours(1)));
        RentLegacyValues.EnteredAt(new DateTime(1900, 1, 1), created, _fallback)
            .Should().Be(new DateTimeOffset(2025, 1, 15, 10, 0, 0, TimeSpan.FromHours(1)));
        RentLegacyValues.EnteredAt(null, null, _fallback).Should().Be(_fallback);
    }

    [Fact]
    public void Der_Zeitpunkt_der_Bewegung_setzt_Datum_und_Uhrzeit_zusammen()
    {
        var movedAt = RentLegacyValues.MovedAt(new DateTime(2025, 7, 3), new DateTime(1900, 1, 1, 16, 45, 0), null, _fallback);

        movedAt.Should().Be(new DateTimeOffset(2025, 7, 3, 16, 45, 0, TimeSpan.FromHours(2)));
        RentLegacyValues.MovedAt(new DateTime(2025, 7, 3, 8, 0, 0), null, null, _fallback)
            .Should().Be(new DateTimeOffset(2025, 7, 3, 8, 0, 0, TimeSpan.FromHours(2)));
        RentLegacyValues.MovedAt(null, null, new DateTime(2025, 7, 1, 7, 0, 0), _fallback)
            .Should().Be(new DateTimeOffset(2025, 7, 1, 7, 0, 0, TimeSpan.FromHours(2)));
        RentLegacyValues.MovedAt(null, null, null, _fallback).Should().Be(_fallback);
    }

    [Fact]
    public void Eine_leere_Valuta_nimmt_den_Schweizer_Tag_der_Bewegung()
    {
        var movedAt = new DateTimeOffset(2025, 7, 3, 23, 30, 0, TimeSpan.Zero); // 04.07. 01:30 in Zürich

        RentLegacyValues.ValueDate(null, movedAt).Should().Be(new DateOnly(2025, 7, 4));
        RentLegacyValues.ValueDate(new DateTime(1900, 1, 1), movedAt).Should().Be(new DateOnly(2025, 7, 4));
        RentLegacyValues.ValueDate(new DateTime(2025, 6, 30), movedAt).Should().Be(new DateOnly(2025, 6, 30));
    }

    [Fact]
    public void Fakturiert_bis_ist_das_Datum_ohne_Zeit()
    {
        RentLegacyValues.BilledThrough(new DateTime(2025, 8, 31, 0, 0, 0)).Should().Be(new DateOnly(2025, 8, 31));
        RentLegacyValues.BilledThrough(null).Should().BeNull();
    }

    [Theory]
    [InlineData(5000L, 4000L, 0L, 5000L)]
    [InlineData(5000L, 6000L, 0L, 6000L)]
    [InlineData(5000L, 6000L, 7000L, 7000L)]
    [InlineData(null, 0L, 0L, 0L)]
    public void Der_Zaehler_wird_nie_gesenkt(long? legacy, long highest, long current, long expected)
    {
        RentLegacyValues.CounterValue(legacy, highest, current).Should().Be(expected);
    }

    [Fact]
    public void Die_Anweisung_des_Zaehlers_hebt_nur()
    {
        var sql = RentHistoryCounterImport.UpsertSql("warehouse.warehouse_counters", "tenant_id", "key", "value");

        sql.Should().Contain("INSERT INTO warehouse.warehouse_counters (tenant_id, key, value)");
        sql.Should().Contain("VALUES ({0}, {1}, {2})");
        sql.Should().Contain("ON CONFLICT (tenant_id, key) DO UPDATE");
        sql.Should().Contain("GREATEST(warehouse.warehouse_counters.value, EXCLUDED.value)");
    }

    [Fact]
    public void Der_Saldo_im_Bericht_hat_zwei_Stellen()
    {
        RentLegacyValues.Amount(1234.5m).Should().Be("1234.50");
        RentLegacyValues.Amount(-0.005m).Should().Be("-0.01");
    }

    // ----- Konten zusammenlegen -----

    [Fact]
    public void Konten_desselben_Kunden_und_derselben_Art_haengen_am_kleinsten_Schluessel()
    {
        var groups = RentAccountPlanner.Plan(
            [
                new RentAccountCandidate(30, _customer1, RentAccountKind.Rent, null),
                new RentAccountCandidate(10, _customer1, RentAccountKind.Rent, null),
                new RentAccountCandidate(20, _customer1, RentAccountKind.CustomerStorage, null),
                new RentAccountCandidate(15, _customer2, RentAccountKind.Rent, null),
            ],
            new Dictionary<int, RentAccountId>(),
            new Dictionary<(Guid, RentAccountKind), RentAccountId>());

        groups.Should().HaveCount(3);
        groups[0].Keep.LegacyId.Should().Be(10);
        groups[0].Members.Should().Equal(10, 30);
        groups[0].Merged.Should().Equal(30);
        groups[0].ExistingTarget.Should().BeNull();
        groups.Select(group => group.Keep.LegacyId).Should().Equal(10, 15, 20);
    }

    [Fact]
    public void Ein_frueher_uebernommenes_Konto_der_Gruppe_bleibt_das_Ziel()
    {
        var existing = RentAccountId.New();
        var here = RentAccountId.New();

        var group = RentAccountPlanner.Plan(
            [new RentAccountCandidate(10, _customer1, RentAccountKind.Rent, null), new RentAccountCandidate(30, _customer1, RentAccountKind.Rent, null)],
            new Dictionary<int, RentAccountId> { [30] = existing },
            new Dictionary<(Guid, RentAccountKind), RentAccountId> { [(_customer1, RentAccountKind.Rent)] = here }).Single();

        group.ExistingTarget.Should().Be(existing);
        group.IsLegacyTarget.Should().BeTrue();
    }

    [Fact]
    public void Ein_im_neuen_System_angelegtes_Konto_desselben_Kunden_wird_das_Ziel()
    {
        var here = RentAccountId.New();

        var group = RentAccountPlanner.Plan(
            [new RentAccountCandidate(10, _customer1, RentAccountKind.Rent, null)],
            new Dictionary<int, RentAccountId>(),
            new Dictionary<(Guid, RentAccountKind), RentAccountId> { [(_customer1, RentAccountKind.Rent)] = here }).Single();

        group.ExistingTarget.Should().Be(here);
        group.IsLegacyTarget.Should().BeFalse();
    }

    // ----- Rechnungsperioden -----

    [Fact]
    public void Perioden_werden_ueber_den_alten_Schluessel_der_Position_zugeordnet()
    {
        var period1 = Guid.NewGuid();
        var period2 = Guid.NewGuid();
        var period3 = Guid.NewGuid();
        var line = Guid.NewGuid();

        var block = RentLinkPlanner.Plan(
            [new RentLinkCandidate(period1, 9001), new RentLinkCandidate(period2, 9002), new RentLinkCandidate(period3, 0)],
            new Dictionary<int, Guid> { [9001] = line });

        block.PeriodIds.Should().Equal(period1);
        block.LineIds.Should().Equal(line);
        block.MissingLineIds.Should().Equal(9002, 0);
    }

    [Fact]
    public void Die_Anweisung_der_Zuordnung_setzt_nur_leere_Verweise_des_Mandanten()
    {
        var sql = RentLinkPlanner.UpdateSql("invoice.invoice_line_periods", "id", "rent_account_line_id", "tenant_id");

        sql.Should().Contain("UPDATE invoice.invoice_line_periods AS p");
        sql.Should().Contain("FROM unnest({0}::uuid[], {1}::uuid[]) AS m(id, line_id)");
        sql.Should().Contain("p.tenant_id = {2}");
        sql.Should().Contain("p.rent_account_line_id IS NULL");
    }

    // ----- Vergleich der Perioden -----

    [Fact]
    public void Eine_alte_Periode_gleich_der_Regel_des_Nachbaus_weicht_nicht_ab()
    {
        var period = new RentCheckedPeriod(1, new DateOnly(2025, 2, 1), new DateOnly(2025, 2, 28), 10m, 1m);

        var comparison = RentPeriodComparer.Compare(period, RentGridKind.Month, new DateOnly(2025, 1, 1), Delivered(10m, new DateOnly(2025, 1, 1)));

        comparison.Legacy.Should().Be(10m);
        comparison.Rebuilt.Should().Be(10m);
        comparison.Deviates.Should().BeFalse();
    }

    [Fact]
    public void Eine_alte_Periode_mit_anderem_Faktor_weicht_ab()
    {
        var period = new RentCheckedPeriod(2, new DateOnly(2025, 2, 1), new DateOnly(2025, 2, 28), 10m, 2m);

        var comparison = RentPeriodComparer.Compare(period, RentGridKind.Month, new DateOnly(2025, 1, 1), Delivered(10m, new DateOnly(2025, 1, 1)));

        comparison.Deviates.Should().BeTrue();
        comparison.Difference.Should().Be(-10m);
    }

    private static IReadOnlyList<RentMovement> Delivered(decimal quantity, DateOnly valueDate) =>
        [new RentMovement(valueDate, quantity, IsReturn: false)];
}
#endif
