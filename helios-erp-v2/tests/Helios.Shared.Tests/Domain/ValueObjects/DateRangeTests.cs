using FluentAssertions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Shared.Tests.Domain.ValueObjects;

public sealed class DateRangeTests
{
    private static DateOnly D(int day) => new(2025, 1, day);

    [Fact]
    public void Constructor_WithEndBeforeStart_Throws()
    {
        Action act = () => _ = new DateRange(D(10), D(5));

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void Constructor_WithEqualDates_CreatesSingleDayRange()
    {
        var range = new DateRange(D(5), D(5));

        range.IsSingleDay.Should().BeTrue();
        range.DayCount.Should().Be(1);
    }

    [Fact]
    public void DayCount_IsInclusive()
    {
        new DateRange(D(1), D(10)).DayCount.Should().Be(10);
    }

    [Fact]
    public void Duration_IsExclusiveOfEndDay()
    {
        new DateRange(D(1), D(10)).Duration.Should().Be(TimeSpan.FromDays(9));
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(7, true)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public void Contains_ChecksInclusiveBounds(int day, bool expected)
    {
        new DateRange(D(5), D(10)).Contains(D(day)).Should().Be(expected);
    }

    [Fact]
    public void Contains_WithNestedRange_ReturnsTrue()
    {
        new DateRange(D(1), D(31)).Contains(new DateRange(D(10), D(20))).Should().BeTrue();
    }

    [Theory]
    [InlineData(1, 4, false)]
    [InlineData(1, 5, true)]
    [InlineData(1, 7, true)]
    [InlineData(5, 10, true)]
    [InlineData(6, 9, true)]
    [InlineData(10, 15, true)]
    [InlineData(11, 15, false)]
    public void Overlaps_HandlesAllBoundaryCases(int start, int end, bool expected)
    {
        var reference = new DateRange(D(5), D(10));

        reference.Overlaps(new DateRange(D(start), D(end))).Should().Be(expected);
    }

    [Fact]
    public void Overlaps_IsSymmetric()
    {
        var first = new DateRange(D(5), D(10));
        var second = new DateRange(D(8), D(12));

        first.Overlaps(second).Should().Be(second.Overlaps(first));
    }

    [Fact]
    public void Intersect_WithOverlap_ReturnsCommonRange()
    {
        var intersection = new DateRange(D(5), D(10)).Intersect(new DateRange(D(8), D(20)));

        intersection.Should().NotBeNull();
        intersection!.Start.Should().Be(D(8));
        intersection.End.Should().Be(D(10));
    }

    [Fact]
    public void Intersect_WithoutOverlap_ReturnsNull()
    {
        new DateRange(D(1), D(5)).Intersect(new DateRange(D(6), D(10))).Should().BeNull();
    }

    [Fact]
    public void WorkingDays_CountsMondayToFriday()
    {
        // 06.01.2025 ist ein Montag, 12.01.2025 ein Sonntag.
        new DateRange(new DateOnly(2025, 1, 6), new DateOnly(2025, 1, 12))
            .WorkingDays()
            .Should()
            .Be(5);
    }

    [Fact]
    public void WorkingDays_ForWeekendOnly_ReturnsZero()
    {
        new DateRange(new DateOnly(2025, 1, 11), new DateOnly(2025, 1, 12))
            .WorkingDays()
            .Should()
            .Be(0);
    }

    [Fact]
    public void FromDayCount_CreatesInclusiveRange()
    {
        var range = DateRange.FromDayCount(D(1), 5);

        range.Start.Should().Be(D(1));
        range.End.Should().Be(D(5));
    }

    [Fact]
    public void FromDayCount_WithZeroDays_Throws()
    {
        Action act = () => DateRange.FromDayCount(D(1), 0);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void Days_EnumeratesAllDates()
    {
        new DateRange(D(1), D(3)).Days().Should().Equal(D(1), D(2), D(3));
    }

    [Fact]
    public void Equality_IsValueBased()
    {
        new DateRange(D(1), D(5)).Should().Be(new DateRange(D(1), D(5)));
        new DateRange(D(1), D(5)).Should().NotBe(new DateRange(D(1), D(6)));
    }

    [Fact]
    public void CompareTo_OrdersByStartThenEnd()
    {
        var ranges = new List<DateRange>
        {
            new(D(10), D(20)),
            new(D(1), D(31)),
            new(D(1), D(2)),
        };

        ranges.Sort();

        ranges[0].Should().Be(new DateRange(D(1), D(2)));
        ranges[2].Should().Be(new DateRange(D(10), D(20)));
    }
}
