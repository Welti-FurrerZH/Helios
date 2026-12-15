using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Warehouse.Application.Wms.Pricing;

/// <summary>Grenzen des Preismodells und der Preisberechnung.</summary>
public static class WmsPricingLimits
{
    /// <summary>Höchstens so viele Tage umfasst der Zeitraum der Schrittkosten (WR-72).</summary>
    public const int MaxStepCostDays = 366;

    /// <summary>Höchstens so viele Stufen, Distanzen bzw. Stufengruppen je Preismodell (heute 29, 5, 20).</summary>
    public const int MaxParts = 500;

    /// <summary>Höchstens so viele Preise je Preismodell (heute 32 Zeilen; Kategorie × Distanz × Stufe).</summary>
    public const int MaxPrices = 20_000;

    /// <summary>Höchstens so viele Kundenartikel bzw. Positionen je Preisberechnung.</summary>
    public const int MaxItems = 1_000;

    /// <summary>Höchstens so viele Etappen liest die Schrittkosten-Rechnung (darüber: Zeitraum kürzen).</summary>
    public const int MaxTasks = 20_000;

    /// <summary>Höchstens so viele WMS-Aufträge eines Lagerkunden liest die Schrittkosten-Rechnung.</summary>
    public const int MaxOrders = 100_000;

    /// <summary>Höchstlänge eines Schlüssels der Eingabe.</summary>
    public const int MaxKeyLength = 64;
}

/// <summary>Das Preismodell eines Lagerkunden mit Distanzen, Kategorien und Auftragsarten (Maske «Artikel-Preismodell»).</summary>
public sealed record GetWmsPriceModel(Guid ClientId) : IQuery<WmsPriceModelDto>;

/// <summary>
/// Speichert das Preismodell eines Lagerkunden als Ganzes (WR-70; eine Zelle = Speichern des Modells mit Versionsmarke):
/// Stufen, Stufengruppen, Distanzen und Preise der Eingabe ersetzen die bisherigen. Ohne Preismodell legt der Befehl eines
/// an (<paramref name="ExpectedVersion"/> leer). Liefert die Id des Preismodells.
/// </summary>
public sealed record SaveWmsPriceModel(Guid ClientId, uint? ExpectedVersion, WmsPriceModelInput Input) : ICommand<Guid>;

/// <summary>Preis je Kundenartikel des Lagerkunden für eine Auftragsart (WR-71; auch Teil 4); nur Anmeldung.</summary>
public sealed record CalculateWmsPrices(Guid ClientId, int LineTypeNumber, IReadOnlyList<Guid> ItemIds) : IQuery<IReadOnlyList<WmsItemPriceDto>>;

/// <summary>Preis eines Kundenartikels (WR-71); fremde Artikel fehlen in der Antwort.</summary>
/// <param name="ItemId">Der Kundenartikel.</param>
/// <param name="LineTypeNumber">Die Auftragsart.</param>
/// <param name="DistanceId">Die Distanz der Rechnung (Vorgabe des Lagerkunden, sonst kleinstes «km von»); leer ohne Distanz.</param>
/// <param name="Price">Σ der Preise der Stufen der Auftragsart; fehlender Preis = 0.</param>
public sealed record WmsItemPriceDto(Guid ItemId, int LineTypeNumber, Guid? DistanceId, decimal Price);

