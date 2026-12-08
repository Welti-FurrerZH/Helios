using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Inventory;

// Abfragen der Maske «Lager Inventur» (Entwurf «Lager» 8.4 «L5»). Recht `warehouse.inventory.view`;
// Nicht-Administratoren mit Bereich sehen nur die Läufe ihres Bereichs (R-L46).

// ---------------------------------------------------------------------------
// Vorgaben der Maske
// ---------------------------------------------------------------------------

/// <summary>Rechte des Benutzers und die Bereiche des Suchdialogs.</summary>
public sealed record GetInventoryOptions : IQuery<InventoryOptionsDto>;

/// <summary>Liest den Bereich des Benutzers und die Bereiche über <see cref="IWarehouseNames"/>.</summary>
public sealed class GetInventoryOptionsHandler(IWarehouseNames names, ICurrentUser currentUser)
    : IQueryHandler<GetInventoryOptions, InventoryOptionsDto>
{
    /// <inheritdoc />
    public async Task<Result<InventoryOptionsDto>> Handle(GetInventoryOptions request, CancellationToken cancellationToken)
    {
        var permission = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.InventoryView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);

        // Der Administrator wählt den Bereich; vorbelegt ist sein eigener.
        var own = scope.DepartmentId;
        if (own is null && names.IsAvailable && currentUser.Id is { } userId && userId.Value != Guid.Empty)
        {
            var department = await names.GetUserDepartmentIdAsync(userId.Value, cancellationToken).ConfigureAwait(false);
            own = department is { } id && id != Guid.Empty ? id : null;
        }

        IReadOnlyList<InventoryDepartmentDto> departments = [];
        if (names.IsAvailable)
        {
            departments = (await names.GetDepartmentsAsync(cancellationToken).ConfigureAwait(false))
                .Where(department => !department.IsDeleted && (scope.SeesAll || department.Id == scope.DepartmentId))
                .GroupBy(department => department.Id)
                .Select(group => new InventoryDepartmentDto(group.Key, group.First().Name.Trim()))
                .OrderBy(department => department.Name, LocationRules.LabelOrder)
                .ThenBy(department => department.Id)
                .ToList();
        }

        return Result.Ok(new InventoryOptionsDto(
            currentUser.HasPermission(WarehousePermissions.InventoryEdit),
            scope.SeesAll,
            own,
            departments));
    }
}

// ---------------------------------------------------------------------------
// Suchen (Dialog «Inventur suchen»)
// ---------------------------------------------------------------------------

/// <summary>
/// Sucht Inventurläufe (R-L46), nach Bezeichnung sortiert. Ohne Bereich findet der Administrator alle Läufe
/// (im Original nichts, F-L21); ein Nicht-Administrator sucht immer in seinem Bereich.
/// </summary>
/// <param name="DepartmentId">Bereich; leer = alle (nur Administrator oder Benutzer ohne Bereich).</param>
/// <param name="Name">Bezeichnung enthält.</param>
/// <param name="Date">Datum der Inventur (gleicher Tag); die Maske sendet es nur mit gesetztem Häkchen (F-L30).</param>
/// <param name="Status">Status 1 bis 4.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Seitengrösse 1 bis 200.</param>
public sealed record SearchInventoryRuns(
    Guid? DepartmentId,
    string? Name,
    DateOnly? Date,
    int? Status,
    int Page = 1,
    int PageSize = InventoryLimits.DefaultPageSize)
    : IQuery<PagedResult<InventoryRunRowDto>>;

/// <summary>Prüft die Anfrage.</summary>
public sealed class SearchInventoryRunsValidator : AbstractValidator<SearchInventoryRuns>
{
    /// <summary>Regeln.</summary>
    public SearchInventoryRunsValidator()
    {
        RuleFor(query => query.DepartmentId).NotEqual(Guid.Empty).When(query => query.DepartmentId is not null);
        RuleFor(query => query.Name).MaximumLength(WarehouseValues.InventoryNameMaxLength);
        RuleFor(query => query.Status)
            .Must(status => status is null || Enum.IsDefined((InventoryStatus)status.Value))
            .WithMessage("Unbekannter Status der Inventur.");
        RuleFor(query => query.Page).InclusiveBetween(1, InventoryLimits.MaxPage);
        RuleFor(query => query.PageSize).InclusiveBetween(1, InventoryLimits.MaxPageSize);
    }
}

