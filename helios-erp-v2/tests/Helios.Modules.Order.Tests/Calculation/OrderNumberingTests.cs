using FluentAssertions;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Tests.Calculation;

/// <summary>Entwurf Auftrag 3.10, F-11, N-08: Nummernkreis und Schreibweise der Auftragsnummer.</summary>
public sealed class OrderNumberingTests
{
    /// <summary>Kreis des Originals, <c>usp_ORDE_NO_GetOrderNo.sql:38-44</c>.</summary>
    private static long OriginalNumber(int departmentNumber, int counter)
    {
        var block = (long)departmentNumber * 100_000;
        return counter < block ? block + counter : counter;
    }

    /// <summary>Schreibweise des Originals, <c>udf_ORDE_FormatOrderNo.sql</c>: drei Zeichen, Bindestrich, Rest.</summary>
    private static string OriginalFormat(int orderNumber)
    {
        if (orderNumber <= 0)
        {
            return string.Empty;
        }

        var text = orderNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return text[..Math.Min(3, text.Length)] + "-" + (text.Length > 3 ? text[3..] : string.Empty);
    }

    [Fact]
    public void Constants_MatchTheDesign()
    {
        OrderNumbering.BlockSize.Should().Be(100_000);
        OrderNumbering.MaxSerial.Should().Be(99_999);
        OrderNumbering.MaxDepartmentNumber.Should().Be(21_473);
    }

    [Theory]
    [InlineData(150, 123, 15_000_123)]
    [InlineData(150, 1, 15_000_001)]
    [InlineData(150, 99_999, 15_099_999)]
    [InlineData(423, 12_345, 42_312_345)]
    [InlineData(3, 4711, 304_711)]
    [InlineData(0, 4711, 4711)]
    public void Compose_IsDepartmentNumberTimesBlockSizePlusCounter(int departmentNumber, int counter, int expected)
    {
        OrderNumbering.Compose(departmentNumber, counter).Should().Be(expected);
        OriginalNumber(departmentNumber, counter).Should().Be(expected, "innerhalb des Blocks rechnet das Original gleich");
    }

