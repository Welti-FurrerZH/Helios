using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Printing;

/// <summary>
/// Prüft die Angaben je Liste. Den Zeitraum prüft sie wie der Leser des Journals
/// (<see cref="ListRange.IsValid"/> mit <see cref="WarehouseSettings.MaxListRangeDays"/>), damit die
/// Meldung beim Feld steht.
/// </summary>
public sealed class BuildWarehouseListValidator : AbstractValidator<BuildWarehouseList>
{
    /// <summary>Meldung zu einem Zeitraum, der vor seinem Beginn endet.</summary>
    public const string RangeOrderMessage = "«Datum bis» darf nicht vor «Datum von» liegen.";

    /// <summary>Meldung zu Auftrags-Nr. ohne Schein-Nr.</summary>
    public const string TaskMissingMessage = "Bitte zur Auftrags-Nr. auch die Schein-Nr. angeben.";

    /// <summary>Mit den Vorgaben (ohne eingetragene Einstellungen).</summary>
    public BuildWarehouseListValidator()
        : this(WarehouseSettings.Default)
    {
    }

    /// <summary>Mit den Einstellungen des Lagers.</summary>
    public BuildWarehouseListValidator(WarehouseSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var maxDays = settings.MaxListRangeDays;

        RuleFor(query => query.Kind).IsInEnum().WithMessage("Diese Liste gibt es nicht.");
        RuleFor(query => query.Filter).NotNull().WithMessage("Die Angaben der Liste fehlen.");
        When(query => query.Filter is not null, () =>
        {
            When(query => UsesRange(query.Kind), () =>
            {
                RuleFor(query => query.Filter.From).NotNull().WithMessage("Bitte «Datum von» wählen.");
                RuleFor(query => query.Filter.To)
                    .NotNull().WithMessage("Bitte «Datum bis» wählen.")
                    .Must((query, to) => query.Filter.From is not { } from || to is not { } end || end >= from)
                    .WithMessage(RangeOrderMessage)
                    .Must((query, to) => query.Filter.From is not { } from || to is not { } end || end < from || ListRange.IsValid(from, end, maxDays))
                    .WithMessage($"Der Zeitraum darf höchstens {maxDays} Tage umfassen.");
            });

            When(query => query.Kind == WarehouseListKind.ItemAccount, () =>
                RuleFor(query => query.Filter.ItemId).NotNull().WithMessage("Bitte einen Artikel wählen."));

            When(query => query.Kind == WarehouseListKind.BinLabels, () =>
                RuleFor(query => query.Filter.LocationId).NotNull().WithMessage("Bitte im Baum einen Ort wählen."));

            When(query => query.Kind == WarehouseListKind.Journal, () =>
            {
                RuleFor(query => query.Filter.TaskNumber)
                    .NotNull().When(query => query.Filter.OrderNumber is not null)
                    .WithMessage(TaskMissingMessage);
                RuleFor(query => query.Filter.OrderNumber)
                    .NotNull().When(query => query.Filter.TaskNumber is not null)
                    .WithMessage("Bitte zur Schein-Nr. auch die Auftrags-Nr. angeben.");
            });

            RuleFor(query => query.Filter.OrderNumber).GreaterThan(0).When(query => query.Filter.OrderNumber is not null)
                .WithMessage("Die Auftrags-Nr. ist keine Nummer (z. B. 300-00001).");
            RuleFor(query => query.Filter.TaskNumber).GreaterThan(0).When(query => query.Filter.TaskNumber is not null)
                .WithMessage("Die Schein-Nr. ist eine Zahl ab 1.");
            RuleFor(query => query.Filter.ItemGroupId).NotEqual(Guid.Empty).When(query => query.Filter.ItemGroupId is not null);
            RuleFor(query => query.Filter.ItemId).NotEqual(Guid.Empty).When(query => query.Filter.ItemId is not null);
            RuleFor(query => query.Filter.CustomerId).NotEqual(Guid.Empty).When(query => query.Filter.CustomerId is not null);
            RuleFor(query => query.Filter.DepartmentId).NotEqual(Guid.Empty).When(query => query.Filter.DepartmentId is not null);
            RuleFor(query => query.Filter.LocationId).NotEqual(Guid.Empty).When(query => query.Filter.LocationId is not null);
        });
    }

    /// <summary>Die Liste braucht «Datum von» und «bis».</summary>
    public static bool UsesRange(WarehouseListKind kind) =>
        kind is WarehouseListKind.Journal or WarehouseListKind.ItemAccount or WarehouseListKind.RentOrders or WarehouseListKind.SalesOrders;

    /// <summary>
    /// Die Liste wertet den Bereich aus (R-L05). Das Kontoblatt ist wie im Original firmenweit (der
    /// Dialog hat keinen Bereich); ohne Administratorrecht verbirgt es nur fremde Pfade.
    /// </summary>
    public static bool UsesDepartment(WarehouseListKind kind) =>
        kind is WarehouseListKind.Journal or WarehouseListKind.RentOrders or WarehouseListKind.SalesOrders;
}

