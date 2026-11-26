using FluentResults;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Address.Application.Salutations;

// Abfragen der Maske «Anrede». Andere Masken und Module lesen Anreden über die Abfragen in
// SalutationOptionQueries.cs; diese hier verlangen das Recht auf die Maske.

/// <summary>
/// Alle Anreden des Mandanten, sortiert nach der deutschen Anrede
/// (Altsystem: <c>usp_ADDR_GetAddrSalutation</c>).
/// </summary>
public sealed record ListSalutations : IQuery<IReadOnlyList<SalutationDto>>;

public sealed class ListSalutationsHandler(
    ISalutationRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListSalutations, IReadOnlyList<SalutationDto>>
{
    public async Task<Result<IReadOnlyList<SalutationDto>>> Handle(ListSalutations query, CancellationToken cancellationToken)
    {
        var permission = SalutationSupport.EnsurePermission(currentUser, SalutationPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var salutations = await repository.ListAsync(cancellationToken);

        IReadOnlyList<SalutationDto> result = salutations
            .OrderBy(salutation => salutation.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(salutation => salutation.CreatedAt)
            .Select(salutation => salutation.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Anrede mit ihren Übersetzungen.</summary>
public sealed record GetSalutation(Guid Id) : IQuery<SalutationDto>;

public sealed class GetSalutationHandler(
    ISalutationRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetSalutation, SalutationDto>
{
    public async Task<Result<SalutationDto>> Handle(GetSalutation query, CancellationToken cancellationToken)
    {
        var permission = SalutationSupport.EnsurePermission(currentUser, SalutationPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var salutation = await repository.GetByIdAsync(SalutationId.From(query.Id), cancellationToken);
        return salutation is null
            ? Result.Fail<SalutationDto>(SalutationSupport.SalutationNotFound(query.Id))
            : Result.Ok(salutation.ToDto());
    }
}
