using FluentAssertions;
using FluentResults;
using FluentValidation.TestHelper;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Orders;

/// <summary>Liste, Einzelansicht, Dokumente, Bestätigung und Kostenstellen im Portal (WR-P23, WR-P38, WR-P39, WR-P43, B-6, B-10).</summary>
public sealed class PortalOrderQueryTests
{
    private static readonly WmsPortalOrderFilter NoFilter = new(null, null, null, null, null, null, null, null, null, null, null, null);

    [Fact]
    public async Task Search_always_uses_the_client_of_the_account_with_a_bounded_page()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersRead);
        kit.Directory.SearchAsync(default, default!, default, default, default, default, default)
            .ReturnsForAnyArgs(new WmsPortalOrderPage([PortalOrderTestKit.View()], 1));

        var result = await new SearchPortalOrdersHandler(kit.Guard, kit.Directory, kit.Accounts, kit.Clock)
            .Handle(new SearchPortalOrders(new PortalOrderQuery(NoFilter, 0, 5000, "orderNumber", true)), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Items.Should().ContainSingle();
        await kit.Directory.Received(1).SearchAsync(
            PortalOrderTestKit.ClientId, NoFilter, 1, PortalOrderLimits.MaxPageSize, WmsPortalOrderSort.OrderNumber, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Search_without_the_function_orders_read_is_forbidden()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersEdit);

        var result = await new SearchPortalOrdersHandler(kit.Guard, kit.Directory, kit.Accounts, kit.Clock)
            .Handle(new SearchPortalOrders(new PortalOrderQuery(NoFilter)), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is ForbiddenError);
    }

    [Theory]
    [InlineData(15, true, null, 21)]
    [InlineData(25, true, null, 25)]
    [InlineData(14, false, null, 14)]
    [InlineData(15, false, -1, 99)]
    [InlineData(15, false, 0, 15)]
    public async Task Get_shows_the_portal_status_wr_p39(int taskStatus, bool shown, int? closingOffset, int expected)
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersRead);
        DateOnly? closing = closingOffset is { } offset ? PortalOrderTestKit.Today.AddDays(offset) : null;
        kit.KnowsOrder(PortalOrderTestKit.View(taskStatus, shown, closing));

        var result = await new GetPortalOrderHandler(kit.Guard, kit.Directory, kit.Accounts, kit.Clock)
            .Handle(new GetPortalOrder(PortalOrderTestKit.OrderId), CancellationToken.None);

        result.Value.PortalStatus.Should().Be(expected);
    }

    [Fact]
    public async Task Get_of_a_foreign_order_is_not_found_wr_p23()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersRead);
        kit.Directory.GetAsync(PortalOrderTestKit.OtherClientId, PortalOrderTestKit.OrderId, Arg.Any<CancellationToken>()).Returns(PortalOrderTestKit.View());

        var result = await new GetPortalOrderHandler(kit.Guard, kit.Directory, kit.Accounts, kit.Clock)
            .Handle(new GetPortalOrder(PortalOrderTestKit.OrderId), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is NotFoundError);
    }

    [Fact]
    public async Task Imported_orders_show_the_account_of_the_former_user_b_6()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersRead);
        var mapped = Guid.Parse("0190a000-0000-7000-8000-0000000000b9");
        kit.KnowsOrder(PortalOrderTestKit.View(createdBy: Guid.Empty, legacyUserId: 812));
        kit.Accounts.MapLegacyUsersAsync(Arg.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 812 })), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<int, Guid> { [812] = mapped });

        var result = await new GetPortalOrderHandler(kit.Guard, kit.Directory, kit.Accounts, kit.Clock)
            .Handle(new GetPortalOrder(PortalOrderTestKit.OrderId), CancellationToken.None);

        result.Value.Order.CreatedByPortalAccountId.Should().Be(mapped);
    }

    [Fact]
    public async Task Unknown_document_is_not_found()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersRead);

        var result = await new OpenPortalOrderDocumentHandler(kit.Guard, kit.Directory)
            .Handle(new OpenPortalOrderDocument(PortalOrderTestKit.OrderId, Guid.NewGuid()), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is NotFoundError);
    }

    [Theory]
    [InlineData(14, WmsConfirmationKind.Reservation)]
    [InlineData(15, WmsConfirmationKind.Order)]
    public async Task Confirmation_pdf_uses_the_variant_and_the_language_of_the_account_b_10(int taskStatus, WmsConfirmationKind kind)
    {
        var kit = new PortalOrderTestKit(PortalFunctions.OrdersRead);
        kit.KnowsOrder(PortalOrderTestKit.View(taskStatus));
        var confirmations = Substitute.For<IWmsOrderConfirmationDocument>();
        confirmations.RenderAsync(default, default, default, default!, default).ReturnsForAnyArgs(Result.Ok(new WmsPdf("b.pdf", [1])));

        var result = await new GetPortalOrderConfirmationHandler(kit.Guard, kit.Directory, confirmations)
            .Handle(new GetPortalOrderConfirmation(PortalOrderTestKit.OrderId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await confirmations.Received(1).RenderAsync(PortalOrderTestKit.OrderId, PortalOrderTestKit.TaskId, kind, "fr", Arg.Any<CancellationToken>());
        kit.Notifications.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Cost_centers_need_their_own_function_and_come_trimmed_unique_and_sorted_wr_p43()
    {
        var kit = new PortalOrderTestKit(PortalFunctions.CostCentersRead);
        kit.Directory.ListCostCentersAsync(PortalOrderTestKit.ClientId, Arg.Any<CancellationToken>()).Returns(["  B 200", "a 100", "", "A 100", "B 200 "]);

        var result = await new ListPortalCostCentersHandler(kit.Guard, kit.Directory).Handle(new ListPortalCostCenters(), CancellationToken.None);
        var refused = await new ListPortalCostCentersHandler(new PortalOrderTestKit(PortalFunctions.OrdersRead).Guard, kit.Directory)
            .Handle(new ListPortalCostCenters(), CancellationToken.None);

        result.Value.Should().Equal("a 100", "B 200");
        refused.Errors.Should().ContainSingle(error => error is ForbiddenError);
    }

    [Theory]
    [InlineData(null, WmsPortalOrderSort.Title)]
    [InlineData("title", WmsPortalOrderSort.Title)]
    [InlineData("ExecutionDate", WmsPortalOrderSort.ExecutionDate)]
    [InlineData("orderNumber", WmsPortalOrderSort.OrderNumber)]
    public void Sorting_follows_a_fixed_list_wr_p38(string? value, WmsPortalOrderSort expected) =>
        (PortalOrderSorting.Parse(value) ?? WmsPortalOrderSort.Title).Should().Be(expected);

    [Fact]
    public void Unknown_sort_columns_are_refused_wr_p38()
    {
        PortalOrderSorting.Parse("1; DROP TABLE").Should().BeNull();
        new PortalOrderQueryValidator().TestValidate(new PortalOrderQuery(NoFilter, 1, 100, "strTitle desc")).ShouldHaveAnyValidationError();
    }

    [Theory]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 }, "application/pdf")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00 }, "image/png")]
    [InlineData(new byte[] { 0x3C, 0x68, 0x74, 0x6D, 0x6C }, null)]
    [InlineData(new byte[] { }, null)]
    public void Documents_are_recognised_by_their_first_bytes_wr_p45(byte[] content, string? expected) =>
        PortalOrderDocuments.Detect(content).Should().Be(expected);

    [Fact]
    public void An_order_needs_a_title_and_lines_with_an_item_and_a_positive_quantity()
    {
        var input = PortalOrderTestKit.Input() with
        {
            Title = " ",
            Lines = [new WmsPortalOrderLine(null, null, 0m, 0m, 1, string.Empty)],
        };

        var result = new CreatePortalOrderValidator().TestValidate(new CreatePortalOrder(input, Guid.Empty));

        result.Errors.Should().HaveCountGreaterThanOrEqualTo(3);
        result.Errors.Should().Contain(error => error.PropertyName.Contains("IdempotencyKey", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(15, "2026-12-15", true)]
    [InlineData(15, "2026-12-16", false)]
    public void Urgency_depends_on_the_execution_date_being_today_wr_p49(int status, string date, bool urgent)
    {
        PortalOrderNotices.IsUrgent(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture), PortalOrderTestKit.Today).Should().Be(urgent);
        PortalOrderNotices.VariantFor(status, isNew: true).Should().Be(PortalNotificationVariant.New);
    }

    [Theory]
    [InlineData(14, true, PortalNotificationVariant.Reservation)]
    [InlineData(14, false, PortalNotificationVariant.ReservationChange)]
    [InlineData(15, true, PortalNotificationVariant.New)]
    [InlineData(15, false, PortalNotificationVariant.Change)]
    public void Variant_of_the_order_mails_follows_the_rule_of_the_portal_core_wr_p52(int status, bool isNew, PortalNotificationVariant expected)
    {
        PortalOrderNotices.VariantFor(status, isNew).Should().Be(expected);
        PortalOrderNotices.VariantFor(status, isNew).Should().Be(PortalNotificationVariants.For(status, isNew));
    }

    [Theory]
    [InlineData(14, PortalNotificationVariant.Reservation)]
    [InlineData(15, PortalNotificationVariant.Change)]
    public void Deletion_notice_keeps_a_reservation_a_reservation_wf_p04(int status, PortalNotificationVariant expected)
    {
        PortalOrderNotices.DeletionVariantFor(status).Should().Be(expected);
    }
}
