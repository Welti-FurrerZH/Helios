using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Locations;

// Abfragen an Lagerorten des WMS (Entwurf «WMS-Kern» 4.4, 8.5): Platzcode auflösen, Lagerplatz-Etiketten.

// ---------------------------------------------------------------------------
// Platzcode
// ---------------------------------------------------------------------------

/// <summary>Platzcode «Lager-Geschoss-Regal-Fach» auflösen (WR-33); nur Anmeldung.</summary>
/// <param name="Code">Der Platzcode.</param>
public sealed record ResolveLocationCode(string Code) : IQuery<WmsBinRefDto>;

/// <summary>Prüft die Form.</summary>
public sealed class ResolveLocationCodeValidator : AbstractValidator<ResolveLocationCode>
{
    /// <summary>Regeln.</summary>
    public ResolveLocationCodeValidator() =>
        RuleFor(query => query.Code).NotEmpty().MaximumLength(WmsValues.ShortTextMaxLength);
}

/// <summary>
/// Löst den Platzcode auf: genau ein nicht gelöschtes Fach muss passen; sonst scheitert die Abfrage mit
/// <c>wms.location.unknown</c> bzw. <c>wms.location.ambiguous</c> (Antwort 422 mit Regelname).
/// </summary>
public sealed class ResolveLocationCodeHandler(IWmsScanLookup lookup, ICurrentUser currentUser)
    : IQueryHandler<ResolveLocationCode, WmsBinRefDto>
{
    /// <inheritdoc />
    public async Task<Result<WmsBinRefDto>> Handle(ResolveLocationCode request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var signedIn = WarehousePermissions.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var resolved = await lookup.ResolveLocationCodeAsync(request.Code ?? string.Empty, cancellationToken).ConfigureAwait(false);
        return resolved.LocationId is not null
            ? Result.Ok(resolved)
            : Result.Fail(WarehouseErrors.Rule(resolved.Rule ?? WmsRuleNames.LocationUnknown, resolved.Message));
    }
}

// ---------------------------------------------------------------------------
// Lagerplatz-Etiketten
// ---------------------------------------------------------------------------

/// <summary>
/// Daten der Lagerplatz-Etiketten (Platzcode, Name, Ebene) für den Ort und alle Fächer darunter (Teil 2 WR-M62),
/// nach Platzcode; Fächer ohne vollständigen Platzcode stehen am Schluss mit leerem Code (FW-14).
/// </summary>
/// <param name="LocationId">Der Ort (Lagerhaus, Geschoss, Regal oder Fach).</param>
public sealed record ListLocationLabels(Guid LocationId) : IQuery<IReadOnlyList<LocationLabelDto>>;

/// <summary>Prüft die Form.</summary>
public sealed class ListLocationLabelsValidator : AbstractValidator<ListLocationLabels>
{
    /// <summary>Regeln.</summary>
    public ListLocationLabelsValidator() => RuleFor(query => query.LocationId).NotEmpty();
}

/// <summary>
/// Liest die Fächer unter dem Ort im Sichtbereich (R-L05). Recht «Kundenartikel ansehen» (8.5) oder «Lager ansehen»
/// (Teil 2 WR-M70: «Lagerplatz-Etiketten» aus der Maske «Lager»).
/// </summary>
public sealed class ListLocationLabelsHandler(
    IWarehouseTreeReader trees,
    IWmsLocationCodes codes,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<ListLocationLabels, IReadOnlyList<LocationLabelDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<LocationLabelDto>>> Handle(ListLocationLabels request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(WmsPermissions.ItemsView) && !currentUser.HasPermission(WarehousePermissions.StockView))
        {
            return Result.Fail(ForbiddenError.MissingPermission(WmsPermissions.ItemsView));
        }

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var locationId = StorageLocationId.From(request.LocationId);
        if (tree.Find(locationId) is null)
        {
            return Result.Fail(WarehouseErrors.LocationNotFound(request.LocationId));
        }

        if (!scope.CanSee(tree, locationId))
        {
            return Result.Fail(WarehouseErrors.NotVisible());
        }

        var bins = await codes.ListBinsUnderAsync(request.LocationId, WmsLocationLimits.MaxLabels, cancellationToken).ConfigureAwait(false);
        if (bins.Count > WmsLocationLimits.MaxLabels)
        {
            return Result.Fail(WarehouseErrors.ListTooManyRows(WmsLocationLimits.MaxLabels));
        }

        IReadOnlyList<LocationLabelDto> labels = bins
            .Where(bin => !bin.IsDeleted && scope.CanSee(tree, StorageLocationId.From(bin.LocationId)))
            .OrderBy(bin => bin.HasCode ? 0 : 1)
            .ThenBy(bin => bin.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(bin => bin.Path, StringComparer.OrdinalIgnoreCase)
            .Select(bin => new LocationLabelDto(bin.LocationId, bin.Code, bin.Name, WmsLocationSupport.LevelOf(bin.Abbreviation), bin.Path))
            .ToList();
        return Result.Ok(labels);
    }
}
