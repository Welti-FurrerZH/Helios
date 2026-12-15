using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Structure;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Locations;

// Befehle an Lagerorten des WMS (Entwurf «WMS-Kern» 4.4, 8.5; Teil 2 WR-M71 bis WR-M73): WMS-Angaben setzen, Fächer
// eines Regals generieren und löschen. Recht «warehouse.stock.wmsbins» bzw. «…wmsbinsdelete» (4.9), Sichtbereich R-L05.

// ---------------------------------------------------------------------------
// WMS-Angaben
// ---------------------------------------------------------------------------

/// <summary>
/// Kürzel, Masse des Fachs, Paletten je Regal und Kennzeichen «WMS-Lagerhaus» setzen (WR-31, WR-32; Teil 2 WR-M71).
/// </summary>
/// <param name="LocationId">Der Ort (Arten 1 bis 4).</param>
/// <param name="ExpectedVersion">Versionsmarke beim Lesen.</param>
/// <param name="Abbreviation">Kürzel; leer = ohne. An Lagerhaus, Geschoss und Regal ohne «-».</param>
/// <param name="BinLengthCm">Länge in cm (nur Fach).</param>
/// <param name="BinWidthCm">Breite in cm (nur Fach).</param>
/// <param name="BinHeightCm">Höhe in cm (nur Fach).</param>
/// <param name="PalletCapacity">Paletten je Regal (nur Regal).</param>
/// <param name="IsWmsWarehouse">Kennzeichen «WMS-Lagerhaus» (nur Lagerhaus).</param>
public sealed record SetLocationWmsAttributes(
    Guid LocationId,
    uint ExpectedVersion,
    string Abbreviation,
    decimal? BinLengthCm,
    decimal? BinWidthCm,
    decimal? BinHeightCm,
    int? PalletCapacity,
    bool IsWmsWarehouse)
    : ICommand;

/// <summary>Prüft die Form (die Regeln je Art prüft der Ort, WR-31).</summary>
public sealed class SetLocationWmsAttributesValidator : AbstractValidator<SetLocationWmsAttributes>
{
    /// <summary>Regeln.</summary>
    public SetLocationWmsAttributesValidator()
    {
        RuleFor(command => command.LocationId).NotEmpty();
        RuleFor(command => command.Abbreviation).MaximumLength(WmsValues.AbbreviationMaxLength);
        RuleFor(command => command.BinLengthCm).Must(IsMeasure).WithMessage(MeasureMessage);
        RuleFor(command => command.BinWidthCm).Must(IsMeasure).WithMessage(MeasureMessage);
        RuleFor(command => command.BinHeightCm).Must(IsMeasure).WithMessage(MeasureMessage);
        RuleFor(command => command.PalletCapacity).GreaterThanOrEqualTo(0).When(command => command.PalletCapacity is not null);
    }

    /// <summary>Meldung zu einem ungültigen Mass.</summary>
    public const string MeasureMessage = "Ein Mass ist leer oder eine Zahl ab 0 mit höchstens zwei Nachkommastellen.";

    private static bool IsMeasure(decimal? value) =>
        value is not { } measure || (measure >= 0m && measure <= WmsValues.MaxMeasure && decimal.Round(measure, WmsValues.Scale) == measure);
}

