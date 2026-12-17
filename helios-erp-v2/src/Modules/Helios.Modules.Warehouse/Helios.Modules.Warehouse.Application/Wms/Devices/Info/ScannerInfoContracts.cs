using FluentValidation;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Info;

// Verträge der Lagerinformation am Scanner (Entwurf «Scanner-App» 5.10, 8.3, WR-S44, WR-S45; Paket S4). Quelle
// APP/ViewModels/WarehouseInfoViewModel.cs:116-149, SP/usp_WMS_SD_WARE_GetItemInfo.sql:27-66 (Code und Artikeldetail),
// SP/usp_WMS_SD_WARE_GetBinInfo.sql:39-75 (Fach), SP/usp_WMS_SD_WARE_GetItemPicture.sql (Bild). Keine Scanliste.

/// <summary>Ergebnis eines Scans in der Lagerinformation.</summary>
/// <param name="Kind"><c>code</c> (Seriennummer oder Artikelcode), <c>bin</c> (Lagerplatz) oder <c>unknown</c>.</param>
/// <param name="Message">Meldung, z. B. «Seriennummer wurde noch nicht erfasst»; leer bei Erfolg.</param>
/// <param name="Item">Karte des Kundenartikels (nur <c>code</c>).</param>
/// <param name="SerialNumber">Gescannte Nummer (nur <c>code</c>).</param>
/// <param name="LocationCode">
/// Lagerort: Platzcode des Fachs der Nummer bzw. des gescannten Platzes, sonst Pfad; beim Artikelcode eines
/// Mengenartikels die Fächer mit Bestand «Fach (Menge), …» (höchstens 200).
/// </param>
/// <param name="BinItems">Kundenartikel im Fach (nur <c>bin</c>), nach Artikelnummer.</param>
public sealed record ScannerInfoDto(
    string Kind,
    string Message,
    ScannerItemCardDto? Item,
    string? SerialNumber,
    string? LocationCode,
    IReadOnlyList<ScannerBinItemDto> BinItems);

/// <summary>Karte eines Kundenartikels («Artikel-Nr.:», «Artikel:», «B/L/H:», «Farbe:», «Material:»).</summary>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="Number">Artikelnummer.</param>
/// <param name="Name">Bezeichnung (Deutsch).</param>
/// <param name="ClientName">Lagerkunde.</param>
/// <param name="Dimensions">«Breite/Länge/Höhe» wie heute (<c>GetBinInfo.sql:61</c>; fehlende Masse als 0).</param>
/// <param name="Color">Farbe.</param>
/// <param name="Material">Material.</param>
/// <param name="HasPicture">Mit Bild; ohne Bild zeigt die App einen Platzhalter (WR-S45).</param>
public sealed record ScannerItemCardDto(
    Guid ItemId,
    string Number,
    string Name,
    string ClientName,
    string Dimensions,
    string Color,
    string Material,
    bool HasPicture);

/// <summary>Kundenartikel im Fach («{0}x» und Seriennummern, <c>GetBinInfo.sql:50-75</c>).</summary>
/// <param name="Item">Karte.</param>
/// <param name="Quantity">Anzahl der Seriennummern an Lager im Fach; bei Mengenartikeln der Bestand.</param>
/// <param name="SerialNumbers">Seriennummern an Lager (Zustand 1, 2) im Fach, nach Nummer.</param>
public sealed record ScannerBinItemDto(ScannerItemCardDto Item, decimal Quantity, IReadOnlyList<string> SerialNumbers);

/// <summary>Erstes Bild eines Kundenartikels (Original).</summary>
/// <param name="Content">Inhalt.</param>
/// <param name="ContentType">Art (image/…).</param>
public sealed record ScannerPictureResult(Stream Content, string ContentType);

/// <summary>WR-S44: Code oder Lagerplatz nachschlagen (Route <c>GET info?code=&amp;symbology=</c>); Code 39 gilt hier.</summary>
/// <param name="Code">Roher Text des Scans.</param>
/// <param name="Symbology">Angabe des Geräts oder der Kamera.</param>
public sealed record LookupScannerInfo(string Code, string? Symbology) : IQuery<ScannerInfoDto>;

/// <summary>«Tipp → Artikeldetail» (Route <c>GET items/{itemId}</c>; <c>GetItemInfo.sql:50-66</c>).</summary>
/// <param name="ItemId">Kundenartikel.</param>
public sealed record GetScannerItemCard(Guid ItemId) : IQuery<ScannerItemCardDto>;

/// <summary>Bild des Kundenartikels (Route <c>GET items/{itemId}/picture</c>; ohne Bild 404, WR-S45).</summary>
/// <param name="ItemId">Kundenartikel.</param>
public sealed record GetScannerItemPicture(Guid ItemId) : IQuery<ScannerPictureResult>;

public sealed class LookupScannerInfoValidator : AbstractValidator<LookupScannerInfo>
{
    public LookupScannerInfoValidator()
    {
        RuleFor(query => query.Code).NotNull().MaximumLength(SubmitScanValidator.RawTextMaxLength);
        RuleFor(query => query.Symbology).MaximumLength(50);
    }
}

public sealed class GetScannerItemCardValidator : AbstractValidator<GetScannerItemCard>
{
    public GetScannerItemCardValidator() => RuleFor(query => query.ItemId).NotEmpty();
}

public sealed class GetScannerItemPictureValidator : AbstractValidator<GetScannerItemPicture>
{
    public GetScannerItemPictureValidator() => RuleFor(query => query.ItemId).NotEmpty();
}
