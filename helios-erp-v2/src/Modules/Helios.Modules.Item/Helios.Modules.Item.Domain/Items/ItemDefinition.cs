using System.Globalization;
using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Domain.Groups;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Domain.Items;

/// <summary>
/// Angaben eines Artikels, wie die Maske «Artikel» sie erfasst. Dient als Eingabe für
/// <see cref="ItemDefinition.Create"/> und <see cref="ItemDefinition.Change"/>.
/// </summary>
public sealed record ItemValues
{
    /// <summary>Bezeichnung auf Deutsch (Hauptsprache).</summary>
    public string? Name { get; init; }

    /// <summary>Bezeichnung auf Französisch; leer, wenn die deutsche gilt.</summary>
    public string? NameFr { get; init; }

    /// <summary>Bezeichnung auf Italienisch; leer, wenn die deutsche gilt.</summary>
    public string? NameIt { get; init; }

    /// <summary>Bezeichnung auf Englisch; leer, wenn die deutsche gilt.</summary>
    public string? NameEn { get; init; }

    /// <summary>Beschreibung auf Deutsch (Hauptsprache).</summary>
    public string? Description { get; init; }

    /// <summary>Beschreibung auf Französisch; leer, wenn die deutsche gilt.</summary>
    public string? DescriptionFr { get; init; }

    /// <summary>Beschreibung auf Italienisch; leer, wenn die deutsche gilt.</summary>
    public string? DescriptionIt { get; init; }

    /// <summary>Beschreibung auf Englisch; leer, wenn die deutsche gilt.</summary>
    public string? DescriptionEn { get; init; }

    public string? Number { get; init; }

    public string? Number1 { get; init; }

    public string? Number2 { get; init; }

    public string? Number3 { get; init; }

    public string? Number4 { get; init; }

    public ItemGroupId? GroupId { get; init; }

    public ItemCategoryId? CategoryId { get; init; }

    public int UnitNumber { get; init; }

    public string? Manufacturer { get; init; }

    public decimal PurchasePrice { get; init; }

    public decimal ValuePrice { get; init; }

    public decimal Volume { get; init; }

    public decimal MinQuantity { get; init; }

    public decimal QuantityOnPallet { get; init; }

    public Guid? LedgerAccountDomesticId { get; init; }

    public Guid? LedgerAccountExportId { get; init; }

    public Guid? VatCodeDomesticId { get; init; }

    public Guid? VatCodeExportId { get; init; }

    public Guid? EmployeeFunctionId { get; init; }

    public Guid? VehicleFunctionId { get; init; }

    public Guid? DepartmentId { get; init; }

    public bool IsDiscountAllowed { get; init; }

    public bool IsFlatPrice { get; init; }

    public bool IsOverwritable { get; init; }

    public bool HasSerialNumbers { get; init; }

    public bool IsWarehouseBox { get; init; }

    public bool PrintOnEmptyMaterialSlip { get; init; }

    public bool IsActive { get; init; } = true;
}

/// <summary>
/// Artikel der Stammdaten (Altsystem: <c>tblItem</c>, Maske «Artikel»).
/// </summary>
/// <remarks>
/// <para>
/// Die Klasse heisst nicht «Item», weil der Namensraum des Moduls so heisst
/// (<c>Helios.Modules.Item</c>) und der einfache Name sonst auf den Namensraum zeigt.
/// </para>
/// <para>
/// Offerte, Auftrag, Rechnung, Lager und Mietkonto verweisen auf Artikel. Über den Typ der
/// Artikelgruppe unterscheiden sie Verkaufs-, Miet- und Dienstleistungsartikel. Bezeichnung
/// und Beschreibung liegen im Altsystem als mehrsprachige Texte in <c>tblTextDetail</c>
/// (<c>intText1_tx_key</c>, <c>intText2_tx_key</c>); hier sind es Felder je Sprache
/// (Entscheid C-025). Deutsch ist die Hauptsprache (<see cref="Name"/>,
/// <see cref="Description"/>); Französisch, Italienisch und Englisch sind freiwillig. Fehlt ein
/// Text in einer Sprache, gilt beim Lesen der deutsche (<see cref="ItemTranslations.TextIn"/>).
/// </para>
/// <para>
/// Bestände (Gesamt-, Kunden- und reservierte Menge) führt das Altsystem ebenfalls in
/// <c>tblItem</c>; sie werden dort nur von Lagerbuchungen geschrieben und gehören hier zum
/// Lager, nicht zu den Stammdaten.
/// </para>
/// </remarks>
public sealed class ItemDefinition : AuditableEntity<ItemId>
{
    public const int NameMaxLength = 300;
    public const int DescriptionMaxLength = 4000;
    public const int NumberMaxLength = 50;
    public const int ManufacturerMaxLength = 200;

