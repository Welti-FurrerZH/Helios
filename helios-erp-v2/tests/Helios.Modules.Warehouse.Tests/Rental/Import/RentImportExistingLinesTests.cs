#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>
/// Lesen und Nachführen von «fakturiert bis» bereits übernommener Positionen (Paket MU, Befehl «rent-accounts»):
/// die Abfragen geprüft ohne Datenbank (eine Verbindung wird nie geöffnet, wie <see cref="RentImportSqlTests"/>),
/// Aufteilung und Abbildung über einen Ersatz. Alle Werte sind frei erfunden.
/// </summary>
public sealed class RentImportExistingLinesTests
{
    private static readonly Guid _tenant = Guid.Parse("00000000-0000-7000-8000-0000000000ab");

    [Fact]
    public void Das_Lesen_nimmt_Wert_Raster_und_geloescht_im_eigenen_Mandanten()
    {
        using var context = Context();

        var sql = RentImportLookups.ExistingLinesQuery(context, _tenant, [4711, 4712]).ToQueryString();

        sql.Should().Contain("legacy_billed_through");
        sql.Should().Contain("is_warehouse_rent");
        sql.Should().Contain("is_deleted");
        sql.Should().Contain(".tenant_id = @");
        sql.Should().Contain(".legacy_id");
        sql.Should().NotContain("ef_filter", "die Filter des Modells sind aufgehoben: auch gelöschte Positionen werden gelesen");
        sql.Should().NotContain("NOT (", "gelöschte Positionen werden nicht ausgefiltert, sondern mitgelesen");
    }

    [Fact]
    public void Die_gelesenen_Positionen_tragen_Wert_Raster_und_geloescht()
    {
        var month = RentAccountLineId.New();
        var half = RentAccountLineId.New();
        var duplicate = RentAccountLineId.New();

        var map = RentImportLookups.ToExistingLines(
        [
            new RentImportExistingLineRow(4711, month, new DateOnly(2027, 4, 30), IsWarehouseRent: true, IsDeleted: false),
            new RentImportExistingLineRow(4712, half, null, IsWarehouseRent: false, IsDeleted: true),
            new RentImportExistingLineRow(4711, duplicate, new DateOnly(2027, 9, 30), IsWarehouseRent: false, IsDeleted: false),
        ]);

        map.Should().HaveCount(2);
        map[4711].Should().Be(new RentImportExistingLine(month.Value, new DateOnly(2027, 4, 30), IsWarehouseRent: true, IsDeleted: false), "bei doppeltem Schlüssel gilt die erste");
        map[4711].Grid.Should().Be(RentGridKind.Month);
        map[4712].Should().Be(new RentImportExistingLine(half.Value, null, IsWarehouseRent: false, IsDeleted: true));
        map[4712].Grid.Should().Be(RentGridKind.HalfMonth);
    }

    [Fact]
    public void Das_Nachfuehren_trifft_nur_nicht_geloeschte_Positionen_des_eigenen_Mandanten()
    {
        using var context = Context();

        var sql = RentImportLookups.BilledThroughTargetsQuery(context, _tenant, [RentAccountLineId.New(), RentAccountLineId.New()]).ToQueryString();

        sql.Should().StartWith("-- @");
        sql.Should().Contain("FROM warehouse.");
        sql.Should().Contain(".tenant_id = @");
        sql.Should().Contain("NOT (");
        sql.Should().Contain(".is_deleted");
        sql.Should().Contain(".id = ANY (@");
        sql.Should().NotContain("ef_filter", "die Filter des Modells sind aufgehoben und ausdrücklich gesetzt");
    }

    [Fact]
    public async Task Das_Nachfuehren_setzt_je_Wert_und_in_Bloecken()
    {
        var a = new DateOnly(2027, 5, 31);
        var b = new DateOnly(2027, 8, 15);
        var ids = Enumerable.Range(1, 8).Select(_ => Guid.NewGuid()).ToList();
        var changes = new List<RentBilledThroughChange>
        {
            new(ids[0], a), new(ids[1], b), new(ids[2], a), new(ids[3], null),
            new(ids[4], a), new(ids[5], a), new(ids[6], b), new(ids[7], a),
        };
        var calls = new List<(DateOnly? Value, List<Guid> Ids)>();

        var updated = await RentImportLookups.UpdateBilledThroughInChunksAsync(
            changes,
            (value, chunk, _) =>
            {
                calls.Add((value, chunk.Select(id => id.Value).ToList()));
                return Task.FromResult(chunk.Count - (value is null ? 1 : 0));
            },
            chunkSize: 2,
            CancellationToken.None);

        calls.Select(call => call.Value).Should().Equal(a, a, a, b, null);
        calls[0].Ids.Should().Equal(ids[0], ids[2]);
        calls[1].Ids.Should().Equal(ids[4], ids[5]);
        calls[2].Ids.Should().Equal(ids[7]);
        calls[3].Ids.Should().Equal(ids[1], ids[6]);
        calls[4].Ids.Should().Equal(ids[3]);
        updated.Should().Be(8 - 1, "die Summe dessen, was jede Anweisung meldet");
    }

    [Fact]
    public async Task Ohne_Aenderungen_geht_keine_Anweisung_hinaus()
    {
        var calls = 0;

        var updated = await RentImportLookups.UpdateBilledThroughInChunksAsync(
            [],
            (_, _, _) =>
            {
                calls++;
                return Task.FromResult(0);
            },
            RentImportLookups.UpdateChunkSize,
            CancellationToken.None);

        updated.Should().Be(0);
        calls.Should().Be(0);
        RentImportLookups.UpdateChunkSize.Should().Be(1000);
    }

    private static WarehouseDbContext Context()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(_tenant));
        return new WarehouseDbContext(
            new DbContextOptionsBuilder<WarehouseDbContext>().UseNpgsql("Host=localhost;Database=helios_model_only").Options,
            tenantContext);
    }
}
#endif
