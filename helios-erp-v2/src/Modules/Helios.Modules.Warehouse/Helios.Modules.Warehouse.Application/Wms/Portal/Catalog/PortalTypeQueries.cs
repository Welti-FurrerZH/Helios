using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;

/// <summary>
/// Typen einer freigegebenen Gruppe (WR-P29; Original <c>api/Type/GetType</c>, <c>TY:22-99</c>,
/// <c>usp_WEBAPI_COMM_GetTypeMaster</c>): nur Gruppen aus <see cref="PortalSettings.TypeGroups"/>, bei einer Werteliste nur
/// diese Werte; Texte in der Sprache des Kontos, ersatzweise Deutsch. Eine andere Gruppe ergibt 404 (das Original lieferte
/// ohne Gruppe alle 411 Typen).
/// </summary>
public sealed record ListPortalTypes(int Group) : IQuery<IReadOnlyList<PortalTypeValue>>;

/// <summary>Die Gruppe ist eine positive Nummer.</summary>
public sealed class ListPortalTypesValidator : AbstractValidator<ListPortalTypes>
{
    public ListPortalTypesValidator()
    {
        RuleFor(query => query.Group).GreaterThan(0).WithMessage("Bitte eine Typgruppe angeben.");
    }
}

/// <summary>Liest die Typen über <see cref="IPortalTypeDirectory"/> (ohne Modul Stammdaten: leere Liste).</summary>
public sealed class ListPortalTypesHandler(IPortalAccessGuard guard, IPortalTypeDirectory types, PortalSettings settings)
    : IQueryHandler<ListPortalTypes, IReadOnlyList<PortalTypeValue>>
{
    public async Task<Result<IReadOnlyList<PortalTypeValue>>> Handle(ListPortalTypes request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.TypesRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<IReadOnlyList<PortalTypeValue>>();
        }

        var groups = settings.TypeGroupsOrDefault();
        if (!PortalTypeGroups.IsGroupAllowed(groups, request.Group))
        {
            return Result.Fail<IReadOnlyList<PortalTypeValue>>(PortalErrors.From(PortalResult.Fail(
                PortalResultCodes.NotFound, "WR-P29", $"Die Typgruppe {request.Group} ist im Portal nicht freigegeben.")));
        }

        if (!types.IsAvailable)
        {
            return Result.Ok<IReadOnlyList<PortalTypeValue>>([]);
        }

        var values = await types.ListAsync(request.Group, PortalLanguage.Of(principal.Value.Language), cancellationToken).ConfigureAwait(false);
        return Result.Ok<IReadOnlyList<PortalTypeValue>>([.. values
            .Where(value => PortalTypeGroups.IsAllowed(groups, request.Group, value.Number))
            .OrderBy(value => value.Number)]);
    }
}
