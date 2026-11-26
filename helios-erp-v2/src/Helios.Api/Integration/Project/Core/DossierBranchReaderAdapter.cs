using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Departments;
using MediatR;

namespace Helios.Api.Integration.Project.Core;

/// <summary>
/// Adapter des Ports <see cref="IDossierBranchReader"/> (Dossier → Systemverwaltung, Sparten;
/// Geschäftskern-Vertrag M-4): fragt die Systemverwaltung nur über MediatR ab und übersetzt deren
/// Auswahl. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Gefragt wird <see cref="ListDepartmentOptions"/> mit gelöschten Einträgen, nicht
/// <c>GetDepartment</c>: Nur so meldet der Port eine gelöschte Sparte oder einen gelöschten Bereich
/// als solche (<see cref="DossierBranchInfo.IsDeleted"/>), statt sie wie «unbekannt» zu behandeln.
/// Die Bereiche einer Firma sind wenige; ein Aufruf liefert alle.
/// </remarks>
internal sealed class DossierBranchReaderAdapter(ISender sender) : IDossierBranchReader
{
    public bool IsAvailable => true;

    public async Task<DossierBranchInfo?> FindAsync(Guid departmentId, Guid branchId, CancellationToken cancellationToken)
    {
        if (departmentId == Guid.Empty || branchId == Guid.Empty)
        {
            return null;
        }

        var result = await sender.Send(new ListDepartmentOptions(IncludeDeleted: true), cancellationToken);
        if (result.IsFailed)
        {
            throw IntegrationFailure.Of(nameof(ListDepartmentOptions), result);
        }

        var department = result.Value.FirstOrDefault(candidate => candidate.Id == departmentId);
        var branch = department?.Branches.FirstOrDefault(candidate => candidate.Id == branchId);
        return department is null || branch is null
            ? null
            : new DossierBranchInfo(department.Id, branch.Id, branch.Number, department.IsDeleted || branch.IsDeleted);
    }
}
