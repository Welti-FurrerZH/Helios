using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Notifications;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Notifications;
using Helios.Modules.Warehouse.Tests.Wms.Portal.Orders;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using HeliosError = Helios.Shared.Application.Errors.Error;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Notifications;

/// <summary>Versandlauf, «Erneut senden», «Abbrechen» und Versanddienst (WR-P55, WR-P61, 5.11).</summary>
public sealed class PortalNotificationRunTests
{
    private readonly MemoryPortalNotifications _notifications = new();
    private readonly IPortalMailComposer _composer = Substitute.For<IPortalMailComposer>();
    private readonly IMailSender _mailSender = Substitute.For<IMailSender>();
    private readonly IPortalNotificationCheckpoint _checkpoint = Substitute.For<IPortalNotificationCheckpoint>();
    private readonly MemoryPortalEventLog _events = new();
    private readonly PortalSettings _settings = new() { MailFrom = "portal@example.ch", DispositionMail = "dispo@example.ch" };
    private readonly PortalTestClock _clock = new(PortalOrderTestKit.Now);
    private readonly IWmsClientDirectory _clients = Substitute.For<IWmsClientDirectory>();

    public PortalNotificationRunTests()
    {
        _checkpoint.CommitAsync(Arg.Any<CancellationToken>()).Returns(Result.Ok());
        _mailSender.SendAsync(Arg.Any<MailMessage>(), Arg.Any<CancellationToken>()).Returns(Result.Ok());
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)null);
    }

    [Fact]
    public async Task Run_sends_due_mails_with_the_copy_among_the_recipients_and_saves_after_each()
    {
        var notification = Due();
        _composer.ComposeAsync(notification, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new PortalMail(["a@example.ch"], ["c@example.ch"], "Betreff", "<p>Text</p>", null)));

        var result = await Runner().Handle(new RunPortalNotifications(50), CancellationToken.None);

        result.Value.Should().Be(1);
        notification.Status.Should().Be(PortalNotificationStatus.Sent);
        await _mailSender.Received(1).SendAsync(
            Arg.Is<MailMessage>(mail => mail.From == "portal@example.ch" && mail.To.SequenceEqual(new[] { "a@example.ch", "c@example.ch" })),
            Arg.Any<CancellationToken>());
        await _checkpoint.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Run_without_the_right_is_forbidden()
    {
        var runner = new RunPortalNotificationsHandler(
            _notifications, _composer, _mailSender, _checkpoint, _events, _settings, _clock, new PortalTestUser(), NullLogger<RunPortalNotificationsHandler>.Instance);

        var result = await runner.Handle(new RunPortalNotifications(50), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is ForbiddenError);
    }

    [Fact]
    public async Task A_failed_pdf_is_retried_later_and_after_six_attempts_marked_failed_with_an_event_wf_p18()
    {
        var notification = Due();
        _composer.ComposeAsync(notification, Arg.Any<CancellationToken>())
            .Returns(Result.Fail<PortalMail>(new BusinessRuleError(PortalMailCodes.PdfFailed, "PDF")));

        await Runner().Handle(new RunPortalNotifications(50), CancellationToken.None);

        notification.Status.Should().Be(PortalNotificationStatus.Pending);
        notification.LastError.Should().Be(PortalMailCodes.PdfFailed);
        notification.NextAttemptAt.Should().BeAfter(PortalOrderTestKit.Now);
        await _mailSender.DidNotReceiveWithAnyArgs().SendAsync(default!, default);

        for (var attempt = 2; attempt <= PortalLimits.MaxNotificationAttempts; attempt++)
        {
            _clock.UtcNow = notification.NextAttemptAt!.Value;
            await Runner().Handle(new RunPortalNotifications(50), CancellationToken.None);
        }

        notification.Status.Should().Be(PortalNotificationStatus.Failed);
        _events.Entries.Should().ContainSingle(entry =>
            entry.Kind == PortalEventKinds.NotificationFailed && entry.SubjectId == notification.Id.Value && entry.Detail == PortalMailCodes.PdfFailed);
    }

    [Fact]
    public async Task A_mail_server_error_is_retried()
    {
        var notification = Due();
        _composer.ComposeAsync(notification, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new PortalMail(["a@example.ch"], [], "Betreff", "<p>Text</p>", null)));
        _mailSender.SendAsync(Arg.Any<MailMessage>(), Arg.Any<CancellationToken>()).Returns(Result.Fail(new HeliosError("mail.smtp_failed", "SMTP")));

        var result = await Runner().Handle(new RunPortalNotifications(50), CancellationToken.None);

        result.Value.Should().Be(0);
        notification.Status.Should().Be(PortalNotificationStatus.Pending);
        notification.Attempts.Should().Be(1);
        notification.LastError.Should().Be("mail.smtp_failed");
    }

    [Fact]
    public async Task An_exception_while_composing_counts_as_a_failed_attempt_and_the_later_mails_still_go()
    {
        var broken = Due();
        var fine = Due();
        _composer.ComposeAsync(broken, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<Result<PortalMail>>(new InvalidOperationException("Port nicht erreichbar")));
        _composer.ComposeAsync(fine, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new PortalMail(["a@example.ch"], [], "Betreff", "<p>Text</p>", null)));

        var result = await Runner().Handle(new RunPortalNotifications(50), CancellationToken.None);

        result.Value.Should().Be(1);
        fine.Status.Should().Be(PortalNotificationStatus.Sent);
        broken.Status.Should().Be(PortalNotificationStatus.Pending);
        broken.Attempts.Should().Be(1);
        broken.LastError.Should().Be(PortalMailCodes.Unexpected);
        broken.NextAttemptAt.Should().BeAfter(PortalOrderTestKit.Now);
        _checkpoint.Received(2).Discard();
        await _checkpoint.Received(2).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_exception_while_sending_six_times_ends_failed_with_an_event()
    {
        var notification = Due();
        _composer.ComposeAsync(notification, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new PortalMail(["a@example.ch"], [], "Betreff", "<p>Text</p>", null)));
        _mailSender.SendAsync(Arg.Any<MailMessage>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<Result>(new TaskCanceledException("Zeitüberschreitung des Mailservers")));

        for (var attempt = 1; attempt <= PortalLimits.MaxNotificationAttempts; attempt++)
        {
            await Runner().Handle(new RunPortalNotifications(50), CancellationToken.None);
            _clock.UtcNow = notification.NextAttemptAt ?? _clock.UtcNow;
        }

        notification.Status.Should().Be(PortalNotificationStatus.Failed);
        _events.Entries.Should().ContainSingle(entry =>
            entry.Kind == PortalEventKinds.NotificationFailed && entry.SubjectId == notification.Id.Value && entry.Detail == PortalMailCodes.Unexpected);
    }

    [Fact]
    public async Task Stopping_the_run_is_not_counted_as_a_failed_attempt()
    {
        var notification = Due();
        using var stop = new CancellationTokenSource();
        _composer.ComposeAsync(notification, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            stop.Cancel();
            return Task.FromException<Result<PortalMail>>(new OperationCanceledException(stop.Token));
        });

        var run = () => Runner().Handle(new RunPortalNotifications(50), stop.Token);

        await run.Should().ThrowAsync<OperationCanceledException>();
        notification.Attempts.Should().Be(0);
        notification.Status.Should().Be(PortalNotificationStatus.Pending);
    }

    [Fact]
    public async Task A_failed_save_counts_as_not_sent_and_the_run_goes_on()
    {
        Due();
        Due();
        _composer.ComposeAsync(Arg.Any<PortalNotification>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new PortalMail(["a@example.ch"], [], "Betreff", "<p>Text</p>", null)));
        _checkpoint.CommitAsync(Arg.Any<CancellationToken>())
            .Returns(Result.Fail(new ConflictError("warehouse.wms.portal.notification_save_failed", "Gleichzeitig geändert.")), Result.Ok());

        var result = await Runner().Handle(new RunPortalNotifications(50), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(1);
        await _mailSender.Received(2).SendAsync(Arg.Any<MailMessage>(), Arg.Any<CancellationToken>());
        await _checkpoint.Received(2).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_list_needs_the_view_right_and_hides_foreign_clients()
    {
        var reader = Substitute.For<IPortalNotificationReader>();
        var entry = new PortalNotificationDto(
            Guid.NewGuid(), PortalNotificationKind.Confirmation, PortalNotificationVariant.New, "150-00123", PortalNotificationStatus.Failed, 6, "pdf_failed",
            PortalOrderTestKit.Now, null);
        reader.ListAsync(PortalOrderTestKit.ClientId, PortalNotificationStatus.Failed, PortalNotificationLimits.MaxListed, Arg.Any<CancellationToken>())
            .Returns([entry]);
        var query = new ListPortalNotifications(PortalOrderTestKit.ClientId, PortalNotificationStatus.Failed);

        var listed = await new ListPortalNotificationsHandler(reader, _clients, new PortalTestUser(WmsPermissions.PortalAccessView))
            .Handle(query, CancellationToken.None);
        var forbidden = await new ListPortalNotificationsHandler(reader, _clients, new PortalTestUser(WmsPermissions.PortalAccessEdit))
            .Handle(query, CancellationToken.None);
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { PortalOrderTestKit.OtherClientId });
        var foreign = await new ListPortalNotificationsHandler(reader, _clients, new PortalTestUser(WmsPermissions.PortalAccessView))
            .Handle(query, CancellationToken.None);

        listed.Value.Should().Equal(entry);
        forbidden.Errors.Should().ContainSingle(error => error is ForbiddenError);
        foreign.Errors.Should().ContainSingle(error => error is NotFoundError);
        await reader.Received(1).ListAsync(Arg.Any<Guid>(), Arg.Any<PortalNotificationStatus?>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_obsolete_mail_is_cancelled()
    {
        var notification = Due();
        _composer.ComposeAsync(notification, Arg.Any<CancellationToken>())
            .Returns(Result.Fail<PortalMail>(new BusinessRuleError(PortalMailCodes.Obsolete, "Konto deaktiviert")));

        await Runner().Handle(new RunPortalNotifications(50), CancellationToken.None);

        notification.Status.Should().Be(PortalNotificationStatus.Cancelled);
        _events.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Mails_not_yet_due_wait()
    {
        var notification = Due();
        _composer.ComposeAsync(notification, Arg.Any<CancellationToken>())
            .Returns(Result.Fail<PortalMail>(new BusinessRuleError(PortalMailCodes.PdfFailed, "PDF")));
        await Runner().Handle(new RunPortalNotifications(50), CancellationToken.None);
        _composer.ClearReceivedCalls();

        await Runner().Handle(new RunPortalNotifications(50), CancellationToken.None);

        await _composer.DidNotReceiveWithAnyArgs().ComposeAsync(default!, default);
    }

    [Fact]
    public async Task Resend_puts_a_failed_mail_back_and_refuses_others_with_409_wr_p55()
    {
        var failed = Due();
        for (var attempt = 0; attempt < PortalLimits.MaxNotificationAttempts; attempt++)
        {
            failed.MarkAttemptFailed(PortalOrderTestKit.Now, PortalMailCodes.MailFailed);
        }

        var pending = Due();
        var handler = new ResendPortalNotificationHandler(_notifications, _clients, Editor(), _clock);

        var resent = await handler.Handle(new ResendPortalNotification(failed.Id.Value), CancellationToken.None);
        var refused = await handler.Handle(new ResendPortalNotification(pending.Id.Value), CancellationToken.None);

        resent.IsSuccess.Should().BeTrue();
        failed.Status.Should().Be(PortalNotificationStatus.Pending);
        failed.Attempts.Should().Be(0);
        refused.Errors.Should().ContainSingle(error => error is ConflictError);
    }

    [Fact]
    public async Task Cancel_stops_a_pending_mail()
    {
        var pending = Due();

        var result = await new CancelPortalNotificationHandler(_notifications, _clients, Editor(), _clock)
            .Handle(new CancelPortalNotification(pending.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        pending.Status.Should().Be(PortalNotificationStatus.Cancelled);
    }

    [Fact]
    public async Task Resend_and_cancel_need_the_edit_right_and_hide_foreign_clients()
    {
        var pending = Due();
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { PortalOrderTestKit.OtherClientId });

        var foreign = await new CancelPortalNotificationHandler(_notifications, _clients, Editor(), _clock)
            .Handle(new CancelPortalNotification(pending.Id.Value), CancellationToken.None);
        var forbidden = await new CancelPortalNotificationHandler(_notifications, _clients, new PortalTestUser(WmsPermissions.PortalAccessView), _clock)
            .Handle(new CancelPortalNotification(pending.Id.Value), CancellationToken.None);

        foreign.Errors.Should().ContainSingle(error => error is NotFoundError);
        forbidden.Errors.Should().ContainSingle(error => error is ForbiddenError);
        pending.Status.Should().Be(PortalNotificationStatus.Pending);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void The_service_is_off_in_development_and_on_elsewhere_unless_configured(bool isDevelopment, bool expected)
    {
        var settings = PortalNotificationWorker.ResolveEnabled(new PortalSettings(), isDevelopment);

        settings.Notifications.Enabled.Should().Be(expected);
    }

    [Fact]
    public void An_explicit_setting_wins()
    {
        var settings = new PortalSettings();
        settings.Notifications.Enabled = false;

        PortalNotificationWorker.ResolveEnabled(settings, isDevelopment: false).Notifications.Enabled.Should().BeFalse();
    }

    [Fact]
    public async Task A_disabled_service_does_not_run()
    {
        var runner = Substitute.For<IBackgroundRunner>();
        var settings = new PortalSettings();
        settings.Notifications.Enabled = false;
        var worker = new PortalNotificationWorker(runner, settings, _clock, NullLogger<PortalNotificationWorker>.Instance);

        var sent = await worker.RunOnceAsync(CancellationToken.None);

        sent.Should().Be(0);
        await runner.DidNotReceiveWithAnyArgs().RunForEachTenantAsync(default!, default!, default!, default);
    }

    [Fact]
    public void The_service_keeps_interval_and_batch_within_bounds()
    {
        var settings = new PortalSettings();
        settings.Notifications.IntervalSeconds = 1;
        settings.Notifications.BatchSize = 10_000;
        var worker = new PortalNotificationWorker(Substitute.For<IBackgroundRunner>(), settings, _clock, NullLogger<PortalNotificationWorker>.Instance);

        worker.Interval.Should().Be(TimeSpan.FromSeconds(PortalNotificationWorker.MinimumIntervalSeconds));
        worker.BatchSize.Should().Be(PortalNotificationLimits.MaxTake);
    }

    private static PortalTestUser Editor() => new(WmsPermissions.PortalAccessEdit, WmsPermissions.PortalAccessView);

    private PortalNotification Due()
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
            new PortalNotificationSnapshot("150-00123", 1, "Umzug", 2612001L, "anna@example.ch", PortalOrderTestKit.Today, null),
            PortalOrderTestKit.Now);
        _notifications.Add(notification);
        return notification;
    }

    private RunPortalNotificationsHandler Runner() => new(
        _notifications,
        _composer,
        _mailSender,
        _checkpoint,
        _events,
        _settings,
        _clock,
        new PortalTestUser(WmsPermissions.PortalAccessEdit),
        NullLogger<RunPortalNotificationsHandler>.Instance);
}
