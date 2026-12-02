using Helios.Modules.Warehouse.Application.Common;

namespace Helios.Api.Integration.Warehouse.Core;

/// <summary>Liest den Abschnitt <c>Helios:Warehouse</c> einmal beim Start und prüft ihn.</summary>
public static class WarehouseConfiguration
{
    /// <summary>Längster Zeitraum einer Liste, der sich einstellen lässt (zehn Jahre).</summary>
    public const int MaxListRangeDaysLimit = 3660;

    public static WarehouseSettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var settings = configuration.GetSection(WarehouseSettings.SectionName).Get<WarehouseSettings>() ?? new WarehouseSettings();
        Ensure(
            settings.SyncIntervalMinutes is >= WarehouseSettings.MinSyncIntervalMinutes and <= WarehouseSettings.MaxSyncIntervalMinutes,
            nameof(WarehouseSettings.SyncIntervalMinutes),
            $"zwischen {WarehouseSettings.MinSyncIntervalMinutes} und {WarehouseSettings.MaxSyncIntervalMinutes} liegen");
        Ensure(
            settings.MaxListRangeDays is >= 1 and <= MaxListRangeDaysLimit,
            nameof(WarehouseSettings.MaxListRangeDays),
            $"zwischen 1 und {MaxListRangeDaysLimit} liegen");
        Ensure(
            settings.MaxListRows is >= 1 and <= WarehouseSettings.MaxPrintRows,
            nameof(WarehouseSettings.MaxListRows),
            $"zwischen 1 und {WarehouseSettings.MaxPrintRows} liegen");

        return settings with { ItemStockNumberBelow = (settings.ItemStockNumberBelow ?? string.Empty).Trim() };
    }

    private static void Ensure(bool valid, string name, string requirement)
    {
        if (!valid)
        {
            throw new InvalidOperationException($"{WarehouseSettings.SectionName}:{name} muss {requirement}.");
        }
    }
}
