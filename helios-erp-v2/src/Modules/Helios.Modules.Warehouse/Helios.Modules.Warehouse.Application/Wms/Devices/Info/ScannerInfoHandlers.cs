using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Info;

/// <summary>
/// WR-S44 Lagerinformation: Die Erkennung von S1 (<see cref="IScanClassifier"/>, wie auf den Buchungsseiten: Code 128
/// oder Muster mit Fach = Lagerplatz, sonst bekannter Code vor Artikelnummer) entscheidet; Code 39 ist hier eine
/// Seriennummer (WR-S11). Code → Karte und Lagerort der Nummer über Teil 1 (beim Artikelcode eines Mengenartikels die
/// Fächer mit Bestand); Platz → Inhalt des Fachs; unbekannt → «Seriennummer wurde noch nicht erfasst».
/// </summary>
/// <remarks>
/// Berichtigt: Ein Code-128-Etikett mit weniger als vier Teilen brach heute ab (<c>WarehouseInfoViewModel.cs:145</c>,
/// B-S04); hier «Lagerplatz unbekannt» mit der Ursache von Teil 1.
/// </remarks>
public sealed class LookupScannerInfoHandler(
    IScanClassifier classifier,
    IWmsScanLookup lookup,
    IWmsItemCatalog catalog,
    ICurrentUser currentUser) : IQueryHandler<LookupScannerInfo, ScannerInfoDto>
{
    /// <summary>«Seriennummer wurde noch nicht erfasst» (<c>WarehouseInfoViewModel.cs:138</c>).</summary>
    public const string NotRegistered = "Seriennummer wurde noch nicht erfasst";

    /// <summary>Kennung des Ergebnisses: Code.</summary>
    public const string KindCode = "code";

    /// <summary>Kennung des Ergebnisses: Lagerplatz.</summary>
    public const string KindBin = "bin";

    /// <summary>Kennung des Ergebnisses: unbekannt.</summary>
    public const string KindUnknown = "unknown";

    public async Task<Result<ScannerInfoDto>> Handle(LookupScannerInfo request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.View);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        // Die Erkennung braucht eine Funktion: eine Buchungsseite (bekannter Code vor Artikelnummer, WR-S13; Leerzeichen
        // nur am Rand entfernt). Lagerkunde: keiner (allgemeine Artikelnummer-Regeln).
        var scan = await classifier
            .ClassifyAsync(new ScanInput(request.Code ?? string.Empty, request.Symbology), new ScanContext(ScanFunction.StoreIn, null), cancellationToken)
            .ConfigureAwait(false);
        return scan.Kind switch
        {
            ScanClassKind.Empty => Unknown("Leerer Scan."),
            ScanClassKind.Location => await BinAsync(scan, cancellationToken).ConfigureAwait(false),
            ScanClassKind.KnownCode when scan.CodeInfo is { } code => await CodeAsync(code, cancellationToken).ConfigureAwait(false),
            ScanClassKind.ItemNumber => Unknown("Artikelnummer, bitte Seriennummer scannen."),
            _ => Unknown(NotRegistered),
        };
    }

    private static ScannerInfoDto Unknown(string message) => new(KindUnknown, message, null, null, null, []);

    private async Task<ScannerInfoDto> BinAsync(ScanClass scan, CancellationToken cancellationToken)
    {
        if (scan.Location is not { LocationId: { } locationId } location)
        {
            return Unknown(scan.Location?.Message is { Length: > 0 } message ? message : "Lagerplatz unbekannt.");
        }

        var content = await lookup.GetBinContentAsync(locationId, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false);
        if (content is null)
        {
            return Unknown("Lagerplatz unbekannt.");
        }

        var code = content.Code.Length > 0 ? content.Code : location.Code;
        IReadOnlyList<ScannerBinItemDto> items = [.. content.Items.Select(item => new ScannerBinItemDto(
            ScannerCards.From(item.Card),
            item.HasSerialNumbers ? item.SerialCount : item.Quantity,
            item.SerialNumbers))];
        return new ScannerInfoDto(KindBin, items.Count == 0 ? "Im Fach liegt nichts." : string.Empty, null, null, code, items);
    }

    private async Task<ScannerInfoDto> CodeAsync(WmsCodeInfo code, CancellationToken cancellationToken)
    {
        var card = await catalog.GetItemCardAsync(code.ItemId, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false);
        var item = card is not null
            ? ScannerCards.From(card)
            : new ScannerItemCardDto(code.ItemId, code.ItemNumber, code.ItemName, string.Empty, ScannerCards.Dimensions(null, null, null), string.Empty, string.Empty, false);
        var location = code.IsSerialItem ? code.LocationCode : await QuantityLocationsAsync(code.ItemId, cancellationToken).ConfigureAwait(false);
        return new ScannerInfoDto(KindCode, string.Empty, item, code.Code, location, []);
    }

    /// <summary>
    /// Lagerort eines Artikelcodes (Mengenartikel): die Fächer mit Bestand «Fach (Menge)», wie die frühere Fassung von
    /// <c>usp_WMS_SD_WARE_GetItemInfo.sql:28-32</c> (mode 0, Pfad und Menge je Fach). Der Artikelcode selbst hat in Helios
    /// keinen Ort (WR-24, die Übernahme legt ihn ohne Ort an), heute las die Prozedur das Fach der Codezeile. Höchstens
    /// 200 Fächer (Teil 1), jüngster Bestand zuerst; ohne Bestand leer.
    /// </summary>
    private async Task<string> QuantityLocationsAsync(Guid itemId, CancellationToken cancellationToken)
    {
        var locations = await lookup.GetItemLocationsAsync(itemId, cancellationToken).ConfigureAwait(false);
        return string.Join(", ", locations.Select(location =>
            $"{(location.LocationCode.Length > 0 ? location.LocationCode : "?")} ({ScanDraftViews.FormatQuantity(location.Quantity)})"));
    }
}

