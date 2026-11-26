using System.Globalization;
using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Tablet.Application.Outbound;

/// <summary>
/// Richtet die Zähler der Schlüssel ein (XR-16, Einführung 7.2 Schritt 3): je Art höchster alter
/// Schlüssel plus 1, bei Artikeln zusätzlich über der grössten rein numerischen Artikelnummer;
/// Fahrzeuge bleiben unter 100000. Abgeleitet werden die Werte aus der Fahrzeug- und der
/// Artikelliste; die Zahlen aus dem Altsystem (<see cref="InitializeExternalKeys.LegacyMaxima"/>)
/// gelten, wo sie grösser sind. Zuteilungen kennt nur das Altsystem: Ohne diese Zahl wird beim ersten
/// Mal nichts eingerichtet. Zähler steigen nur. Recht <c>tablet.transfer.admin</c>; die Listen
/// verlangen zusätzlich <c>tablet.transfer.send</c>.
/// </summary>
public sealed class InitializeExternalKeysHandler(
    ITabletResourceSource resourceSource,
    ITabletItemSource itemSource,
    IExternalKeys keys,
    ICurrentUser currentUser)
    : ICommandHandler<InitializeExternalKeys, ExternalKeyCountersDto>
{
    public async Task<Result<ExternalKeyCountersDto>> Handle(InitializeExternalKeys command, CancellationToken cancellationToken)
    {
        var ready = TransferTaskNowHandler.Merge(
            TabletOutboundEngine.EnsureAccess(currentUser, TabletPermissions.Admin),
            TabletOutboundEngine.EnsureAccess(currentUser, TabletPermissions.Send),
            resourceSource.IsAvailable ? Result.Ok() : Result.Fail(Helios.Shared.Application.Business.IntegrationErrors.Unavailable(UnavailableTabletResourceSource.PortName)),
            itemSource.IsAvailable ? Result.Ok() : Result.Fail(Helios.Shared.Application.Business.IntegrationErrors.Unavailable(UnavailableTabletItemSource.PortName)));
        if (ready.IsFailed)
        {
            return Result.Fail<ExternalKeyCountersDto>(ready.Errors);
        }

        var existing = await keys.GetCountersAsync(cancellationToken);
        var complete = ExternalKeyKinds.All.All(existing.ContainsKey);
        if (command.LegacyMaxima is null && !complete)
        {
            return Result.Fail<ExternalKeyCountersDto>(TabletErrors.Rule(
                TabletOutboundRules.LegacyMaximaMissing,
                "Für die Einführung fehlen die höchsten alten Schlüssel aus dem Altsystem (Fahrzeug, Agenturfahrzeug, Artikel, Artikelnummer, Zuteilung)."));
        }

        var vehicles = await resourceSource.ListVehiclesAsync(cancellationToken);
        if (vehicles.IsFailed)
        {
            return Result.Fail<ExternalKeyCountersDto>(vehicles.Errors);
        }

        var items = await itemSource.ListItemsAsync(cancellationToken);
        if (items.IsFailed)
        {
            return Result.Fail<ExternalKeyCountersDto>(items.Errors);
        }

        var maxima = Combine(Derive(vehicles.Value, items.Value), command.LegacyMaxima);
        var starts = ExternalKeyRules.ComputeCounterStarts(maxima);
        if (starts.IsFailed)
        {
            return Result.Fail<ExternalKeyCountersDto>(TabletErrors.Rule(starts.Rule, starts.Error));
        }

        var next = new Dictionary<int, int>();
        foreach (var start in starts.Value)
        {
            await keys.SetCounterAsync(start.Kind, start.NextValue, cancellationToken);
            next[start.Kind] = Math.Max(start.NextValue, existing.GetValueOrDefault(start.Kind));
        }

        return Result.Ok(new ExternalKeyCountersDto(
            next[ExternalKeyKinds.Vehicle],
            next[ExternalKeyKinds.AgencyVehicle],
            next[ExternalKeyKinds.Item],
            next[ExternalKeyKinds.Assignment],
            maxima));
    }

    /// <summary>Höchste alte Schlüssel aus der Fahrzeug- und der Artikelliste (Zuteilungen: 0).</summary>
    public static ExternalKeyLegacyMaxima Derive(IReadOnlyList<TabletVehicleSource> vehicles, IReadOnlyList<TabletItemSource> items)
    {
        ArgumentNullException.ThrowIfNull(vehicles);
        ArgumentNullException.ThrowIfNull(items);
        return new ExternalKeyLegacyMaxima(
            vehicles.Where(vehicle => vehicle.ResourceKind == TabletResourceKinds.Vehicle).Select(vehicle => vehicle.LegacyId ?? 0).DefaultIfEmpty(0).Max(),
            vehicles.Where(vehicle => vehicle.ResourceKind == TabletResourceKinds.AgencyVehicle).Select(vehicle => vehicle.LegacyId ?? 0).DefaultIfEmpty(0).Max(),
            items.Select(item => item.LegacyId ?? 0).DefaultIfEmpty(0).Max(),
            items.Select(item => NumericNumber(item.Number)).DefaultIfEmpty(0).Max(),
            0);
    }

    /// <summary>Je Art der grössere Wert.</summary>
    public static ExternalKeyLegacyMaxima Combine(ExternalKeyLegacyMaxima derived, ExternalKeyLegacyMaxima? given)
    {
        ArgumentNullException.ThrowIfNull(derived);
        if (given is null)
        {
            return derived;
        }

        return new ExternalKeyLegacyMaxima(
            Math.Max(derived.MaxVehicle, given.MaxVehicle),
            Math.Max(derived.MaxAgencyVehicle, given.MaxAgencyVehicle),
            Math.Max(derived.MaxItem, given.MaxItem),
            Math.Max(derived.MaxNumericItemNumber, given.MaxNumericItemNumber),
            Math.Max(derived.MaxAssignment, given.MaxAssignment));
    }

    private static int NumericNumber(string? number) =>
        !string.IsNullOrEmpty(number) && number.All(char.IsAsciiDigit) && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0;
}