/// <summary>
/// Erzeugt die Liste: Recht <c>warehouse.stock.view</c>, Bereich nach R-L05, Daten aus Journal, Baum,
/// Beständen und den Ports, Kopf über <see cref="IWarehousePrintLayoutSource"/>. Liest nur und
/// wiederholt nichts.
/// </summary>
public sealed class BuildWarehouseListHandler(
    IWarehouseTreeReader trees,
    IStockRepository stock,
    IStockJournalReader journal,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    IWarehouseOrderGateway orders,
    IWarehouseDemandSource demand,
    IWarehousePrintLayoutSource layouts,
    IPdfRenderer renderer,
    WarehouseSettings settings,
    IDateTimeProvider clock,
    ICurrentUser currentUser,
    ILogger<BuildWarehouseListHandler> logger)
    : IQueryHandler<BuildWarehouseList, WarehouseListPdf>
{
    /// <inheritdoc />
    public async Task<Result<WarehouseListPdf>> Handle(BuildWarehouseList query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockView);
        if (access.IsFailed)
        {
            return Result.Fail<WarehouseListPdf>(access.Errors);
        }

        var filter = query.Filter ?? new WarehouseListFilter();
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        Guid? departmentId = null;
        var departmentName = string.Empty;
        if (BuildWarehouseListValidator.UsesDepartment(query.Kind))
        {
            var department = WarehouseListAccess.Department(scope, filter.DepartmentId);
            if (department.IsFailed)
            {
                return Result.Fail<WarehouseListPdf>(department.Errors);
            }

            departmentId = department.Value;
            departmentName = await WarehouseListLookups.DepartmentNameAsync(names, departmentId, cancellationToken).ConfigureAwait(false);
        }

        var sources = new WarehouseListSources(trees, stock, journal, names, items, orders, demand, settings);
        var request = new WarehouseListRequest(
            filter,
            scope,
            departmentId,
            departmentName,
            WarehouseListFormat.Stamp(clock.UtcNow, clock.SwissTimeZone),
            clock.SwissTimeZone);

        Result<WarehouseListDocument> built;
        try
        {
            built = query.Kind switch
            {
                WarehouseListKind.Journal => await JournalList.BuildAsync(sources, request, cancellationToken).ConfigureAwait(false),
                WarehouseListKind.ItemAccount => await ItemAccountList.BuildAsync(sources, request, cancellationToken).ConfigureAwait(false),
                WarehouseListKind.ItemStock => await ItemStockList.BuildAsync(sources, request, cancellationToken).ConfigureAwait(false),
                WarehouseListKind.RentOrders => await DemandList.BuildAsync(sources, request, rent: true, cancellationToken).ConfigureAwait(false),
                WarehouseListKind.SalesOrders => await DemandList.BuildAsync(sources, request, rent: false, cancellationToken).ConfigureAwait(false),
                WarehouseListKind.BinLabels => await BinLabelList.BuildAsync(sources, request, cancellationToken).ConfigureAwait(false),
                _ => Result.Fail<WarehouseListDocument>(new ValidationError(nameof(BuildWarehouseList.Kind), "Diese Liste gibt es nicht.")),
            };
        }
        catch (DomainException exception)
        {
            // Grenzen des Lesers (Zeitraum, zu viele Bewegungen nach dem Stichtag) als Regel.
            return Result.Fail<WarehouseListPdf>(WarehouseErrors.FromException(exception));
        }

        if (built.IsFailed)
        {
            return Result.Fail<WarehouseListPdf>(built.Errors);
        }

        var layoutDepartment = departmentId ?? scope.DepartmentId
            ?? await WarehouseListAccess.UserDepartmentAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var layout = await WarehouseListAccess.LayoutAsync(layouts, layoutDepartment, logger, cancellationToken).ConfigureAwait(false);
        return await WarehouseListAccess.RenderAsync(renderer, built.Value, layout, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Vorgaben des Dialogs «Drucken»: Bereich wählbar, Vorbelegung, Bestelllisten angeschlossen.</summary>
public sealed class GetWarehouseListOptionsHandler(
    IWarehouseNames names,
    IWarehouseDemandSource demand,
    WarehouseSettings settings,
    ICurrentUser currentUser)
    : IQueryHandler<GetWarehouseListOptions, WarehouseListOptionsDto>
{
    /// <inheritdoc />
    public async Task<Result<WarehouseListOptionsDto>> Handle(GetWarehouseListOptions query, CancellationToken cancellationToken)
    {
        var access = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockView);
        if (access.IsFailed)
        {
            return Result.Fail<WarehouseListOptionsDto>(access.Errors);
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var department = scope.DepartmentId
            ?? await WarehouseListAccess.UserDepartmentAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        return Result.Ok(new WarehouseListOptionsDto(
            scope.SeesAll,
            department,
            demand.IsAvailable,
            settings.MaxListRangeDays,
            WarehouseListRules.MaxLabels));
    }
}
