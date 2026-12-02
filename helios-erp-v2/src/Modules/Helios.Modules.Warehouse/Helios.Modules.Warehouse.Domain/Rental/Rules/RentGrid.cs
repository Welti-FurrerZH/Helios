namespace Helios.Modules.Warehouse.Domain.Rental.Rules;

/// <summary>Raster der Mietperioden (R-33): Halbmonate 1.–15. und 16.–Monatsende oder Kalendermonate.</summary>
public static class RentGrid
{
    /// <summary>Der letzte Tag des ersten Halbmonats.</summary>
    public const int HalfMonthLastDay = 15;

    /// <summary>Die Zelle, die den Tag enthält.</summary>
    /// <param name="day">Tag.</param>
    /// <param name="grid">Raster.</param>
    /// <returns>Erster und letzter Tag der Zelle.</returns>
    public static (DateOnly Start, DateOnly End) CellOf(DateOnly day, RentGridKind grid)
    {
        var monthStart = new DateOnly(day.Year, day.Month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        return grid switch
        {
            RentGridKind.Month => (monthStart, monthEnd),
            RentGridKind.HalfMonth => day.Day <= HalfMonthLastDay
                ? (monthStart, new DateOnly(day.Year, day.Month, HalfMonthLastDay))
                : (new DateOnly(day.Year, day.Month, HalfMonthLastDay + 1), monthEnd),
            _ => throw new ArgumentOutOfRangeException(nameof(grid), grid, "Unbekanntes Raster."),
        };
    }

    /// <summary>Periode einer Zelle: 0.5 je Halbmonat, 1 je Monat.</summary>
    public static decimal UnitOf(RentGridKind grid) => grid switch
    {
        RentGridKind.Month => 1m,
        RentGridKind.HalfMonth => 0.5m,
        _ => throw new ArgumentOutOfRangeException(nameof(grid), grid, "Unbekanntes Raster."),
    };
}
