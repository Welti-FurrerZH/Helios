using FluentAssertions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Shared.Tests.Domain.ValueObjects;

public sealed class DateTimeRangeTests
{
    private static DateTimeOffset At(int hour) =>
        new(2025, 6, 2, hour, 0, 0, TimeSpan.FromHours(2));

    [Fact]
    public void Constructor_WithEndBeforeStart_Throws()
    {
        Action act = () => _ = new DateTimeRange(At(10), At(8));

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void Duration_ReturnsDifference()
    {
        new DateTimeRange(At(8), At(12)).Duration.Should().Be(TimeSpan.FromHours(4));
    }

    [Fact]
    public void FromDuration_CreatesRange()
    {
        var range = DateTimeRange.FromDuration(At(8), TimeSpan.FromHours(2));

        range.End.Should().Be(At(10));
    }

    [Fact]
    public void FromDuration_WithNegativeDuration_Throws()
    {
        Action act = () => DateTimeRange.FromDuration(At(8), TimeSpan.FromHours(-1));

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void Contains_UsesHalfOpenInterval()
    {
        var range = new DateTimeRange(At(8), At(12));

        range.Contains(At(8)).Should().BeTrue();
        range.Contains(At(11)).Should().BeTrue();
        range.Contains(At(12)).Should().BeFalse();
    }

    [Fact]
    public void Overlaps_WithAdjacentRanges_ReturnsFalse()
    {
        var morning = new DateTimeRange(At(8), At(12));
        var afternoon = new DateTimeRange(At(12), At(16));

        morning.Overlaps(afternoon).Should().BeFalse();
    }

    [Fact]
    public void Overlaps_WithRealOverlap_ReturnsTrue()
    {
        var first = new DateTimeRange(At(8), At(12));
        var second = new DateTimeRange(At(11), At(16));

        first.Overlaps(second).Should().BeTrue();
        second.Overlaps(first).Should().BeTrue();
    }

    [Fact]
    public void Overlaps_WithDisjunctRanges_ReturnsFalse()
    {
        new DateTimeRange(At(8), At(10))
            .Overlaps(new DateTimeRange(At(11), At(12)))
            .Should()
            .BeFalse();
    }

    [Fact]
    public void Intersect_ReturnsCommonWindow()
    {
        var intersection = new DateTimeRange(At(8), At(12))
            .Intersect(new DateTimeRange(At(10), At(16)));

        intersection.Should().NotBeNull();
        intersection!.Start.Should().Be(At(10));
        intersection.End.Should().Be(At(12));
    }

    [Fact]
    public void Intersect_WithoutOverlap_ReturnsNull()
    {
        new DateTimeRange(At(8), At(10))
            .Intersect(new DateTimeRange(At(10), At(12)))
            .Should()
            .BeNull();
    }

    [Fact]
    public void Contains_WithNestedRange_ReturnsTrue()
    {
        new DateTimeRange(At(8), At(18))
            .Contains(new DateTimeRange(At(9), At(10)))
            .Should()
            .BeTrue();
    }

    [Fact]
    public void ToDateRange_ProjectsToDateOnly()
    {
        var range = new DateTimeRange(At(8), At(18)).ToDateRange();

        range.Start.Should().Be(new DateOnly(2025, 6, 2));
        range.End.Should().Be(new DateOnly(2025, 6, 2));
    }

    [Fact]
    public void IsEmpty_ForZeroLengthRange_ReturnsTrue()
    {
        new DateTimeRange(At(8), At(8)).IsEmpty.Should().BeTrue();
    }
}
