using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;

namespace Helios.Modules.Warehouse.Domain.Stock;

/// <summary>Filter des Journals (Listen und Kontoblatt; alle Angaben wahlweise).</summary>
/// <param name="ValueFrom">Valuta ab (einschliesslich).</param>
/// <param name="ValueTo">Valuta bis (einschliesslich).</param>
/// <param name="Kind">Art der Bewegung.</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="CustomerId">Kunde.</param>
/// <param name="OrderId">Auftrag.</param>
/// <param name="TaskId">Etappe.</param>
/// <param name="LocationIds">Orte (Quelle oder Ziel; höchstens 500).</param>
/// <param name="WarehouseNames">
/// Namen von Lagerhäusern (erster Teil des gespeicherten Pfads; höchstens
/// <see cref="MaxWarehouseNames"/>). Erweitert die Bedingung der Orte um ein ODER: Der Pfad der Quelle
/// oder des Ziels ist der Name oder beginnt mit «Name/». So erscheinen auch übernommene Bewegungen ohne
/// Ort (nur mit Pfad). Ohne <paramref name="LocationIds"/> gilt die Bedingung der Namen allein.
/// </param>
public sealed record StockMovementFilter(
    DateOnly? ValueFrom,
    DateOnly? ValueTo,
    StockMovementKind? Kind,
    Guid? ItemId,
    Guid? CustomerId,
    Guid? OrderId,
    Guid? TaskId,
    IReadOnlyCollection<StorageLocationId>? LocationIds,
    IReadOnlyCollection<string>? WarehouseNames = null)
{
    /// <summary>Höchstens so viele Namen von Lagerhäusern je Abfrage (je Name vier Bedingungen).</summary>
    public const int MaxWarehouseNames = 50;

    /// <summary>Trennzeichen der Teile eines gespeicherten Pfads.</summary>
    public const string PathSeparator = "/";

    /// <summary>
    /// Der gespeicherte Pfad liegt im Lagerhaus mit diesem Namen: Er ist der Name oder beginnt mit
    /// «Name/» (genau nach Zeichen; «Lager 1» trifft «Lager 10/…» nicht).
    /// </summary>
    public static bool IsUnder(string? path, string? warehouseName)
    {
        if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(warehouseName))
        {
            return false;
        }

        return string.Equals(path, warehouseName, StringComparison.Ordinal)
            || path.StartsWith(warehouseName + PathSeparator, StringComparison.Ordinal);
    }
}

/// <summary>Leser des Journals für Listen und Stichtag (nur lesen, geblättert; Entwurf «Lager» 8.3).</summary>
public interface IStockJournalReader
{
    /// <summary>
    /// Bewegungen nach Valuta und Buchungszeit, geblättert (<paramref name="take"/> 1 bis 5000). Ohne
    /// Artikel und ohne Auftrag (die zwei Indizes, die eine Suche allein eingrenzen) braucht der Filter
    /// Valuta von und bis über höchstens <c>WarehouseSettings.MaxListRangeDays</c> Tage (beide
    /// eingeschlossen, <see cref="Rules.ListRange"/>), sonst Regel
    /// <see cref="Rules.WarehouseRuleNames.ListRangeInvalid"/>. Die Listen (Paket LD) prüfen den
    /// Zeitraum zusätzlich in ihrer Prüfung, damit die Meldung beim Feld steht.
    /// </summary>
    Task<(IReadOnlyList<StockMovement> Items, int Total)> SearchAsync(StockMovementFilter filter, int skip, int take, CancellationToken ct = default);

    /// <summary>Bewegungen mit Valuta nach dem Stichtag (R-L50), wahlweise nur der Artikel (höchstens 500).</summary>
    Task<IReadOnlyList<MovementDelta>> ListAfterAsync(DateOnly valueDate, IReadOnlyCollection<Guid>? itemIds, CancellationToken ct = default);

    /// <summary>
    /// Summe des Journals je Artikel: Einlagerungen − Auslagerungen (Abgleich R-L50; Umlagerungen
    /// neutral). Mit Artikeln je 500 über den Index <c>(tenant_id, item_id, value_date)</c> mit
    /// <c>kind</c>, <c>quantity</c>; ohne Artikel (<c>null</c>) alle Artikel des Journals über denselben
    /// Index allein (wie das Original die ganze Journalsumme bildet), höchstens 50'000 Artikel, sonst
    /// Regel <see cref="Rules.WarehouseRuleNames.ListTooManyRows"/>.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, decimal>> JournalTotalsAsync(IReadOnlyCollection<Guid>? itemIds, CancellationToken ct = default);
}