/// <summary>Preismodell eines Lagerkunden (Maske «Artikel-Preismodell»).</summary>
/// <param name="ClientId">Der Lagerkunde.</param>
/// <param name="ModelId">Das Preismodell; leer, solange keines besteht.</param>
/// <param name="Version">Versionsmarke des Preismodells; leer, solange keines besteht.</param>
/// <param name="Description">Bezeichnung.</param>
/// <param name="DefaultDistanceId">Distanz des Lagerkunden (Vorgabe der Rechnung, WR-71).</param>
/// <param name="Steps">Stufen nach Auftragsart und Reihenfolge.</param>
/// <param name="StepGroups">Stufengruppen (welche Stufen eine Auftragsart kostet).</param>
/// <param name="Distances">Distanzen des Lagerkunden nach «km von».</param>
/// <param name="Prices">Preise je Kategorie, Distanz und Stufe.</param>
/// <param name="Categories">Kategorien des Lagerkunden (Achse des Rasters).</param>
/// <param name="LineTypes">Auftragsarten (Liste 1087 des WMS).</param>
public sealed record WmsPriceModelDto(
    Guid ClientId,
    Guid? ModelId,
    uint? Version,
    string Description,
    Guid? DefaultDistanceId,
    IReadOnlyList<WmsPriceStepDto> Steps,
    IReadOnlyList<WmsPriceStepGroupDto> StepGroups,
    IReadOnlyList<WmsPriceDistanceDto> Distances,
    IReadOnlyList<WmsPriceEntryDto> Prices,
    IReadOnlyList<WmsPriceCategoryDto> Categories,
    IReadOnlyList<WmsLineTypeDto> LineTypes);

/// <summary>Stufe (Prozessschritt) des Preismodells.</summary>
public sealed record WmsPriceStepDto(Guid Id, int LineTypeNumber, string Description, int SortOrder);

/// <summary>Stufengruppe: die Auftragsart kostet die Stufe.</summary>
public sealed record WmsPriceStepGroupDto(Guid Id, int LineTypeNumber, Guid StepId, string Description);

/// <summary>Distanz des Lagerkunden.</summary>
public sealed record WmsPriceDistanceDto(Guid Id, string Description, decimal KmFrom, decimal KmTo, bool ShowInPortal);

/// <summary>Preis je Kategorie, Distanz und Stufe.</summary>
public sealed record WmsPriceEntryDto(Guid CategoryId, Guid DistanceId, Guid StepId, decimal Price);

/// <summary>Kategorie des Lagerkunden.</summary>
public sealed record WmsPriceCategoryDto(Guid Id, string Number, string Name);

/// <summary>Auftragsart (Liste 1087 des WMS).</summary>
public sealed record WmsLineTypeDto(int Number, string Letter, string Name);

/// <summary>
/// Eingabe des Preismodells. Stufen und Distanzen tragen einen Schlüssel der Eingabe (<c>Key</c>), auf den Stufengruppen und
/// Preise verweisen; bestehende tragen zudem ihre <c>Id</c>. Was fehlt, wird entfernt (weich); eine Stufe mit ihren
/// Stufengruppen und Preisen, eine Distanz mit ihren Preisen.
/// </summary>
public sealed record WmsPriceModelInput(
    string Description,
    IReadOnlyList<WmsPriceStepInput> Steps,
    IReadOnlyList<WmsPriceStepGroupInput> StepGroups,
    IReadOnlyList<WmsPriceDistanceInput> Distances,
    IReadOnlyList<WmsPriceEntryInput> Prices);

/// <summary>Stufe der Eingabe; <c>Id</c> leer = neu.</summary>
public sealed record WmsPriceStepInput(string Key, Guid? Id, int LineTypeNumber, string Description, int SortOrder);

/// <summary>Stufengruppe der Eingabe: Auftragsart und Schlüssel der Stufe.</summary>
public sealed record WmsPriceStepGroupInput(int LineTypeNumber, string StepKey, string? Description);

/// <summary>Distanz der Eingabe; <c>Id</c> leer = neu (WR-70: 0 ≤ «km von» ≤ «km bis»).</summary>
public sealed record WmsPriceDistanceInput(string Key, Guid? Id, string Description, decimal KmFrom, decimal KmTo, bool ShowInPortal);

/// <summary>Preis der Eingabe (WR-70: ≥ 0); fehlt eine Zelle, gibt es keinen Preis (zählt 0).</summary>
public sealed record WmsPriceEntryInput(Guid CategoryId, string DistanceKey, string StepKey, decimal Price);
