#if HELIOS_TABLET_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Modules.Tablet.Infrastructure;
using Helios.Modules.Tablet.Infrastructure.Persistence;
using Helios.Modules.Tablet.Infrastructure.Share;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Modules.Tablet.Tests.Domain.Persistence;

/// <summary>
/// Modell des Datenbankkontexts ohne Datenbank (Entwurf 3.2): Tabellen im Schema <c>tablet</c>,
/// Sequenzen, eindeutige Indizes. Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class TabletModelTests
{
    private static TabletDbContext CreateContext()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(false);
        var options = new DbContextOptionsBuilder<TabletDbContext>()
            .UseNpgsql("Host=model-only.invalid;Database=helios_model_only")
            .Options;
        return new TabletDbContext(options, tenantContext);
    }

    private static IModel DesignModel(TabletDbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static IEntityType Entity<T>(IModel model) =>
        model.FindEntityType(typeof(T)) ?? throw new InvalidOperationException(typeof(T).Name + " fehlt im Modell.");

    private static IEnumerable<string> UniqueIndexes(IEntityType entity) =>
        entity.GetIndexes().Where(index => index.IsUnique).Select(index => string.Join(",", index.Properties.Select(property => property.GetColumnName())));

    [Fact]
    public void Alle_Tabellen_liegen_im_Schema_tablet()
    {
        using var context = CreateContext();

        var tables = DesignModel(context).GetEntityTypes().Select(entity => (entity.GetSchema(), entity.GetTableName())).ToList();

        tables.Should().BeEquivalentTo(new[]
        {
            ("tablet", "runs"),
            ("tablet", "outbound_files"),
            ("tablet", "task_transfers"),
            ("tablet", "transfer_events"),
            ("tablet", "inbound_messages"),
            ("tablet", "inbound_positions"),
            ("tablet", "inbound_infos"),
            ("tablet", "attachments"),
            ("tablet", "external_keys"),
            ("tablet", "key_counters"),
            ("tablet", "known_employee_numbers"),
        });
    }

    [Fact]
    public void Sequenzen_fuer_Datei_Nr_und_Lauf_Nr_beginnen_ueber_den_alten_Nummern()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        foreach (var name in new[] { TabletDbContext.FileNumberSequence, TabletDbContext.RunNumberSequence })
        {
            var sequence = model.FindSequence(name, TabletDbContext.SchemaName);
            sequence.Should().NotBeNull(name);
            sequence!.StartValue.Should().Be(TabletDbContext.SequenceStart);
            sequence.StartValue.Should().BeGreaterThan(113_365, "die Erhebung zeigt Datei-Nr. bis 113365");
        }
    }

    [Fact]
    public void Eindeutige_Indizes_nach_Entwurf()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        UniqueIndexes(Entity<TabletRun>(model)).Should().Contain(["run_number", "tenant_id,kind,business_date"]);
        UniqueIndexes(Entity<TabletOutboundFile>(model)).Should().Contain(["file_number", "file_name"]);
        UniqueIndexes(Entity<TabletTaskTransfer>(model)).Should().Contain(["tenant_id,task_id", "tenant_id,external_order_id"]);
        UniqueIndexes(Entity<TabletInboundMessage>(model)).Should().Contain("tenant_id,content_hash");
        UniqueIndexes(Entity<TabletInboundPosition>(model)).Should().Contain("message_id,sequence");
        UniqueIndexes(Entity<TabletInboundInfo>(model)).Should().Contain("message_id,sequence");
        UniqueIndexes(Entity<TabletAttachment>(model)).Should().Contain("tenant_id,task_id,kind,sha256");
        UniqueIndexes(Entity<TabletExternalKey>(model)).Should().Contain(["tenant_id,kind,entity_id", "tenant_id,kind,external_key"]);
        UniqueIndexes(Entity<TabletKeyCounter>(model)).Should().Contain("tenant_id,kind");
        UniqueIndexes(Entity<Helios.Modules.Tablet.Domain.Employees.KnownEmployeeNumber>(model)).Should().Contain("tenant_id,number");

        var scheduled = Entity<TabletRun>(model).GetIndexes().Single(index => index.GetDatabaseName() == "ux_runs_scheduled_day");
        scheduled.GetFilter().Should().Contain("\"trigger\" = 1");
    }

    [Fact]
    public void Ereignisse_einer_Etappe_haben_einen_Index_und_Inhalte_sind_bytea()
    {
        using var context = CreateContext();
        var model = DesignModel(context);

        Entity<TabletTransferEvent>(model).GetIndexes()
            .Select(index => string.Join(",", index.Properties.Select(property => property.GetColumnName())))
            .Should().Contain("tenant_id,task_id,occurred_at");
        Entity<TabletOutboundFile>(model).FindProperty(nameof(TabletOutboundFile.Content))!.GetColumnType().Should().Be("bytea");
        Entity<TabletAttachment>(model).FindProperty(nameof(TabletAttachment.Content))!.GetColumnType().Should().Be("bytea");
        Entity<TabletInboundPosition>(model).FindProperty(nameof(TabletInboundPosition.Quantity))!.GetPrecision().Should().Be(12);
    }

    [Fact]
    public void Registrierung_liefert_Ports_mit_Ersatz_Umsetzung_und_Vorgaben()
    {
        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<ITenantContext>());
        services.AddSingleton(Substitute.For<ICurrentUser>());
        services.AddSingleton(Substitute.For<IDateTimeProvider>());
        services.AddSingleton<AuditingInterceptor>();
        services.AddTabletInfrastructure("Host=model-only.invalid;Database=helios_model_only");

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<ITabletOrderSource>().Should().BeOfType<UnavailableTabletOrderSource>();
        scope.ServiceProvider.GetRequiredService<ITabletOrderWriter>().Should().BeOfType<UnavailableTabletOrderWriter>();
        scope.ServiceProvider.GetRequiredService<ITabletResourceSource>().Should().BeOfType<UnavailableTabletResourceSource>();
        scope.ServiceProvider.GetRequiredService<ITabletItemSource>().Should().BeOfType<UnavailableTabletItemSource>();
        scope.ServiceProvider.GetRequiredService<ITabletDocumentSink>().Should().BeOfType<UnavailableTabletDocumentSink>();
        scope.ServiceProvider.GetRequiredService<TabletOptions>().Enabled.Should().BeFalse();
        scope.ServiceProvider.GetRequiredService<ITabletFolder>().Should().NotBeNull();
        scope.ServiceProvider.GetRequiredService<IShareConnector>().HasAccount.Should().BeFalse();
        scope.ServiceProvider.GetRequiredService<IExternalKeys>().Should().NotBeNull();
        scope.ServiceProvider.GetRequiredService<ITabletUnitOfWork>().Should().BeOfType<TabletDbContext>();
        scope.ServiceProvider.GetServices<IUnitOfWork>().Should().ContainSingle(unit => unit is TabletDbContext);
        foreach (var type in new[] { typeof(ITabletRunRepository), typeof(ITabletOutboundFileRepository), typeof(ITabletTaskTransferRepository), typeof(ITabletEventRepository), typeof(ITabletInboundRepository), typeof(ITabletAttachmentRepository), typeof(IKnownEmployeeNumbers), typeof(ITabletStepLock) })
        {
            scope.ServiceProvider.GetRequiredService(type).Should().NotBeNull(type.Name);
        }
    }

    [Fact]
    public void Sperrschluessel_ist_fest_und_je_Mandant_verschieden()
    {
        var tenant = Guid.Parse("11111111-2222-3333-4444-555555555555");

        TabletStepLock.LockKey(tenant, "tablet-outbound").Should().Be(TabletStepLock.LockKey(tenant, "tablet-outbound"));
        TabletStepLock.LockKey(tenant, "tablet-outbound").Should().NotBe(TabletStepLock.LockKey(tenant, "tablet-inbound"));
        TabletStepLock.LockKey(Guid.Empty, "tablet-outbound").Should().NotBe(TabletStepLock.LockKey(tenant, "tablet-outbound"));
    }

    [Fact]
    public void Ohne_Mandant_wird_nichts_gespeichert()
    {
        var entity = TabletKeyCounter.Create(Guid.NewGuid(), ExternalKeyKinds.Item, 1);

        ((ITenantStamp)entity).TenantId.Should().Be(Guid.Empty, "der Mandant wird erst beim Speichern gesetzt");
    }
}
#endif
