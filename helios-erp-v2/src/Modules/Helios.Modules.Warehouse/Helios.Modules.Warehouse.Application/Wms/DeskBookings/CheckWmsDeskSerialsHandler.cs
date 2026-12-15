using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

/// <summary>
/// Vorprüfung der Seriennummern im Dialog der Handbuchung (ändert nichts): dieselben Regeln und Regelnamen wie die
/// Buchung – Form (WR-20), doppelt (WR-91), unbekannt bzw. neu zu erfassen (WR-47), anderer Artikel (WR-91), anderer
/// Lagerkunde (WR-42), Zustand je Buchungsart (WR-21, WR-93), nicht an der Quelle (WR-43). Je Nummer gilt die erste
/// verletzte Regel; Warnungen («war entsorgt», «wird neu erfasst») verhindern die Buchung nicht.
/// </summary>
public sealed class CheckWmsDeskSerialsHandler(
    IWmsClientDirectory clients,
    IWmsDeskReader reader,
    IWmsDeskLocations locations,
    ICurrentUser currentUser)
    : IQueryHandler<CheckWmsDeskSerials, IReadOnlyList<WmsDeskSerialCheckDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsDeskSerialCheckDto>>> Handle(CheckWmsDeskSerials request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WmsDeskAccess.EnsureView(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var client = await WmsDeskAccess.GetVisibleClientAsync(clients, request.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return client.ToResult();
        }

        var item = await reader.GetItemAsync(request.ItemId, cancellationToken).ConfigureAwait(false);
        if (item is null || item.ClientId != request.ClientId || !item.IsActive)
        {
            return Result.Fail(WarehouseErrors.Rule(
                WmsDeskRuleNames.ItemUnavailable,
                $"{(item is null ? "Der Artikel" : $"Artikel {item.Number}")} gehört nicht zum Lagerkunden {client.Value.Name} oder ist nicht aktiv."));
        }

        if (!item.HasSerialNumbers)
        {
            return Result.Fail(WarehouseErrors.Rule(
                WmsDeskRuleNames.SerialsNotAllowed,
                $"Artikel {item.Number} ist ein Mengenartikel: nur Menge, keine Seriennummern."));
        }

        if (WmsDeskBookingPlan.KindFor(request.Mode, request.ForTask) is not { } kind)
        {
            return Result.Fail(WarehouseErrors.Rule(WmsDeskRuleNames.TaskNotAllowed, "Umlagern ist nicht auf einen Lagerauftrag buchbar."));
        }

        var normalized = request.Numbers.Select(raw => (Raw: raw, Text: SerialNumberText.Normalize(raw))).ToList();
        var valid = normalized.Select(entry => entry.Text.Number).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        var found = valid.Count == 0
            ? []
            : await reader.FindSerialsAsync(valid, cancellationToken).ConfigureAwait(false);
        var byNumber = new Dictionary<string, WmsDeskSerialRow>(StringComparer.Ordinal);
        foreach (var row in found)
        {
            byNumber.TryAdd(row.Number, row);
        }

        var checkSource = request.SourceLocationId is not null && request.Mode is BookingMode.Remove or BookingMode.Move;
        var locationIds = byNumber.Values.Select(row => row.LocationId).OfType<Guid>().ToList();
        if (checkSource)
        {
            locationIds.Add(request.SourceLocationId!.Value);
        }

        var context = await locations.LoadAsync(cancellationToken).ConfigureAwait(false);
        var facts = await locations.GetFactsAsync(context, locationIds, cancellationToken).ConfigureAwait(false);
        string CodeOf(Guid? locationId) =>
            locationId is { } id && facts.TryGetValue(id, out var location) ? location.Code : string.Empty;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<WmsDeskSerialCheckDto>(normalized.Count);
        foreach (var (raw, (number, formRule)) in normalized)
        {
            if (number is null)
            {
                var rule = formRule ?? WmsRuleNames.SerialNumberRequired;
                result.Add(new WmsDeskSerialCheckDto((raw ?? string.Empty).Trim(), false, null, null, rule, WmsDeskLineRules.InvalidSerialMessage(raw, rule), false));
                continue;
            }

            byNumber.TryGetValue(number, out var serial);
            var state = serial?.State;
            var locationCode = serial is null ? null : CodeOf(serial.LocationId);
            if (!seen.Add(number))
            {
                result.Add(new WmsDeskSerialCheckDto(number, serial is not null, state, locationCode, WmsDeskRuleNames.SerialDuplicate,
                    $"Seriennummer {number} steht mehrfach in der Liste.", false));
                continue;
            }

            var (checkRule, message, isWarning) = serial is null
                ? Unknown(number, kind, request.RegisterNewSerials)
                : Known(serial, number, item, kind, checkSource ? request.SourceLocationId : null, CodeOf);
            result.Add(new WmsDeskSerialCheckDto(number, serial is not null, state, locationCode, checkRule, message, isWarning));
        }

        return Result.Ok<IReadOnlyList<WmsDeskSerialCheckDto>>(result);
    }

    private static (string? Rule, string? Message, bool IsWarning) Unknown(string number, WmsBookingKind kind, bool registerNew)
    {
        if (kind == WmsBookingKind.Store && registerNew)
        {
            return (WmsDeskRuleNames.SerialRegistered, $"Seriennummer {number} wird neu erfasst.", true);
        }

        var message = $"Seriennummer {number} ist nicht erfasst.";
        if (kind == WmsBookingKind.Store)
        {
            message += " Mit «neue Seriennummern erfassen» wird sie angelegt.";
        }

        return (WmsRuleNames.SerialUnknown, message, false);
    }

    private static (string? Rule, string? Message, bool IsWarning) Known(
        WmsDeskSerialRow serial,
        string number,
        WmsDeskItemRow item,
        WmsBookingKind kind,
        Guid? sourceId,
        Func<Guid?, string> codeOf)
    {
        if (serial.ItemId != item.ItemId)
        {
            var other = string.IsNullOrWhiteSpace(serial.ItemNumber) ? "einem anderen Artikel" : $"Artikel {serial.ItemNumber}";
            return (WmsRuleNames.SerialWrongItem, $"Seriennummer {number} gehört zu {other}.", false);
        }

        if (serial.ClientId != item.ClientId)
        {
            return (WmsRuleNames.SerialWrongClient, $"Seriennummer {number} gehört einem anderen Lagerkunden.", false);
        }

        var (next, rule, warn) = SerialStateRules.Next(serial.State, kind);
        if (next is null)
        {
            return (
                rule ?? WmsRuleNames.SerialState,
                $"Seriennummer {number} ist {SerialStateRules.Text(serial.State, WmsDeskLimits.Language)} und kann nicht {VerbOf(kind)} werden.",
                false);
        }

        if (sourceId is { } source && serial.LocationId != source)
        {
            var where = serial.LocationId is null ? "in keinem Fach" : $"in {codeOf(serial.LocationId)}";
            return (WmsRuleNames.SerialNotAtSource, $"Seriennummer {number} liegt nicht in {codeOf(source)}, sondern {where}.", false);
        }

        return warn
            ? (rule ?? WmsRuleNames.SerialWasDisposed, $"Seriennummer {number} war entsorgt.", true)
            : (null, null, false);
    }

    private static string VerbOf(WmsBookingKind kind) => kind switch
    {
        WmsBookingKind.Store or WmsBookingKind.ReceiveForOrder => "eingelagert",
        WmsBookingKind.Relocate => "umgelagert",
        _ => "ausgelagert",
    };
}
