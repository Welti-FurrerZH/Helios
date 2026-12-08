using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Structure;

// Befehle der Lagerstruktur (Entwurf «Lager» 8.4 «L2»). Jede Änderung ist ein eigener Befehl mit
// einer Speicherung (A-L04, W-L19); die Versionsmarke ändert sich erst beim Speichern, die Befehle
// geben deshalb nur die Id zurück, der Aufrufer lädt den Ort neu (GetLocation).
//
// Rechte (8.3, R-L05): `warehouse.stock.edit` für Anlegen, Ändern, Umbenennen, Umhängen; Löschen
// `warehouse.stock.delete`; Bereiche zuordnen nur der Administrator. Ort und Ziel müssen im
// Sichtbereich liegen (ein Container/Liftvan «nicht im Lager» liegt immer darin). Bereich eines
// Lagerhauses ändert nur der Administrator; ein neues Lagerhaus eines anderen Benutzers erhält dessen
// Bereich (F-L28). OZL/ZFL ändert ein Nicht-Administrator nur an einem Fach ohne Kinder, Bestand und
// Belegung.

// ---------------------------------------------------------------------------
// Anlegen (Menü «Neu»)
// ---------------------------------------------------------------------------

/// <summary>Legt einen Ort an (R-L01, R-L02, R-L05, R-L06).</summary>
/// <param name="Kind">Art.</param>
/// <param name="ParentId">Übergeordneter Ort; leer beim Lagerhaus und bei Container/Liftvan «nicht im Lager».</param>
/// <param name="Data">Die Felder des Eigenschaften-Dialogs.</param>
public sealed record CreateLocation(StorageLocationKind Kind, Guid? ParentId, StorageLocationData Data) : ICommand<Guid>;

/// <summary>Prüft den Befehl.</summary>
public sealed class CreateLocationValidator : AbstractValidator<CreateLocation>
{
    /// <summary>Regeln.</summary>
    public CreateLocationValidator()
    {
        RuleFor(command => command.Kind).IsInEnum();
        RuleFor(command => command.ParentId).NotEqual(Guid.Empty).When(command => command.ParentId is not null);
        RuleFor(command => command.Data).NotNull().WithMessage("Die Angaben des Orts fehlen.");
    }
}

