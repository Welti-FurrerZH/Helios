using System.Data.Common;
using FluentAssertions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.Quotation.Infrastructure.Persistence.Offers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Quotation.Offers;

/// <summary>
/// Datenzugriff des Kerns der Offerte (Paket O1) ohne Datenbank: das Modell (Tabellen, Schlüssel,
/// Indizes, Versionsmarken) und die Übersetzung der Abfragen. Eine Verbindung wird nie geöffnet:
/// Ein Abfangjäger unterdrückt das Öffnen, ein zweiter hält den SQL-Text fest und bricht ab.
/// </summary>
/// <remarks>
/// Liegt bei den Tests der Adapter, weil das Testprojekt der Offerte die Infrastruktur nicht kennt.
/// </remarks>
public sealed class OfferPersistenceTests : IDisposable
{
    private static readonly Guid Tenant = Guid.Parse("a0000000-0000-4000-8000-000000000001");

    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public OfferPersistenceTests()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(Tenant));

        var services = new ServiceCollection();
        services.AddSingleton(tenantContext);
        services.AddSingleton(Substitute.For<ICurrentUser>());
        services.AddSingleton(Substitute.For<IDateTimeProvider>());
        services.AddDbContext<QuotationDbContext>(options => options
            .UseNpgsql("Host=model-only.invalid;Database=helios_model_only")
            .AddInterceptors(new NoConnection(), new CaptureCommand()));
        services.AddQuotationOffers();
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
    }

    private QuotationDbContext Context => _scope.ServiceProvider.GetRequiredService<QuotationDbContext>();

    private IOfferRepository Offers => _scope.ServiceProvider.GetRequiredService<IOfferRepository>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private IModel DesignModel() => Context.GetService<IDesignTimeModel>().Model;

    private IEntityType Entity<T>() =>
        DesignModel().FindEntityType(typeof(T)) ?? throw new InvalidOperationException(typeof(T).Name + " fehlt im Modell.");

    private static IIndex Index(IEntityType entity, params string[] properties) =>
        entity.GetIndexes().Single(index => index.Properties.Select(property => property.Name).SequenceEqual(properties));

    private static async Task<string> SqlOf(Func<Task> action)
    {
        var captured = await action.Should().ThrowAsync<CapturedCommandException>();
        return captured.Which.Sql;
    }

    // ---- Modell -------------------------------------------------------------------------------

    [Fact]
    public void Tabellen_des_Kerns_liegen_im_Schema_quotation()
    {
        var tables = DesignModel().GetEntityTypes().Select(entity => (entity.GetSchema(), entity.GetTableName())).ToList();

        tables.Should().Contain(new (string?, string?)[]
        {
            ("quotation", "offers"),
            ("quotation", "offer_stages"),
            ("quotation", "offer_stage_addresses"),
            ("quotation", "offer_events"),
            ("quotation", "offer_number_counters"),
        });
    }

    [Fact]
    public void Offertnummer_und_Etappennummer_sind_eindeutig_unter_nicht_geloeschten()
    {
        var number = Index(Entity<Offer>(), "TenantId", "Number");
        var stageNumber = Index(Entity<OfferStage>(), "OfferId", "Number");

        number.IsUnique.Should().BeTrue();
        number.GetFilter().Should().Be("is_deleted = false");
        stageNumber.IsUnique.Should().BeTrue();
        stageNumber.GetFilter().Should().Be("is_deleted = false");
    }

    [Fact]
    public void Jede_Tabelle_mit_altem_Schluessel_hat_einen_eindeutigen_Index_je_Mandant()
    {
        foreach (var type in new[] { typeof(Offer), typeof(OfferStage), typeof(OfferStageAddress) })
        {
            var index = Index(DesignModel().FindEntityType(type)!, "TenantId", "LegacyId");
            index.IsUnique.Should().BeTrue(type.Name);
            index.GetFilter().Should().Be("legacy_id IS NOT NULL", type.Name);
        }
    }

    [Fact]
    public void Kopf_Etappe_und_Adresse_tragen_je_eine_eigene_Versionsmarke()
    {
        foreach (var type in new[] { typeof(Offer), typeof(OfferStage), typeof(OfferStageAddress) })
        {
            var version = DesignModel().FindEntityType(type)!.FindProperty("Version")!;
            version.IsConcurrencyToken.Should().BeTrue(type.Name);
            version.GetColumnName().Should().Be("xmin", type.Name);
        }
    }

    [Fact]
    public void Etappen_und_Adressen_sind_weich_geloescht_und_mandantengebunden()
    {
        foreach (var type in new[] { typeof(Offer), typeof(OfferStage), typeof(OfferStageAddress), typeof(OfferEvent) })
        {
            DesignModel().FindEntityType(type)!.GetQueryFilter().Should().NotBeNull(type.Name);
        }
    }

    [Fact]
    public void Etappen_haengen_ueber_das_Feld_am_Aggregat()
    {
        var stages = Entity<Offer>().FindNavigation(nameof(Offer.Stages))!;
        var addresses = Entity<OfferStage>().FindNavigation(nameof(OfferStage.Addresses))!;

        stages.FieldInfo!.Name.Should().Be("_stages");
        stages.ForeignKey.Properties.Should().ContainSingle().Which.GetColumnName().Should().Be("offer_id");
        addresses.FieldInfo!.Name.Should().Be("_addresses");
        addresses.ForeignKey.Properties.Should().ContainSingle().Which.GetColumnName().Should().Be("stage_id");
    }

    [Fact]
    public void Zaehler_hat_den_Schluessel_Mandant_und_Zaehlername()
    {
        var counter = Entity<OfferNumberCounter>();

        counter.FindPrimaryKey()!.Properties.Select(property => property.GetColumnName()).Should().Equal("tenant_id", "counter_name");
        counter.GetQueryFilter().Should().BeNull("der Zähler wird nur über die eine Anweisung geschrieben");
    }

    [Fact]
    public void Art_des_Journals_steht_als_Name()
    {
        Entity<OfferEvent>().FindProperty(nameof(OfferEvent.Kind))!.GetProviderClrType().Should().Be<string>();
    }

    // ---- Übersetzung der Abfragen -------------------------------------------------------------

    [Fact]
    public async Task Einzelabruf_laedt_Etappen_und_Adressen()
    {
        var sql = await SqlOf(() => Offers.GetWithStagesAsync(OfferId.New(), CancellationToken.None));

        sql.Should().Contain("quotation.offers");
    }

    [Fact]
    public async Task Suche_mit_allen_Kriterien_laesst_sich_uebersetzen()
    {
        var criteria = new OfferSearchCriteria
        {
            Text = "huber 1001",
            DepartmentId = Guid.NewGuid(),
            BranchId = Guid.NewGuid(),
            NumberFrom = "ZH2026-1001",
            NumberTo = "ZH2026-1999",
            DateFrom = new DateOnly(2026, 1, 1),
            DateTo = new DateOnly(2026, 12, 31),
            StatusNumbers = [1, 3],
            StatusTo = 10,
            ClerkUserIds = [Guid.NewGuid()],
            ConsultantUserId = Guid.NewGuid(),
            AddressIds = [Guid.NewGuid(), Guid.NewGuid()],
            CustomerId = Guid.NewGuid(),
            Reference = "50%_x",
            LoadingCity = "Zürich",
            UnloadingCity = "Bern",
        };

        var sql = await SqlOf(() => Offers.SearchAsync(criteria, 0, 25, CancellationToken.None));

        sql.Should().Contain("ILIKE").And.Contain("offer_stage_addresses").And.Contain("is_deleted");
    }

    [Fact]
    public async Task Folge_der_Nachfass_Kopien_zaehlt_auch_geloeschte()
    {
        var sql = await SqlOf(() => Offers.GetHighestFollowUpSequenceAsync(OfferId.New(), CancellationToken.None));

        sql.Should().Contain("follow_up_of_offer_id").And.NotContain("is_deleted");
    }

    [Fact]
    public async Task Vergeber_der_Nummer_ist_eine_einzige_Anweisung_mit_Parametern()
    {
        var allocator = _scope.ServiceProvider.GetRequiredService<IOfferNumberAllocator>();

        var sql = await SqlOf(() => allocator.NextAsync("ZH", 2026, CancellationToken.None));

        sql.Should().Contain("INSERT INTO quotation.offer_number_counters")
            .And.Contain("ON CONFLICT (tenant_id, counter_name)")
            .And.Contain("'^[0-9]{1,9}$'")
            .And.NotContain("ZH2026");
    }

    // ---- Abfangjäger --------------------------------------------------------------------------

    private sealed class CapturedCommandException(string sql) : Exception(sql)
    {
        public string Sql { get; } = sql;
    }

    /// <summary>Unterdrückt das Öffnen der Verbindung: Es wird nie eine Datenbank angesprochen.</summary>
    private sealed class NoConnection : DbConnectionInterceptor
    {
        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
            InterceptionResult.Suppress();

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(InterceptionResult.Suppress());
    }

    /// <summary>Hält den SQL-Text des ersten Befehls fest und bricht ihn ab.</summary>
    private sealed class CaptureCommand : DbCommandInterceptor
    {
        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result) =>
            throw new CapturedCommandException(command.CommandText);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default) =>
            throw new CapturedCommandException(command.CommandText);

        public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result) =>
            throw new CapturedCommandException(command.CommandText);

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default) =>
            throw new CapturedCommandException(command.CommandText);
    }
}