/// <summary>Sucht über <see cref="IInventoryRunRepository.SearchAsync"/> (Bereich über den Index, geblättert).</summary>
public sealed class SearchInventoryRunsHandler(
    IInventoryRunRepository runs,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<SearchInventoryRuns, PagedResult<InventoryRunRowDto>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<InventoryRunRowDto>>> Handle(SearchInventoryRuns request, CancellationToken cancellationToken)
    {
        var permission = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.InventoryView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        Guid? requested = request.DepartmentId is { } wanted && wanted != Guid.Empty ? wanted : null;
        var departmentId = scope.SeesAll ? requested : scope.DepartmentId;

        var criteria = new InventorySearch(
            departmentId,
            string.IsNullOrWhiteSpace(request.Name) ? null : request.Name.Trim(),
            request.Date,
            request.Status is { } status ? (InventoryStatus)status : null);
        var (found, total) = await runs
            .SearchAsync(criteria, InventorySupport.Skip(request.Page, request.PageSize), request.PageSize, cancellationToken)
            .ConfigureAwait(false);

        var departments = found.Any(run => run.DepartmentId is not null)
            ? await InventorySupport.DepartmentNamesAsync(names, cancellationToken).ConfigureAwait(false)
            : new Dictionary<Guid, string>();
        IReadOnlyList<InventoryRunRowDto> rows = found
            .Select(run => new InventoryRunRowDto(
                run.Id.Value,
                run.Number,
                run.Name,
                run.InventoryDate,
                (int)run.Status,
                InventoryTexts.Status((int)run.Status),
                run.DepartmentId,
                run.DepartmentId is { } id ? departments.GetValueOrDefault(id, string.Empty) : string.Empty))
            .ToList();
        return Result.Ok(PagedResult<InventoryRunRowDto>.Create(rows, request.Page, request.PageSize, total));
    }
}

// ---------------------------------------------------------------------------
// Ein Lauf: Kopf, Vergleich, Inventurzeilen
// ---------------------------------------------------------------------------

/// <summary>Der Lauf mit dem Vergleich (R-L43) und den Inventurzeilen; auch «Aktualisieren» (im Original ohne Wirkung, F-L22).</summary>
/// <param name="Id">Der Lauf.</param>
public sealed record GetInventoryRun(Guid Id) : IQuery<InventoryRunDto>;

/// <summary>Prüft die Anfrage.</summary>
public sealed class GetInventoryRunValidator : AbstractValidator<GetInventoryRun>
{
    /// <summary>Regeln.</summary>
    public GetInventoryRunValidator() => RuleFor(query => query.Id).NotEmpty();
}

