using FluentResults;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Application.CalculationTemplates;

/// <summary>
/// Alle Kalkulationsschemas der Firma mit ihren Zeilen, sortiert nach Bezeichnung
/// (Altsystem: <c>usp_COMM_InitCalculation</c>; dort ohne festgelegte Reihenfolge).
/// </summary>
public sealed record ListCalculationTemplates : IQuery<IReadOnlyList<CalculationTemplateDto>>;

public sealed class ListCalculationTemplatesHandler(
    ICalculationTemplateRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListCalculationTemplates, IReadOnlyList<CalculationTemplateDto>>
{
    public async Task<Result<IReadOnlyList<CalculationTemplateDto>>> Handle(
        ListCalculationTemplates query,
        CancellationToken cancellationToken)
    {
        var permission = CalculationTemplateSupport.EnsurePermission(currentUser, CalculationTemplatePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var templates = await repository.ListAsync(cancellationToken);

        IReadOnlyList<CalculationTemplateDto> result = templates
            .InListOrder()
            .Select(template => template.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ein Kalkulationsschema mit seinen Zeilen.</summary>
public sealed record GetCalculationTemplate(Guid Id) : IQuery<CalculationTemplateDto>;

public sealed class GetCalculationTemplateHandler(
    ICalculationTemplateRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetCalculationTemplate, CalculationTemplateDto>
{
    public async Task<Result<CalculationTemplateDto>> Handle(GetCalculationTemplate query, CancellationToken cancellationToken)
    {
        var permission = CalculationTemplateSupport.EnsurePermission(currentUser, CalculationTemplatePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var template = await repository.GetByIdAsync(CalculationTemplateId.From(query.Id), cancellationToken);
        return template is null
            ? Result.Fail<CalculationTemplateDto>(CalculationTemplateSupport.TemplateNotFound(query.Id))
            : Result.Ok(template.ToDto());
    }
}

/// <summary>
/// Die Kalkulationsschemas für die Auswahlliste der Offerte («Kalkulationsschema» je
/// Verkehrsträger), ohne die Zeilen.
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske
/// «Kalkulationsschema».
/// </remarks>
/// <param name="CarrierTypeNumber">
/// Ohne Angabe alle Schemas der Firma. Mit Angabe die Schemas dieses Verkehrsträgers und jene
/// für alle Verkehrsträger (Nummer 0), wie die Offerte des Altsystems sie filtert.
/// </param>
public sealed record ListCalculationTemplateOptions(int? CarrierTypeNumber = null)
    : IQuery<IReadOnlyList<CalculationTemplateOption>>;

public sealed class ListCalculationTemplateOptionsHandler(
    ICalculationTemplateRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListCalculationTemplateOptions, IReadOnlyList<CalculationTemplateOption>>
{
    public async Task<Result<IReadOnlyList<CalculationTemplateOption>>> Handle(
        ListCalculationTemplateOptions query,
        CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<CalculationTemplateOption>>(new UnauthorizedError());
        }

        var templates = await repository.ListAsync(cancellationToken);

        IReadOnlyList<CalculationTemplateOption> result = templates
            .Where(template => query.CarrierTypeNumber is not { } number || template.AppliesTo(number))
            .InListOrder()
            .Select(template => template.ToOption())
            .ToList();

        return Result.Ok(result);
    }
}

internal static class CalculationTemplateOrdering
{
    /// <summary>Reihenfolge der Liste: Bezeichnung, dann Verkehrsträger, dann Id (damit sie eindeutig ist).</summary>
    public static IEnumerable<CalculationTemplate> InListOrder(this IEnumerable<CalculationTemplate> templates) =>
        templates
            .OrderBy(template => template.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(template => template.CarrierTypeNumber)
            .ThenBy(template => template.Id.Value);
}
