using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Application.OfferCalculations;

// ---------------------------------------------------------------------------
// Was die Kalkulation von der Offerte (Paket 1) und den Positionen (Paket 2) braucht. Beides
// steht hinter je einer kleinen Schnittstelle: Die Handler hängen so nur an dem, was sie wirklich
// lesen, und die Tests kommen ohne die Fabriken der anderen Pakete aus.
// ---------------------------------------------------------------------------

/// <summary>Etappe der Offerte aus Sicht der Kalkulation.</summary>
public sealed record OfferCalculationStage(OfferStageId Id, int Number, string Name);

/// <summary>Die Offerte aus Sicht der Kalkulation.</summary>
/// <param name="Id">Die Offerte.</param>
/// <param name="OfferDate">Stichtag für Kurse und MwSt.-Sätze (Register C-037).</param>
/// <param name="DepartmentId">Bereich: bestimmt die Freigabegrenze.</param>
/// <param name="Editable">Erfolg, wenn die Offerte geändert werden darf (<see cref="OfferGuard.EnsureEditable"/>).</param>
/// <param name="Stages">Die nicht gelöschten Etappen.</param>
public sealed record OfferCalculationOffer(
    OfferId Id,
    DateOnly OfferDate,
    Guid DepartmentId,
    Result Editable,
    IReadOnlyList<OfferCalculationStage> Stages);

/// <summary>Liest die Offerte für die Kalkulation.</summary>
public interface IOfferCalculationOffers
{
    /// <summary>Die Offerte; <c>null</c>, wenn es sie nicht gibt oder sie gelöscht ist.</summary>
    Task<OfferCalculationOffer?> FindAsync(OfferId id, CancellationToken ct);
}

/// <summary>Liest MwSt.-Sätze, Kurse und die Summen der Positionen für die Rechnung.</summary>
public interface IOfferCalculationSources
{
    /// <summary>Sätze aller MwSt.-Codes am Offertdatum und die Summen der Positionen je Etappe.</summary>
    Task<OfferCalculationContext> GetContextAsync(OfferId offerId, DateOnly offerDate, CancellationToken ct);

    /// <summary>Der Kurs einer Währung am Offertdatum (Entwurf 4.7: «Währung gewählt → Kurs am OfferDate»).</summary>
    Task<Result<decimal>> GetExchangeRateAsync(Guid currencyId, DateOnly offerDate, CancellationToken ct);

    /// <summary><c>true</c>, wenn die MwSt.-Sätze erreichbar sind.</summary>
    bool VatRatesAvailable { get; }
}

/// <summary>Liest die Offerte über das Repository des Kerns (Paket 1).</summary>
public sealed class OfferCalculationOffers(IOfferRepository offers) : IOfferCalculationOffers
{
    public async Task<OfferCalculationOffer?> FindAsync(OfferId id, CancellationToken ct)
    {
        var offer = await offers.GetWithStagesAsync(id, ct);
        if (offer is null)
        {
            return null;
        }

        return new OfferCalculationOffer(
            offer.Id,
            offer.OfferDate,
            offer.DepartmentId,
            OfferGuard.EnsureEditable(offer),
            offer.Stages
                .Where(stage => !stage.IsDeleted)
                .OrderBy(stage => stage.Number)
                .Select(stage => new OfferCalculationStage(stage.Id, stage.Number, stage.Name))
                .ToList());
    }
}

/// <summary>
/// Liest Sätze und Kurse über die Ports von Paket 2 (<see cref="IOfferVatRates"/>,
/// <see cref="IOfferCurrencyRates"/>) und die Summen der Positionen über
/// <see cref="IOfferPositionReader"/> (Entwurf 8.3).
/// </summary>
public sealed class OfferCalculationSources(
    IOfferVatRates vatRates,
    IOfferCurrencyRates currencyRates,
    IOfferPositionReader positions) : IOfferCalculationSources
{
    private static readonly IReadOnlyDictionary<Guid, decimal?> NoRates = new Dictionary<Guid, decimal?>();

    public bool VatRatesAvailable => vatRates.IsAvailable;

    public async Task<OfferCalculationContext> GetContextAsync(OfferId offerId, DateOnly offerDate, CancellationToken ct)
    {
        var rates = await vatRates.GetRatesOnAsync(offerDate, ct);

        // Summe der Zeilentotale T (Entwurf 4.2) je Etappe: Dienstleistung und Verkauf.
        var list = await positions.GetStageKindTotalsAsync(offerId, ct);
        var totals = list
            .GroupBy(total => total.StageId)
            .ToDictionary(
                group => OfferStageId.From(group.Key),
                group => new StagePositionTotals(
                    group.Where(total => total.Kind == PriceLineKind.Service).Sum(total => total.Total),
                    group.Where(total => total.Kind == PriceLineKind.Sales).Sum(total => total.Total)));

        return new OfferCalculationContext(rates.IsSuccess ? rates.Value : NoRates, totals);
    }

    public async Task<Result<decimal>> GetExchangeRateAsync(Guid currencyId, DateOnly offerDate, CancellationToken ct)
    {
        var rate = await currencyRates.GetRateAsync(currencyId, offerDate, ct);
        return rate.IsSuccess ? Result.Ok(rate.Value.Rate) : Result.Fail<decimal>(rate.Errors);
    }
}

