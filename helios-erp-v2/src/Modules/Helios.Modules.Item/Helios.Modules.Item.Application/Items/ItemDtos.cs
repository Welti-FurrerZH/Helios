using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Item.Application.Items;

/// <summary>Angaben eines Artikels beim Anlegen und Ändern.</summary>
/// <param name="Name">Bezeichnung (Pflicht).</param>
/// <param name="Description">Beschreibung, mehrzeilig.</param>
/// <param name="Number">Artikelnummer.</param>
/// <param name="Number4">4. Artikelnummer; ist sie gesetzt, gilt der Artikel als Hilfsartikel.</param>
/// <param name="GroupId">Artikelgruppe (Maske «Artikelgruppe»).</param>
/// <param name="CategoryId">Artikelkategorie (Maske «Artikelkategorie»).</param>
/// <param name="UnitNumber">Nummer des Werts im Typ «Mengeneinheit» (Gruppenschlüssel 1072); 0 = keine.</param>
/// <param name="Manufacturer">Hersteller als Text.</param>
/// <param name="LedgerAccountDomesticId">Buchungskonto Inland (Maske «Buchungskonto»).</param>
/// <param name="LedgerAccountExportId">Buchungskonto Export (Maske «Buchungskonto»).</param>
/// <param name="VatCodeDomesticId">MwSt.-Code Inland (Maske «MwSt.»).</param>
/// <param name="VatCodeExportId">MwSt.-Code Export (Maske «MwSt.»).</param>
/// <param name="EmployeeFunctionId">Funktion des Mitarbeiters (Maske «Funktion»).</param>
/// <param name="VehicleFunctionId">Fahrzeugtyp (Maske «Funktion»).</param>
/// <param name="DepartmentId">Bereich (Maske «Bereich»).</param>
/// <param name="NameFr">Bezeichnung auf Französisch; leer, wenn die deutsche (<paramref name="Name"/>) gilt.</param>
/// <param name="NameIt">Bezeichnung auf Italienisch; leer, wenn die deutsche gilt.</param>
/// <param name="NameEn">Bezeichnung auf Englisch; leer, wenn die deutsche gilt.</param>
/// <param name="DescriptionFr">Beschreibung auf Französisch; leer, wenn die deutsche (<paramref name="Description"/>) gilt.</param>
/// <param name="DescriptionIt">Beschreibung auf Italienisch; leer, wenn die deutsche gilt.</param>
/// <param name="DescriptionEn">Beschreibung auf Englisch; leer, wenn die deutsche gilt.</param>
public sealed record ItemData(
    string Name,
    string? Description,
    string? Number,
    string? Number1,
    string? Number2,
    string? Number3,
    string? Number4,
    Guid? GroupId,
    Guid? CategoryId,
    int UnitNumber,
    string? Manufacturer,
    decimal PurchasePrice,
    decimal ValuePrice,
    decimal Volume,
    decimal MinQuantity,
    decimal QuantityOnPallet,
    Guid? LedgerAccountDomesticId,
    Guid? LedgerAccountExportId,
    Guid? VatCodeDomesticId,
    Guid? VatCodeExportId,
    Guid? EmployeeFunctionId,
    Guid? VehicleFunctionId,
    Guid? DepartmentId,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    bool IsOverwritable,
    bool HasSerialNumbers,
    bool IsWarehouseBox,
    bool PrintOnEmptyMaterialSlip,
    bool IsActive,
    string? NameFr = null,
    string? NameIt = null,
    string? NameEn = null,
    string? DescriptionFr = null,
    string? DescriptionIt = null,
    string? DescriptionEn = null);

/// <summary>Artikel, wie die Maske «Artikel» ihn zeigt.</summary>
/// <param name="Name">Bezeichnung auf Deutsch (Hauptsprache).</param>
/// <param name="Description">Beschreibung auf Deutsch (Hauptsprache).</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intItemID</c>), nur bei übernommenen Artikeln.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
/// <param name="NameFr">Bezeichnung auf Französisch; leer, wenn die deutsche gilt.</param>
/// <param name="NameIt">Bezeichnung auf Italienisch; leer, wenn die deutsche gilt.</param>
/// <param name="NameEn">Bezeichnung auf Englisch; leer, wenn die deutsche gilt.</param>
/// <param name="DescriptionFr">Beschreibung auf Französisch; leer, wenn die deutsche gilt.</param>
/// <param name="DescriptionIt">Beschreibung auf Italienisch; leer, wenn die deutsche gilt.</param>
/// <param name="DescriptionEn">Beschreibung auf Englisch; leer, wenn die deutsche gilt.</param>
public sealed record ItemDto(
    Guid Id,
    string Name,
    string Description,
    string Number,
    string Number1,
    string Number2,
    string Number3,
    string Number4,
    Guid? GroupId,
    Guid? CategoryId,
    int UnitNumber,
    string Manufacturer,
    decimal PurchasePrice,
    decimal ValuePrice,
    decimal Volume,
    decimal MinQuantity,
    decimal QuantityOnPallet,
    Guid? LedgerAccountDomesticId,
    Guid? LedgerAccountExportId,
    Guid? VatCodeDomesticId,
    Guid? VatCodeExportId,
    Guid? EmployeeFunctionId,
    Guid? VehicleFunctionId,
    Guid? DepartmentId,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    bool IsOverwritable,
    bool HasSerialNumbers,
    bool IsWarehouseBox,
    bool PrintOnEmptyMaterialSlip,
    bool IsActive,
    int? LegacyId,
    uint Version,
    string NameFr,
    string NameIt,
    string NameEn,
    string DescriptionFr,
    string DescriptionIt,
    string DescriptionEn);

