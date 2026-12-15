#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;
using Helios.Modules.Warehouse.Tests.Inventory;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Persistence;

/// <summary>
/// Die Leser des WMS-Kerns gegen eine echte PostgreSQL (Nachprüfung WK; Muster <see cref="InventoryDatabaseTests"/>):
/// Kundenartikel nach Id (Mandant trotz <c>IgnoreQueryFilters</c>, gelöschte, Gruppentyp, Zubehör, Seriennummern),
/// Platzcodes über vier Ebenen (unbekannt, mehrdeutig, ungültig, ohne Gross- und Kleinschreibung, Mandant, gelöscht),
/// die Dateiablage vor und nach dem Speichern, die Etikettennummern über den Zähler und das Journal der
/// Mietkonto-Zeilen. Läuft nur mit <see cref="PostgresFactAttribute.Variable"/> und dem Schema «warehouse» auf dem Stand
/// der Migration der Welle W5; sonst übersprungen. Alle Daten sind erfunden, liegen in eigens erzeugten Mandanten und
/// werden in einer Transaktion geschrieben, die am Ende zurückgerollt wird.
/// </summary>
public sealed class WmsCoreDatabaseTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Customer = Guid.Parse("0a5e0000-0000-4000-8000-000000000d21");
    private static readonly Guid Branch = Guid.Parse("0a5e0000-0000-4000-8000-000000000d41");

    private static WmsClientData ClientData(int number) => new(
        number, "KD", "Kunde AG", Customer, StructureFixture.DepartmentA, Branch, null, null, null, null, "lager@example.test",
        WmsClientTexts.Empty, "ZH", null, string.Empty);

    private static WmsItemData ItemData(WmsClientId client, string number, bool serials, WmsItemGroupId? group = null, string? translations = null) => new(
        client, number, string.Empty, string.Empty, string.Empty, string.Empty, "Bürostuhl " + number, string.Empty, translations,
        group, null, null, 1, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, string.Empty, string.Empty, string.Empty,
        false, false, false, serials, false, true);

    // ---- Kundenartikel (Katalog-Dekorator, vorgeschaltete Schritte von WH) ------------------------

    [PostgresFact]
    public async Task Kundenartikel_nach_Id_im_Mandanten_auch_geloeschte_mit_Gruppe_und_Seriennummern()
    {
        await using var database = await Database.OpenAsync();
        var context = database.Context;
        var client = WmsClient.Create(WmsClientId.New(), ClientData(4711));
        var group = WmsItemGroup.Create(WmsItemGroupId.New(), client.Id, new WmsItemGroupData("Z", "Zubehör", null, 3, true, false, 1));
        var chair = WmsItem.Create(WmsItemId.New(), ItemData(client.Id, "A-100", serials: true, group.Id, "{\"fr\":{\"Name\":\"Chaise\"}}"));
        var table = WmsItem.Create(WmsItemId.New(), ItemData(client.Id, "A-200", serials: false));
        var deleted = WmsItem.Create(WmsItemId.New(), ItemData(client.Id, "A-300", serials: true, group.Id));
        deleted.MarkDeleted(Now, "Test");
        context.AddRange(client, group, chair, table, deleted);
        await database.SaveAndForgetAsync();

        // Ein anderer Mandant: sein Kundenartikel und seine Gruppe bleiben unsichtbar, auch über die Gruppen-Id.
        database.Use(database.OtherTenant);
        var foreignGroup = WmsItemGroup.Create(WmsItemGroupId.New(), client.Id, new WmsItemGroupData("F", "Fremd", null, 7, true, false, 1));
        var foreign = WmsItem.Create(WmsItemId.New(), ItemData(client.Id, "A-100", serials: true));
        context.AddRange(foreignGroup, foreign);
        await database.SaveAndForgetAsync();
        database.Use(database.Tenant);
        var crossTenant = WmsItem.Create(WmsItemId.New(), ItemData(client.Id, "A-400", serials: false, foreignGroup.Id));
        context.Add(crossTenant);
        await database.SaveAndForgetAsync();
        var reader = new WmsItemReader(context);

        var items = await reader.GetManyAsync(
            [chair.Id.Value, Guid.Empty, table.Id.Value, deleted.Id.Value, foreign.Id.Value, crossTenant.Id.Value, Guid.NewGuid()], "fr", None);

        items.Select(item => item.ItemId).Should().BeEquivalentTo(new[] { chair.Id.Value, table.Id.Value, deleted.Id.Value, crossTenant.Id.Value });
        items.Single(item => item.ItemId == chair.Id.Value).Should().Be(
            new WmsItemSummary(chair.Id.Value, client.Id.Value, "A-100", "Chaise", true, group.Id.Value, null, 3, IsAccessories: true));
        items.Single(item => item.ItemId == table.Id.Value).Should().Be(
            new WmsItemSummary(table.Id.Value, client.Id.Value, "A-200", "Bürostuhl A-200", false));
        var gone = items.Single(item => item.ItemId == deleted.Id.Value);
        gone.IsDeleted.Should().BeTrue("alte Bewegungen behalten den Namen des gelöschten Kundenartikels");
        gone.HasSerialNumbers.Should().BeTrue();
        gone.GroupTypeNumber.Should().Be(3);
        var cross = items.Single(item => item.ItemId == crossTenant.Id.Value);
        cross.GroupTypeNumber.Should().Be(WmsItemGroup.DefaultTypeNumber, "die Gruppe des anderen Mandanten wird nicht gelesen");
        cross.IsAccessories.Should().BeFalse();

        // Ohne Mandant: nichts.
        database.UseNone();
        (await reader.GetManyAsync([chair.Id.Value], "de", None)).Should().BeEmpty();
    }

    // ---- Platzcodes (WR-33) ----------------------------------------------------------------------

    [PostgresFact]
    public async Task Platzcodes_ueber_vier_Ebenen_im_Mandanten_ohne_Gross_und_Kleinschreibung()
    {
        await using var database = await Database.OpenAsync();
        var context = database.Context;
        var structure = new StructureFixture();
        var chain = structure.Chain("Zürich", StructureFixture.DepartmentA);
        chain.Warehouse.SetWmsAttributes("zh", null, null, null, null, isWmsWarehouse: true);
        chain.Floor.SetWmsAttributes("00", null, null, null, null);
        chain.Rack.SetWmsAttributes("R01", null, null, null, 12);
        chain.Bin.SetWmsAttributes("01-00", 120m, 80m, 180m, null);
        var lower = Bin(structure, chain.Rack, "F2", "1a-10");
        var twinA = Bin(structure, chain.Rack, "F3", "02-00");
        var twinB = Bin(structure, chain.Rack, "F4", "02-00");
        var caseTwinA = Bin(structure, chain.Rack, "F5", "03-x");
        var caseTwinB = Bin(structure, chain.Rack, "F6", "03-X");
        var removed = Bin(structure, chain.Rack, "F7", "04-00");
        removed.MarkDeleted(Now, "Test");
        var unnamed = Bin(structure, chain.Rack, "F8", string.Empty);
        context.AddRange(chain.Warehouse, chain.Floor, chain.Rack, chain.Bin, lower, twinA, twinB, caseTwinA, caseTwinB, removed, unnamed);
        await database.SaveAndForgetAsync();

        // Derselbe Platzcode im anderen Mandanten macht den eigenen nicht mehrdeutig.
        database.Use(database.OtherTenant);
        var foreignStructure = new StructureFixture();
        var foreign = foreignStructure.Chain("Fremd", StructureFixture.DepartmentA);
        foreign.Warehouse.SetWmsAttributes("ZH", null, null, null, null, isWmsWarehouse: true);
        foreign.Floor.SetWmsAttributes("00", null, null, null, null);
        foreign.Rack.SetWmsAttributes("R01", null, null, null, null);
        foreign.Bin.SetWmsAttributes("01-00", null, null, null, null);
        var foreignOnly = Bin(foreignStructure, foreign.Rack, "F9", "09-00");
        context.AddRange(foreign.Warehouse, foreign.Floor, foreign.Rack, foreign.Bin, foreignOnly);
        await database.SaveAndForgetAsync();
        database.Use(database.Tenant);
        var reader = new WmsLocationReader(context);

        var result = await reader.ResolveCodesAsync(
        [
            "ZH-00-R01-01-00", " zh-00-r01-01-00 ", "ZH-00-R01-1A-10", "ZH-00-R01-02-00", "ZH-00-R01-03-X", "ZH-00-R01-04-00",
            "ZH-00-R01-09-00", "BE-00-R01-01-00", "ZH-00", string.Empty, "ZH-00-R01- ",
        ], None);

        result.Select(bin => bin.LocationId).Should().Equal(
            chain.Bin.Id, chain.Bin.Id, lower.Id, null, null, null, null, null, null, null, null);
        result.Select(bin => bin.Rule).Should().Equal(new string?[]
        {
            null,
            null,
            null,
            WmsRuleNames.LocationAmbiguous,
            WmsRuleNames.LocationAmbiguous,
            WmsRuleNames.LocationUnknown,
            WmsRuleNames.LocationUnknown,
            WmsRuleNames.LocationUnknown,
            WmsRuleNames.LocationCodeInvalid,
            WmsRuleNames.LocationCodeInvalid,
            WmsRuleNames.LocationCodeInvalid,
        });
        result[1].Code.Should().Be("zh-00-r01-01-00", "der Code wird getrimmt zurückgegeben");

        // Im anderen Mandanten: nur sein Fach.
        database.Use(database.OtherTenant);
        var other = await reader.ResolveCodesAsync(["zh-00-r01-01-00", "ZH-00-R01-1A-10"], None);
        other.Select(bin => bin.LocationId).Should().Equal(foreign.Bin.Id, null);
    }

    private static StorageLocation Bin(StructureFixture structure, StorageLocation rack, string name, string abbreviation)
    {
        var bin = structure.Child(rack, StorageLocationKind.Bin, name, shareDepartment: StructureFixture.DepartmentA);
        bin.SetWmsAttributes(abbreviation, null, null, null, null);
        return bin;
    }

    // ---- Dateiablage (A-WK-07) -------------------------------------------------------------------

    [PostgresFact]
    public async Task Dateiablage_vor_und_nach_dem_Speichern_und_im_Mandanten()
    {
        await using var database = await Database.OpenAsync();
        var store = new DatabaseWmsFileStore(database.Context);

        var id = await store.PutAsync([1, 2, 3], "Image/PNG", None);
        var before = await store.GetAsync(id, None);
        await database.SaveAndForgetAsync();
        var after = await store.GetAsync(id, None);
        var unknown = await store.GetAsync(WmsFileId.New(), None);
        database.Use(database.OtherTenant);
        var foreign = await store.GetAsync(id, None);

        before.Should().NotBeNull("vor dem Speichern liest die Ablage die verfolgte Datei");
        var (beforeContent, beforeType) = before!.Value;
        beforeContent.Should().Equal(1, 2, 3);
        beforeType.Should().Be("image/png");
        after.Should().NotBeNull();
        var (afterContent, afterType) = after!.Value;
        afterContent.Should().Equal(1, 2, 3);
        afterType.Should().Be("image/png");
        unknown.Should().BeNull();
        foreign.Should().BeNull("die Datei gehört dem anderen Mandanten nicht");
    }

    // ---- Etikettennummern (WR-25) ----------------------------------------------------------------

    [PostgresFact]
    public async Task Etikettennummern_fortlaufend_je_Lagerkunde_und_Mandant()
    {
        await using var database = await Database.OpenAsync();
        var counter = new WmsSerialLabelCounter(new WarehouseCounterStore(database.Context));

        var first = await counter.ReserveSerialLabelsAsync(4711, 3, None);
        var next = await counter.ReserveSerialLabelsAsync(4711, 2, None);
        var otherClient = await counter.ReserveSerialLabelsAsync(815, 1, None);
        database.Use(database.OtherTenant);
        var otherTenant = await counter.ReserveSerialLabelsAsync(4711, 1, None);

        first.Should().Equal("00004711-00000001", "00004711-00000002", "00004711-00000003");
        next.Should().Equal("00004711-00000004", "00004711-00000005");
        otherClient.Should().Equal("00000815-00000001");
        otherTenant.Should().Equal("00004711-00000001");
    }

    // ---- Journal der Mietkonto-Zeilen (6.3, R-18) --------------------------------------------------

    [PostgresFact]
    public async Task Journal_der_Mietkonto_Zeilen_vollstaendig_sortiert_und_im_Mandanten()
    {
        await using var database = await Database.OpenAsync();
        var context = database.Context;
        var lineA = Guid.NewGuid();
        var lineB = Guid.NewGuid();
        var lineC = Guid.NewGuid();
        var item = Guid.NewGuid();
        var serials = Enumerable.Range(1, 3).Select(index => ErpSerial(item, $"S-{index}")).ToList();
        context.AddRange(serials);
        context.AddRange(
            Journal(serials[0], lineA, 30),
            Journal(serials[0], lineA, 10),
            Journal(serials[1], lineA, 20),
            Journal(serials[2], lineB, 5),
            Journal(serials[0], lineB, 40),
            Journal(serials[1], lineC, 1));
        await database.SaveAndForgetAsync();
        database.Use(database.OtherTenant);
        var foreignSerial = ErpSerial(item, "S-1");
        context.AddRange(foreignSerial, Journal(foreignSerial, lineA, 0));
        await database.SaveAndForgetAsync();
        database.Use(database.Tenant);
        var repository = new SerialNumberRepository(context);

        var all = await repository.ListByRentLinesAsync([lineA, Guid.Empty, lineB, lineA], None);
        var split = await SerialNumberRepository.ReadRentJournalAsync([lineA, lineB], repository.QueryRentJournalAsync, maxPerQuery: 2, maxTotal: 10, None);
        var tooMany = () => SerialNumberRepository.ReadRentJournalAsync([lineA], repository.QueryRentJournalAsync, maxPerQuery: 2, maxTotal: 2, None);

        all.Should().HaveCount(5).And.OnlyContain(entry => entry.RentAccountLineId == lineA || entry.RentAccountLineId == lineB);
        all.Should().BeInAscendingOrder(entry => entry.SerialNumberId.Value);
        all.Where(entry => entry.SerialNumberId == serials[0].Id).Select(entry => entry.CreatedAt)
            .Should().Equal(Now.AddMinutes(10), Now.AddMinutes(30), Now.AddMinutes(40));
        all.Should().NotContain(entry => entry.SerialNumberId == foreignSerial.Id, "der andere Mandant bleibt unsichtbar");
        split.Select(entry => entry.Id).Should().Equal(all.Select(entry => entry.Id), "auch über geteilte Abschnitte vollständig");
        (await tooMany.Should().ThrowAsync<BusinessRuleViolationException>()).Which.Rule.Should().Be(WmsRuleNames.SerialJournalTooLarge);
    }

    private static SerialNumber ErpSerial(Guid item, string number) =>
        SerialNumber.Import(
            SerialNumberId.New(),
            new SerialImportData(DataOrigin.Erp, SerialKind.Serial, number, item, null, SerialState.Issued, null, null, null, false, null));

    private static SerialJournalEntry Journal(SerialNumber serial, Guid line, int minutes) =>
        SerialJournalEntry.Import(
            Guid.NewGuid(),
            serial.Id,
            new SerialJournalData(
                DataOrigin.Erp, serial.ItemId, SerialMove.Outbound, SerialState.Issued, 1m, null, line, null, null, null, null,
                string.Empty, string.Empty, 0, Now.AddMinutes(minutes), "Test", null, null));

    /// <summary>Kontext auf der Testdatenbank in einer Transaktion, die beim Schliessen zurückgerollt wird.</summary>
    private sealed class Database : IAsyncDisposable
    {
        private IDbContextTransaction? _transaction;
        private Guid _current;

        private Database() => _current = Tenant;

        public WarehouseDbContext Context { get; private set; } = null!;

        public Guid Tenant { get; } = Guid.NewGuid();

        public Guid OtherTenant { get; } = Guid.NewGuid();

        public static async Task<Database> OpenAsync()
        {
            var database = new Database();
            var user = Substitute.For<ICurrentUser>();
            user.UserName.Returns("Test WK");
            var clock = Substitute.For<IDateTimeProvider>();
            clock.UtcNow.Returns(Now);
            var tenantContext = Substitute.For<ITenantContext>();
            tenantContext.HasTenant.Returns(_ => database._current != Guid.Empty);
            tenantContext.CurrentTenant.Returns(_ => new TenantId(database._current));
            var options = new DbContextOptionsBuilder<WarehouseDbContext>()
                .UseNpgsql(Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable))
                .AddInterceptors(new AuditingInterceptor(user, clock, tenantContext))
                .Options;
            database.Context = new WarehouseDbContext(options, tenantContext);
            database._transaction = await database.Context.Database.BeginTransactionAsync(None);
            return database;
        }

        /// <summary>Wechselt den Mandanten der folgenden Abfragen und Speicherungen.</summary>
        public void Use(Guid tenant) => _current = tenant;

        /// <summary>Folgende Abfragen laufen ohne Mandant.</summary>
        public void UseNone() => _current = Guid.Empty;

        /// <summary>Speichert wie am Ende eines Befehls und leert die Verfolgung wie am Ende der Anfrage.</summary>
        public async Task SaveAndForgetAsync()
        {
            await Context.SaveChangesAsync(None);
            Context.ChangeTracker.Clear();
        }

        public async ValueTask DisposeAsync()
        {
            if (_transaction is not null)
            {
                await _transaction.RollbackAsync(None);
                await _transaction.DisposeAsync();
            }

            await Context.DisposeAsync();
        }
    }
}
#endif
