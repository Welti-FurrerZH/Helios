using FluentAssertions;
using Helios.Modules.Order.Domain.Calculation;

namespace Helios.Modules.Order.Tests.Calculation;

/// <summary>
/// Entwurf Auftrag 4.9 (R-43 bis R-45): Termine der Serienkopie. Die Erwartungen «Original» stammen
/// aus einer Nachbildung von <c>xsOrderManager.btnTaskSerialOK_Click</c> (<c>M:774-939</c>).
/// Kalender: 1.12.2026 ist ein Dienstag.
/// </summary>
public sealed class SeriesDatesTests
{
    private static DateOnly D(int year, int month, int day) => new(year, month, day);

    private static HashSet<DayOfWeek> Days(params DayOfWeek[] days) => [.. days];

    [Fact]
    public void Weekly_EachWeekdayFromItsFirstOccurrence_EveryWeek()
    {
        var dates = SeriesDates.Build(D(2026, 12, 2), D(2026, 12, 31), Days(DayOfWeek.Monday, DayOfWeek.Thursday), 1, SeriesMode.Weekly);

        dates.Should().Equal(
            D(2026, 12, 3), D(2026, 12, 7), D(2026, 12, 10), D(2026, 12, 14), D(2026, 12, 17),
            D(2026, 12, 21), D(2026, 12, 24), D(2026, 12, 28), D(2026, 12, 31));
    }

    [Fact]
    public void Weekly_StartCounts()
    {
        var dates = SeriesDates.Build(D(2026, 12, 7), D(2026, 12, 28), Days(DayOfWeek.Monday), 1, SeriesMode.Weekly);

        dates.Should().Equal(D(2026, 12, 7), D(2026, 12, 14), D(2026, 12, 21), D(2026, 12, 28));
    }

    [Fact]
    public void Weekly_EveryTwoWeeks_EachWeekdayHasItsOwnSequence()
    {
        var dates = SeriesDates.Build(D(2026, 12, 2), D(2027, 1, 31), Days(DayOfWeek.Monday, DayOfWeek.Thursday), 2, SeriesMode.Weekly);

        dates.Should().Equal(
            D(2026, 12, 3), D(2026, 12, 7), D(2026, 12, 17), D(2026, 12, 21), D(2026, 12, 31),
            D(2027, 1, 4), D(2027, 1, 14), D(2027, 1, 18), D(2027, 1, 28));
    }

    [Fact]
    public void Weekly_EndIsIncluded()
    {
        var dates = SeriesDates.Build(D(2026, 12, 1), D(2026, 12, 15), Days(DayOfWeek.Tuesday), 1, SeriesMode.Weekly);

        dates.Should().Equal(D(2026, 12, 1), D(2026, 12, 8), D(2026, 12, 15));
    }

    [Fact]
    public void Weekly_WholeYearWithAllWeekdays_GivesEveryDayOnce()
    {
        var all = Days(Enum.GetValues<DayOfWeek>());

        var dates = SeriesDates.Build(D(2026, 1, 1), D(2026, 12, 31), all, 1, SeriesMode.Weekly);

        dates.Should().HaveCount(365).And.BeInAscendingOrder().And.OnlyHaveUniqueItems();
        dates[0].Should().Be(D(2026, 1, 1));
        dates[^1].Should().Be(D(2026, 12, 31));
    }

    [Fact]
    public void R43_NoSelectedWeekdayAfterStart_GivesNothingEvenIfTheStartMatches()
    {
        // Wie im Original (GetSelectedDaysInPeriod zählt erst ab dem Tag nach dem Start).
        var dates = SeriesDates.Build(D(2026, 12, 7), D(2026, 12, 13), Days(DayOfWeek.Monday), 1, SeriesMode.Weekly);

        dates.Should().BeEmpty();
    }

    [Theory]
    [InlineData(SeriesMode.Weekly)]
    [InlineData(SeriesMode.Monthly)]
    public void R43_StartNotBeforeEnd_GivesNothing(SeriesMode mode)
    {
        SeriesDates.Build(D(2026, 12, 7), D(2026, 12, 7), Days(DayOfWeek.Monday), 1, mode).Should().BeEmpty();
        SeriesDates.Build(D(2026, 12, 14), D(2026, 12, 7), Days(DayOfWeek.Monday), 1, mode).Should().BeEmpty();
    }

