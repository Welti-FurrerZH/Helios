using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Tracking.Rules;

namespace Helios.Modules.Warehouse.Tests.Wms.Tracking.Domain;

/// <summary>WR-T58: Strichcode des Materialscheins «&lt;Auftrag&gt;-M&lt;Etappe&gt;» (Entwurf «WMS-Tracking» 4.8).</summary>
public sealed class TrackingCodeParserTests
{
    [Theory]
    [InlineData("12345-M2", 12345, 2)]
    [InlineData(" 12345 - m 2 ", 12345, 2)]
    [InlineData("12345-m02", 12345, 2)]
    [InlineData("150-00123-M2", 15000123, 2)]
    [InlineData("150-00123-m15", 15000123, 15)]
    [InlineData("15000123-M1", 15000123, 1)]
    public void Liest_Auftrag_und_Etappe(string code, int order, int task)
    {
        TrackingCodeParser.TryParse(code, out var orderNumber, out var taskNumber).Should().BeTrue();

        orderNumber.Should().Be(order);
        taskNumber.Should().Be(task);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345")]
    [InlineData("12345-M")]
    [InlineData("-M2")]
    [InlineData("12345-M0")]
    [InlineData("0-M2")]
    [InlineData("abc-M2")]
    [InlineData("12345-X2")]
    [InlineData("12345-A2")]
    [InlineData("150-123456-M2")]
    [InlineData("99999999999-M1")]
    [InlineData("12345-M2x")]
    [InlineData("+12345-M2")]
    public void Sonst_false(string? code)
    {
        TrackingCodeParser.TryParse(code, out var orderNumber, out var taskNumber).Should().BeFalse();

        orderNumber.Should().Be(0);
        taskNumber.Should().Be(0);
    }
}
