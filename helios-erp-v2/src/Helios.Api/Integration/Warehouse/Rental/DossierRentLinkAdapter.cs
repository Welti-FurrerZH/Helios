using FluentResults;
using Helios.Modules.Warehouse.Application.Rental.Common;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Rental;

/// <summary>
/// Umsetzung von <see cref="IDossierRentLink"/>: fragt das Mietkonto nur über sein Angebot
/// <see cref="GetDossierRentFacts"/> (Gesamtplan 3.4; nur Anmeldung, ohne Route). Eine Fachregel enthält
/// sie nicht; Fehler gehen unverändert an den Adapter des Dossiers.
/// </summary>
internal sealed class DossierRentLinkAdapter(ISender sender) : IDossierRentLink
{
    /// <inheritdoc />
    public async Task<Result<DossierRentLinkFacts>> GetFactsAsync(Guid dossierId, CancellationToken cancellationToken)
    {
        var facts = await sender.Send(new GetDossierRentFacts(dossierId), cancellationToken);
        return facts.IsFailed
            ? Result.Fail<DossierRentLinkFacts>(facts.Errors)
            : Result.Ok(new DossierRentLinkFacts(facts.Value.HasOpenRentItems, facts.Value.OpenLineCount));
    }
}