    /// <summary>Grösster Betrag und grösste Menge (Altsystem: <c>decimal(10,2)</c>).</summary>
    public const decimal AmountMax = 99_999_999.99m;

    /// <summary>Grösstes Volumen in m³ (Altsystem: Validator «Number.Min0.Max10000»).</summary>
    public const decimal VolumeMax = 10_000m;

    /// <summary>Nummer der Mengeneinheit eines Artikels ohne Einheit.</summary>
    public const int NoUnit = 0;

    private ItemDefinition(ItemId id)
        : base(id)
    {
        Name = string.Empty;
        Description = string.Empty;
        Number = string.Empty;
        Number1 = string.Empty;
        Number2 = string.Empty;
        Number3 = string.Empty;
        Number4 = string.Empty;
        Manufacturer = string.Empty;
    }

    private ItemDefinition()
    {
        Name = string.Empty;
        Description = string.Empty;
        Number = string.Empty;
        Number1 = string.Empty;
        Number2 = string.Empty;
        Number3 = string.Empty;
        Number4 = string.Empty;
        Manufacturer = string.Empty;
    }

    /// <summary>
    /// Bezeichnung auf Deutsch, einzeilig (Altsystem: <c>strItemDescr</c>). Nur bei migrierten
    /// Altdaten leer.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>Bezeichnung auf Französisch; leer, wenn die deutsche gilt.</summary>
    public string NameFr { get; private set; } = string.Empty;

    /// <summary>Bezeichnung auf Italienisch; leer, wenn die deutsche gilt.</summary>
    public string NameIt { get; private set; } = string.Empty;

    /// <summary>Bezeichnung auf Englisch; leer, wenn die deutsche gilt.</summary>
    public string NameEn { get; private set; } = string.Empty;

    /// <summary>Beschreibung auf Deutsch, mehrzeilig (Altsystem: <c>strItemText</c>).</summary>
    public string Description { get; private set; }

    /// <summary>Beschreibung auf Französisch; leer, wenn die deutsche gilt.</summary>
    public string DescriptionFr { get; private set; } = string.Empty;

    /// <summary>Beschreibung auf Italienisch; leer, wenn die deutsche gilt.</summary>
    public string DescriptionIt { get; private set; } = string.Empty;

    /// <summary>Beschreibung auf Englisch; leer, wenn die deutsche gilt.</summary>
    public string DescriptionEn { get; private set; } = string.Empty;

    /// <summary>Artikelnummer (Altsystem: <c>strItemNo</c>). Frei wählbar, darf leer sein und sich wiederholen.</summary>
    public string Number { get; private set; }

    /// <summary>1. Artikelnummer (Altsystem: <c>strItemNo1</c>; erscheint auf Arbeitsaufträgen).</summary>
    public string Number1 { get; private set; }

    /// <summary>2. Artikelnummer (Altsystem: <c>strItemNo2</c>; von der Lagerbuchung des Scanners gelesen).</summary>
    public string Number2 { get; private set; }

    /// <summary>3. Artikelnummer (Altsystem: <c>strItemNo3</c>; von der Lagerbuchung des Scanners gelesen).</summary>
    public string Number3 { get; private set; }

    /// <summary>
    /// 4. Artikelnummer (Altsystem: <c>strItemNo4</c>). Ist sie gesetzt, gilt der Artikel als
    /// Hilfsartikel und fehlt in den Auswahllisten von Offerte, Auftrag und Rechnung
    /// (<c>usp_ITEM_GetItemList</c>).
    /// </summary>
    public string Number4 { get; private set; }

    /// <summary>Artikelgruppe; <c>null</c> ohne Gruppe.</summary>
    public ItemGroupId? GroupId { get; private set; }