/// <summary>
/// Artikel für die Auswahl in anderen Masken (Offerte, Auftrag, Rechnung, Lager, Preise), in
/// einer Sprache.
/// </summary>
/// <param name="Name">Bezeichnung in der verlangten Sprache, ersatzweise auf Deutsch.</param>
/// <param name="GroupTypeNumber">
/// Typ der Artikelgruppe (Nummer im Typ «Artikelgruppentyp», Gruppenschlüssel 1078); 0 ohne
/// Gruppe oder ohne Typ. Über ihn unterscheiden die Belege Verkaufs-, Miet- und weitere Artikel.
/// </param>
/// <param name="IsWarehouseRent">Die Artikelgruppe rechnet als Lagermiete ab.</param>
/// <param name="UnitNumber">Nummer des Werts im Typ «Mengeneinheit» (Gruppenschlüssel 1072); 0 = keine.</param>
/// <param name="IsHelperItem">Der Artikel trägt eine 4. Artikelnummer (Hilfsartikel).</param>
/// <param name="Description">
/// Beschreibung in der verlangten Sprache, ersatzweise auf Deutsch. Reiner Text mit <c>\n</c> als
/// Zeilenumbruch; er darf nie als HTML ausgegeben werden.
/// </param>
/// <param name="Language">Sprache, in der Bezeichnung und Beschreibung verlangt wurden (de, fr, it, en).</param>
/// <param name="IsNameTranslated">
/// Die Bezeichnung steht in der verlangten Sprache. <c>false</c>, wenn dort keine erfasst ist und
/// deshalb die deutsche geliefert wird.
/// </param>
/// <param name="IsDescriptionTranslated">
/// Die Beschreibung steht in der verlangten Sprache (oder der Artikel hat gar keine).
/// <c>false</c>, wenn dort keine erfasst ist und deshalb die deutsche geliefert wird.
/// </param>
/// <param name="MinQuantity">
/// Mindestmenge (Altsystem <c>decMinQty</c>): Eine Mietposition der Rechnung hat mindestens diese Menge
/// (R-82; <c>usp_INVOv2_InitNewInvoiceDetail.sql:587</c>, <c>usp_INVOv3_InitNewInvoiceSeries.sql:756</c>).
/// 0 = keine.
/// </param>
public sealed record ItemOptionDto(
    Guid Id,
    string Number,
    string Name,
    Guid? GroupId,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    Guid? CategoryId,
    int UnitNumber,
    Guid? LedgerAccountDomesticId,
    Guid? LedgerAccountExportId,
    Guid? VatCodeDomesticId,
    Guid? VatCodeExportId,
    Guid? EmployeeFunctionId,
    Guid? VehicleFunctionId,
    bool IsDiscountAllowed,
    bool IsFlatPrice,
    bool IsOverwritable,
    bool HasSerialNumbers,
    bool IsWarehouseBox,
    bool PrintOnEmptyMaterialSlip,
    bool IsHelperItem,
    bool IsActive,
    string Description = "",
    string Language = "de",
    bool IsNameTranslated = true,
    bool IsDescriptionTranslated = true,
    decimal MinQuantity = 0m)
{
    /// <summary>
    /// Bezeichnung und Beschreibung stehen beide in der verlangten Sprache; <c>false</c>, sobald
    /// für eines von beiden der deutsche Text einspringt.
    /// </summary>
    public bool IsTranslated => IsNameTranslated && IsDescriptionTranslated;
}

/// <summary>Artikelkategorie für die Auswahlliste der Maske «Artikel».</summary>
public sealed record ItemCategoryOptionDto(Guid Id, string Number, string Name);

