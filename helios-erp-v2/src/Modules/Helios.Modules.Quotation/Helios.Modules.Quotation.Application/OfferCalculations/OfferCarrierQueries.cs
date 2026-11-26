using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Application.OfferCalculations;

/// <summary>
/// Die Verkehrsträger einer Offerte mit ihrer Kalkulation, frisch gerechnet (Zeilen aus den
/// Positionen folgen bei jedem Laden den Positionen, Entwurf 4.7 Schritt 1a); dazu die Etappen
/// für die Zuordnung und die Freigabegrenze des angemeldeten Benutzers. Gespeichert wird nichts.
/// </summary>
public sealed record ListOfferCarriers(Guid OfferId) : IQuery<OfferCarrierListDto>;

public sealed class ListOfferCarriersHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    IOfferCalculationSources sources,
    IOfferApprovalLimits approvalLimits,
    ICurrentUser currentUser)
    : IQueryHandler<ListOfferCarriers, OfferCarrierListDto>
{
    public async Task<Result<OfferCarrierListDto>> Handle(ListOfferCarriers query, CancellationToken cancellationToken)
    {
        var permission = OfferCalculationSupport.EnsurePermission(currentUser, OfferPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await offers.FindAsync(OfferId.From(query.OfferId), cancellationToken);
        if (offer is null)
        {
            return Result.Fail<OfferCarrierListDto>(OfferCalculationSupport.OfferNotFound(query.OfferId));
        }

        var context = await sources.GetContextAsync(offer.Id, offer.OfferDate, cancellationToken);
        var list = await carriers.ListByOfferForReadingAsync(offer.Id, cancellationToken);
        foreach (var carrier in list)
        {
            carrier.Recalculate(context);
        }

        decimal? limit = null;
        if (approvalLimits.IsAvailable && currentUser.Id is { IsEmpty: false } userId)
        {
            var found = await approvalLimits.GetLimitAsync(userId.Value, offer.DepartmentId, cancellationToken);
            limit = found.IsSuccess ? found.Value : null;
        }

        return Result.Ok(new OfferCarrierListDto(
            offer.Id.Value,
            offer.OfferDate,
            offer.Editable.IsSuccess,
            list.Select(carrier => carrier.ToDto()).ToList(),
            offer.Stages.Select(stage => new OfferCalculationStageDto(stage.Id.Value, stage.Number, stage.Name)).ToList(),
            approvalLimits.IsAvailable,
            limit,
            context.PositionTotalsByStage is not null,
            OfferCarrierWarnings.For(list, context, sources.VatRatesAvailable)));
    }
}

/// <summary>Ein Verkehrsträger mit seiner Kalkulation, frisch gerechnet; gespeichert wird nichts.</summary>
public sealed record GetOfferCarrier(Guid OfferId, Guid CarrierId) : IQuery<OfferCarrierDto>;

public sealed class GetOfferCarrierHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    IOfferCalculationSources sources,
    ICurrentUser currentUser)
    : IQueryHandler<GetOfferCarrier, OfferCarrierDto>
{
    public async Task<Result<OfferCarrierDto>> Handle(GetOfferCarrier query, CancellationToken cancellationToken)
    {
        var permission = OfferCalculationSupport.EnsurePermission(currentUser, OfferPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await offers.FindAsync(OfferId.From(query.OfferId), cancellationToken);
        if (offer is null)
        {
            return Result.Fail<OfferCarrierDto>(OfferCalculationSupport.OfferNotFound(query.OfferId));
        }

        var list = await carriers.ListByOfferForReadingAsync(offer.Id, cancellationToken);
        var carrier = list.FirstOrDefault(entry => entry.Id.Value == query.CarrierId);
        if (carrier is null)
        {
            return Result.Fail<OfferCarrierDto>(OfferCalculationSupport.CarrierNotFound(query.CarrierId));
        }

        carrier.Recalculate(await sources.GetContextAsync(offer.Id, offer.OfferDate, cancellationToken));
        return Result.Ok(carrier.ToDto());
    }
}

/// <summary>Die Verkehrsträger einer Offerte für Druck (Paket 4) und Übergabe (Paket 7).</summary>
public interface IOfferCarrierReader
{
    /// <summary>
    /// Die nicht gelöschten Verkehrsträger nach Sortierung, mit ihren Zeilen. Zeilen, die ihren
    /// Betrag aus den Positionen holen, sind frisch gerechnet; gespeichert wird nichts. Ohne Offerte
    /// eine leere Liste. Prüft keine Rechte: Das tut der aufrufende Befehl oder die Abfrage.
    /// </summary>
    Task<IReadOnlyList<OfferCarrierDto>> ListAsync(OfferId id, CancellationToken ct);
}

public sealed class OfferCarrierReader(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    IOfferCalculationSources sources) : IOfferCarrierReader
{
    public async Task<IReadOnlyList<OfferCarrierDto>> ListAsync(OfferId id, CancellationToken ct)
    {
        var offer = await offers.FindAsync(id, ct);
        if (offer is null)
        {
            return [];
        }

        var list = await carriers.ListByOfferForReadingAsync(id, ct);
        if (list.Count == 0)
        {
            return [];
        }

        var context = await sources.GetContextAsync(id, offer.OfferDate, ct);
        foreach (var carrier in list)
        {
            carrier.Recalculate(context);
        }

        return list.Select(carrier => carrier.ToDto()).ToList();
    }
}

/// <summary>Hinweise zur Rechnung, ohne Inhalte der Offerte ausser den Beschreibungen der Zeilen.</summary>
internal static class OfferCarrierWarnings
{
    public static IReadOnlyList<string> For(IReadOnlyList<OfferCarrier> carriers, OfferCalculationContext context, bool vatRatesAvailable)
    {
        var warnings = new List<string>();
        var lines = carriers.SelectMany(carrier => carrier.Lines).Where(line => line.Kind == CalculationLineKind.Cost).ToList();

        if (!vatRatesAvailable && lines.Any(line => line.VatCodeId is not null))
        {
            warnings.Add("Die MwSt.-Sätze sind nicht erreichbar; die Zeilen werden ohne MwSt. gerechnet.");
        }
        else
        {
            var withoutRate = lines
                .Where(line => line.VatCodeId is { } code
                    && (!context.VatRatePercentByCode.TryGetValue(code, out var rate) || rate is null))
                .Select(line => line.Description.Length > 0 ? $"«{line.Description}»" : "(ohne Beschreibung)")
                .Distinct()
                .ToList();
            if (withoutRate.Count > 0)
            {
                warnings.Add($"Für den MwSt.-Code dieser Zeilen gilt am Offertdatum kein Satz; sie tragen keine MwSt.: {string.Join(", ", withoutRate)}.");
            }
        }

        if (context.PositionTotalsByStage is null && lines.Any(line => line.CostSource != CalculationCostSource.Manual))
        {
            warnings.Add("Die Summen der Positionen sind nicht erreichbar; Zeilen aus «Dienstleistung» und «Verkauf» zeigen den zuletzt gespeicherten Betrag.");
        }

        return warnings;
    }
}
