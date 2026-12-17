using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;
using HeliosError = Helios.Shared.Application.Errors.Error;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Orders;

/// <summary>Erfassen, Ändern, Löschen im Portal (WR-P23, WR-P40 bis WR-P45, WR-P50 bis WR-P52, WR-P56, WR-P61).</summary>
public sealed class PortalOrderCommandTests
{
    private static readonly Guid Key = Guid.Parse("0190a000-0000-7000-8000-00000000abcd");

    private static readonly byte[] PdfBytes = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37];

    [Fact]
    public async Task Create_without_a_portal_session_is_unauthorized()
    {
        var kit = new PortalOrderTestKit();

        var result = await kit.CreateHandler().Handle(new CreatePortalOrder(PortalOrderTestKit.Input(), Key), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is UnauthorizedError);
        await kit.Intake.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task Create_without_the_function_orders_edit_is_forbidden()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersRead);

        var result = await kit.CreateHandler().Handle(new CreatePortalOrder(PortalOrderTestKit.Input(), Key), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is ForbiddenError);
        kit.Notifications.Items.Should().BeEmpty();
    }

    [Theory]
    [InlineData(99)]
    [InlineData(21)]
    [InlineData(0)]
    public async Task Create_accepts_only_status_14_or_15(int status)
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);

        var result = await kit.CreateHandler().Handle(new CreatePortalOrder(PortalOrderTestKit.Input(status), Key), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is BusinessRuleError && ((BusinessRuleError)error).Code == "warehouse.wms.portal.status_invalid");
        await kit.Intake.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task Create_hands_the_order_to_part_1_for_the_own_client_and_queues_two_mails_in_the_same_save()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        kit.IntakeCreates(PortalOrderTestKit.Reference());

        var result = await kit.CreateHandler().Handle(new CreatePortalOrder(PortalOrderTestKit.Input(), Key), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new PortalOrderSaved(PortalOrderTestKit.OrderId, 7u, "150-00123", 2612001L, 15));
        await kit.Intake.Received(1).CreateAsync(
            PortalOrderTestKit.ClientId,
            Arg.Any<WmsPortalOrderInput>(),
            new WmsOrderOrigin(PortalOrderTestKit.AccountId.Value, Key),
            Arg.Any<CancellationToken>());
        kit.Notifications.Items.Select(item => item.Kind).Should()
            .Equal(PortalNotificationKind.Confirmation, PortalNotificationKind.DispositionNotice);
        kit.Notifications.Items.Should().OnlyContain(item =>
            item.Variant == PortalNotificationVariant.New
            && !item.IsUrgent
            && item.TenantId == PortalOrderTestKit.TenantId
            && item.WmsClientId == PortalOrderTestKit.ClientId
            && item.OrderId == PortalOrderTestKit.OrderId
            && item.Snapshot!.OrderNumber == "150-00123"
            && item.Snapshot.ResponsibleUserId == PortalOrderTestKit.ResponsibleId);
        kit.Events.Entries.Should().ContainSingle(entry =>
            entry.Kind == PortalOrderEvents.Created
            && entry.SubjectId == PortalOrderTestKit.OrderId
            && entry.Detail == "150-00123 op:" + Key.ToString("N"));
    }

    [Fact]
    public async Task Create_of_a_reservation_queues_reservation_mails_wf_p05()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        kit.IntakeCreates(PortalOrderTestKit.Reference(taskStatus: 14));

        var result = await kit.CreateHandler().Handle(new CreatePortalOrder(PortalOrderTestKit.Input(14), Key), CancellationToken.None);

        result.Value.PortalStatus.Should().Be(14);
        kit.Notifications.Items.Should().HaveCount(2).And.OnlyContain(item => item.Variant == PortalNotificationVariant.Reservation);
    }

    [Fact]
    public async Task Create_for_today_is_urgent_wr_p49()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        kit.IntakeCreates(PortalOrderTestKit.Reference(executionDate: PortalOrderTestKit.Today));

        await kit.CreateHandler().Handle(new CreatePortalOrder(PortalOrderTestKit.Input(executionDate: PortalOrderTestKit.Today), Key), CancellationToken.None);

        kit.Notifications.Items.Should().OnlyContain(item => item.IsUrgent);
    }

    [Fact]
    public async Task Create_sent_twice_gives_the_same_order_without_new_mails_wr_p42()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        kit.Replays.FindAsync(PortalOrderTestKit.AccountId, PortalOrderEvents.Created, Key, Arg.Any<CancellationToken>())
            .Returns(PortalOrderTestKit.OrderId);
        kit.KnowsOrder();

        var result = await kit.CreateHandler().Handle(new CreatePortalOrder(PortalOrderTestKit.Input(), Key), CancellationToken.None);

        result.Value.OrderId.Should().Be(PortalOrderTestKit.OrderId);
        await kit.Intake.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default!, default);
        kit.Notifications.Items.Should().BeEmpty();
        kit.Events.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_takes_the_document_type_from_the_first_bytes_wr_p45()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        kit.IntakeCreates(PortalOrderTestKit.Reference());
        var input = PortalOrderTestKit.Input(documents: [new WmsPortalOrderDocument("Plan", "plan.pdf", "text/plain", PdfBytes)]);

        await kit.CreateHandler().Handle(new CreatePortalOrder(input, Key), CancellationToken.None);

        await kit.Intake.Received(1).CreateAsync(
            PortalOrderTestKit.ClientId,
            Arg.Is<WmsPortalOrderInput>(sent => sent.Documents.Single().ContentType == "application/pdf"),
            Arg.Any<WmsOrderOrigin>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_refuses_documents_that_are_neither_pdf_nor_image_wr_p45()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        var input = PortalOrderTestKit.Input(documents: [new WmsPortalOrderDocument("Programm", "tool.pdf", "application/pdf", [0x4D, 0x5A, 0x90, 0x00])]);

        var result = await kit.CreateHandler().Handle(new CreatePortalOrder(input, Key), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => ((HeliosError)error).Code == "warehouse.wms.portal.upload_type");
        await kit.Intake.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task Create_refuses_documents_above_the_upload_limit_wr_p45()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        kit.Settings.MaxUploadMegabytes = 1;
        var big = new byte[(1024 * 1024) + 1];
        PdfBytes.CopyTo(big, 0);
        var input = PortalOrderTestKit.Input(documents: [new WmsPortalOrderDocument("Plan", "plan.pdf", "application/pdf", big)]);

        var result = await kit.CreateHandler().Handle(new CreatePortalOrder(input, Key), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => ((HeliosError)error).Code == "warehouse.wms.portal.upload_too_large");
    }

    [Fact]
    public async Task Update_of_a_foreign_or_unknown_order_is_not_found_and_never_reaches_part_1_wf_p17()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        kit.Directory.GetAsync(PortalOrderTestKit.OtherClientId, PortalOrderTestKit.OrderId, Arg.Any<CancellationToken>()).Returns(PortalOrderTestKit.View());

        var result = await kit.UpdateHandler().Handle(
            new UpdatePortalOrder(PortalOrderTestKit.OrderId, 7u, PortalOrderTestKit.Input(99), Key), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is NotFoundError);
        await kit.Intake.DidNotReceiveWithAnyArgs().UpdateAsync(default, default, default, default!, default!, default);
    }

    [Fact]
    public async Task Update_refused_by_part_1_answers_409_without_mail_wf_p01()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        kit.KnowsOrder();
        var refusal = new BusinessRuleError("Der Auftrag ist schon in der Disposition.");
        refusal.WithMetadata(BusinessRuleError.RuleMetadataKey, WmsRuleNames.OrderNotChangeable);
        kit.Intake.UpdateAsync(PortalOrderTestKit.ClientId, PortalOrderTestKit.OrderId, 7u, Arg.Any<WmsPortalOrderInput>(), Arg.Any<WmsOrderOrigin>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<WmsOrderRef>(refusal));

        var result = await kit.UpdateHandler().Handle(
            new UpdatePortalOrder(PortalOrderTestKit.OrderId, 7u, PortalOrderTestKit.Input(99), Key), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is ConflictError && ((ConflictError)error).Code == WmsRuleNames.OrderNotChangeable);
        kit.Notifications.Items.Should().BeEmpty();
        kit.Events.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(14, 15, true)]
    [InlineData(14, 99, true)]
    [InlineData(15, 99, true)]
    [InlineData(15, 15, true)]
    [InlineData(15, 14, false)]
    [InlineData(15, 21, false)]
    public async Task Update_checks_the_status_against_the_current_task_wr_p40(int current, int requested, bool allowed)
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        kit.KnowsOrder(PortalOrderTestKit.View(taskStatus: current));
        kit.IntakeUpdates(PortalOrderTestKit.Reference(taskStatus: requested == 99 ? current : requested));

        var result = await kit.UpdateHandler().Handle(
            new UpdatePortalOrder(PortalOrderTestKit.OrderId, 7u, PortalOrderTestKit.Input(requested), Key), CancellationToken.None);

        result.IsSuccess.Should().Be(allowed);
    }

    [Fact]
    public async Task Update_queues_change_mails_and_reservation_mails_for_a_reservation_wr_p52()
    {
        var change = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        change.KnowsOrder();
        change.IntakeUpdates(PortalOrderTestKit.Reference());
        await change.UpdateHandler().Handle(new UpdatePortalOrder(PortalOrderTestKit.OrderId, 7u, PortalOrderTestKit.Input(99), Key), CancellationToken.None);

        var reservation = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        reservation.KnowsOrder(PortalOrderTestKit.View(taskStatus: 14));
        reservation.IntakeUpdates(PortalOrderTestKit.Reference(taskStatus: 14));
        await reservation.UpdateHandler().Handle(new UpdatePortalOrder(PortalOrderTestKit.OrderId, 7u, PortalOrderTestKit.Input(99), Key), CancellationToken.None);

        change.Notifications.Items.Should().HaveCount(2).And.OnlyContain(item => item.Variant == PortalNotificationVariant.Change);
        reservation.Notifications.Items.Should().HaveCount(2).And.OnlyContain(item => item.Variant == PortalNotificationVariant.ReservationChange);
        change.Events.Entries.Should().ContainSingle(entry => entry.Kind == PortalOrderEvents.Changed);
    }

    [Fact]
    public async Task Update_sent_twice_changes_once_wr_p42()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        kit.KnowsOrder();
        kit.Replays.FindAsync(PortalOrderTestKit.AccountId, PortalOrderEvents.Changed, Key, Arg.Any<CancellationToken>()).Returns(PortalOrderTestKit.OrderId);

        var result = await kit.UpdateHandler().Handle(
            new UpdatePortalOrder(PortalOrderTestKit.OrderId, 6u, PortalOrderTestKit.Input(99), Key), CancellationToken.None);

        result.Value.Version.Should().Be(7u);
        await kit.Intake.DidNotReceiveWithAnyArgs().UpdateAsync(default, default, default, default!, default!, default);
        kit.Notifications.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_of_a_foreign_order_is_not_found_and_never_reaches_part_1_wf_p03()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersDelete);

        var result = await kit.DeleteHandler().Handle(new DeletePortalOrder(PortalOrderTestKit.OrderId, Key), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is NotFoundError);
        await kit.Intake.DidNotReceiveWithAnyArgs().DeleteAsync(default, default, default!, default);
    }

    [Fact]
    public async Task Delete_refused_by_part_1_answers_409_without_mail_wf_p02()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersDelete);
        kit.KnowsOrder();
        var refusal = new BusinessRuleError("Der Auftrag ist in Bearbeitung.");
        refusal.WithMetadata(BusinessRuleError.RuleMetadataKey, WmsRuleNames.OrderNotDeletable);
        kit.Intake.DeleteAsync(PortalOrderTestKit.ClientId, PortalOrderTestKit.OrderId, Arg.Any<WmsOrderOrigin>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<WmsOrderRef>(refusal));

        var result = await kit.DeleteHandler().Handle(new DeletePortalOrder(PortalOrderTestKit.OrderId, Key), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is ConflictError && ((ConflictError)error).Code == WmsRuleNames.OrderNotDeletable);
        kit.Notifications.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_queues_one_deletion_notice_from_the_snapshot_and_keeps_a_reservation_a_reservation_wf_p04()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersDelete);
        kit.KnowsOrder(PortalOrderTestKit.View(taskStatus: 14));
        kit.IntakeDeletes(PortalOrderTestKit.Reference(taskStatus: 14));

        var result = await kit.DeleteHandler().Handle(new DeletePortalOrder(PortalOrderTestKit.OrderId, Key), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var notice = kit.Notifications.Items.Should().ContainSingle().Subject;
        notice.Kind.Should().Be(PortalNotificationKind.DeletionNotice);
        notice.Variant.Should().Be(PortalNotificationVariant.Reservation);
        notice.Snapshot!.Title.Should().Be("Umzug Büro 3. Stock");
        kit.Events.Entries.Should().ContainSingle(entry => entry.Kind == PortalOrderEvents.Deleted);
    }

    [Fact]
    public async Task Delete_sent_twice_answers_like_the_first_time_wr_p42()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersDelete);
        kit.Replays.FindAsync(PortalOrderTestKit.AccountId, PortalOrderEvents.Deleted, Key, Arg.Any<CancellationToken>()).Returns(PortalOrderTestKit.OrderId);

        var result = await kit.DeleteHandler().Handle(new DeletePortalOrder(PortalOrderTestKit.OrderId, Key), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await kit.Intake.DidNotReceiveWithAnyArgs().DeleteAsync(default, default, default!, default);
        kit.Notifications.Items.Should().BeEmpty();
    }

    [Theory]
    [InlineData(14)]
    [InlineData(15)]
    public async Task Update_with_status_99_hands_the_current_status_of_the_task_to_part_1_wr_p40(int current)
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        kit.KnowsOrder(PortalOrderTestKit.View(taskStatus: current));
        kit.IntakeUpdates(PortalOrderTestKit.Reference(taskStatus: current));

        var result = await kit.UpdateHandler().Handle(
            new UpdatePortalOrder(PortalOrderTestKit.OrderId, 7u, PortalOrderTestKit.Input(99), Key), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await kit.Intake.Received(1).UpdateAsync(
            PortalOrderTestKit.ClientId,
            PortalOrderTestKit.OrderId,
            7u,
            Arg.Is<WmsPortalOrderInput>(sent => sent.Status == current),
            Arg.Any<WmsOrderOrigin>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_from_reservation_to_order_hands_15_to_part_1_wr_p40()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);
        kit.KnowsOrder(PortalOrderTestKit.View(taskStatus: 14));
        kit.IntakeUpdates(PortalOrderTestKit.Reference(taskStatus: 15));

        await kit.UpdateHandler().Handle(new UpdatePortalOrder(PortalOrderTestKit.OrderId, 7u, PortalOrderTestKit.Input(15), Key), CancellationToken.None);

        await kit.Intake.Received(1).UpdateAsync(
            PortalOrderTestKit.ClientId,
            PortalOrderTestKit.OrderId,
            7u,
            Arg.Is<WmsPortalOrderInput>(sent => sent.Status == 15),
            Arg.Any<WmsOrderOrigin>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Delete_cancels_unsent_confirmations_and_notices_of_the_order_in_the_same_save()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersDelete);
        kit.KnowsOrder();
        kit.IntakeDeletes(PortalOrderTestKit.Reference());
        var principal = PortalOrderTestKit.Principal(PortalFunctions.OrdersDelete);
        var earlier = PortalOrderNotices.ForSaved(principal, PortalOrderTestKit.Reference(), isNew: true, PortalOrderTestKit.Today, PortalOrderTestKit.Now);
        var pendingConfirmation = earlier[0];
        var failedNotice = earlier[1];
        for (var attempt = 0; attempt < PortalLimits.MaxNotificationAttempts; attempt++)
        {
            failedNotice.MarkAttemptFailed(PortalOrderTestKit.Now, "mail_failed");
        }

        var sentConfirmation = PortalOrderNotices.ForSaved(principal, PortalOrderTestKit.Reference(), isNew: false, PortalOrderTestKit.Today, PortalOrderTestKit.Now)[0];
        sentConfirmation.MarkSent(PortalOrderTestKit.Now);
        var otherOrder = PortalOrderNotices.ForSaved(
            principal, PortalOrderTestKit.Reference() with { OrderId = Guid.Parse("0190a000-0000-7000-8000-0000000000d2") }, isNew: true, PortalOrderTestKit.Today, PortalOrderTestKit.Now)[0];
        foreach (var notification in new[] { pendingConfirmation, failedNotice, sentConfirmation, otherOrder })
        {
            kit.Notifications.Add(notification);
        }

        var result = await kit.DeleteHandler().Handle(new DeletePortalOrder(PortalOrderTestKit.OrderId, Key), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        failedNotice.Status.Should().Be(PortalNotificationStatus.Cancelled);
        pendingConfirmation.Status.Should().Be(PortalNotificationStatus.Cancelled);
        sentConfirmation.Status.Should().Be(PortalNotificationStatus.Sent);
        otherOrder.Status.Should().Be(PortalNotificationStatus.Pending);
        kit.Notifications.Items.Should().ContainSingle(item => item.Kind == PortalNotificationKind.DeletionNotice && item.Status == PortalNotificationStatus.Pending);
    }

    [Fact]
    public async Task Delete_refused_by_part_1_keeps_the_mails_of_the_order()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersDelete);
        kit.KnowsOrder();
        var refusal = new BusinessRuleError("Der Auftrag ist in Bearbeitung.");
        refusal.WithMetadata(BusinessRuleError.RuleMetadataKey, WmsRuleNames.OrderNotDeletable);
        kit.Intake.DeleteAsync(PortalOrderTestKit.ClientId, PortalOrderTestKit.OrderId, Arg.Any<WmsOrderOrigin>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<WmsOrderRef>(refusal));
        var pending = PortalOrderNotices.ForSaved(
            PortalOrderTestKit.Principal(PortalFunctions.OrdersDelete), PortalOrderTestKit.Reference(), isNew: true, PortalOrderTestKit.Today, PortalOrderTestKit.Now)[0];
        kit.Notifications.Add(pending);

        await kit.DeleteHandler().Handle(new DeletePortalOrder(PortalOrderTestKit.OrderId, Key), CancellationToken.None);

        pending.Status.Should().Be(PortalNotificationStatus.Pending);
    }

    [Theory]
    [InlineData("Umzug\nBüro")]
    [InlineData("Umzug\r\nBüro")]
    [InlineData("Umzug\tBüro")]
    [InlineData("Umzug\x2028Büro")]
    public void A_title_with_line_breaks_or_control_characters_is_refused(string title)
    {
        var result = new CreatePortalOrderValidator().Validate(new CreatePortalOrder(PortalOrderTestKit.Input() with { Title = title }, Key));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(error => error.ErrorMessage.Contains("Zeilenumbrüche", StringComparison.Ordinal));
    }

    [Fact]
    public void A_plain_title_passes_the_check()
    {
        new CreatePortalOrderValidator().Validate(new CreatePortalOrder(PortalOrderTestKit.Input(), Key)).IsValid.Should().BeTrue();
        new UpdatePortalOrderValidator().Validate(new UpdatePortalOrder(PortalOrderTestKit.OrderId, 7u, PortalOrderTestKit.Input(99), Key)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("kein-schluessel")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void A_missing_or_invalid_idempotency_key_is_refused_by_the_check_wr_p42(string? header)
    {
        var key = PortalIdempotency.Parse(header);

        key.Should().Be(Guid.Empty);
        new CreatePortalOrderValidator().Validate(new CreatePortalOrder(PortalOrderTestKit.Input(), key)).IsValid.Should().BeFalse();
        new UpdatePortalOrderValidator().Validate(new UpdatePortalOrder(PortalOrderTestKit.OrderId, 7u, PortalOrderTestKit.Input(99), key)).IsValid.Should().BeFalse();
        new DeletePortalOrderValidator().Validate(new DeletePortalOrder(PortalOrderTestKit.OrderId, key)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void The_idempotency_key_is_read_with_spaces_around_it()
    {
        PortalIdempotency.Parse(" " + Key.ToString("D") + " ").Should().Be(Key);
        PortalIdempotency.Parse(Key.ToString("N")).Should().Be(Key);
    }

    [Fact]
    public void Other_errors_of_part_1_stay_as_they_are()
    {
        var mapped = PortalOrderErrors.FromIntake(Result.Fail(new NotFoundError("Lagerauftrag", PortalOrderTestKit.OrderId)));

        mapped.Errors.Should().ContainSingle(error => error is NotFoundError);
    }
}