internal static class ItemMapping
{
    public static ItemDto ToDto(this ItemDefinition item) =>
        new(
            item.Id.Value,
            item.Name,
            item.Description,
            item.Number,
            item.Number1,
            item.Number2,
            item.Number3,
            item.Number4,
            item.GroupId?.Value,
            item.CategoryId?.Value,
            item.UnitNumber,
            item.Manufacturer,
            item.PurchasePrice,
            item.ValuePrice,
            item.Volume,
            item.MinQuantity,
            item.QuantityOnPallet,
            item.LedgerAccountDomesticId,
            item.LedgerAccountExportId,
            item.VatCodeDomesticId,
            item.VatCodeExportId,
            item.EmployeeFunctionId,
            item.VehicleFunctionId,
            item.DepartmentId,
            item.IsDiscountAllowed,
            item.IsFlatPrice,
            item.IsOverwritable,
            item.HasSerialNumbers,
            item.IsWarehouseBox,
            item.PrintOnEmptyMaterialSlip,
            item.IsActive,
            item.LegacyId,
            item.Version,
            item.NameFr,
            item.NameIt,
            item.NameEn,
            item.DescriptionFr,
            item.DescriptionIt,
            item.DescriptionEn);

    /// <param name="item">Der Artikel.</param>
    /// <param name="groups">Die nicht gelöschten Artikelgruppen je Id.</param>
    /// <param name="language">
    /// Sprache von Bezeichnung und Beschreibung; ohne Angabe Deutsch. Ist ein Text in der Sprache
    /// nicht erfasst, gilt für dieses Feld der deutsche.
    /// </param>
    public static ItemOptionDto ToOption(
        this ItemDefinition item,
        IReadOnlyDictionary<ItemGroupId, ItemGroup> groups,
        LanguageCode language = default)
    {
        var group = item.GroupId is { } groupId ? groups.GetValueOrDefault(groupId) : null;
        var names = item.GetNames();
        var descriptions = item.GetDescriptions();

        return new ItemOptionDto(
            item.Id.Value,
            item.Number,
            names.TextIn(language),
            item.GroupId?.Value,
            group?.TypeNumber ?? ItemGroup.NoType,
            group?.IsWarehouseRent ?? false,
            item.CategoryId?.Value,
            item.UnitNumber,
            item.LedgerAccountDomesticId,
            item.LedgerAccountExportId,
            item.VatCodeDomesticId,
            item.VatCodeExportId,
            item.EmployeeFunctionId,
            item.VehicleFunctionId,
            item.IsDiscountAllowed,
            item.IsFlatPrice,
            item.IsOverwritable,
            item.HasSerialNumbers,
            item.IsWarehouseBox,
            item.PrintOnEmptyMaterialSlip,
            item.Number4.Length > 0,
            item.IsActive,
            descriptions.TextIn(language),
            language.Value,
            names.IsTranslatedIn(language),
            descriptions.IsTranslatedIn(language),
            item.MinQuantity);
    }

    public static ItemValues ToValues(this ItemData data) =>
        new()
        {
            Name = data.Name,
            NameFr = data.NameFr,
            NameIt = data.NameIt,
            NameEn = data.NameEn,
            Description = data.Description,
            DescriptionFr = data.DescriptionFr,
            DescriptionIt = data.DescriptionIt,
            DescriptionEn = data.DescriptionEn,
            Number = data.Number,
            Number1 = data.Number1,
            Number2 = data.Number2,
            Number3 = data.Number3,
            Number4 = data.Number4,
            GroupId = data.GroupId is { } groupId ? ItemGroupId.From(groupId) : null,
            CategoryId = data.CategoryId is { } categoryId ? ItemCategoryId.From(categoryId) : null,
            UnitNumber = data.UnitNumber,
            Manufacturer = data.Manufacturer,
            PurchasePrice = data.PurchasePrice,
            ValuePrice = data.ValuePrice,
            Volume = data.Volume,
            MinQuantity = data.MinQuantity,
            QuantityOnPallet = data.QuantityOnPallet,
            LedgerAccountDomesticId = data.LedgerAccountDomesticId,
            LedgerAccountExportId = data.LedgerAccountExportId,
            VatCodeDomesticId = data.VatCodeDomesticId,
            VatCodeExportId = data.VatCodeExportId,
            EmployeeFunctionId = data.EmployeeFunctionId,
            VehicleFunctionId = data.VehicleFunctionId,
            DepartmentId = data.DepartmentId,
            IsDiscountAllowed = data.IsDiscountAllowed,
            IsFlatPrice = data.IsFlatPrice,
            IsOverwritable = data.IsOverwritable,
            HasSerialNumbers = data.HasSerialNumbers,
            IsWarehouseBox = data.IsWarehouseBox,
            PrintOnEmptyMaterialSlip = data.PrintOnEmptyMaterialSlip,
            IsActive = data.IsActive,
        };
}
