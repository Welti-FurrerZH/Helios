using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;

namespace Helios.Modules.Warehouse.Application.Wms.Serials;

/// <summary>Die reine Prüfung eines Codes für einen Zweck (WR-21, WR-24).</summary>
public static class WmsScanRules
{
    /// <summary>
    /// Artikelcodes haben keine Zustandslogik und sind für jede Buchung zulässig (ausser «Erfassen»); Seriennummern
    /// folgen <see cref="SerialStateRules.Next"/> (Warnung bei «entsorgt»).
    /// </summary>
    public static WmsCodeCheck Check(WmsBookingKind kind, WmsCodeInfo code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (!code.IsSerialItem)
        {
            return kind == WmsBookingKind.Register
                ? new WmsCodeCheck(false, WmsRuleNames.SerialExists, $"«{code.Code}» ist ein Artikelcode und schon erfasst.", false)
                : new WmsCodeCheck(true, null, string.Empty, false);
        }

        var (next, rule, warn) = SerialStateRules.Next(code.State, kind);
        if (next is null)
        {
            var state = SerialStateRules.Text(code.State, WmsValues.DefaultLanguage);
            return new WmsCodeCheck(
                false,
                rule ?? WmsRuleNames.SerialState,
                rule == WmsRuleNames.SerialExists
                    ? $"Die Seriennummer {code.Code} ist schon erfasst."
                    : $"Die Seriennummer {code.Code} ist im Zustand «{state}» und lässt diese Buchung nicht zu.",
                false);
        }

        return warn
            ? new WmsCodeCheck(true, rule ?? WmsRuleNames.SerialWasDisposed, $"Die Seriennummer {code.Code} war entsorgt.", true)
            : new WmsCodeCheck(true, null, string.Empty, false);
    }
}
