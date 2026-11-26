using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Quotation.Offers;

/// <summary>
/// Adapter des Ports <see cref="IOfferDepartmentDirectory"/> (Offerte → Systemverwaltung; Paket O1):
/// liest die Bereiche über <see cref="ListDepartmentOptions"/> mit gelöschten Einträgen, damit auch
/// eine alte Offerte in einem gelöschten Bereich ihren Bereich findet. Keine Fachregel.
/// </summary>
internal sealed class OfferDepartmentDirectoryAdapter(ISender sender) : IOfferDepartmentDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<OfferDepartment>> GetAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var options = await sender.Send(new ListDepartmentOptions(IncludeDeleted: true), cancellationToken);
        if (options.IsFailed)
        {
            return Result.Fail<OfferDepartment>(options.Errors);
        }

        var department = options.Value.FirstOrDefault(candidate => candidate.Id == departmentId);
        return department is null
            ? Result.Fail<OfferDepartment>(new NotFoundError("Bereich", departmentId))
            : Result.Ok(new OfferDepartment(
                department.Id,
                department.Abbreviation,
                department.Name,
                department.PriceListId,
                department.IsDeleted,
                department.Branches.Select(branch => new OfferDepartmentBranch(branch.Id, branch.Name, branch.IsDeleted)).ToList()));
    }
}
