using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Devices;

/// <summary>
/// Erkennung eines Scans (Entwurf «Scanner-App» WR-S10 bis WR-S15; Original <c>MoveInViewModel.cs:217-301</c>,
/// <c>AddViewModel.cs:285-349</c>, <c>WarehouseInfoViewModel.cs:116-149</c>):
/// <list type="number">
/// <item>Bereinigen (WR-S10; in «Hinzufügen» alle Leerzeichen), AIM-Kennung abtrennen (WR-S11).</item>
/// <item>Code 128 ist ein Lagerplatz (auch ohne Treffer, dann mit Regelname von Teil 1, WR-S15). Ohne Symbologie
/// entscheidet das Muster: vier «-»-Teile, die genau ein Fach treffen, sind ein Lagerplatz.</item>
/// <item>«Hinzufügen»: zuerst die Artikelnummer-Regeln des gewählten Lagerkunden (WR-S12), dann der bekannte Code.
/// Übrige Funktionen: zuerst der bekannte Code (WR-S13), dann die Regeln.</item>
/// </list>
/// </summary>
internal sealed class ScanClassifier(
    IWmsScanLookup lookup,
    IBarcodeRuleRepository rules,
    IWmsItemCatalog catalog,
    WmsScannerSettings settings) : IScanClassifier
{
    public async Task<ScanClass> ClassifyAsync(ScanInput input, ScanContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(context);

        var removeAllWhitespace = context.Function == ScanFunction.AddSerials;
        var text = ScanText.Normalize(input.Text, removeAllWhitespace);
        var symbology = ScanText.ParseSymbology(input.Symbology);
        if (settings.AcceptAimPrefix)
        {
            var (rest, aim) = ScanText.StripAimPrefix(text);
            if (aim is not null)
            {
                text = ScanText.Normalize(rest, removeAllWhitespace);
                symbology = aim;
            }
        }

        if (text.Length == 0)
        {
            return Class(ScanClassKind.Empty, text, symbology);
        }

        if (text.Length > ScanText.MaxLength)
        {
            // Zu lang: keine Abfrage; der Befehl weist ab.
            return Class(ScanClassKind.UnknownCode, text, symbology);
        }

        if (symbology == ScanSymbology.Code128)
        {
            var bin = await lookup.ResolveLocationCodeAsync(text, cancellationToken).ConfigureAwait(false);
            return Class(ScanClassKind.Location, text, symbology) with { Location = bin };
        }

        if ((symbology is null or ScanSymbology.Other) && ScanText.TrySplitLocation(text, out _))
        {
            var bin = await lookup.ResolveLocationCodeAsync(text, cancellationToken).ConfigureAwait(false);
            if (bin.LocationId is not null)
            {
                return Class(ScanClassKind.Location, text, symbology) with { Location = bin };
            }
        }

        if (context.Function == ScanFunction.AddSerials)
        {
            return await ItemNumberAsync(text, symbology, context.ClientId, cancellationToken).ConfigureAwait(false)
                ?? await KnownAsync(text, symbology, cancellationToken).ConfigureAwait(false)
                ?? Class(ScanClassKind.UnknownCode, text, symbology);
        }

        return await KnownAsync(text, symbology, cancellationToken).ConfigureAwait(false)
            ?? await ItemNumberAsync(text, symbology, context.ClientId, cancellationToken).ConfigureAwait(false)
            ?? Class(ScanClassKind.UnknownCode, text, symbology);
    }

    private static ScanClass Class(ScanClassKind kind, string code, ScanSymbology? symbology) =>
        new(kind, code, symbology, null, null, null, []);

    private async Task<ScanClass?> KnownAsync(string text, ScanSymbology? symbology, CancellationToken cancellationToken)
    {
        var code = await lookup.FindCodeAsync(text, cancellationToken).ConfigureAwait(false);
        return code is null ? null : Class(ScanClassKind.KnownCode, text, symbology) with { CodeInfo = code };
    }

    private async Task<ScanClass?> ItemNumberAsync(string text, ScanSymbology? symbology, Guid? clientId, CancellationToken cancellationToken)
    {
        var active = await rules.ListActiveAsync(clientId, cancellationToken).ConfigureAwait(false);
        if (ItemNumberRules.Match(text, active) is not { } number)
        {
            return null;
        }

        IReadOnlyList<WmsItemOption> items = clientId is { } client
            ? await catalog.FindByItemNumberAsync(client, number, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false)
            : [];
        return Class(ScanClassKind.ItemNumber, text, symbology) with { ItemNumber = number, Items = items };
    }
}
