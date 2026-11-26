using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Departments;
using MediatR;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Api.Integration.Order.Orders;

/// <summary>
/// Adapter des Ports <see cref="IDepartmentDirectory"/> (Auftrag → Systemverwaltung; Paket A3,
/// Entwurf Auftrag 6.1): liest die Bereiche über <see cref="ListDepartmentOptions"/> mit gelöschten
/// Einträgen, damit auch ein alter Auftrag in einem gelöschten Bereich seinen Bereich findet. Keine
/// Fachregel.
/// </summary>
/// <remarks>
/// Der Port meldet einen unbekannten Bereich als <c>null</c>. Jeder Fehler der Abfrage ist unerwartet
/// (die Befehle des Auftrags verlangen schon eine Anmeldung) und bricht mit einer Ausnahme ab, statt
/// still als «kein Bereich» zu gelten.
/// </remarks>
internal sealed class DepartmentDirectoryAdapter(ISender sender) : IDepartmentDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<DepartmentReference?> GetAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        if (departmentId == Guid.Empty)
        {
            return null;
        }

        var options = await sender.Send(new ListDepartmentOptions(IncludeDeleted: true), cancellationToken);
        if (options.IsFailed)
        {
            var codes = options.Errors.Select(error => (error as Error)?.Code ?? error.GetType().Name);
            throw new InvalidOperationException($"Die Abfrage {nameof(ListDepartmentOptions)} ist unerwartet gescheitert ({string.Join(", ", codes)}).");
        }

        var department = options.Value.FirstOrDefault(candidate => candidate.Id == departmentId);
        return department is null
            ? null
            : new DepartmentReference(department.Id, department.Number, department.Abbreviation, department.IsSchedulingDepartment);
    }
}