    [Fact]
    public void F11_Compose_CounterBeyondTheBlock_IsRejectedInsteadOfRunningIntoTheNextDepartment()
    {
        OriginalNumber(150, 100_000).Should().Be(15_100_000, "Nummer ausserhalb jedes Blocks");
        OriginalNumber(150, 100_001).Should().Be(15_100_001);
        OrderNumbering.IsInBlock(151, 15_100_001).Should().BeTrue("das Original vergäbe danach Nummern des Bereichs 151");

        var act = () => OrderNumbering.Compose(150, 100_000);
        var next = () => OrderNumbering.Compose(150, 100_001);

        act.Should().Throw<BusinessRuleViolationException>()
            .Where(exception => exception.Rule == OrderNumbering.BlockExhaustedRule)
            .WithMessage("*Bereichs 150*15000001 bis 15099999*");
        next.Should().Throw<BusinessRuleViolationException>()
            .Where(exception => exception.Rule == OrderNumbering.BlockExhaustedRule);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Compose_CounterBelowOne_Throws(int counter)
    {
        var act = () => OrderNumbering.Compose(150, counter);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(150, 15_000_001, 15_099_999)]
    [InlineData(0, 1, 99_999)]
    [InlineData(1, 100_001, 199_999)]
    [InlineData(21_473, 2_147_300_001, 2_147_399_999)]
    public void Block_IsFirstAndLastNumberOfTheDepartment(int departmentNumber, int first, int last)
    {
        OrderNumbering.Block(departmentNumber).Should().Be((first, last));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(21_474)]
    [InlineData(int.MaxValue)]
    public void Block_DepartmentNumberOutOfRange_IsRejected(int departmentNumber)
    {
        var act = () => OrderNumbering.Block(departmentNumber);

        act.Should().Throw<BusinessRuleViolationException>()
            .Where(exception => exception.Rule == OrderNumbering.DepartmentNumberOutOfRangeRule);
    }

    [Theory]
    [InlineData(15_000_001, true)]
    [InlineData(15_099_999, true)]
    [InlineData(15_000_000, false)]
    [InlineData(15_100_000, false)]
    [InlineData(14_999_999, false)]
    public void IsInBlock_ChecksBothBounds(int orderNumber, bool expected)
    {
        OrderNumbering.IsInBlock(150, orderNumber).Should().Be(expected);
    }

    [Theory]
    [InlineData(0, 0, 15_000_001)]
    [InlineData(15_000_041, 0, 15_000_042)]
    [InlineData(15_000_041, 15_000_050, 15_000_051)]
    [InlineData(15_000_060, 15_000_050, 15_000_061)]
    [InlineData(4711, 0, 15_000_001)]
    [InlineData(15_099_998, 15_099_000, 15_099_999)]
    public void Next_IsTheGreaterOfCounterAndHighestNumberPlusOne_AtLeastTheFirstOfTheBlock(int lastNumber, int highestNumberInBlock, int expected)
    {
        OrderNumbering.Next(150, lastNumber, highestNumberInBlock).Should().Be(expected);
    }

    [Theory]
    [InlineData(15_099_999, 0)]
    [InlineData(0, 15_099_999)]
    [InlineData(15_100_005, 0)]
    [InlineData(int.MaxValue, int.MaxValue)]
    public void F11_Next_ExhaustedBlock_IsRejected(int lastNumber, int highestNumberInBlock)
    {
        var act = () => OrderNumbering.Next(150, lastNumber, highestNumberInBlock);

        act.Should().Throw<BusinessRuleViolationException>()
            .Where(exception => exception.Rule == OrderNumbering.BlockExhaustedRule);
    }

    [Fact]
    public void Next_TheLastNumberOfTheBlockIsStillGiven()
    {
        OrderNumbering.Next(150, 15_099_998, 0).Should().Be(15_099_999);
        OrderNumbering.Next(21_473, 0, 0).Should().Be(2_147_300_001);
        OrderNumbering.Next(21_473, 2_147_399_998, 0).Should().Be(2_147_399_999);
    }

    [Theory]
    [InlineData(15_000_123, "150-00123")]
    [InlineData(15_099_999, "150-99999")]
    [InlineData(42_312_345, "423-12345")]
    [InlineData(15_100_000, "151-00000")]
    [InlineData(1_600_123, "16-00123")]
    [InlineData(123, "0-00123")]
    [InlineData(2_147_399_999, "21473-99999")]
    [InlineData(0, "")]
    [InlineData(-5, "")]
    public void Format_SeparatesDepartmentAndSerial(int orderNumber, string expected)
    {
        OrderNumbering.Format(orderNumber).Should().Be(expected);
    }

    [Theory]
    [InlineData(100, 1)]
    [InlineData(150, 123)]
    [InlineData(260, 99_999)]
    [InlineData(423, 12_345)]
    [InlineData(999, 50_000)]
    public void Format_EqualsTheOriginalForThreeDigitDepartments(int departmentNumber, int counter)
    {
        var orderNumber = OrderNumbering.Compose(departmentNumber, counter);

        OrderNumbering.Format(orderNumber).Should().Be(OriginalFormat(orderNumber));
    }

    [Theory]
    [InlineData(1_600_123, "160-0123")]
    [InlineData(123, "123-")]
    public void Format_CorrectsTheOriginalForOtherDepartmentNumbers(int orderNumber, string original)
    {
        OriginalFormat(orderNumber).Should().Be(original);
        OrderNumbering.Format(orderNumber).Should().NotBe(original);
    }

    [Theory]
    [InlineData("150-00123", 15_000_123)]
    [InlineData("150-123", 15_000_123)]
    [InlineData(" 150-00123 ", 15_000_123)]
    [InlineData("15000123", 15_000_123)]
    [InlineData("151-00000", 15_100_000)]
    [InlineData("0-00123", 123)]
    [InlineData("21473-99999", 2_147_399_999)]
    public void TryParse_ReadsWrittenAndPlainNumbers(string text, int expected)
    {
        OrderNumbering.TryParse(text, out var orderNumber).Should().BeTrue();
        orderNumber.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("0-00000")]
    [InlineData("-123")]
    [InlineData("150-")]
    [InlineData("150-123456")]
    [InlineData("150-00-123")]
    [InlineData("+15000123")]
    [InlineData("15'000'123")]
    [InlineData("21474-00001")]
    [InlineData("99999999999")]
    [InlineData("150 - 00123")]
    public void TryParse_RejectsEverythingElse(string? text)
    {
        OrderNumbering.TryParse(text, out var orderNumber).Should().BeFalse();
        orderNumber.Should().Be(0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4711)]
    [InlineData(15_000_123)]
    [InlineData(15_100_000)]
    [InlineData(42_399_999)]
    [InlineData(2_147_399_999)]
    public void Format_And_TryParse_RoundTrip(int orderNumber)
    {
        OrderNumbering.TryParse(OrderNumbering.Format(orderNumber), out var parsed).Should().BeTrue();
        parsed.Should().Be(orderNumber);
    }
}