/// <summary>
/// Liest den Lauf, den Baum (eine Abfrage), die Bestände an den gezählten Orten (Teile zu 500) und die Artikel
/// (Teile zu 500).
/// </summary>
public sealed class GetInventoryRunHandler(
    IInventoryRunRepository runs,
    IWarehouseTreeReader trees,
    IStockRepository stock,
    IWarehouseItemCatalog items,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<GetInventoryRun, InventoryRunDto>
{
    /// <inheritdoc />
    public async Task<Result<InventoryRunDto>> Handle(GetInventoryRun request, CancellationToken cancellationToken)
    {
        var loaded = await InventorySupport
            .LoadAsync(runs, names, currentUser, WarehousePermissions.InventoryView, request.Id, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var run = loaded.Value.Run;
        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var comparison = await InventorySupport.CompareAsync(run, tree, stock, cancellationToken).ConfigureAwait(false);
        var itemsById = await InventorySupport
            .ItemsAsync(items, run.Lines.Select(line => line.ItemId).Concat(comparison.Select(entry => entry.Row.ItemId)), cancellationToken)
            .ConfigureAwait(false);

        // Ein Lauf aus dem Altsystem ist Historie: ausser der Bezeichnung ändert sich nichts (Reg. C-088).
        var history = InventorySupport.IsHistory(run);
        var canEdit = currentUser.HasPermission(WarehousePermissions.InventoryEdit);
        var canChange = canEdit && !history && !run.IsClosed;
        var correctable = canChange && run.Status == InventoryStatus.Compressed;
        IReadOnlyList<InventoryComparisonRowDto> comparisonRows = comparison
            .Select(entry => new InventoryComparisonRowDto(
                entry.Row.LocationId.Value,
                entry.Row.ItemId,
                entry.Row.LineId,
                InventorySupport.ItemName(itemsById, entry.Row.ItemId),
                entry.Row.Counted,
                (run.IsClosed || history) && !entry.IsBooked ? null : entry.Row.System,
                entry.IsBooked ? entry.Line!.CorrectedQuantity : null,
                InventorySupport.PathOf(tree, entry.Row.LocationId),
                entry.Row.IsUncounted,
                entry.IsBooked,
                correctable && !entry.IsBooked && entry.IsUsable && itemsById.ContainsKey(entry.Row.ItemId)))
            .OrderBy(row => row.LocationPath, LocationRules.LabelOrder)
            .ThenBy(row => row.ItemName, LocationRules.LabelOrder)
            .ThenBy(row => row.LocationId)
            .ThenBy(row => row.ItemId)
            .ToList();

        IReadOnlyList<InventoryLineDto> lineRows = run.Lines
            .Select(line => new InventoryLineDto(
                line.Id,
                line.LocationId.Value,
                line.ItemId,
                InventorySupport.ItemName(itemsById, line.ItemId),
                line.CountedQuantity,
                line.MoveKind is { } kind ? (int)kind : null,
                InventoryTexts.MoveKind(line.MoveKind),
                line.Status,
                InventoryTexts.Status(line.Status),
                InventorySupport.PathOf(tree, line.LocationId)))
            .OrderBy(row => row.LocationPath, LocationRules.LabelOrder)
            .ThenBy(row => row.ItemName, LocationRules.LabelOrder)
            .ThenBy(row => row.Id)
            .ToList();

        var openCounts = run.Counts.Count(count => count.IsCompressible);
        var departmentName = string.Empty;
        if (run.DepartmentId is { } departmentId)
        {
            var departments = await InventorySupport.DepartmentNamesAsync(names, cancellationToken).ConfigureAwait(false);
            departmentName = departments.GetValueOrDefault(departmentId, string.Empty);
        }

        return Result.Ok(new InventoryRunDto(
            run.Id.Value,
            run.Number,
            run.Name,
            run.InventoryDate,
            (int)run.Status,
            InventoryTexts.Status((int)run.Status),
            run.DepartmentId,
            departmentName,
            run.Counts.Count,
            openCounts,
            CanRename: canEdit,
            CanAddCount: canChange,
            CanCompress: canChange && openCounts > 0,
            CanBook: correctable && openCounts == 0 && comparisonRows.Any(row => row.CanCorrect),
            comparisonRows,
            lineRows,
            run.Version,
            IsHistory: history));
    }
}

// ---------------------------------------------------------------------------
// Zählungen («Inventar Journal»)
// ---------------------------------------------------------------------------

/// <summary>Die Zählungen des Laufs in der Reihenfolge der Erfassung, geblättert.</summary>
/// <param name="RunId">Der Lauf.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Seitengrösse 1 bis 200.</param>
public sealed record ListInventoryCounts(Guid RunId, int Page = 1, int PageSize = InventoryLimits.DefaultPageSize)
    : IQuery<PagedResult<InventoryCountDto>>;

/// <summary>Prüft die Anfrage.</summary>
public sealed class ListInventoryCountsValidator : AbstractValidator<ListInventoryCounts>
{
    /// <summary>Regeln.</summary>
    public ListInventoryCountsValidator()
    {
        RuleFor(query => query.RunId).NotEmpty();
        RuleFor(query => query.Page).InclusiveBetween(1, InventoryLimits.MaxPage);
        RuleFor(query => query.PageSize).InclusiveBetween(1, InventoryLimits.MaxPageSize);
    }
}

/// <summary>
/// Liest den Lauf mit seinen Zählungen (das Repository des Lagerkerns kennt nur den ganzen Lauf) und blättert im
/// Speicher; Artikel nur für die Zeilen der Seite.
/// </summary>
public sealed class ListInventoryCountsHandler(
    IInventoryRunRepository runs,
    IWarehouseTreeReader trees,
    IWarehouseItemCatalog items,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IQueryHandler<ListInventoryCounts, PagedResult<InventoryCountDto>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<InventoryCountDto>>> Handle(ListInventoryCounts request, CancellationToken cancellationToken)
    {
        var loaded = await InventorySupport
            .LoadAsync(runs, names, currentUser, WarehousePermissions.InventoryView, request.RunId, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var run = loaded.Value.Run;
        var page = run.Counts
            .OrderBy(count => count.CountedAt)
            .ThenBy(count => count.LegacyId ?? int.MaxValue)
            .ThenBy(count => count.Id)
            .Skip(InventorySupport.Skip(request.Page, request.PageSize))
            .Take(request.PageSize)
            .ToList();

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var itemsById = await InventorySupport
            .ItemsAsync(items, page.Where(count => count.ItemId is not null).Select(count => count.ItemId!.Value), cancellationToken)
            .ConfigureAwait(false);
        var removable = currentUser.HasPermission(WarehousePermissions.InventoryEdit) && !run.IsClosed && !InventorySupport.IsHistory(run);

        IReadOnlyList<InventoryCountDto> rows = page
            .Select(count => new InventoryCountDto(
                count.Id,
                count.LocationId?.Value,
                count.ItemId,
                InventorySupport.ItemName(itemsById, count.ItemId),
                count.Quantity,
                count.SerialNumber,
                count.Status,
                InventoryTexts.Status(count.Status),
                InventorySupport.PathOf(tree, count.LocationId),
                removable && count.Status == 1))
            .ToList();
        return Result.Ok(PagedResult<InventoryCountDto>.Create(rows, request.Page, request.PageSize, run.Counts.Count));
    }
}
