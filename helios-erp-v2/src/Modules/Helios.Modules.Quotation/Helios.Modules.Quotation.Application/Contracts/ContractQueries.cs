using FluentResults;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Application.Contracts;

/// <summary>
/// Alle Verträge der Firma mit ihren Textblöcken, sortiert nach Sortierung und Name
/// (Altsystem: <c>usp_COMM_InitContract</c>; dort ohne festgelegte Reihenfolge).
/// </summary>
public sealed record ListContracts : IQuery<IReadOnlyList<ContractDto>>;

public sealed class ListContractsHandler(
    IContractRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListContracts, IReadOnlyList<ContractDto>>
{
    public async Task<Result<IReadOnlyList<ContractDto>>> Handle(ListContracts query, CancellationToken cancellationToken)
    {
        var permission = ContractSupport.EnsurePermission(currentUser, ContractPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var contracts = await repository.ListAsync(cancellationToken);

        IReadOnlyList<ContractDto> result = contracts
            .InListOrder()
            .Select(contract => contract.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ein Vertrag mit seinen Textblöcken.</summary>
public sealed record GetContract(Guid Id) : IQuery<ContractDto>;

public sealed class GetContractHandler(
    IContractRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetContract, ContractDto>
{
    public async Task<Result<ContractDto>> Handle(GetContract query, CancellationToken cancellationToken)
    {
        var permission = ContractSupport.EnsurePermission(currentUser, ContractPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var contract = await repository.GetByIdAsync(ContractId.From(query.Id), cancellationToken);
        return contract is null
            ? Result.Fail<ContractDto>(ContractSupport.ContractNotFound(query.Id))
            : Result.Ok(contract.ToDto());
    }
}

/// <summary>
/// Die Verträge für die Auswahllisten anderer Masken (z. B. «Vorlage»: «Vertrag Gruppe» und
/// «Vertrag»), mit dem Titel und dem reinen Text (Deutsch, ohne Formatierung) ihrer Textblöcke.
/// Den formatierten Vertragstext liefern nur die Abfragen der Maske «Vertrag».
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Vertrag». Seit die
/// Auswahlliste den reinen Text trägt, kann ihn damit jeder angemeldete Benutzer lesen (wie schon
/// bisher die Mailtexte über deren Auswahlliste).
/// </remarks>
/// <param name="DepartmentId">
/// Ohne Angabe alle Verträge der Firma (so liest sie das Altsystem seit dem 30.11.2021). Mit
/// Angabe die Verträge dieses Bereichs und jene ohne Bereich.
/// </param>
public sealed record ListContractOptions(Guid? DepartmentId = null) : IQuery<IReadOnlyList<ContractOption>>;

public sealed class ListContractOptionsHandler(
    IContractRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListContractOptions, IReadOnlyList<ContractOption>>
{
    public async Task<Result<IReadOnlyList<ContractOption>>> Handle(ListContractOptions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<ContractOption>>(new UnauthorizedError());
        }

        var contracts = await repository.ListAsync(cancellationToken);

        IReadOnlyList<ContractOption> result = contracts
            .Where(contract => query.DepartmentId is null
                || contract.DepartmentId is null
                || contract.DepartmentId == query.DepartmentId)
            .InListOrder()
            .Select(contract => contract.ToOption())
            .ToList();

        return Result.Ok(result);
    }
}

internal static class ContractOrdering
{
    /// <summary>Reihenfolge der Liste: Sortierung, dann Name, dann Id (damit sie eindeutig ist).</summary>
    public static IEnumerable<Contract> InListOrder(this IEnumerable<Contract> contracts) =>
        contracts
            .OrderBy(contract => contract.SortOrder)
            .ThenBy(contract => contract.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(contract => contract.Id.Value);
}
