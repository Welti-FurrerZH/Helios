#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Notifications;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Notifications;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Modules.Warehouse.Tests.Wms.Portal.Orders;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using HeliosError = Helios.Shared.Application.Errors.Error;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Notifications;

/// <summary>
/// Infrastruktur der Ausgangsliste ohne Datenbank: SQL-Text der Abfragen (Filter, Sortierung, Grenze, Indexspalten),
/// Zwischenstand des Versandlaufs und Registrierung. Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class PortalNotificationInfrastructureTests
{
    private static readonly Guid Key = Guid.Parse("0190a000-0000-7000-8000-00000000abcd");

    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void The_internal_list_reads_one_client_newest_first_at_most_200()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = PortalNotificationReader.Query(context.Set<PortalNotification>(), PortalOrderTestKit.ClientId, null, 10_000).ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_portal_notifications");
        Where(sql).Should().Contain("wms_client_id = @").And.Contain("tenant_id = @").And.NotContain("status");
        sql.Should().Contain("created_at DESC");
        sql.Should().Contain("LIMIT @").And.Contain("='200'");
    }

    [Fact]
    public void The_internal_list_filters_by_status_when_asked()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = PortalNotificationReader.Query(context.Set<PortalNotification>(), PortalOrderTestKit.ClientId, PortalNotificationStatus.Failed, 0).ToQueryString();

        Where(sql).Should().Contain("wms_client_id = @").And.Contain("status = @");
        sql.Should().Contain("='3'");
    }

    [Fact]
    public void The_internal_list_shows_no_addresses_or_contents()
    {
        var notification = PortalNotification.ForOrder(
            PortalOrderTestKit.TenantId,
            PortalOrderTestKit.ClientId,
            PortalNotificationKind.Confirmation,
            PortalNotificationVariant.New,
            false,
            PortalOrderTestKit.OrderId,
            PortalOrderTestKit.TaskId,
            PortalOrderTestKit.AccountId,
            new PortalNotificationSnapshot("150-00123", 1, "Umzug", 2261104003L, "anna@example.ch", PortalOrderTestKit.Today, null),
            PortalOrderTestKit.Now);

        var dto = PortalNotificationReader.ToDto(notification);

        dto.OrderNumber.Should().Be("150-00123");
        dto.ToString().Should().NotContain("anna@example.ch").And.NotContain("Umzug");
    }

    [Fact]
    public void A_replay_is_searched_only_for_the_account_the_kind_and_the_key_over_the_account_index()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var since = PortalOrderTestKit.Now - PortalOrderEvents.ReplayWindow;

        var sql = PortalOrderReplays.Query(
            context.Set<PortalEvent>(), PortalOrderTestKit.AccountId.Value, PortalOrderEvents.Created, PortalOrderEvents.OperationMarker(Key), since).ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_portal_events");
        Where(sql).Should().Contain("account_id = @").And.Contain("at >= @").And.Contain("kind = @").And.Contain("detail");
        sql.Should().Contain("at DESC").And.Contain("LIMIT ");
        sql.Should().Contain("op:" + Key.ToString("N"));
    }

    [Fact]
    public void A_replay_is_recognised_for_seven_days_by_the_end_of_the_detail()
    {
        PortalOrderEvents.ReplayWindow.Should().Be(TimeSpan.FromDays(7));
        PortalOrderEvents.Detail("150-00123", Key).Should().EndWith(PortalOrderEvents.OperationMarker(Key));
    }

    [Fact]
    public async Task Without_a_key_there_is_no_replay_and_no_query()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var replays = new PortalOrderReplays(context, new PortalTestClock(PortalOrderTestKit.Now));

        var found = await replays.FindAsync(PortalOrderTestKit.AccountId, PortalOrderEvents.Created, Guid.Empty, CancellationToken.None);

        found.Should().BeNull();
    }

    [Fact]
    public void Unsent_mails_of_an_order_are_read_over_the_order_index_and_bounded()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = PortalOrderNotifications.Query(context.Set<PortalNotification>(), PortalOrderTestKit.OrderId).ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_portal_notifications");
        Where(sql).Should().Contain("order_id = @").And.Contain("status").And.Contain("kind").And.Contain("tenant_id = @");
        sql.Should().Contain("LIMIT @").And.Contain("='200'");
    }

    [Fact]
    public async Task Unsent_mails_without_an_order_are_none()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var unsent = await new PortalOrderNotifications(context).ListUnsentAsync(Guid.Empty, CancellationToken.None);

        unsent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_failed_save_becomes_a_result_and_forgets_the_tracked_objects()
    {
        using var context = FailingContext(new InvalidOperationException("Verbindung verloren"));
        context.Add(Notification());

        var result = await new PortalNotificationCheckpoint(context).CommitAsync(CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle(error => error is BusinessRuleError && ((HeliosError)error).Code == PortalNotificationCheckpoint.SaveFailedCode);
        result.Errors[0].Message.Should().NotContain("Verbindung");
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task A_concurrent_change_becomes_a_conflict_and_forgets_the_tracked_objects()
    {
        using var context = FailingContext(new ConcurrencyConflictException(nameof(PortalNotification), Guid.Empty));
        context.Add(Notification());

        var result = await new PortalNotificationCheckpoint(context).CommitAsync(CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is ConflictError && ((HeliosError)error).Code == PortalNotificationCheckpoint.SaveFailedCode);
        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task Stopping_while_saving_is_not_turned_into_a_result()
    {
        using var context = FailingContext(new OperationCanceledException());
        context.Add(Notification());

        var commit = () => new PortalNotificationCheckpoint(context).CommitAsync(CancellationToken.None);

        await commit.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void Discard_forgets_the_tracked_objects()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        context.Add(Notification());

        new PortalNotificationCheckpoint(context).Discard();

        context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public void The_registration_keeps_an_earlier_part_1_and_adds_the_service_once()
    {
        var services = new ServiceCollection();
        var intake = Substitute.For<IWmsPortalOrderIntake>();
        services.AddScoped(_ => intake);

        services.AddWmsPortalOrders();
        services.AddWmsPortalOrders();

        services.Count(descriptor => descriptor.ServiceType == typeof(IHostedService)).Should().Be(1);
        services.Count(descriptor => descriptor.ServiceType == typeof(IWmsPortalOrderIntake)).Should().Be(1);
        services.Count(descriptor => descriptor.ServiceType == typeof(IWmsPortalOrderDirectory)).Should().Be(1);
        services.Single(descriptor => descriptor.ServiceType == typeof(IPortalOrderNotifications)).ImplementationType.Should().Be<PortalOrderNotifications>();
        services.Single(descriptor => descriptor.ServiceType == typeof(IPortalMailComposer)).ImplementationType.Should().Be<PortalMailComposer>();
        services.Single(descriptor => descriptor.ServiceType == typeof(IPortalNotificationCheckpoint)).ImplementationType.Should().Be<PortalNotificationCheckpoint>();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<IWmsPortalOrderIntake>().Should().BeSameAs(intake);
        scope.ServiceProvider.GetRequiredService<IWmsPortalOrderDirectory>().Should().BeOfType<UnavailableWmsPortalOrders>();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("Development", false)]
    public void The_registered_service_is_on_outside_development(string? environment, bool expected)
    {
        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<IBackgroundRunner>());
        services.AddSingleton(new PortalSettings());
        services.AddSingleton<IDateTimeProvider>(new PortalTestClock(PortalOrderTestKit.Now));
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        if (environment is not null)
        {
            var host = Substitute.For<IHostEnvironment>();
            host.EnvironmentName.Returns(environment);
            services.AddSingleton(host);
        }

        services.AddWmsPortalOrders();
        using var provider = services.BuildServiceProvider();

        var worker = provider.GetServices<IHostedService>().Should().ContainSingle().Which.Should().BeOfType<PortalNotificationWorker>().Subject;
        worker.IsEnabled.Should().Be(expected);
    }

    private static PortalNotification Notification() =>
        PortalNotification.ForAccount(PortalOrderTestKit.TenantId, PortalOrderTestKit.ClientId, PortalNotificationKind.Invitation, PortalOrderTestKit.AccountId, PortalOrderTestKit.Now);

    /// <summary>Kontext, dessen Speichern vor jeder Verbindung mit <paramref name="exception"/> scheitert.</summary>
    private static WarehouseDbContext FailingContext(Exception exception)
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(true);
        tenantContext.CurrentTenant.Returns(new TenantId(WarehouseStockModelTests.Tenant));
        var options = new DbContextOptionsBuilder<WarehouseDbContext>()
            .UseNpgsql("Host=localhost;Database=helios_model_only")
            .AddInterceptors(new FailingSave(exception))
            .Options;
        return new WarehouseDbContext(options, tenantContext);
    }

    private sealed class FailingSave(Exception exception) : SaveChangesInterceptor
    {
        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result) => throw exception;

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default) => throw exception;
    }
}
#endif
