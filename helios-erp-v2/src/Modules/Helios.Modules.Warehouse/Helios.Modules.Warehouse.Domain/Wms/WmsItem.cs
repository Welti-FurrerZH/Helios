using System.Text.Json;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms;

/// <summary>Die Felder eines Kundenartikels aus Maske und Übernahme (Entwurf «WMS-Kern» 3.4).</summary>
public sealed record WmsItemData(
    WmsClientId ClientId,
    string Number,
    string Number1,
    string Number2,
    string Number3,
    string Number4,
    string Name,
    string Description,
    string? TranslationsJson,
    WmsItemGroupId? GroupId,
    WmsItemCategoryId? CategoryId,
    WmsManufacturerId? ManufacturerId,
    int UnitNumber,
    decimal Price,
    decimal Volume,
    decimal Weight,
    decimal Length,
    decimal Width,
    decimal Height,
    decimal MinQuantity,
    decimal MaxQuantity,
    decimal QuantityInBox,
    decimal QuantityOnPallet,
    string Color,
    string Material,
    string Owner,
    bool IsFifo,
    bool IsLot,
    bool HasAssetNumber,
    bool HasSerialNumbers,
    bool IsWarehouseBox,
    bool IsActive);

/// <summary>
/// Kundenartikel (Tabelle <c>wms_items</c>; Altsystem <c>tblItem</c> des WMS; Entwurf «WMS-Kern» 3.4, E-1).
/// Bestand und Bewegung tragen seine Id als <c>ItemId</c>; der Katalog-Dekorator löst sie auf (6.3).
/// </summary>
/// <remarks>
/// Die Domäne prüft WR-12 (Mengen und Masse ab 0, Höchstbestand 0 = ohne Grenze, sonst ≥ Mindestbestand) und
/// WR-13 (Kennzeichen «mit Seriennummern»). Gruppe, Kategorie und Hersteller desselben Lagerkunden (WR-10) und die
/// Eindeutigkeit der Nummer (WR-11) prüft die Anwendung.
/// </remarks>
public sealed class WmsItem : AuditableEntity<WmsItemId>
{
    private WmsItem(WmsItemId id, WmsClientId clientId, int? legacyId)
        : base(id)
    {
        ClientId = clientId;
        LegacyId = legacyId;
    }

    private WmsItem()
    {
    }

    /// <summary>Lagerkunde (fest, WR-10).</summary>
    public WmsClientId ClientId { get; private set; }

    public string Number { get; private set; } = string.Empty;

    public string Number1 { get; private set; } = string.Empty;

    public string Number2 { get; private set; } = string.Empty;

    public string Number3 { get; private set; } = string.Empty;

    public string Number4 { get; private set; } = string.Empty;

    /// <summary>Bezeichnung (Deutsch).</summary>
    public string Name { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    /// <summary>Übersetzungen (<c>jsonb</c>, fr/it/en: Name, Description); <c>null</c> ohne.</summary>
    public string? TranslationsJson { get; private set; }

    public WmsItemGroupId? GroupId { get; private set; }

    public WmsItemCategoryId? CategoryId { get; private set; }

    public WmsManufacturerId? ManufacturerId { get; private set; }

    /// <summary>Mengeneinheit (Liste Mengeneinheit).</summary>
    public int UnitNumber { get; private set; }

    /// <summary>«Preis» (<c>decPurchasePrice</c>).</summary>
    public decimal Price { get; private set; }

    public decimal Volume { get; private set; }

    public decimal Weight { get; private set; }

    public decimal Length { get; private set; }

    public decimal Width { get; private set; }

    public decimal Height { get; private set; }

    public decimal MinQuantity { get; private set; }

    /// <summary>Höchstbestand; 0 = ohne Grenze.</summary>
    public decimal MaxQuantity { get; private set; }

    public decimal QuantityInBox { get; private set; }

    public decimal QuantityOnPallet { get; private set; }

    public string Color { get; private set; } = string.Empty;

    public string Material { get; private set; } = string.Empty;

    /// <summary>«Besitzer».</summary>
    public string Owner { get; private set; } = string.Empty;

    public bool IsFifo { get; private set; }

    public bool IsLot { get; private set; }

    /// <summary>«mit Asset-Nr.» (WR-27).</summary>
    public bool HasAssetNumber { get; private set; }

    /// <summary>«mit Seriennummern» (WR-13, WR-23).</summary>
    public bool HasSerialNumbers { get; private set; }

    public bool IsWarehouseBox { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>Altsystem <c>intItemID</c> (WMS).</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Legt einen Kundenartikel an (WR-10, WR-12).</summary>
    public static WmsItem Create(WmsItemId id, WmsItemData data, int? legacyId = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Ein Kundenartikel braucht eine Id.", nameof(id));
        }

        if (data.ClientId.IsEmpty)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.ItemClientRequired, "Ein Kundenartikel gehört genau einem Lagerkunden.");
        }