/// <summary>Gemeinsame Hilfen der Befehle und Abfragen von Verkehrsträger und Kalkulation.</summary>
internal static class OfferCalculationSupport
{
    /// <summary>Name für Audit-Einträge, wenn kein Benutzer angemeldet ist.</summary>
    public const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static string ActorName(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    public static NotFoundError OfferNotFound(Guid id) => new("Offerte", id);

    public static NotFoundError CarrierNotFound(Guid id) => new("Verkehrsträger", id);

    public static NotFoundError LineNotFound(Guid id) => new("Zeile der Kalkulation", id);

    public static NotFoundError TemplateNotFound(Guid id) => new("Kalkulationsschema", id);

    public static ConflictError CarrierChanged() =>
        new("Der Verkehrsträger wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static ConflictError LineChanged() =>
        new("Die Zeile der Kalkulation wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    /// <summary>
    /// Lädt die Offerte und prüft, ob sie geändert werden darf. Ein Fehler kommt als
    /// <c>NotFoundError</c> oder als Fehler des Schreibschutzes zurück.
    /// </summary>
    public static async Task<Result<OfferCalculationOffer>> LoadEditableOfferAsync(
        IOfferCalculationOffers offers, Guid offerId, CancellationToken ct)
    {
        var offer = await offers.FindAsync(OfferId.From(offerId), ct);
        if (offer is null)
        {
            return Result.Fail<OfferCalculationOffer>(OfferNotFound(offerId));
        }

        return offer.Editable.IsFailed
            ? Result.Fail<OfferCalculationOffer>(offer.Editable.Errors)
            : Result.Ok(offer);
    }

    /// <summary>Lädt einen Verkehrsträger, der zur Offerte gehört; einer einer anderen Offerte gilt als nicht vorhanden.</summary>
    public static async Task<Result<OfferCarrier>> LoadCarrierAsync(
        IOfferCarrierRepository carriers, Guid offerId, Guid carrierId, CancellationToken ct)
    {
        var carrier = await carriers.GetByIdAsync(OfferCarrierId.From(carrierId), ct);
        return carrier is null || carrier.OfferId.Value != offerId
            ? Result.Fail<OfferCarrier>(CarrierNotFound(carrierId))
            : Result.Ok(carrier);
    }

    /// <summary>
    /// Füllt einen fehlenden Kurs: Ist eine Währung gewählt und der Kurs 0, gilt der Kurs am
    /// Offertdatum; ohne Währung gilt 1 (Vertrag RK-11).
    /// </summary>
    public static async Task<Result<OfferCalculationLineData>> CompleteRateAsync(
        IOfferCalculationSources sources, OfferCalculationLineData data, DateOnly offerDate, CancellationToken ct)
    {
        if (data.ExchangeRate > 0m)
        {
            return Result.Ok(data);
        }

        if (data.CurrencyId is not { } currencyId)
        {
            return Result.Ok(data with { ExchangeRate = 1m });
        }

        var rate = await sources.GetExchangeRateAsync(currencyId, offerDate, ct);
        if (rate.IsFailed)
        {
            return Result.Fail<OfferCalculationLineData>(rate.Errors);
        }

        var value = decimal.Round(rate.Value, OfferCalculationLimits.RateDecimals, MidpointRounding.AwayFromZero);
        return Result.Ok(data with { ExchangeRate = value > 0m ? value : 1m });
    }

    /// <summary>Rechnet den Verkehrsträger mit den Sätzen und Summen der Offerte neu.</summary>
    public static async Task RecalculateAsync(
        IOfferCalculationSources sources, OfferCarrier carrier, DateOnly offerDate, CancellationToken ct)
    {
        var context = await sources.GetContextAsync(carrier.OfferId, offerDate, ct);
        carrier.Recalculate(context);
    }
}
