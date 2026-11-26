using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Project.Core;

/// <summary>
/// Adapter des Ports <see cref="IDossierUserReader"/> (Dossier → Systemverwaltung, Benutzer;
/// Geschäftskern-Vertrag M-4, Vorarbeit VA-1): fragt die Systemverwaltung nur über MediatR ab und
/// übersetzt deren Auswahlzeilen. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Ein unbekannter Benutzer ist <c>null</c> bzw. fehlt in der Liste (Vertrag K-4); jeder andere
/// Fehler der Abfrage ist unerwartet und bricht mit einer Ausnahme ab.
/// </remarks>
internal sealed class DossierUserReaderAdapter(ISender sender) : IDossierUserReader
{
    public bool IsAvailable => true;

    public async Task<DossierUserInfo?> FindAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return null;
        }

        var result = await sender.Send(new GetUserOption(userId), cancellationToken);
        if (result.IsSuccess)
        {
            return ToInfo(result.Value);
        }

        if (result.HasError<NotFoundError>())
        {
            return null;
        }

        throw IntegrationFailure.Of(nameof(GetUserOption), result);
    }

    public async Task<IReadOnlyList<DossierUserInfo>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var wanted = userIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        // Ein Aufruf je 200 Ids (Vertrag K-2, K-6).
        var found = new List<DossierUserInfo>(wanted.Count);
        foreach (var chunk in wanted.Chunk(ListUserOptionsByIds.MaxIds))
        {
            var result = await sender.Send(new ListUserOptionsByIds(chunk), cancellationToken);
            if (result.IsFailed)
            {
                throw IntegrationFailure.Of(nameof(ListUserOptionsByIds), result);
            }

            found.AddRange(result.Value.Select(ToInfo));
        }

        return found;
    }

    private static DossierUserInfo ToInfo(UserOptionDto user) =>
        new(
            user.Id,
            user.DisplayName,
            user.DepartmentId,
            user.IsFieldStaff,
            user.IsMiddleman,
            user.CanLockCustomers,
            user.CanTransferOrders,
            user.IsLocked)
        {
            IsDeleted = user.IsDeleted,
            IsCompanyMember = user.IsCompanyMember,
        };
}
