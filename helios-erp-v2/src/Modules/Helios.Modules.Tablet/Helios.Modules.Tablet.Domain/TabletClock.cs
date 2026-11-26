namespace Helios.Modules.Tablet.Domain;

/// <summary>Zeitpunkte des Moduls werden in UTC gespeichert.</summary>
public static class TabletClock
{
    /// <summary>Wandelt in UTC; ein Zeitpunkt ohne Art gilt als UTC.</summary>
    public static DateTime Utc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    /// <summary>Wie <see cref="Utc(DateTime)"/> für einen Wert, der fehlen kann.</summary>
    public static DateTime? Utc(DateTime? value) => value is { } time ? Utc(time) : null;
}
