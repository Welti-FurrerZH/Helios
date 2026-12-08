using Helios.Api.Integration.Order.Tasks;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Order.PaperLists;

/// <summary>
/// Adapter des Ports <see cref="IPaperListUsers"/> (Auftrag → Systemverwaltung; Entwurf Materialschein
/// L-12, 6.2): der Bereich eines Benutzers über <see cref="GetUserOption"/>. Eine Fachregel enthält er
/// nicht.
/// </summary>
/// <remarks>
/// «Kein Bereich» ist kein Fehler: Systembenutzer und unbekannte Benutzer liefern <c>null</c>. Jeder
/// andere Fehler (etwa eine fehlende Anmeldung) ist unerwartet und bricht mit einer Ausnahme ab, statt
/// still als «ohne Bereich» zu gelten (dann fiele der feste Bereich nach L-12 weg).
/// </remarks>
internal sealed class PaperListUsersAdapter(ISender sender) : IPaperListUsers
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Guid?> GetDepartmentIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return null;
        }

        var user = await sender.Send(new GetUserOption(userId), cancellationToken);
        if (user.IsSuccess)
        {
            return user.Value.DepartmentId is { } departmentId && departmentId != Guid.Empty ? departmentId : null;
        }

        return user.HasError<NotFoundError>()
            ? null
            : throw OrderTaskIntegrationFailure.Of(nameof(GetUserOption), user);
    }
}
