namespace Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;

/// <summary>Wiederholung des Versands (WR-P55): sofort, dann nach 1, 5, 15, 60 und 240 Minuten; danach «fehlgeschlagen».</summary>
public static class PortalNotificationRules
{
    private static readonly TimeSpan[] _retryDelays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromMinutes(60),
        TimeSpan.FromMinutes(240),
    ];

    /// <summary>
    /// Zeitpunkt des nächsten Versuchs nach <paramref name="attempts"/> misslungenen Versuchen: 0 → sofort, 1 → nach einer
    /// Minute … 5 → nach 240 Minuten; ab 6 <c>null</c> (fehlgeschlagen; das Original verschluckte Fehler, A-P16).
    /// </summary>
    public static DateTimeOffset? NextAttempt(int attempts, DateTimeOffset now)
    {
        if (attempts <= 0)
        {
            return now;
        }

        return attempts <= _retryDelays.Length ? now.Add(_retryDelays[attempts - 1]) : null;
    }
}

/// <summary>Freigegebene Typengruppen des Portals (WR-P29; Einstellung <c>TypeGroups</c>).</summary>
public static class PortalTypeGroups
{
    /// <summary>Gruppe «Auftragsstatus».</summary>
    public const int OrderStatus = 1092;

    /// <summary>Gruppe «Einheiten».</summary>
    public const int Units = 1072;

    /// <summary>Gruppe «Adressarten».</summary>
    public const int AddressKinds = 1106;

    /// <summary>
    /// Vorgabe: 1092 nur mit 14, 15, 21, 99 (Status-Filter des Originals), 1072 und 1106 ganz. Das Original lieferte ohne
    /// Gruppe alle 411 Typen (A-P18).
    /// </summary>
    public static IReadOnlyDictionary<int, int[]?> Default { get; } = new Dictionary<int, int[]?>
    {
        [OrderStatus] = [PortalOrderStatus.Reservation, PortalOrderStatus.Entered, PortalOrderStatus.Confirmed, PortalOrderStatus.Done],
        [Units] = null,
        [AddressKinds] = null,
    };

    /// <summary><c>true</c>, wenn die Gruppe freigegeben ist.</summary>
    public static bool IsGroupAllowed(IReadOnlyDictionary<int, int[]?> allowed, int group)
    {
        ArgumentNullException.ThrowIfNull(allowed);
        return allowed.ContainsKey(group);
    }

    /// <summary>
    /// <c>true</c>, wenn die Gruppe freigegeben ist und der Wert darin: ohne Werteliste (<c>null</c>) jeder Wert, sonst nur
    /// die genannten.
    /// </summary>
    public static bool IsAllowed(IReadOnlyDictionary<int, int[]?> allowed, int group, int value)
    {
        ArgumentNullException.ThrowIfNull(allowed);
        return allowed.TryGetValue(group, out var values) && (values is null || values.Contains(value));
    }
}
