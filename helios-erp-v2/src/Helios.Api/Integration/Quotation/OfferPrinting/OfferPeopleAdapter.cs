using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Users;
using MediatR;

namespace Helios.Api.Integration.Quotation.OfferPrinting;

/// <summary>
/// Adapter des Ports <see cref="IOfferPeople"/> (Offerte → Systemverwaltung; Geschäftskern-Vertrag
/// M-4) über <see cref="ListUserContactsByIds"/>, je 200 Ids ein Aufruf (K-6).
/// </summary>
/// <remarks>
/// Name, Funktion, Telefon, E-Mail und Kürzel der Benutzer sind für jeden angemeldeten Benutzer
/// lesbar (Reg. C-051, entschieden 25.11.2026); Druck und Mail setzen sie damit ein.
/// </remarks>
internal sealed class OfferPeopleAdapter(ISender sender) : IOfferPeople
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<OfferPersonEntry>>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var wanted = userIds.Where(id => id != Guid.Empty).Distinct().ToList();
        var result = new List<OfferPersonEntry>(wanted.Count);
        foreach (var chunk in wanted.Chunk(ListUserContactsByIds.MaxIds))
        {
            var users = await sender.Send(new ListUserContactsByIds(chunk), cancellationToken);
            if (users.IsFailed)
            {
                return Result.Fail<IReadOnlyList<OfferPersonEntry>>(users.Errors);
            }

            result.AddRange(users.Value.Select(user => new OfferPersonEntry(
                user.Id,
                user.DisplayName,
                user.FirstName,
                user.LastName,
                user.JobFunction,
                user.Phone,
                user.Email,
                HasContactDetails: true)
            {
                Initials = user.Initials,
            }));
        }

        return Result.Ok<IReadOnlyList<OfferPersonEntry>>(result);
    }
}