    /// <summary>Artikelkategorie; <c>null</c> ohne Kategorie.</summary>
    public ItemCategoryId? CategoryId { get; private set; }

    /// <summary>
    /// Mengeneinheit: die Nummer eines Werts des zentralen Typs «Mengeneinheit»
    /// (Gruppenschlüssel 1072; Altsystem: <c>intUnit</c>). <see cref="NoUnit"/> bedeutet «keine».
    /// </summary>
    public int UnitNumber { get; private set; }

    /// <summary>
    /// Hersteller als Text. Das Altsystem verweist auf <c>tblItemManufacturer</c>, eine Tabelle
    /// ohne Maske zur Pflege.
    /// </summary>
    public string Manufacturer { get; private set; }

    /// <summary>Einkaufspreis (Altsystem: <c>decPurchasePrice</c>).</summary>
    public decimal PurchasePrice { get; private set; }

    /// <summary>Wert des Artikels (Altsystem: <c>decValuePrice</c>).</summary>
    public decimal ValuePrice { get; private set; }

    /// <summary>Volumen in m³.</summary>
    public decimal Volume { get; private set; }

    /// <summary>Mindestmenge (Altsystem: <c>decMinQty</c>; von der Fakturierung und der Liste der Mindestbestände gelesen).</summary>
    public decimal MinQuantity { get; private set; }

    /// <summary>Menge auf einer Palette (Altsystem: <c>decQtyOnPalette</c>).</summary>
    public decimal QuantityOnPallet { get; private set; }

    /// <summary>Buchungskonto für Verkäufe im Inland (Altsystem: <c>intLedgerID1</c>); Id aus dem Modul Finanzen.</summary>
    public Guid? LedgerAccountDomesticId { get; private set; }

    /// <summary>Buchungskonto für den Export (Altsystem: <c>intLedgerID2</c>); Id aus dem Modul Finanzen.</summary>
    public Guid? LedgerAccountExportId { get; private set; }

    /// <summary>MwSt.-Code im Inland (Altsystem: <c>intVATID1</c>); Id aus dem Modul Finanzen.</summary>
    public Guid? VatCodeDomesticId { get; private set; }

    /// <summary>MwSt.-Code für den Export (Altsystem: <c>intVATID2</c>); Id aus dem Modul Finanzen.</summary>
    public Guid? VatCodeExportId { get; private set; }

    /// <summary>Funktion des Mitarbeiters, die der Artikel verrechnet (Altsystem: <c>intFunctionID1</c>); Id aus dem Modul Mitarbeiter.</summary>
    public Guid? EmployeeFunctionId { get; private set; }

    /// <summary>Fahrzeugtyp, den der Artikel verrechnet (Altsystem: <c>intFunctionID2</c>); Id aus dem Modul Mitarbeiter.</summary>
    public Guid? VehicleFunctionId { get; private set; }

    /// <summary>Bereich (Altsystem: <c>intCompDepID</c>); Id aus der Systemverwaltung.</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Schalter «Rabatt berechtigt».</summary>
    public bool IsDiscountAllowed { get; private set; }

    /// <summary>Schalter «Ist Pauschalpreis» (Altsystem: <c>IsCalculateFlat</c>).</summary>
    public bool IsFlatPrice { get; private set; }

    /// <summary>Schalter «überschreibbar»: Bezeichnung und Preis dürfen im Beleg überschrieben werden (Altsystem: <c>IsDummyItem</c>).</summary>
    public bool IsOverwritable { get; private set; }

    /// <summary>Schalter «mit Serien-Nr.» (Altsystem: <c>IsSerialNo</c>).</summary>
    public bool HasSerialNumbers { get; private set; }

    /// <summary>Schalter «Lagerbox».</summary>
    public bool IsWarehouseBox { get; private set; }

    /// <summary>Schalter «drucken auf Materialschein (leer)» (Altsystem: <c>IsMultiQty</c>).</summary>
    public bool PrintOnEmptyMaterialSlip { get; private set; }