/// <summary>Legt den Ort an; bei Fach, Container und Liftvan mit der Freigabe für den Bereich des Benutzers.</summary>
public sealed class CreateLocationHandler(
    IStorageLocationRepository locations,
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<CreateLocation, Guid>
{
    /// <summary>Ein Nicht-Administrator ohne bekannten Bereich legt ein Lagerhaus an.</summary>
    public const string NoDepartmentMessage =
        "Ihrem Benutzer ist kein Bereich zugeordnet. Ein neues Lagerhaus erhält den Bereich des Benutzers; "
        + "ohne Bereich legt es nur ein Administrator an.";

    /// <inheritdoc />
    public async Task<Result<Guid>> Handle(CreateLocation command, CancellationToken cancellationToken)
    {
        var permission = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockEdit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        StorageLocation? parent = null;
        if (command.ParentId is { } parentId)
        {
            parent = await locations.GetAsync(StorageLocationId.From(parentId), cancellationToken).ConfigureAwait(false);
            if (parent is null)
            {
                return Result.Fail(WarehouseErrors.LocationNotFound(parentId));
            }

            var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
            if (!scope.CanSee(tree, parent.Id))
            {
                return Result.Fail(WarehouseErrors.NotVisible());
            }
        }

        // Bereich des Benutzers: für die Freigabe (R-L06) und als Bereich eines neuen Lagerhauses.
        var creatorDepartment = scope.IsAdministrator
            ? await StructureSupport.UserDepartmentAsync(currentUser, names, cancellationToken).ConfigureAwait(false)
            : scope.DepartmentId;

        var data = command.Data;
        if (command.Kind == StorageLocationKind.Warehouse && !scope.IsAdministrator)
        {
            if (scope.DepartmentId is null)
            {
                // Ohne bekannten Bereich gäbe es nur die allgemeine Meldung des Orts, und die Auswahl
                // des Bereichs ist für den Benutzer gesperrt: er erfährt hier, woran es liegt.
                return Result.Fail(WarehouseErrors.Rule(WarehouseRuleNames.LocationDepartmentRequired, NoDepartmentMessage));
            }

            // F-L28: Im Original blieb ein neues Lagerhaus eines Nicht-Administrators ohne Bereich.
            data = data with { DepartmentId = scope.DepartmentId };
        }

        try
        {
            var location = StorageLocation.Create(StorageLocationId.New(), command.Kind, parent, data, creatorDepartment);
            locations.Add(location);
            return Result.Ok(location.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Eigenschaften ändern
// ---------------------------------------------------------------------------

/// <summary>Ändert die Felder des Eigenschaften-Dialogs; Art, Ort und Freigaben bleiben.</summary>
/// <param name="Id">Der Ort.</param>
/// <param name="ExpectedVersion">Versionsmarke beim Lesen.</param>
/// <param name="Data">Die Felder.</param>
public sealed record UpdateLocation(Guid Id, uint ExpectedVersion, StorageLocationData Data) : ICommand;

/// <summary>Prüft den Befehl.</summary>
public sealed class UpdateLocationValidator : AbstractValidator<UpdateLocation>
{
    /// <summary>Regeln.</summary>
    public UpdateLocationValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().WithMessage("Die Angaben des Orts fehlen.");
    }
}

/// <summary>Ändert den Ort (R-L05: Bereich nur Administrator, OZL/ZFL eingeschränkt).</summary>
public sealed class UpdateLocationHandler(
    IStorageLocationRepository locations,
    IWarehouseTreeReader trees,
    IStockRepository stock,
    ILocationOccupancyRepository occupancies,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateLocation>
{
    /// <inheritdoc />
    public async Task<Result> Handle(UpdateLocation command, CancellationToken cancellationToken)
    {
        var loaded = await LocationCommandSupport.LoadEditableAsync(
                locations, trees, names, currentUser, WarehousePermissions.StockEdit, command.Id, command.ExpectedVersion, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var (location, tree, scope) = loaded.Value;
        var data = command.Data;

        if (location.Kind == StorageLocationKind.Warehouse && !scope.IsAdministrator)
        {
            var wanted = StructureSupport.NonEmpty(data.DepartmentId);
            if (wanted is not null && wanted != location.DepartmentId)
            {
                return Result.Fail(ForbiddenError.MissingPermission(WarehousePermissions.Administrator));
            }

            data = data with { DepartmentId = location.DepartmentId };
        }

        if (location.Kind == StorageLocationKind.Bin
            && !scope.IsAdministrator
            && (data.IsBonded != location.IsBonded || data.IsFreeZone != location.IsFreeZone))
        {
            var blocking = await StructureSupport.BlockingRuleAsync(location.Id, tree, stock, occupancies, cancellationToken).ConfigureAwait(false);
            if (blocking is not null)
            {
                return Result.Fail(WarehouseErrors.Rule(blocking, StructureSupport.FlagsBlockedMessage));
            }
        }

        try
        {
            location.Update(data);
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
// Umbenennen (F2)
// ---------------------------------------------------------------------------

/// <summary>Umbenennen: bei Container und Liftvan die Nummer, sonst der Name.</summary>
/// <param name="Id">Der Ort.</param>
/// <param name="ExpectedVersion">Versionsmarke beim Lesen.</param>
/// <param name="Name">Neuer Name bzw. neue Nummer.</param>
public sealed record RenameLocation(Guid Id, uint ExpectedVersion, string Name) : ICommand;

/// <summary>Prüft den Befehl.</summary>
public sealed class RenameLocationValidator : AbstractValidator<RenameLocation>
{
    /// <summary>Regeln.</summary>
    public RenameLocationValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Name).NotNull().WithMessage("Bitte einen Namen eingeben.");
    }
}

/// <summary>Benennt den Ort um.</summary>
public sealed class RenameLocationHandler(
    IStorageLocationRepository locations,
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<RenameLocation>
{
    /// <inheritdoc />
    public async Task<Result> Handle(RenameLocation command, CancellationToken cancellationToken)
    {
        var loaded = await LocationCommandSupport.LoadEditableAsync(
                locations, trees, names, currentUser, WarehousePermissions.StockEdit, command.Id, command.ExpectedVersion, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var location = loaded.Value.Location;
        try
        {
            location.Rename(command.Name);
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
// Umhängen, Einchecken, Auschecken
// ---------------------------------------------------------------------------

/// <summary>
/// Hängt den Ort unter einen anderen (Ziehen, «Verschieben nach…»), checkt einen Container/Liftvan ein
/// oder – ohne Ziel – aus (R-L01 bis R-L03, R-L07). Nur Orte: Bestand und Belegung wandern mit ihrem
/// Ort, umgehängt werden sie nie (F-L17; Bestand nur durch Umlagern).
/// </summary>
/// <param name="Id">Der Ort.</param>
/// <param name="ExpectedVersion">Versionsmarke beim Lesen.</param>
/// <param name="TargetParentId">Neuer übergeordneter Ort; leer = auschecken.</param>
public sealed record MoveLocation(Guid Id, uint ExpectedVersion, Guid? TargetParentId) : ICommand;

/// <summary>Prüft den Befehl.</summary>
public sealed class MoveLocationValidator : AbstractValidator<MoveLocation>
{
    /// <summary>Regeln.</summary>
    public MoveLocationValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.TargetParentId).NotEqual(Guid.Empty).When(command => command.TargetParentId is not null);
    }
}

/// <summary>Hängt den Ort um.</summary>
public sealed class MoveLocationHandler(
    IStorageLocationRepository locations,
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<MoveLocation>
{
    /// <inheritdoc />
    public async Task<Result> Handle(MoveLocation command, CancellationToken cancellationToken)
    {
        var loaded = await LocationCommandSupport.LoadEditableAsync(
                locations, trees, names, currentUser, WarehousePermissions.StockEdit, command.Id, command.ExpectedVersion, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var (location, tree, scope) = loaded.Value;
        StorageLocation? target = null;
        if (command.TargetParentId is { } targetId)
        {
            target = await locations.GetAsync(StorageLocationId.From(targetId), cancellationToken).ConfigureAwait(false);
            if (target is null)
            {
                return Result.Fail(WarehouseErrors.LocationNotFound(targetId));
            }

            if (!scope.CanSee(tree, target.Id))
            {
                return Result.Fail(WarehouseErrors.NotVisible());
            }
        }
        else if (!LocationRules.IsMovable(location.Kind))
        {
            return Result.Fail(WarehouseErrors.Rule(
                WarehouseRuleNames.LocationCannotCheckOut,
                "Nur Container und Liftvans lassen sich auschecken."));
        }

        try
        {
            location.MoveTo(target, tree.DescendantsOf(location.Id));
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
// Bereiche zuordnen (Freigaben)
// ---------------------------------------------------------------------------

/// <summary>Ersetzt die Freigaben eines Fachs, Containers oder Liftvans (R-L06; nur Administrator, R-L05).</summary>
/// <param name="Id">Der Ort.</param>
/// <param name="ExpectedVersion">Versionsmarke beim Lesen.</param>
/// <param name="DepartmentIds">Die Bereiche.</param>
public sealed record SetLocationShares(Guid Id, uint ExpectedVersion, IReadOnlyList<Guid> DepartmentIds) : ICommand
{
    /// <summary>Höchstens so viele Bereiche.</summary>
    public const int MaxDepartments = 200;
}

/// <summary>Prüft den Befehl.</summary>
public sealed class SetLocationSharesValidator : AbstractValidator<SetLocationShares>
{
    /// <summary>Regeln.</summary>
    public SetLocationSharesValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.DepartmentIds).NotNull();
        When(command => command.DepartmentIds is not null, () =>
        {
            RuleFor(command => command.DepartmentIds)
                .Must(ids => ids.Count <= SetLocationShares.MaxDepartments)
                .WithMessage($"Höchstens {SetLocationShares.MaxDepartments} Bereiche.");
            RuleForEach(command => command.DepartmentIds).NotEmpty();
        });
    }
}

/// <summary>Ersetzt die Freigaben; unbekannte Bereiche werden abgelehnt, solange die Namen angeschlossen sind.</summary>
public sealed class SetLocationSharesHandler(
    IStorageLocationRepository locations,
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<SetLocationShares>
{
    /// <inheritdoc />
    public async Task<Result> Handle(SetLocationShares command, CancellationToken cancellationToken)
    {
        var loaded = await LocationCommandSupport.LoadEditableAsync(
                locations, trees, names, currentUser, WarehousePermissions.Administrator, command.Id, command.ExpectedVersion, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var location = loaded.Value.Location;
        var wanted = command.DepartmentIds.Distinct().ToList();
        if (names.IsAvailable && wanted.Count > 0)
        {
            var known = (await names.GetDepartmentsAsync(cancellationToken).ConfigureAwait(false))
                .Select(department => department.Id)
                .ToHashSet();
            var current = location.Shares.Select(share => share.DepartmentId).ToHashSet();
            if (wanted.Exists(id => !known.Contains(id) && !current.Contains(id)))
            {
                return Result.Fail(WarehouseErrors.Rule(WarehouseRuleNames.LocationValueInvalid, "Ein gewählter Bereich ist unbekannt."));
            }
        }

        try
        {
            location.SetShares(wanted);
            locations.Touch(location);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Löschen
// ---------------------------------------------------------------------------

/// <summary>Löscht den Ort weich (R-L04: ohne untergeordnete Orte, ohne Bestand, ohne Belegung).</summary>
/// <param name="Id">Der Ort.</param>
/// <param name="ExpectedVersion">Versionsmarke beim Lesen.</param>
public sealed record DeleteLocation(Guid Id, uint ExpectedVersion) : ICommand;

/// <summary>Prüft den Befehl.</summary>
public sealed class DeleteLocationValidator : AbstractValidator<DeleteLocation>
{
    /// <summary>Regeln.</summary>
    public DeleteLocationValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

/// <summary>Löscht den Ort.</summary>
public sealed class DeleteLocationHandler(
    IStorageLocationRepository locations,
    IWarehouseTreeReader trees,
    IStockRepository stock,
    ILocationOccupancyRepository occupancies,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteLocation>
{
    /// <inheritdoc />
    public async Task<Result> Handle(DeleteLocation command, CancellationToken cancellationToken)
    {
        var loaded = await LocationCommandSupport.LoadEditableAsync(
                locations, trees, names, currentUser, WarehousePermissions.StockDelete, command.Id, command.ExpectedVersion, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var (location, tree, _) = loaded.Value;
        var blocking = await StructureSupport.BlockingRuleAsync(location.Id, tree, stock, occupancies, cancellationToken).ConfigureAwait(false);
        if (blocking is not null)
        {
            return Result.Fail(WarehouseErrors.Rule(blocking, StructureSupport.DeleteMessage(blocking)));
        }

        locations.Remove(location);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Gemeinsam
// ---------------------------------------------------------------------------

/// <summary>Ein geladener Ort mit Baum und Sichtbereich.</summary>
internal sealed record EditableLocation(StorageLocation Location, LocationTree Tree, WarehouseScope Scope);

/// <summary>Gemeinsamer Anfang der Befehle an einem bestehenden Ort.</summary>
internal static class LocationCommandSupport
{
    /// <summary>
    /// Recht, Ort laden (verfolgt), Versionsmarke vergleichen, Sichtbereich prüfen (R-L05). Ein
    /// Container/Liftvan «nicht im Lager» liegt für alle im Sichtbereich.
    /// </summary>
    public static async Task<Result<EditableLocation>> LoadEditableAsync(
        IStorageLocationRepository locations,
        IWarehouseTreeReader trees,
        IWarehouseNames names,
        ICurrentUser currentUser,
        string permission,
        Guid id,
        uint expectedVersion,
        CancellationToken ct)
    {
        var allowed = WarehousePermissions.EnsurePermission(currentUser, permission);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var location = await locations.GetAsync(StorageLocationId.From(id), ct).ConfigureAwait(false);
        if (location is null)
        {
            return Result.Fail(WarehouseErrors.LocationNotFound(id));
        }

        if (location.Version != expectedVersion)
        {
            return Result.Fail(StructureSupport.Changed());
        }

        var tree = await trees.LoadAsync(ct).ConfigureAwait(false);
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, ct).ConfigureAwait(false);
        if (!scope.CanSee(tree, location.Id))
        {
            return Result.Fail(WarehouseErrors.NotVisible());
        }

        return Result.Ok(new EditableLocation(location, tree, scope));
    }
}
