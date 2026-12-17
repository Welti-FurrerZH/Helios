using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Devices.Functions;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Common;

/// <summary>
/// Fachwahl am Gerät für Mengenartikel (W6b; «Auftrag Auslagern», «Entsorgen», «Umlagern Ausgang»). Der Artikelcode
/// bestimmt nie den Ort (Kern WR-24; im Original legte die Artikelcode-Zeile über <c>intMappingID</c> den Ort fest,
/// <c>usp_WMS_SD_WARE_SaveMoveOutOrder.sql:105-115</c>). Liegt der Kundenartikel in genau einem Fach, gilt dieses ohne
/// Rückfrage; in mehreren fragt der Scan «Aus welchem Fach?» mit den Fächern und ihrem Bestand (höchstens 200, wie die
/// Fachhinweise WR-S44). Mit der Wahl prüft der Scan: Das Fach führt Bestand des Kundenartikels (damit gehört es zu
/// Lagerkunde und Artikel), und alle Zeilen des Artikels aus diesem Fach zusammen übersteigen den Bestand nicht. Der
/// Abschluss bucht über Teil 1 aus genau diesem Fach (<c>WmsBookingLineInput.SourceLocationId</c>).
/// </summary>
/// <remarks>Berichtigt die Abweisung «liegt in mehreren Fächern; am Gerät nur aus genau einem Fach» der Welle W6.</remarks>
public static class ScanSourceChoice
{
    /// <summary>Regel der Rückfrage «Aus welchem Fach?» (kein Fehler).</summary>
    public const string Rule = "wms.scanner.source_choice";

    /// <summary>Das gewählte Fach führt keinen Bestand des Kundenartikels (fremdes Fach oder leer geworden).</summary>
    public const string SourceWithoutStock = "wms.scanner.source_without_stock";

    /// <summary>Text der Rückfrage.</summary>
    public const string Question = "Aus welchem Fach?";

    /// <summary>
    /// Kein Fach mit Bestand: nicht an Lager oder nur an Orten, die keine Fächer sind (das Gerät bucht nur aus Fächern).
    /// </summary>
    public const string NoBin = "liegt in keinem Fach mit Bestand; Bestand ausserhalb der Fächer nur über die Handbuchung.";

    /// <summary>Höchstens so viele Fächer zeigt die Rückfrage (wie die Fachhinweise, WR-S44).</summary>
    public const int MaxSources = 200;

    /// <summary>
    /// Quelle eines Mengen-Codes: <see cref="ScanSourceResult.Answer"/> ist die Abweisung oder die Rückfrage, sonst
    /// steht in <see cref="ScanSourceResult.Bin"/> das Fach (das einzige mit Bestand bzw. das gewählte).
    /// </summary>
    internal static async Task<ScanSourceResult> ResolveAsync(
        IWmsScanLookup lookup,
        WmsCodeInfo code,
        Guid? chosen,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(code);
        var locations = await lookup.GetItemLocationsAsync(code.ItemId, cancellationToken).ConfigureAwait(false);
        var bins = locations.Where(location => location.Quantity > 0m).ToList();
        if (chosen is { } chosenId)
        {
            if (bins.Find(location => location.LocationId == chosenId) is { } bin)
            {
                return new ScanSourceResult(null, bin);
            }

            // Leer gewordenes Fach (Bestand 0 oder kleiner, mit seinem Platzcode) bzw. fremdes Fach oder ein Ort, den es
            // nicht gibt: Den Inhalt eines fremden Fachs liest die Prüfung nicht (nur für den Text wäre das zu viel).
            var known = locations.FirstOrDefault(location => location.LocationId == chosenId)?.LocationCode;
            return new ScanSourceResult(
                ScanDecision.Rejected(
                    SourceWithoutStock,
                    known is { Length: > 0 }
                        ? $"Im Fach {known} liegt kein Bestand von {FreeBookingSupport.ItemText(code)}; bitte ein Fach aus der Liste wählen."
                        : $"Das gewählte Fach führt keinen Bestand von {FreeBookingSupport.ItemText(code)}; bitte ein Fach aus der Liste wählen."),
                null);
        }

        if (bins.Count == 0)
        {
            // Kein Fach mit Bestand: Der Artikel ist nicht an Lager oder liegt nur an Orten, die keine Fächer sind
            // (Lagerhaus, Geschoss, Regal, Container ausserhalb); von dort bucht nur die Handbuchung.
            return new ScanSourceResult(
                ScanDecision.Rejected(WmsRuleNames.SourceRequired, $"{FreeBookingSupport.ItemText(code)}: {NoBin}"),
                null);
        }

        if (bins.Count == 1)
        {
            return new ScanSourceResult(null, bins[0]);
        }

        IReadOnlyList<ScanSourceDto> options =
            [.. bins.Take(MaxSources).Select(location => new ScanSourceDto(location.LocationId, location.LocationCode, location.Quantity))];
        return new ScanSourceResult(ScanDecision.NeedsSource($"{FreeBookingSupport.ItemText(code)}: {Question}", options), null);
    }

    /// <summary>
    /// Menge gegen den Bestand des Fachs: alle Zeilen des Kundenartikels aus diesem Fach (Zeilen ohne Quelle zählen mit,
    /// Teil 1 nimmt für sie das einzige Fach) ohne die Zeile, deren Menge der Scan ersetzt (WR-S21), plus die neue Menge
    /// höchstens den Bestand (Kern WR-43); <c>null</c> = genug.
    /// </summary>
    internal static ScanDecision? CheckQuantity(ScanDraft draft, WmsCodeInfo code, WmsItemLocationDto bin, decimal wanted, ScanDraftLine? replaced)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(bin);
        var others = draft.LinesOf(code.ItemId)
            .Where(line => !line.IsSerial
                && line.Id != replaced?.Id
                && (line.SourceLocationId is null || line.SourceLocationId == bin.LocationId))
            .Sum(line => line.Quantity);
        if (others + wanted <= bin.Quantity)
        {
            return null;
        }

        return ScanDecision.Rejected(
            WmsRuleNames.StockInsufficient,
            $"Im Fach {bin.LocationCode} liegen nur {FreeBookingSupport.Quantity(bin.Quantity)} von {code.ItemNumber}"
            + (others > 0m ? $"; in der Liste stehen schon {FreeBookingSupport.Quantity(others)}." : "."));
    }

    /// <summary>Zeile der Liste mit dem Fach als Quelle.</summary>
    internal static ScanLinePlan Line(WmsCodeInfo code, decimal quantity, WmsItemLocationDto? bin, bool isForeign = false, bool overbookingConfirmed = false) =>
        new(
            code.Code,
            code.SerialId,
            code.ItemId,
            false,
            quantity,
            isForeign,
            overbookingConfirmed,
            bin?.LocationId,
            bin?.LocationCode);
}

/// <summary>Ergebnis der Fachwahl: Abweisung bzw. Rückfrage oder das Fach.</summary>
internal sealed record ScanSourceResult(ScanDecision? Answer, WmsItemLocationDto? Bin);
