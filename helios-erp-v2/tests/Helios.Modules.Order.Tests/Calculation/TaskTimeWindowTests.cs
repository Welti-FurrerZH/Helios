using FluentAssertions;
using Helios.Modules.Order.Domain.Calculation;

namespace Helios.Modules.Order.Tests.Calculation;

/// <summary>Entwurf Auftrag 4.7 (R-30, R-31) und 4.1 (R-09): Zeiten der Etappe und Dauer des Depot-Fensters.</summary>
public sealed class TaskTimeWindowTests
{
    private static TimeOnly T(int hour, int minute = 0, int second = 0) => new(hour, minute, second);

    [Fact]
    public void Normalize_KeepsTimesThatAreAlreadyInOrder()
    {
        var times = TaskTimeWindow.Normalize(T(6, 30), T(18), T(8), T(16, 15));

        times.Should().Be((T(6, 30), T(18), T(8), T(16, 15)));
    }

    [Fact]
    public void Normalize_AllowsEqualTimes()
    {
        TaskTimeWindow.Normalize(T(8), T(8), T(8), T(8)).Should().Be((T(8), T(8), T(8), T(8)));
    }

    [Fact]
    public void Normalize_DepotToBeforeDepotFrom_SetsDepotToDepotFrom()
    {
        var times = TaskTimeWindow.Normalize(T(10), T(9), T(10), T(10));

        times.DepotTo.Should().Be(T(10));
    }

    [Fact]
    public void Normalize_CustomerFromBeforeDepotFrom_SetsItToDepotFrom()
    {
        var times = TaskTimeWindow.Normalize(T(7), T(17), T(6), T(12));

        times.Should().Be((T(7), T(17), T(7), T(12)));
    }

    [Fact]
    public void Normalize_CustomerFromAfterDepotTo_SetsItToDepotFromLikeTheOriginal()
    {
        // xsRange.ValidateTime2: ausserhalb → Depot von, nicht die nähere Grenze Depot bis.
        var times = TaskTimeWindow.Normalize(T(7), T(12), T(13), T(14));

        times.Should().Be((T(7), T(12), T(7), T(12)));
    }

    [Fact]
    public void Normalize_CustomerToAfterDepotTo_SetsItToDepotTo()
    {
        var times = TaskTimeWindow.Normalize(T(7), T(17), T(8), T(18));

        times.Should().Be((T(7), T(17), T(8), T(17)));
    }

    [Fact]
    public void Normalize_CustomerToBeforeCustomerFrom_SetsItToDepotToLikeTheOriginal()
    {
        // xsRange.ValidateTime3: ausserhalb → Depot bis, nicht die nähere Grenze Kunde von.
        var times = TaskTimeWindow.Normalize(T(7), T(17), T(10), T(9));

        times.Should().Be((T(7), T(17), T(10), T(17)));
    }

    [Fact]
    public void Normalize_ShorterDepotWindow_OpensCustomerWindowToTheDepotWindow()
    {
        // Kunde 10:00–11:00, Depot wird auf 07:00–09:00 gekürzt (A13 3.4).
        var times = TaskTimeWindow.Normalize(T(7), T(9), T(10), T(11));

        times.Should().Be((T(7), T(9), T(7), T(9)));
    }

    [Fact]
    public void Normalize_EverythingReversed_EndsInValidOrder()
    {
        var times = TaskTimeWindow.Normalize(T(18), T(6), T(20), T(5));

        times.Should().Be((T(18), T(18), T(18), T(18)));
    }

    [Theory]
    [InlineData(0, 23, 0, 23)]
    [InlineData(7, 6, 8, 5)]
    [InlineData(6, 18, 19, 20)]
    [InlineData(12, 12, 11, 13)]
    [InlineData(5, 22, 23, 4)]
    public void Normalize_AlwaysYieldsDepotFromCustomerFromCustomerToDepotTo(int depotFrom, int depotTo, int customerFrom, int customerTo)
    {
        var times = TaskTimeWindow.Normalize(T(depotFrom), T(depotTo), T(customerFrom), T(customerTo));

        times.DepotFrom.Should().Be(T(depotFrom), "Depot von wird nie verändert");
        times.CustomerFrom.Should().BeOnOrAfter(times.DepotFrom);
        times.CustomerTo.Should().BeOnOrAfter(times.CustomerFrom);
        times.DepotTo.Should().BeOnOrAfter(times.CustomerTo);
        TaskTimeWindow.Normalize(times.DepotFrom, times.DepotTo, times.CustomerFrom, times.CustomerTo)
            .Should().Be(times, "ein zweiter Durchlauf ändert nichts");
    }

    [Fact]
    public void NormalizeOptional_WithoutBothDepotTimes_ClearsAllFour()
    {
        TaskTimeWindow.NormalizeOptional(null, null, T(8), T(9)).Should().Be(((TimeOnly?)null, (TimeOnly?)null, (TimeOnly?)null, (TimeOnly?)null));
        TaskTimeWindow.NormalizeOptional(T(7), null, T(8), T(9)).Should().Be(((TimeOnly?)null, (TimeOnly?)null, (TimeOnly?)null, (TimeOnly?)null));
        TaskTimeWindow.NormalizeOptional(null, T(17), null, null).Should().Be(((TimeOnly?)null, (TimeOnly?)null, (TimeOnly?)null, (TimeOnly?)null));
    }

    [Fact]
    public void NormalizeOptional_MissingCustomerTimes_TakeTheDepotWindow()
    {
        var times = TaskTimeWindow.NormalizeOptional(T(7), T(17), null, null);

        times.Should().Be(((TimeOnly?)T(7), (TimeOnly?)T(17), (TimeOnly?)T(7), (TimeOnly?)T(17)));
    }