    [Theory]
    [InlineData(SeriesMode.Weekly, 0)]
    [InlineData(SeriesMode.Monthly, 0)]
    [InlineData(SeriesMode.Weekly, -1)]
    [InlineData(SeriesMode.Monthly, -3)]
    public void R43_IntervalBelowOne_GivesNothing(SeriesMode mode, int interval)
    {
        // Berichtigt: Das Original lief wöchentlich mit negativem Intervall endlos.
        SeriesDates.Build(D(2026, 12, 1), D(2027, 3, 31), Days(DayOfWeek.Monday), interval, mode).Should().BeEmpty();
    }

    [Theory]
    [InlineData(SeriesMode.Weekly)]
    [InlineData(SeriesMode.Monthly)]
    public void R43_NoWeekdays_GivesNothing(SeriesMode mode)
    {
        SeriesDates.Build(D(2026, 12, 1), D(2027, 3, 31), Days(), 1, mode).Should().BeEmpty();
    }

    [Fact]
    public void Monthly_FirstMondayOfEachMonth()
    {
        var dates = SeriesDates.Build(D(2026, 12, 1), D(2027, 3, 31), Days(DayOfWeek.Monday), 1, SeriesMode.Monthly);

        dates.Should().Equal(D(2026, 12, 7), D(2027, 1, 4), D(2027, 2, 1), D(2027, 3, 1));
    }

    [Fact]
    public void Monthly_SecondMondayAndFriday_StaysWithinTheEnd()
    {
        // Original zusätzlich 8.2. und 12.2.2027, nach dem Ende (F-09).
        var dates = SeriesDates.Build(D(2026, 12, 1), D(2027, 1, 31), Days(DayOfWeek.Monday, DayOfWeek.Friday), 2, SeriesMode.Monthly);

        dates.Should().Equal(D(2026, 12, 11), D(2026, 12, 14), D(2027, 1, 8), D(2027, 1, 11));
    }

    [Fact]
    public void F09_Monthly_NoDateAfterTheEnd()
    {
        // Original: 28.12.2026 und 25.1.2027; der 25.1. liegt nach dem Ende 20.1.
        var dates = SeriesDates.Build(D(2026, 12, 1), D(2027, 1, 20), Days(DayOfWeek.Monday), 4, SeriesMode.Monthly);

        dates.Should().Equal(D(2026, 12, 28));
    }

    [Fact]
    public void Monthly_SeveralWeekdays_EachWeekdayCountsForItself()
    {
        // Original: 7.12.2026, 4.1. und 6.1.2027 – es verliert den ersten Mittwoch (2.12.), weil es den
        // Tag in der inneren Schleife verschiebt (M:888-893), und läuft über das Ende (F-09).
        var dates = SeriesDates.Build(D(2026, 12, 1), D(2026, 12, 31), Days(DayOfWeek.Monday, DayOfWeek.Wednesday), 1, SeriesMode.Monthly);

        dates.Should().Equal(D(2026, 12, 2), D(2026, 12, 7));
    }

    [Fact]
    public void Monthly_StartDoesNotCount()
    {
        // 7.12.2026 ist der erste Montag im Dezember und zugleich der Start.
        var dates = SeriesDates.Build(D(2026, 12, 7), D(2027, 1, 31), Days(DayOfWeek.Monday), 1, SeriesMode.Monthly);

        dates.Should().Equal(D(2027, 1, 4));
    }

    [Fact]
    public void Monthly_EndIsIncluded()
    {
        var dates = SeriesDates.Build(D(2026, 12, 1), D(2027, 1, 4), Days(DayOfWeek.Monday), 1, SeriesMode.Monthly);

        dates.Should().Equal(D(2026, 12, 7), D(2027, 1, 4));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(9)]
    public void Monthly_OrdinalFiveOrMore_MeansTheLastOfThatWeekday(int interval)
    {
        var dates = SeriesDates.Build(D(2026, 12, 1), D(2027, 3, 31), Days(DayOfWeek.Monday), interval, SeriesMode.Monthly);

        dates.Should().Equal(D(2026, 12, 28), D(2027, 1, 25), D(2027, 2, 22), D(2027, 3, 29));
    }

