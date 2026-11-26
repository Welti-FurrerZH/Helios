using FluentResults;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Application.Functions;

/// <summary>
/// Alle Funktionen des Mandanten, auch die nicht aktiven, sortiert nach Art und Sortierung
/// (Altsystem: <c>usp_EMPL_GetEmpVehFunction</c>).
/// </summary>
public sealed record ListResourceFunctions : IQuery<IReadOnlyList<ResourceFunctionDto>>;

public sealed class ListResourceFunctionsHandler(
    IResourceFunctionRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListResourceFunctions, IReadOnlyList<ResourceFunctionDto>>
{
    public async Task<Result<IReadOnlyList<ResourceFunctionDto>>> Handle(ListResourceFunctions query, CancellationToken cancellationToken)
    {
        var permission = ResourceFunctionSupport.EnsurePermission(currentUser, ResourceFunctionPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var functions = await repository.ListAsync(cancellationToken);

        IReadOnlyList<ResourceFunctionDto> result = functions
            .InDisplayOrder()
            .Select(function => function.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Funktion.</summary>
public sealed record GetResourceFunction(Guid Id) : IQuery<ResourceFunctionDto>;

public sealed class GetResourceFunctionHandler(
    IResourceFunctionRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetResourceFunction, ResourceFunctionDto>
{
    public async Task<Result<ResourceFunctionDto>> Handle(GetResourceFunction query, CancellationToken cancellationToken)
    {
        var permission = ResourceFunctionSupport.EnsurePermission(currentUser, ResourceFunctionPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var function = await repository.GetByIdAsync(ResourceFunctionId.From(query.Id), cancellationToken);
        return function is null
            ? Result.Fail<ResourceFunctionDto>(ResourceFunctionSupport.FunctionNotFound(query.Id))
            : Result.Ok(function.ToDto());
    }
}

/// <summary>
/// Auswahlliste der Funktionen für andere Masken (Mitarbeiter, Fahrzeug, Artikel, Auftrag,
/// Einsatzplanung). Verlangt nur eine Anmeldung, kein Recht auf die Maske «Funktion».
/// </summary>
/// <param name="Kind">
/// Nur Funktionen dieser Art (<see cref="ResourceFunctionKinds"/>): 1 Funktion, 2 Fähigkeit,
/// 3 Beurteilung, 4 Fahrzeugtyp. Ohne Angabe alle Arten.
/// </param>
/// <param name="Target">Nur Funktionen für Mitarbeiter (Arten 1 bis 3) oder für Fahrzeuge (Art 4). Ohne Angabe beide.</param>
/// <param name="IncludeInactive">
/// Auch nicht aktive Funktionen liefern, um eine bestehende Zuordnung zu beschriften. Für neue
/// Zuordnungen werden nur aktive angeboten (Altsystem: <c>IsActive = 1</c> in
/// <c>usp_EMPL_GetFunctionAvailable</c> und <c>usp_VEHI_GetFunctionAvailable</c>).
/// </param>
public sealed record ListResourceFunctionOptions(
    int? Kind = null,
    ResourceFunctionTarget? Target = null,
    bool IncludeInactive = false) : IQuery<IReadOnlyList<ResourceFunctionOptionDto>>;

public sealed class ListResourceFunctionOptionsHandler(
    IResourceFunctionRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListResourceFunctionOptions, IReadOnlyList<ResourceFunctionOptionDto>>
{
    public async Task<Result<IReadOnlyList<ResourceFunctionOptionDto>>> Handle(ListResourceFunctionOptions query, CancellationToken cancellationToken)
    {
        var signedIn = ResourceFunctionSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var functions = await repository.ListAsync(cancellationToken);

        IReadOnlyList<ResourceFunctionOptionDto> result = functions
            .Where(function => query.IncludeInactive || function.IsActive)
            .Where(function => query.Kind is null || function.Kind == query.Kind)
            .Where(function => query.Target switch
            {
                ResourceFunctionTarget.Employee => !function.IsForVehicles,
                ResourceFunctionTarget.Vehicle => function.IsForVehicles,
                _ => true,
            })
            .InDisplayOrder()
            .Select(function => function.ToOption())
            .ToList();

        return Result.Ok(result);
    }
}
