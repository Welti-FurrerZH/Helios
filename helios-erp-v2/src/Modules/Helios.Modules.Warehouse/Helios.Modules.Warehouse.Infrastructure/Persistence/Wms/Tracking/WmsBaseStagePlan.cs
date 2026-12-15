using Helios.Modules.Warehouse.Application.Wms.Tracking.Common;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Tracking;

/// <summary>Schlüssel der Einmaligkeit je Stufe (WR-T62; eindeutige Indizes <c>task_stage_serial</c> und <c>task_stage_item</c>).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="Stage">Die Stufe.</param>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="SerialNumberId">Die Seriennummer; leer bei Mengenartikeln.</param>
internal readonly record struct WmsStageKey(Guid TaskId, int Stage, Guid ItemId, Guid? SerialNumberId)
{
    public static WmsStageKey Of(WmsTrackingEntry entry) => new(entry.TaskId, entry.Stage, entry.ItemId, entry.SerialNumberId);
}

/// <summary>Ergebnis der Planung: neue Einträge und übergangene unvollständige Eingaben.</summary>
/// <param name="Entries">Angaben der neuen Einträge in der Reihenfolge der Eingaben.</param>
/// <param name="Incomplete">Eingaben ohne Auftrag, Etappe, Lagerkunde, Artikel oder mit unbekannter Richtung.</param>
internal sealed record WmsBaseStagePlanResult(IReadOnlyList<WmsTrackingEntryData> Entries, IReadOnlyList<WmsBaseStageInput> Incomplete);

/// <summary>
/// Reine Planung der Grundstufen (WR-T62, WR-T68) für <see cref="WmsTrackingJournal"/>: vorhandene Stücke übergehen,
/// dieselbe Seriennummer einmal, Mengen desselben Mengenartikels je Etappe zusammenzählen.
/// </summary>
internal static class WmsBaseStagePlan
{
    /// <summary>Plant die neuen Einträge.</summary>
    /// <param name="inputs">Die gebuchten Stücke.</param>
    /// <param name="existing">Schon vorhandene, nicht zurückgenommene Grundstufen (gespeichert oder neu in dieser Anfrage).</param>
    public static WmsBaseStagePlanResult Plan(IReadOnlyList<WmsBaseStageInput> inputs, IReadOnlySet<WmsStageKey> existing)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(existing);

        var planned = new List<WmsTrackingEntryData>();
        var positions = new Dictionary<WmsStageKey, int>();
        var incomplete = new List<WmsBaseStageInput>();
        foreach (var input in inputs)
        {
            if (!IsComplete(input))
            {
                incomplete.Add(input);
                continue;
            }

            var serial = NonEmpty(input.SerialNumberId);
            var key = KeyOf(input);
            if (existing.Contains(key))
            {
                continue;
            }

            if (positions.TryGetValue(key, out var index))
            {
                if (serial is null)
                {
                    planned[index] = planned[index] with { Quantity = planned[index].Quantity + input.Quantity };
                }

                continue;
            }

            positions[key] = planned.Count;
            planned.Add(new WmsTrackingEntryData(
                input.OrderId,
                input.TaskId,
                NonEmpty(input.PositionId),
                input.ClientId,
                input.ItemId,
                serial,
                input.Direction,
                key.Stage,
                serial is null ? input.Quantity : 1m,
                input.RecordedAt,
                NonEmpty(input.UserId),
                input.UserName ?? string.Empty));
        }

        return new WmsBaseStagePlanResult(planned, incomplete);
    }

    /// <summary>Der Schlüssel einer vollständigen Eingabe.</summary>
    public static WmsStageKey KeyOf(WmsBaseStageInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return new WmsStageKey(input.TaskId, WmsTrackingKeys.BaseStage(input.Direction), input.ItemId, NonEmpty(input.SerialNumberId));
    }

    /// <summary>Auftrag, Etappe, Lagerkunde, Artikel und eine bekannte Richtung.</summary>
    public static bool IsComplete(WmsBaseStageInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.OrderId != Guid.Empty
            && input.TaskId != Guid.Empty
            && input.ClientId != Guid.Empty
            && input.ItemId != Guid.Empty
            && Enum.IsDefined(input.Direction);
    }

    private static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;
}
