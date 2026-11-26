using FluentAssertions;
using Helios.Modules.Order.Domain.Calculation;

namespace Helios.Modules.Order.Tests.Calculation;

/// <summary>Entwurf Auftrag 3.9, R-36 bis R-38, F-10: Status, Übergänge und Sperren.</summary>
public sealed class OrderStatusRulesTests
{
    [Fact]
    public void Constants_KeepTheValuesOfTheOriginal()
    {
        OrderStatusRules.Captured.Should().Be(15);
        OrderStatusRules.Ready.Should().Be(20);
        OrderStatusRules.WarehouseIssued.Should().Be(21);
        OrderStatusRules.DeliverySlipPrinted.Should().Be(22);
        OrderStatusRules.LastEditableTaskStatus.Should().Be(24);
        OrderStatusRules.Dispatched.Should().Be(25);
        OrderStatusRules.PaperPrinted.Should().Be(26);
        OrderStatusRules.Reported.Should().Be(30);
        OrderStatusRules.InvoiceCaptured.Should().Be(35);
        OrderStatusRules.InvoiceClosed.Should().Be(40);
        OrderStatusRules.InvoiceTransferred.Should().Be(45);
        OrderStatusRules.MarkedInvoiced.Should().Be(99);
        OrderStatusRules.OrderDeletableBelow.Should().Be(17);
    }

    [Theory]
    [InlineData(15, 25, 25)]
    [InlineData(20, 25, 25)]
    [InlineData(26, 25, 26)]
    [InlineData(30, 15, 30)]
    [InlineData(25, 25, 25)]
    [InlineData(22, 20, 22)]
    public void Raise_NeverLowersTheStatus(int current, int target, int expected)
    {
        OrderStatusRules.Raise(current, target).Should().Be(expected);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(14, false)]
    [InlineData(15, true)]
    [InlineData(20, true)]
    [InlineData(21, true)]
    [InlineData(22, true)]
    [InlineData(24, true)]
    [InlineData(25, false)]
    [InlineData(26, false)]
    [InlineData(30, false)]
    [InlineData(45, false)]
    [InlineData(99, false)]
    public void R36_TaskIsEditableFrom15To24(int status, bool expected)
    {
        OrderStatusRules.IsTaskEditable(status).Should().Be(expected);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(15, true)]
    [InlineData(22, true)]
    [InlineData(24, true)]
    [InlineData(25, false)]
    [InlineData(26, false)]
    [InlineData(30, false)]
    public void R37_TaskIsNotDeletableFrom25(int status, bool expected)
    {
        OrderStatusRules.IsTaskDeletable(status).Should().Be(expected);
    }

    [Fact]
    public void R38_OrderIsDeletableWhenAllTasksAreBelow17()
    {
        OrderStatusRules.IsOrderDeletable([15, 16, 15]).Should().BeTrue();
        OrderStatusRules.IsOrderDeletable([15, 17]).Should().BeFalse();
        OrderStatusRules.IsOrderDeletable([20]).Should().BeFalse();
        OrderStatusRules.IsOrderDeletable([15, 25]).Should().BeFalse();
    }

    [Fact]
    public void F10_OrderWithoutTasks_IsDeletable()
    {
        // Original: MAX(intStatus) ist leer, die Bedingung «< 17» nie erfüllt (usp_ORDE_DeleteOrder.sql:35).
        OrderStatusRules.IsOrderDeletable([]).Should().BeTrue();
    }

    [Fact]
    public void IsOrderDeletable_WithoutList_Throws()
    {
        var act = () => OrderStatusRules.IsOrderDeletable(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(14, false)]
    [InlineData(15, true)]
    [InlineData(24, true)]
    [InlineData(25, true)]
    [InlineData(26, true)]
    [InlineData(29, true)]
    [InlineData(30, false)]
    [InlineData(35, false)]
    [InlineData(99, false)]
    public void CanResetToCaptured_OnlyBeforeReported(int status, bool expected)
    {
        OrderStatusRules.CanResetToCaptured(status).Should().Be(expected);
    }

    [Theory]
    [InlineData(30, false)]
    [InlineData(34, false)]
    [InlineData(35, true)]
    [InlineData(40, true)]
    [InlineData(45, true)]
    [InlineData(46, false)]
    [InlineData(99, false)]
    public void CanResetToReported_OnlyFromAnInvoiceStatus(int status, bool expected)
    {
        OrderStatusRules.CanResetToReported(status).Should().Be(expected);
    }

    [Fact]
    public void DispatchedTask_IsNeitherEditableNorDeletable_ButCanBeReleasedByScheduling()
    {
        var status = OrderStatusRules.Raise(OrderStatusRules.Captured, OrderStatusRules.Dispatched);

        OrderStatusRules.IsTaskEditable(status).Should().BeFalse();
        OrderStatusRules.IsTaskDeletable(status).Should().BeFalse();
        OrderStatusRules.CanResetToCaptured(status).Should().BeTrue();
        OrderStatusRules.IsTaskEditable(OrderStatusRules.Captured).Should().BeTrue("nach dem Aufheben der Sperre");
    }
}