    [Fact]
    public void NormalizeOptional_WithAllTimes_AppliesNormalize()
    {
        var times = TaskTimeWindow.NormalizeOptional(T(7), T(17), T(6), T(18));

        times.Should().Be(((TimeOnly?)T(7), (TimeOnly?)T(17), (TimeOnly?)T(7), (TimeOnly?)T(17)));
    }

    [Fact]
    public void ApplyDepotSwitch_On_SetsAllFourTimesToTheDefaults()
    {
        var times = TaskTimeWindow.ApplyDepotSwitch(true, TaskTimeWindow.DefaultStart, TaskTimeWindow.DefaultStop);

        TaskTimeWindow.DefaultStart.Should().Be(T(6, 30));
        TaskTimeWindow.DefaultStop.Should().Be(T(18));
        times.Should().Be(((TimeOnly?)T(6, 30), (TimeOnly?)T(18), (TimeOnly?)T(6, 30), (TimeOnly?)T(18)));
    }

    [Fact]
    public void ApplyDepotSwitch_On_WithConfiguredDefaults_UsesThem()
    {
        var times = TaskTimeWindow.ApplyDepotSwitch(true, T(7), T(16, 45));

        times.Should().Be(((TimeOnly?)T(7), (TimeOnly?)T(16, 45), (TimeOnly?)T(7), (TimeOnly?)T(16, 45)));
    }

    [Fact]
    public void ApplyDepotSwitch_On_WithReversedDefaults_StillYieldsValidOrder()
    {
        var times = TaskTimeWindow.ApplyDepotSwitch(true, T(18), T(6, 30));

        times.Should().Be(((TimeOnly?)T(18), (TimeOnly?)T(18), (TimeOnly?)T(18), (TimeOnly?)T(18)));
    }

    [Fact]
    public void ApplyDepotSwitch_Off_ClearsAllFour()
    {
        TaskTimeWindow.ApplyDepotSwitch(false, TaskTimeWindow.DefaultStart, TaskTimeWindow.DefaultStop)
            .Should().Be(((TimeOnly?)null, (TimeOnly?)null, (TimeOnly?)null, (TimeOnly?)null));
    }

    [Theory]
    [InlineData(0, 0, 0, true)]
    [InlineData(6, 30, 0, true)]
    [InlineData(23, 45, 0, true)]
    [InlineData(7, 10, 0, false)]
    [InlineData(7, 59, 0, false)]
    [InlineData(8, 15, 1, false)]
    public void IsOnRaster_AcceptsOnlyFullQuarterHours(int hour, int minute, int second, bool expected)
    {
        TaskTimeWindow.IsOnRaster(T(hour, minute, second)).Should().Be(expected);
    }

    [Fact]
    public void IsOnRaster_RejectsFractionsOfASecond()
    {
        TaskTimeWindow.IsOnRaster(T(8).Add(TimeSpan.FromMilliseconds(1))).Should().BeFalse();
    }

    [Theory]
    [InlineData(6, 30, 18, 0, "11.5")]
    [InlineData(7, 0, 7, 15, "0.25")]
    [InlineData(7, 0, 16, 45, "9.75")]
    [InlineData(0, 0, 23, 45, "23.75")]
    [InlineData(7, 0, 14, 20, "7.33")]
    [InlineData(7, 0, 7, 10, "0.17")]
    [InlineData(7, 0, 7, 40, "0.67")]
    [InlineData(7, 0, 7, 1, "0.02")]
    public void DepotHours_IsWholeMinutesDividedBySixty_RoundedToTwoPlaces(int fromHour, int fromMinute, int toHour, int toMinute, string expected)
    {
        TaskTimeWindow.DepotHours(T(fromHour, fromMinute), T(toHour, toMinute))
            .Should().Be(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void DepotHours_IgnoresSecondsLikeTheOriginal()
    {
        // (Stunden × 60 + Minuten) / 60: 59 Minuten 30 Sekunden zählen als 59 Minuten.
        TaskTimeWindow.DepotHours(T(7, 0, 30), T(8)).Should().Be(0.98m);
        TaskTimeWindow.DepotHours(T(7), T(7, 0, 59)).Should().Be(0m);
    }

    [Fact]
    public void DepotHours_ResultHasAtMostTwoDecimals()
    {
        for (var minute = 1; minute < 24 * 60; minute += 7)
        {
            var hours = TaskTimeWindow.DepotHours(T(0), TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minute)));

            (hours * 100m).Should().Be(decimal.Truncate(hours * 100m), $"{minute} Minuten");
            Math.Abs(hours - (minute / 60m)).Should().BeLessThanOrEqualTo(0.005m);
        }
    }

    [Fact]
    public void DepotHours_WithoutTimes_IsZero()
    {
        TaskTimeWindow.DepotHours(null, null).Should().Be(0m);
        TaskTimeWindow.DepotHours(T(7), null).Should().Be(0m);
        TaskTimeWindow.DepotHours(null, T(17)).Should().Be(0m);
    }

    [Fact]
    public void DepotHours_ToNotAfterFrom_IsZero()
    {
        TaskTimeWindow.DepotHours(T(8), T(8)).Should().Be(0m);
        TaskTimeWindow.DepotHours(T(18), T(6, 30)).Should().Be(0m, "kein Fenster über Mitternacht");
    }

    [Fact]
    public void DepotHours_OfTheDefaultWindow_IsElevenAndAHalf()
    {
        var (depotFrom, depotTo, _, _) = TaskTimeWindow.ApplyDepotSwitch(true, TaskTimeWindow.DefaultStart, TaskTimeWindow.DefaultStop);

        TaskTimeWindow.DepotHours(depotFrom, depotTo).Should().Be(11.5m);
    }
}