        var item = new WmsItem(id, data.ClientId, legacyId);
        item.Apply(data);
        return item;
    }

    /// <summary>
    /// Ändert die Felder (WR-12). «mit Seriennummern» lässt sich nur ändern, solange keine Seriennummer und kein
    /// Bestand des Artikels besteht (WR-13); den Lagerkunden ändert die Maske nie (WR-10).
    /// </summary>
    /// <param name="data">Die neuen Felder.</param>
    /// <param name="hasSerialsOrStock">Es gibt Seriennummern oder Bestand des Artikels.</param>
    public void Update(WmsItemData data, bool hasSerialsOrStock)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.ClientId != ClientId)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.ItemWrongClient, "Ein Kundenartikel wechselt den Lagerkunden nicht.");
        }

        if (data.HasSerialNumbers != HasSerialNumbers && hasSerialsOrStock)
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.ItemSerialFlagLocked,
                "«mit Seriennummern» lässt sich nur ändern, solange keine Seriennummer und kein Bestand des Artikels besteht.");
        }

        Apply(data);
    }

    private void Apply(WmsItemData data)
    {
        var min = WmsValues.Quantity(data.MinQuantity, "Mindestbestand");
        var max = WmsValues.Quantity(data.MaxQuantity, "Höchstbestand");
        if (max != 0m && max < min)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.ItemMaxBelowMin, "Der Höchstbestand ist 0 (ohne Grenze) oder mindestens der Mindestbestand.");
        }

        if (data.UnitNumber < 0)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.ValueInvalid, "Die Mengeneinheit ist ungültig.");
        }

        Number = WmsValues.RequiredText(data.Number, WmsValues.ItemNumberMaxLength, WmsRuleNames.ItemNumberRequired, "Artikelnummer");
        Number1 = WmsValues.Text(data.Number1, WmsValues.ItemNumberMaxLength, "Nummer 1");
        Number2 = WmsValues.Text(data.Number2, WmsValues.ItemNumberMaxLength, "Nummer 2");
        Number3 = WmsValues.Text(data.Number3, WmsValues.ItemNumberMaxLength, "Nummer 3");
        Number4 = WmsValues.Text(data.Number4, WmsValues.ItemNumberMaxLength, "Nummer 4");
        Name = WmsValues.RequiredText(data.Name, WmsValues.ItemNameMaxLength, WmsRuleNames.ItemNameRequired, "Bezeichnung");
        Description = WmsValues.LongText(data.Description);
        TranslationsJson = WmsTranslations.Normalize(data.TranslationsJson);
        GroupId = data.GroupId is { IsEmpty: false } group ? group : null;
        CategoryId = data.CategoryId is { IsEmpty: false } category ? category : null;
        ManufacturerId = data.ManufacturerId is { IsEmpty: false } manufacturer ? manufacturer : null;
        UnitNumber = data.UnitNumber;
        Price = WmsValues.Money(data.Price, "Preis");
        Volume = WmsValues.Measure(data.Volume, "Volumen");
        Weight = WmsValues.NonNegative(data.Weight, WmsValues.MaxWeight, WmsValues.WeightScale, "Gewicht");
        Length = WmsValues.Measure(data.Length, "Länge");
        Width = WmsValues.Measure(data.Width, "Breite");
        Height = WmsValues.Measure(data.Height, "Höhe");
        MinQuantity = min;
        MaxQuantity = max;
        QuantityInBox = WmsValues.Quantity(data.QuantityInBox, "Menge in Kiste");
        QuantityOnPallet = WmsValues.Quantity(data.QuantityOnPallet, "Menge auf Palette");
        Color = WmsValues.Text(data.Color, WmsValues.ShortTextMaxLength, "Farbe");
        Material = WmsValues.Text(data.Material, WmsValues.ShortTextMaxLength, "Material");
        Owner = WmsValues.Text(data.Owner, WmsValues.ShortTextMaxLength, "Besitzer");
        IsFifo = data.IsFifo;
        IsLot = data.IsLot;
        HasAssetNumber = data.HasAssetNumber;
        HasSerialNumbers = data.HasSerialNumbers;
        IsWarehouseBox = data.IsWarehouseBox;
        IsActive = data.IsActive;
    }
}

/// <summary>Übersetzungen als JSON-Objekt (Spalte <c>translations jsonb</c>): Sprachkürzel → Felder.</summary>
public static class WmsTranslations
{
    /// <summary>Leer bzw. <c>{}</c> wird <c>null</c>; sonst muss es ein JSON-Objekt sein.</summary>
    public static string? Normalize(string? json)
    {
        var text = WmsValues.Clean(json);
        if (text.Length == 0)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new BusinessRuleViolationException(WmsRuleNames.ValueInvalid, "Die Übersetzungen müssen ein JSON-Objekt sein.");
            }

            return document.RootElement.EnumerateObject().Any() ? document.RootElement.GetRawText() : null;
        }
        catch (JsonException)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.ValueInvalid, "Die Übersetzungen sind kein gültiges JSON.");
        }
    }

    /// <summary>Der übersetzte Text eines Felds, sonst <paramref name="german"/>.</summary>
    /// <param name="json">Die Übersetzungen.</param>
    /// <param name="language">Sprachkürzel.</param>
    /// <param name="field">Feldname im Objekt der Sprache (z. B. <c>Name</c>).</param>
    /// <param name="german">Der deutsche Text.</param>
    public static string Pick(string? json, string? language, string field, string german)
    {
        var key = WmsValues.Clean(language).ToLowerInvariant();
        if (string.IsNullOrEmpty(json) || key.Length == 0 || key == WmsValues.DefaultLanguage)
        {
            return german;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(key, out var texts)
                && texts.ValueKind == JsonValueKind.Object
                && texts.TryGetProperty(field, out var value)
                && value.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(value.GetString()))
            {
                return value.GetString()!;
            }
        }
        catch (JsonException)
        {
            return german;
        }

        return german;
    }
}