    [Fact]
    public void Monthly_AcrossTheYearEnd_UsesTheRightMonths()
    {
        var dates = SeriesDates.Build(D(2026, 11, 25), D(2027, 2, 28), Days(DayOfWeek.Sunday), 3, SeriesMode.Monthly);

        dates.Should().Equal(D(2026, 12, 20), D(2027, 1, 17), D(2027, 2, 21));
    }

    [Theory]
    [InlineData(2026, 12, DayOfWeek.Monday, 1, 7)]
    [InlineData(2026, 12, DayOfWeek.Tuesday, 1, 1)]
    [InlineData(2026, 12, DayOfWeek.Thursday, 5, 31)]
    [InlineData(2027, 2, DayOfWeek.Sunday, 4, 28)]
    [InlineData(2027, 2, DayOfWeek.Sunday, 5, 28)]
    [InlineData(2026, 3, DayOfWeek.Sunday, 5, 29)]
    [InlineData(2026, 3, DayOfWeek.Monday, 5, 30)]
    [InlineData(2026, 12, DayOfWeek.Monday, 0, 7)]
    [InlineData(2026, 12, DayOfWeek.Monday, -2, 7)]
    [InlineData(2026, 12, DayOfWeek.Monday, 7, 28)]
    [InlineData(2028, 2, DayOfWeek.Tuesday, 5, 29)]
    public void NthWeekdayOfMonth_MatchesTheOriginalHelper(int year, int month, DayOfWeek weekday, int ordinal, int expectedDay)
    {
        SeriesDates.NthWeekdayOfMonth(year, month, weekday, ordinal).Should().Be(D(year, month, expectedDay));
    }

    [Fact]
    public void Build_AtTheEndOfTheCalendar_DoesNotOverflow()
    {
        var all = Days(Enum.GetValues<DayOfWeek>());

        var weekly = SeriesDates.Build(D(9999, 12, 20), DateOnly.MaxValue, all, int.MaxValue, SeriesMode.Weekly);
        var monthly = SeriesDates.Build(D(9999, 11, 1), DateOnly.MaxValue, Days(DayOfWeek.Friday), int.MaxValue, SeriesMode.Monthly);

        weekly.Should().Equal(D(9999, 12, 20), D(9999, 12, 21), D(9999, 12, 22), D(9999, 12, 23), D(9999, 12, 24), D(9999, 12, 25), D(9999, 12, 26));
        monthly.Should().Equal(D(9999, 11, 26), D(9999, 12, 31));
    }

    [Fact]
    public void Build_ReturnsDatesInAscendingOrderWithoutDuplicates()
    {
        var dates = SeriesDates.Build(D(2026, 12, 1), D(2027, 6, 30), Days(DayOfWeek.Saturday, DayOfWeek.Monday, DayOfWeek.Wednesday), 3, SeriesMode.Weekly);

        dates.Should().NotBeEmpty().And.BeInAscendingOrder().And.OnlyHaveUniqueItems();
        dates.Should().OnlyContain(date => date >= D(2026, 12, 1) && date <= D(2027, 6, 30));
    }

    [Fact]
    public void Build_InvalidWeekday_Throws()
    {
        var act = () => SeriesDates.Build(D(2026, 12, 1), D(2026, 12, 31), Days((DayOfWeek)7), 1, SeriesMode.Weekly);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Build_InvalidMode_Throws()
    {
        var act = () => SeriesDates.Build(D(2026, 12, 1), D(2026, 12, 31), Days(DayOfWeek.Monday), 1, (SeriesMode)5);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Build_WithoutWeekdays_Throws()
    {
        var act = () => SeriesDates.Build(D(2026, 12, 1), D(2026, 12, 31), null!, 1, SeriesMode.Weekly);

        act.Should().Throw<ArgumentNullException>();
    }
}