/// <summary>«Tipp → Artikeldetail» (WR-S44) über Teil 1 (<see cref="IWmsItemCatalog.GetItemCardAsync"/>).</summary>
public sealed class GetScannerItemCardHandler(IWmsItemCatalog catalog, ICurrentUser currentUser)
    : IQueryHandler<GetScannerItemCard, ScannerItemCardDto>
{
    public async Task<Result<ScannerItemCardDto>> Handle(GetScannerItemCard request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.View);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var card = await catalog.GetItemCardAsync(request.ItemId, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false);
        return card is null ? Result.Fail(WmsErrors.ItemNotFound(request.ItemId)) : Result.Ok(ScannerCards.From(card));
    }
}

/// <summary>
/// Erstes Bild des Kundenartikels über Teil 1 (<see cref="IWmsItemCatalog.OpenFirstPictureAsync"/>). Ohne Bild 404; die
/// App zeigt einen Platzhalter (WR-S45; berichtigt VF-S20: heute die Zeichenfolge «0xFFD8FFE00010» als Bytes).
/// </summary>
public sealed class GetScannerItemPictureHandler(IWmsItemCatalog catalog, ICurrentUser currentUser)
    : IQueryHandler<GetScannerItemPicture, ScannerPictureResult>
{
    public async Task<Result<ScannerPictureResult>> Handle(GetScannerItemPicture request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.View);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var picture = await catalog.OpenFirstPictureAsync(request.ItemId, cancellationToken).ConfigureAwait(false);
        return picture is null
            ? Result.Fail(WmsErrors.NotFound("Bild", request.ItemId))
            : Result.Ok(new ScannerPictureResult(picture.Content, picture.ContentType));
    }
}

/// <summary>Karten für das Gerät.</summary>
internal static class ScannerCards
{
    /// <summary>Karte aus Teil 1.</summary>
    public static ScannerItemCardDto From(WmsItemCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return new ScannerItemCardDto(
            card.ItemId,
            card.Number,
            card.Name,
            card.ClientName,
            Dimensions(card.Width, card.Length, card.Height),
            card.Color,
            card.Material,
            card.HasPicture);
    }

    /// <summary>«B/L/H» wie heute <c>CONCAT(ISNULL(decWidth, 0), '/', …)</c>, ohne unnötige Nachkommastellen.</summary>
    public static string Dimensions(decimal? width, decimal? length, decimal? height) =>
        $"{ScanDraftViews.FormatQuantity(width ?? 0m)}/{ScanDraftViews.FormatQuantity(length ?? 0m)}/{ScanDraftViews.FormatQuantity(height ?? 0m)}";
}