/// <summary>
/// Setzt die WMS-Angaben am Ort (verfolgt, eine Speicherung). Das Kürzel ist eindeutig unter den nicht gelöschten
/// Geschwistern (WR-32, ohne Gross/Klein wie die Auflösung des Platzcodes); übernommene Doppel bleiben, bis jemand
/// eines ändert.
/// </summary>
public sealed class SetLocationWmsAttributesHandler(
    IStorageLocationRepository locations,
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<SetLocationWmsAttributes>
{
    /// <inheritdoc />
    public async Task<Result> Handle(SetLocationWmsAttributes command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await LocationCommandSupport.LoadEditableAsync(
                locations, trees, names, currentUser, WmsPermissions.LocationsEdit, command.LocationId, command.ExpectedVersion, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var location = loaded.Value.Location;
        var abbreviation = WmsValues.Clean(command.Abbreviation);
        if (abbreviation.Length > 0)
        {
            var siblings = location.ParentId is { } parentId
                ? await locations.ListChildrenAsync(parentId, cancellationToken).ConfigureAwait(false)
                : (await locations.ListStructureAsync(cancellationToken).ConfigureAwait(false))
                    .Where(other => other.ParentId is null && other.Kind == location.Kind)
                    .ToList();
            var taken = siblings.FirstOrDefault(other =>
                other.Id != location.Id && string.Equals(WmsValues.Clean(other.Abbreviation), abbreviation, StringComparison.OrdinalIgnoreCase));
            if (taken is not null)
            {
                return Result.Fail(WarehouseErrors.Rule(
                    WmsRuleNames.LocationAbbreviationExists,
                    $"Das Kürzel «{abbreviation}» trägt schon «{taken.Label}» auf derselben Ebene."));
            }
        }

        try
        {
            location.SetWmsAttributes(
                abbreviation,
                command.BinLengthCm,
                command.BinWidthCm,
                command.BinHeightCm,
                command.PalletCapacity,
                command.IsWmsWarehouse);
            locations.Update(location);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Fächer generieren
// ---------------------------------------------------------------------------

/// <summary>
/// Fächer eines Regals generieren (WR-34, Teil 2 WR-M72): Fächer «NN-EE» mit Name = Kürzel und den Massen; vorhandene
/// Namen und Kürzel im Regal werden übersprungen (WR-32); höchstens 2'000 Fächer je Aufruf; eine Speicherung. <paramref name="DryRun"/>:
/// Vorschau «n neu, m übersprungen», ändert nichts.
/// </summary>
/// <param name="RackId">Das Regal.</param>
/// <param name="Plan">Vorgaben; leer = die Vorgaben von WR-34.</param>
/// <param name="DryRun">Nur Vorschau.</param>
public sealed record GenerateRackBins(Guid RackId, RackBinPlanInput? Plan, bool DryRun) : ICommand<RackBinResultDto>;

/// <summary>Prüft die Form.</summary>
public sealed class GenerateRackBinsValidator : AbstractValidator<GenerateRackBins>
{
    /// <summary>Regeln.</summary>
    public GenerateRackBinsValidator() => RuleFor(command => command.RackId).NotEmpty();
}

/// <summary>Legt die Fächer an (verfolgt) bzw. zeigt die Vorschau.</summary>
public sealed class GenerateRackBinsHandler(
    IStorageLocationRepository locations,
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<GenerateRackBins, RackBinResultDto>
{
    /// <inheritdoc />
    public async Task<Result<RackBinResultDto>> Handle(GenerateRackBins command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var permission = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.LocationsEdit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await WmsLocationSupport.LoadVisibleAsync(locations, trees, names, currentUser, command.RackId, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var (rack, _, scope) = loaded.Value;
        if (rack.Kind != StorageLocationKind.Rack)
        {
            return Result.Fail(WarehouseErrors.Rule(WmsLocationRuleNames.NotRack, "Fächer werden nur in einem Regal generiert."));
        }

        var input = command.Plan ?? new RackBinPlanInput();

        // Übersprungen wird ein vorhandener Name UND ein vorhandenes Kürzel (WR-32, ohne Gross/Klein): Das neue Fach
        // trägt Name = Kürzel, ein Geschwister mit anderem Namen kann das Kürzel schon tragen (gesetzt oder übernommen).
        var children = await locations.ListChildrenAsync(rack.Id, cancellationToken).ConfigureAwait(false);
        var takenNames = children.Select(child => WmsValues.Clean(child.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var takenAbbreviations = children
            .Select(child => WmsValues.Clean(child.Abbreviation))
            .Where(abbreviation => abbreviation.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existing = new HashSet<string>(takenNames, StringComparer.OrdinalIgnoreCase);
        existing.UnionWith(takenAbbreviations);

        RackBinPlanResult planned;
        try
        {
            planned = RackBinGenerator.Plan(
                new RackBinPlan(input.BinFrom, input.BinTo, input.LevelFrom, input.LevelTo, input.LevelStep, input.LengthCm, input.WidthCm, input.HeightCm),
                existing);
        }
        catch (DomainException exception)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }

        var lines = new List<RackBinLineDto>(planned.NewBins.Count + planned.Skipped.Count);
        try
        {
            // Bereich des Benutzers für die Freigabe der neuen Fächer (R-L06), wie «Anlegen» in der Maske «Lager».
            var creatorDepartment = scope.IsAdministrator
                ? await StructureSupport.UserDepartmentAsync(currentUser, names, cancellationToken).ConfigureAwait(false)
                : scope.DepartmentId;
            foreach (var name in planned.NewBins)
            {
                Guid? id = null;
                if (!command.DryRun)
                {
                    var bin = StorageLocation.Create(StorageLocationId.New(), StorageLocationKind.Bin, rack, new StorageLocationData { Name = name }, creatorDepartment);
                    bin.SetWmsAttributes(name, input.LengthCm, input.WidthCm, input.HeightCm, null);
                    locations.Add(bin);
                    id = bin.Id.Value;
                }

                lines.Add(new RackBinLineDto(name, id, true, null, command.DryRun ? "wird angelegt" : "angelegt"));
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }

        lines.AddRange(planned.Skipped.Select(name => takenNames.Contains(name)
            ? new RackBinLineDto(name, null, false, WmsLocationRuleNames.BinNameExists, "übersprungen: Name im Regal vorhanden")
            : new RackBinLineDto(name, null, false, WmsRuleNames.LocationAbbreviationExists, "übersprungen: Kürzel im Regal vorhanden")));
        return Result.Ok(new RackBinResultDto(
            command.DryRun,
            planned.NewBins.Count,
            planned.Skipped.Count,
            lines.OrderBy(line => line.Name, StringComparer.Ordinal).ToList()));
    }
}

// ---------------------------------------------------------------------------
// Fächer löschen
// ---------------------------------------------------------------------------

/// <summary>
/// Fächer eines Regals löschen (WR-35, Teil 2 WR-M73; berichtigt F-WK-25): weich, nur Fächer ohne Bestand, ohne
/// Seriennummern, ohne untergeordnete Orte und ohne Belegung (R-L04); die übrigen bleiben und werden mit Grund gemeldet.
/// <paramref name="DryRun"/>: Vorschau «n löschen, m behalten (mit Inhalt)», ändert nichts.
/// </summary>
/// <param name="RackId">Das Regal.</param>
/// <param name="DryRun">Nur Vorschau.</param>
public sealed record DeleteRackBins(Guid RackId, bool DryRun) : ICommand<RackBinResultDto>;

/// <summary>Prüft die Form.</summary>
public sealed class DeleteRackBinsValidator : AbstractValidator<DeleteRackBins>
{
    /// <summary>Regeln.</summary>
    public DeleteRackBinsValidator() => RuleFor(command => command.RackId).NotEmpty();
}

/// <summary>Löscht die leeren Fächer (verfolgt, weich) bzw. zeigt die Vorschau.</summary>
public sealed class DeleteRackBinsHandler(
    IStorageLocationRepository locations,
    IWarehouseTreeReader trees,
    IStockRepository stock,
    ILocationOccupancyRepository occupancies,
    IWmsLocationUsage usage,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteRackBins, RackBinResultDto>
{
    /// <inheritdoc />
    public async Task<Result<RackBinResultDto>> Handle(DeleteRackBins command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var permission = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.LocationsDeleteBins);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await WmsLocationSupport.LoadVisibleAsync(locations, trees, names, currentUser, command.RackId, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var (rack, tree, _) = loaded.Value;
        if (rack.Kind != StorageLocationKind.Rack)
        {
            return Result.Fail(WarehouseErrors.Rule(WmsLocationRuleNames.NotRack, "Fächer werden nur in einem Regal gelöscht."));
        }

        var bins = tree.ChildrenOf(rack.Id).Where(node => node.Kind == StorageLocationKind.Bin).ToList();
        if (bins.Count > WmsLocationLimits.MaxBinsPerRack)
        {
            return Result.Fail(WarehouseErrors.Rule(
                WmsLocationRuleNames.TooManyBins,
                $"Das Regal hat mehr als {WmsLocationLimits.MaxBinsPerRack} Fächer; sie lassen sich nicht in einem Aufruf löschen."));
        }

        var ids = bins.Select(bin => bin.Id).ToList();
        var withStock = new HashSet<StorageLocationId>();
        var withSerials = new HashSet<StorageLocationId>();
        foreach (var chunk in ids.Chunk(WmsLocationLimits.ChunkSize))
        {
            withStock.UnionWith(await stock.LocationsWithStockAsync(chunk, cancellationToken).ConfigureAwait(false));
            withSerials.UnionWith(await usage.LocationsWithSerialsAsync(chunk, cancellationToken).ConfigureAwait(false));
        }

        var occupied = await StructureSupport.OccupiedAsync(occupancies, ids, cancellationToken).ConfigureAwait(false);

        var lines = new List<RackBinLineDto>(bins.Count);
        var deletable = new List<StorageLocationId>();
        foreach (var bin in bins)
        {
            var hasChildren = tree.ChildrenOf(bin.Id).Count > 0;
            var rule = hasChildren ? WarehouseRuleNames.LocationHasChildren
                : withStock.Contains(bin.Id) ? WarehouseRuleNames.LocationHasStock
                : withSerials.Contains(bin.Id) ? WmsLocationRuleNames.HasSerials
                : occupied.Contains(bin.Id) ? WarehouseRuleNames.LocationHasOccupancy
                : null;
            if (rule is null)
            {
                deletable.Add(bin.Id);
                lines.Add(new RackBinLineDto(bin.Name, bin.Id.Value, true, null, command.DryRun ? "wird gelöscht" : "gelöscht"));
            }
            else
            {
                lines.Add(new RackBinLineDto(bin.Name, bin.Id.Value, false, rule, KeptMessage(rule)));
            }
        }

        if (!command.DryRun)
        {
            foreach (var chunk in deletable.Chunk(WmsLocationLimits.ChunkSize))
            {
                foreach (var bin in await locations.ListAsync(chunk, cancellationToken).ConfigureAwait(false))
                {
                    locations.Remove(bin);
                }
            }
        }

        return Result.Ok(new RackBinResultDto(
            command.DryRun,
            deletable.Count,
            bins.Count - deletable.Count,
            lines.OrderBy(line => line.Name, StringComparer.Ordinal).ToList()));
    }

    /// <summary>Grund, warum ein Fach bleibt.</summary>
    public static string KeptMessage(string rule) => rule switch
    {
        WarehouseRuleNames.LocationHasChildren => "behalten: untergeordnete Orte",
        WarehouseRuleNames.LocationHasStock => "behalten: Bestand",
        WmsLocationRuleNames.HasSerials => "behalten: Seriennummern",
        WarehouseRuleNames.LocationHasOccupancy => "behalten: mit Kundengütern belegt",
        _ => "behalten",
    };
}
