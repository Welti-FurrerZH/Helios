using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.PaperLists;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.PaperLists;

/// <summary>
/// Liste der Maske «Materialschein bearbeiten» (Entwurf Materialschein L-01 bis L-06, L-11). Ansicht
/// Bereitstellen: die Etappen im Status 15 der Aufträge, deren Sachbearbeiter der angemeldete
/// Benutzer ist; Ansicht Standort: alle Etappen des gewählten Dispositionsbereichs (Pflicht,
/// berichtigt F-Ms-07). Beide nur mit Material (MS-01, berichtigt F-Ms-13), im Zeitraum von höchstens
/// 31 Tagen (das Datum ist Pflicht, berichtigt F-Ms-10), sortiert nach Datum, Auftrag, Etappe.
/// </summary>
/// <param name="Mode">Die Ansicht.</param>
/// <param name="SchedulingDepartmentId">Dispositionsbereich der Etappe; in der Ansicht Standort Pflicht.</param>
/// <param name="DateFrom">«Datum (Von)», Pflicht.</param>
/// <param name="DateTo">«bis»; leer = derselbe Tag.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite, höchstens 100.</param>
public sealed record ListMaterialSlipTasks(
    MaterialSlipMode Mode,
    Guid? SchedulingDepartmentId,
    DateOnly DateFrom,
    DateOnly? DateTo,
    int Page = 1,
    int PageSize = PaperListLimits.PageSize)
    : IQuery<PagedResult<MaterialSlipTaskDto>>;

/// <summary>Eine Zeile der Maske «Materialschein bearbeiten».</summary>
/// <param name="TaskId">Id der Etappe.</param>
/// <param name="OrderId">Id des Auftrags.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="TaskNumber">Nummer der Etappe («Arbeitsschrittnr.»).</param>
/// <param name="TaskName">Beschreibung.</param>
/// <param name="CustomerId">Debitor des Auftrags.</param>
/// <param name="DateFrom">«Datum (Von)».</param>
/// <param name="DepotTimeFrom">Zeit.</param>
/// <param name="Status">Status der Etappe.</param>
/// <param name="IsReady">Kästchen «Status»: bereitgestellt (Status ab 20, L-04).</param>
/// <param name="LocationId">Standort des Bereichs.</param>
public sealed record MaterialSlipTaskDto(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    string TaskName,
    Guid? CustomerId,
    DateOnly DateFrom,
    TimeOnly? DepotTimeFrom,
    int Status,
    bool IsReady,
    Guid? LocationId);

public sealed class ListMaterialSlipTasksValidator : AbstractValidator<ListMaterialSlipTasks>
{
    public ListMaterialSlipTasksValidator()
    {
        RuleFor(query => query.Mode).IsInEnum().WithMessage(PaperListSupport.ModeInvalid);
        RuleFor(query => query.DateFrom).NotEqual(default(DateOnly)).WithMessage(PaperListSupport.DateRequired);
        RuleFor(query => query.DateTo)
            .Must((query, dateTo) => dateTo is not { } to || to >= query.DateFrom)
            .WithMessage(PaperListSupport.DateToBeforeFrom);
        RuleFor(query => query.DateTo)
            .Must((query, dateTo) => dateTo is not { } to || to.DayNumber - query.DateFrom.DayNumber < PaperListLimits.MaxRangeDays)
            .When(query => query.DateTo is { } to && to >= query.DateFrom)
            .WithMessage(PaperListSupport.RangeTooLong);
        RuleFor(query => query.SchedulingDepartmentId)
            .Must(departmentId => PaperListSupport.Id(departmentId) is not null)
            .When(query => query.Mode == MaterialSlipMode.Location)
            .WithMessage(PaperListSupport.DepartmentRequired);
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1).WithMessage(PaperListSupport.PageInvalid);
        RuleFor(query => query.PageSize).InclusiveBetween(1, PaperListLimits.PageSize).WithMessage(PaperListSupport.PageSizeInvalid);
    }
}

public sealed class ListMaterialSlipTasksHandler(IOrderPaperListReader reader, ICurrentUser currentUser)
    : IQueryHandler<ListMaterialSlipTasks, PagedResult<MaterialSlipTaskDto>>
{
    public async Task<Result<PagedResult<MaterialSlipTaskDto>>> Handle(ListMaterialSlipTasks query, CancellationToken cancellationToken)
    {
        var permission = PaperListSupport.EnsurePermission(currentUser, PaperListPermissions.MaterialSlipsView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var byLocation = query.Mode == MaterialSlipMode.Location;
        Guid? responsibleUserId = null;
        if (byLocation)
        {
            // R-02: Die Ansicht Standort zeigt alle Etappen eines Bereichs und verlangt beide Änderungsrechte.
            var location = PaperListSupport.EnsureLocationView(currentUser);
            if (location.IsFailed)
            {
                return location;
            }
        }
        else
        {
            // L-02: nur die eigenen Aufträge.
            if (currentUser.Id is not { } userId)
            {
                return Result.Fail<PagedResult<MaterialSlipTaskDto>>(new UnauthorizedError());
            }

            responsibleUserId = userId.Value;
        }

        var criteria = new MaterialSlipTaskCriteria(
            byLocation,
            PaperListSupport.Id(query.SchedulingDepartmentId),
            responsibleUserId,
            query.DateFrom,
            query.DateTo ?? query.DateFrom);
        var skip = (int)Math.Min((long)(query.Page - 1) * query.PageSize, int.MaxValue);
        var page = await reader
            .ListMaterialSlipTasksAsync(criteria, skip, query.PageSize, cancellationToken)
            .ConfigureAwait(false);

        var items = page.Items
            .Select(row => new MaterialSlipTaskDto(
                row.TaskId,
                row.OrderId,
                row.OrderNumber,
                row.TaskNumber,
                row.TaskName,
                row.CustomerId,
                row.DateFrom,
                row.DepotTimeFrom,
                row.TaskStatus,
                row.TaskStatus >= OrderStatusRules.Ready,
                row.LocationId))
            .ToList();
        return Result.Ok(PagedResult<MaterialSlipTaskDto>.Create(items, query.Page, query.PageSize, page.TotalCount));
    }
}
