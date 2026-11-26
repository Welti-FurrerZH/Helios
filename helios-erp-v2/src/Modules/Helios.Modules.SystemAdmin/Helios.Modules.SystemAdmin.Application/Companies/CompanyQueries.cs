using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Companies;

/// <summary>
/// Die Firma des angemeldeten Benutzers (Altsystem: <c>usp_COMM_InitCompany</c>).
/// </summary>
/// <remarks>
/// Das Altsystem zeigte in dieser Maske alle Firmen der Datenbank. Hier ist die Firma der
/// Mandant: gezeigt und geändert wird ausschliesslich die eigene. Die Abfrage nimmt deshalb
/// keine Id entgegen.
/// </remarks>
public sealed record GetCompany : IQuery<CompanyDto>;

public sealed class GetCompanyHandler(
    ICompanyRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetCompany, CompanyDto>
{
    public async Task<Result<CompanyDto>> Handle(GetCompany query, CancellationToken cancellationToken)
    {
        var permission = CompanySupport.EnsurePermission(currentUser, CompanyPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (currentUser.TenantId is not { } companyId)
        {
            return Result.Fail<CompanyDto>(new UnauthorizedError());
        }

        var company = await repository.GetAsync(companyId, cancellationToken);
        return company is null
            ? Result.Fail<CompanyDto>(CompanySupport.CompanyNotFound(companyId.Value))
            : Result.Ok(company.ToDto());
    }
}