    /// <summary>Schalter «Aktiv»: nur aktive Artikel erscheinen in den Auswahllisten der Belege.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblItem.intItemID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static ItemDefinition Create(ItemId id, ItemValues values, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Artikels darf nicht leer sein.", nameof(id));
        }

        var item = new ItemDefinition(id) { LegacyId = legacyId };
        item.Change(values);
        return item;
    }

    /// <summary>Ändert alle Angaben des Artikels.</summary>
    public void Change(ItemValues values)
    {
        ArgumentNullException.ThrowIfNull(values);

        // Erst alle Werte prüfen, dann zuweisen: Bei einem Fehler bleibt der Artikel unverändert.
        var newNames = CheckNames(new ItemTranslations(values.Name, values.NameFr, values.NameIt, values.NameEn));
        var newDescriptions = CheckDescriptions(
            new ItemTranslations(values.Description, values.DescriptionFr, values.DescriptionIt, values.DescriptionEn));
        var newNumber = LimitNumber(values.Number, "Die Artikelnummer");
        var newNumber1 = LimitNumber(values.Number1, "Die 1. Artikelnummer");
        var newNumber2 = LimitNumber(values.Number2, "Die 2. Artikelnummer");
        var newNumber3 = LimitNumber(values.Number3, "Die 3. Artikelnummer");
        var newNumber4 = LimitNumber(values.Number4, "Die 4. Artikelnummer");
        var newManufacturer = Limit(
            NormalizeName(values.Manufacturer), ManufacturerMaxLength, "item.item.manufacturer_too_long", "Der Hersteller");

        if (values.UnitNumber < 0)
        {
            throw new BusinessRuleViolationException(
                "item.item.unit_negative",
                "Die Mengeneinheit darf nicht negativ sein.");
        }

        EnsureAmount(values.PurchasePrice, AmountMax, "Der Einkaufspreis");
        EnsureAmount(values.ValuePrice, AmountMax, "Der Wert");
        EnsureAmount(values.Volume, VolumeMax, "Das Volumen");
        EnsureAmount(values.MinQuantity, AmountMax, "Die Mindestmenge");
        EnsureAmount(values.QuantityOnPallet, AmountMax, "Die Menge auf der Palette");

        Name = newNames.De;
        NameFr = newNames.Fr;
        NameIt = newNames.It;
        NameEn = newNames.En;
        Description = newDescriptions.De;
        DescriptionFr = newDescriptions.Fr;
        DescriptionIt = newDescriptions.It;
        DescriptionEn = newDescriptions.En;
        Number = newNumber;
        Number1 = newNumber1;
        Number2 = newNumber2;
        Number3 = newNumber3;
        Number4 = newNumber4;
        GroupId = values.GroupId is { IsEmpty: false } groupId ? groupId : null;
        CategoryId = values.CategoryId is { IsEmpty: false } categoryId ? categoryId : null;
        UnitNumber = values.UnitNumber;
        Manufacturer = newManufacturer;
        PurchasePrice = values.PurchasePrice;
        ValuePrice = values.ValuePrice;
        Volume = values.Volume;
        MinQuantity = values.MinQuantity;
        QuantityOnPallet = values.QuantityOnPallet;
        LedgerAccountDomesticId = NoEmpty(values.LedgerAccountDomesticId);
        LedgerAccountExportId = NoEmpty(values.LedgerAccountExportId);
        VatCodeDomesticId = NoEmpty(values.VatCodeDomesticId);
        VatCodeExportId = NoEmpty(values.VatCodeExportId);
        EmployeeFunctionId = NoEmpty(values.EmployeeFunctionId);
        VehicleFunctionId = NoEmpty(values.VehicleFunctionId);
        DepartmentId = NoEmpty(values.DepartmentId);
        IsDiscountAllowed = values.IsDiscountAllowed;
        IsFlatPrice = values.IsFlatPrice;
        IsOverwritable = values.IsOverwritable;
        HasSerialNumbers = values.HasSerialNumbers;
        IsWarehouseBox = values.IsWarehouseBox;
        PrintOnEmptyMaterialSlip = values.PrintOnEmptyMaterialSlip;
        IsActive = values.IsActive;
    }

    /// <summary>Die Bezeichnung in allen Sprachen.</summary>
    public ItemTranslations GetNames() => new(Name, NameFr, NameIt, NameEn);

    /// <summary>Die Beschreibung in allen Sprachen.</summary>
    public ItemTranslations GetDescriptions() => new(Description, DescriptionFr, DescriptionIt, DescriptionEn);

    /// <summary>
    /// Setzt Bezeichnung und Beschreibung in Französisch, Italienisch und Englisch; die deutschen
    /// Texte und alle übrigen Angaben bleiben, wie sie sind (die deutschen Texte der Eingabe werden
    /// nicht gelesen). Für die Datenübernahme, die Fremdsprachentexte nachträgt.
    /// </summary>
    /// <returns><c>true</c>, wenn sich dadurch ein Text geändert hat.</returns>
    public bool ChangeForeignTexts(ItemTranslations names, ItemTranslations descriptions)
    {
        // Erst prüfen, dann zuweisen: Bei einem Fehler bleibt der Artikel unverändert.
        var newNames = CheckNames(new ItemTranslations(Name, names.Fr, names.It, names.En));
        var newDescriptions = CheckDescriptions(
            new ItemTranslations(Description, descriptions.Fr, descriptions.It, descriptions.En));

        if (newNames == GetNames() && newDescriptions == GetDescriptions())
        {
            return false;
        }

        NameFr = newNames.Fr;
        NameIt = newNames.It;
        NameEn = newNames.En;
        DescriptionFr = newDescriptions.Fr;
        DescriptionIt = newDescriptions.It;
        DescriptionEn = newDescriptions.En;
        return true;
    }

    /// <summary>
    /// Bringt eine Bezeichnung in die gespeicherte Form: ohne Leerraum am Rand, Zeilenumbrüche
    /// und mehrfacher Leerraum werden zu einem Leerzeichen.
    /// </summary>
    public static string NormalizeName(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Bringt einen mehrzeiligen Text in die gespeicherte Form: Zeilenenden als LF, ohne Leerraum am Rand.</summary>
    public static string NormalizeText(string? text) =>
        (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();

    /// <summary>Die Bezeichnung je Sprache in gespeicherter Form; jede Sprache hält die Höchstlänge ein.</summary>
    private static ItemTranslations CheckNames(ItemTranslations names) =>
        new(
            Limit(NormalizeName(names.De), NameMaxLength, "item.item.name_too_long", "Die Bezeichnung"),
            Limit(NormalizeName(names.Fr), NameMaxLength, "item.item.name_too_long", "Die Bezeichnung (Französisch)"),
            Limit(NormalizeName(names.It), NameMaxLength, "item.item.name_too_long", "Die Bezeichnung (Italienisch)"),
            Limit(NormalizeName(names.En), NameMaxLength, "item.item.name_too_long", "Die Bezeichnung (Englisch)"));

    /// <summary>Die Beschreibung je Sprache in gespeicherter Form; jede Sprache hält die Höchstlänge ein.</summary>
    private static ItemTranslations CheckDescriptions(ItemTranslations descriptions) =>
        new(
            Limit(NormalizeText(descriptions.De), DescriptionMaxLength, "item.item.description_too_long", "Die Beschreibung"),
            Limit(NormalizeText(descriptions.Fr), DescriptionMaxLength, "item.item.description_too_long", "Die Beschreibung (Französisch)"),
            Limit(NormalizeText(descriptions.It), DescriptionMaxLength, "item.item.description_too_long", "Die Beschreibung (Italienisch)"),
            Limit(NormalizeText(descriptions.En), DescriptionMaxLength, "item.item.description_too_long", "Die Beschreibung (Englisch)"));

    private static Guid? NoEmpty(Guid? value) => value is null || value.Value == Guid.Empty ? null : value;

    private static string LimitNumber(string? value, string fieldName) =>
        Limit((value ?? string.Empty).Trim(), NumberMaxLength, "item.item.number_too_long", fieldName);

    private static string Limit(string value, int maxLength, string rule, string fieldName)
    {
        if (value.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return value;
    }

    private static void EnsureAmount(decimal value, decimal max, string fieldName)
    {
        if (value < 0m || value > max)
        {
            throw new BusinessRuleViolationException(
                "item.item.amount_out_of_range",
                $"{fieldName} muss zwischen 0 und {max.ToString("0.##", CultureInfo.InvariantCulture)} liegen.");
        }

        if (decimal.Round(value, 2) != value)
        {
            throw new BusinessRuleViolationException(
                "item.item.amount_precision",
                $"{fieldName} darf höchstens zwei Nachkommastellen haben.");
        }
    }
}
