using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Users;
using MediatR;

namespace Helios.Api.Integration.Quotation.Offers;

/// <summary>
/// Adapter des Ports <see cref="IOfferUserContext"/> (Offerte → Systemverwaltung; Paket O1): Bereich
/// eines Benutzers über <see cref="GetUserOption"/>, alte Benutzernummer über
/// <see cref="ListUserOptions"/>. Scheitert die Abfrage, gilt «unbekannt» (<c>null</c>), wie bei der
/// Ersatz-Umsetzung. Keine Fachregel.
/// </summary>
internal sealed class OfferUserContextAdapter(ISender sender) : IOfferUserContext
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Guid?> GetDepartmentIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        var option = await sender.Send(new GetUserOption(userId), cancellationToken);
        return option.IsSuccess ? option.Value.DepartmentId : null;
    }

    /// <inheritdoc />
    public async Task<Guid?> FindUserIdByLegacyIdAsync(int legacyId, CancellationToken cancellationToken)
    {
        // Ein Aufruf liefert alle nicht gesperrten Benutzer der Firma; gesperrte taugen nicht als Vorgabe.
        var options = await sender.Send(new ListUserOptions(), cancellationToken);
        return options.IsSuccess
            ? options.Value.FirstOrDefault(option => option.LegacyId == legacyId)?.Id
            : null;
    }
}
