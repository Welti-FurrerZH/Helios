using Helios.Modules.Warehouse.Application.Wms.Tracking.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms.Tracking.Rules;

namespace Helios.Modules.Warehouse.Application.Wms.Tracking.Common;

/// <summary>
/// Die Stufentexte einer Sprache als Eingabe der Regeln (WR-T57) und für die Beschriftung (WR-T73). Werte ausserhalb
/// 20..39 übergeht der Katalog (3.4).
/// </summary>
public sealed class WmsTrackingStageCatalog
{
    private readonly Dictionary<int, string> _names;
    private readonly int[]? _defined;

    private WmsTrackingStageCatalog(Dictionary<int, string> names, int[]? defined)
    {
        _names = names;
        _defined = defined;
    }

    /// <summary>
    /// Nummern der nicht gelöschten Werte (wählbare Stufen, WR-T57); <c>null</c> ohne Texte (Port nicht angeschlossen oder
    /// Typ ohne Werte): dann sind alle Stufen des Bereichs wählbar.
    /// </summary>
    public IReadOnlyCollection<int>? DefinedStages => _defined;

    /// <summary>Katalog ohne Texte (alle Stufen als «Stufe n»).</summary>
    public static WmsTrackingStageCatalog Empty { get; } = new(new Dictionary<int, string>(), null);

    /// <summary>Baut den Katalog aus den Werten des Ports.</summary>
    /// <param name="texts">Die Werte des Typs 1675.</param>
    public static WmsTrackingStageCatalog From(IReadOnlyCollection<WmsTrackingStageText> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        var stages = texts.Where(text => TrackingStageRules.DirectionOf(text.Stage) is not null).ToList();
        if (stages.Count == 0)
        {
            return Empty;
        }

        // Je Nummer gilt ein nicht gelöschter Wert vor einem gelöschten.
        var names = new Dictionary<int, string>();
        foreach (var text in stages.OrderBy(text => text.IsDeleted ? 1 : 0))
        {
            names.TryAdd(text.Stage, text.Name);
        }

        var defined = stages.Where(text => !text.IsDeleted).Select(text => text.Stage).Distinct().Order().ToArray();
        return new WmsTrackingStageCatalog(names, defined);
    }

    /// <summary>Lädt den Katalog über den Port.</summary>
    /// <param name="port">Der Port.</param>
    /// <param name="language">Sprachcode.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    public static async Task<WmsTrackingStageCatalog> LoadAsync(IWmsTrackingStageTexts port, string language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(port);
        if (!port.IsAvailable)
        {
            return Empty;
        }

        var texts = await port.ListAsync(string.IsNullOrWhiteSpace(language) ? "de" : language.Trim(), cancellationToken).ConfigureAwait(false);
        return From(texts);
    }

    /// <summary>WR-T73: «Nummer Text», ohne Text «Stufe n».</summary>
    /// <param name="stage">Die Stufe.</param>
    public string Label(int stage) => TrackingStageRules.Label(stage, _names.GetValueOrDefault(stage));
}
