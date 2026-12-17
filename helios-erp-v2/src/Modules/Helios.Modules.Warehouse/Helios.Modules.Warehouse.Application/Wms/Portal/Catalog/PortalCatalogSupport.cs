using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;

/// <summary>Grenzen der Stammdaten-Schnittstelle des Portals (Paket WP3; WR-P27, WR-P31, WR-P32, WR-P36).</summary>
public static class PortalCatalogLimits
{
    /// <summary>Vorgabe der Seitengrösse der Listen (WR-P31).</summary>
    public const int DefaultPageSize = 100;

    /// <summary>Höchste Seitengrösse der Listen (WR-P27, WR-P31).</summary>
    public const int MaxPageSize = 200;

    /// <summary>Höchste Seitennummer (begrenzt den Versatz der Abfrage).</summary>
    public const int MaxPage = 100_000;

    /// <summary>Höchste Länge eines Such- oder Filtertexts.</summary>
    public const int MaxSearchLength = 200;

    /// <summary>Höchste Länge eines Adressfelds der Preisberechnung.</summary>
    public const int MaxPriceTextLength = 200;

    /// <summary>Höchstens so viele Positionen je Preisberechnung (Teil 1).</summary>
    public const int MaxPricePositions = WmsPricingLimits.MaxItems;

    /// <summary>Höchste Länge des Dateinamens eines Bildes.</summary>
    public const int MaxFileNameLength = 255;

    /// <summary>Höchste Länge der Beschreibung eines Bildes (Teil 1).</summary>
    public const int MaxPictureDescriptionLength = WmsItemLimits.MaxPictureDescriptionLength;

    /// <summary>Bytes je Megabyte (Einstellung <c>MaxUploadMegabytes</c>).</summary>
    public const long BytesPerMegabyte = 1024L * 1024L;
}

/// <summary>
/// Sortierung der Artikelliste nur aus fester Liste (WR-P31; das Original setzt das Sortierfeld als SQL-Text ein,
/// <c>usp_WEBAPI_ITEM_GetItem.sql:222</c>, Mangel S8).
/// </summary>
public static class PortalItemSorts
{
    /// <summary>Artikel-Nr. (Vorgabe).</summary>
    public const string Number = "number";

    /// <summary>Bezeichnung.</summary>
    public const string Name = "name";

    /// <summary>Gruppe (nach ihrem Namen).</summary>
    public const string Group = "group";

    /// <summary>Verfügbar (Bestand − reserviert).</summary>
    public const string Available = "available";

    /// <summary>Alle erlaubten Werte.</summary>
    public static IReadOnlyList<string> All { get; } = [Number, Name, Group, Available];

    /// <summary>Liest das Sortierfeld; ohne Angabe die Artikel-Nr. Unbekannte Werte ergeben <c>false</c>.</summary>
    public static bool TryParse(string? value, out WmsItemSort sort)
    {
        var key = (value ?? string.Empty).Trim().ToLowerInvariant();
        sort = key switch
        {
            "" or Number => WmsItemSort.Number,
            Name => WmsItemSort.Name,
            Group => WmsItemSort.Group,
            Available => WmsItemSort.Available,
            _ => 0,
        };
        return sort != 0;
    }
}

/// <summary>Auswertung der Ergebnisse für die Controller der Stammdaten-Schnittstelle (<c>PortalCatalogHttp</c>).</summary>
public static class PortalCatalogResults
{
    /// <summary>
    /// Der erste Fehler ist «Datei zu gross» (WR-P32, WR-P45) oder «Anfrage zu gross» (WR-P60); die Antwort ist dann 413 statt
    /// 422 (WR-P58).
    /// </summary>
    public static bool IsUploadTooLarge(IResultBase result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Errors.Count > 0
            && result.Errors[0] is Helios.Shared.Application.Errors.Error first
            && first.Code == PortalErrors.Code(PortalResultCodes.UploadTooLarge);
    }
}

/// <summary>Sprache der Texte im Portal: Sprache des Kontos, ersatzweise Deutsch (WR-P29).</summary>
internal static class PortalLanguage
{
    private static readonly string[] Known = ["de", "fr", "en", "it"];

    public static string Of(string? language)
    {
        var code = (language ?? string.Empty).Trim();
        code = code.Length >= 2 ? code[..2].ToLowerInvariant() : string.Empty;
        return Known.Contains(code) ? code : "de";
    }
}

/// <summary>
/// Länder der Adressen über <see cref="IPortalCountryDirectory"/> (WR-P25): Name zur Id, Prüfung der Id, Vorgabe Schweiz.
/// Liefert der Port nichts (Ersatz ohne Modul Stammdaten), bleibt der Name leer und jede Id gilt.
/// </summary>
internal sealed class PortalCountryLookup
{
    /// <summary>ISO-Code der Vorgabe (WR-P25; Original Land 756, <c>usp_WEBAPI_ADDR_SaveAddress.sql:81</c>).</summary>
    public const string DefaultIsoAlpha2 = "CH";

    /// <summary>Alte Nummer der Schweiz.</summary>
    public const int DefaultLegacyId = 756;

    private readonly Dictionary<Guid, PortalCountry> _byId;

    private PortalCountryLookup(IReadOnlyList<PortalCountry> countries)
    {
        Countries = countries;
        _byId = countries.GroupBy(country => country.Id).ToDictionary(group => group.Key, group => group.First());
        Default = countries.FirstOrDefault(country => string.Equals(country.IsoAlpha2, DefaultIsoAlpha2, StringComparison.OrdinalIgnoreCase))?.Id
            ?? countries.FirstOrDefault(country => country.LegacyId == DefaultLegacyId)?.Id;
    }

    /// <summary>Alle Länder in der Reihenfolge des Ports.</summary>
    public IReadOnlyList<PortalCountry> Countries { get; }

    /// <summary>Id der Schweiz; <c>null</c>, wenn der Port sie nicht kennt.</summary>
    public Guid? Default { get; }

    public static async Task<PortalCountryLookup> LoadAsync(IPortalCountryDirectory directory, string language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);
        var countries = directory.IsAvailable
            ? await directory.ListAsync(PortalLanguage.Of(language), cancellationToken).ConfigureAwait(false)
            : [];
        return new PortalCountryLookup(countries ?? []);
    }

    /// <summary>Die Id ist ein Land der Liste; ohne Liste gilt jede Id.</summary>
    public bool IsKnown(Guid id) => _byId.Count == 0 || _byId.ContainsKey(id);

    /// <summary>
    /// Land einer Eingabe (Adresse WR-P25, Hersteller WR-P35): eine unbekannte oder leere Id wird abgelehnt (400 mit
    /// <paramref name="field"/>), ohne Angabe gilt die Schweiz. Das Original sucht den Text per <c>LIKE</c>, Vorgabe 756
    /// (<c>usp_WEBAPI_ADDR_SaveAddress.sql:81</c>, <c>usp_WEBAPI_ITEM_SaveItemManufacturer.sql:85</c>).
    /// </summary>
    public Result<Guid?> Resolve(Guid? countryId, string field) =>
        countryId is { } id && (id == Guid.Empty || !IsKnown(id))
            ? Result.Fail<Guid?>(new ValidationError(field, "Das Land ist nicht bekannt.", id))
            : Result.Ok(countryId ?? Default);

    /// <summary>Name des Landes; leer ohne Id oder ohne Liste.</summary>
    public string Name(Guid? id) => id is { } value && _byId.TryGetValue(value, out var country) ? country.Name : string.Empty;
}
