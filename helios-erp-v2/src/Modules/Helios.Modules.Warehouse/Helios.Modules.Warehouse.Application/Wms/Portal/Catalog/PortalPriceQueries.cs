using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;

/// <summary>
/// Preis je Position (WR-P36; Original <c>api/Item/GetItemPrice</c>, <c>IT:819-890</c>, <c>usp_WEBAPI_ITEM_GetItemPrice</c>):
/// Adresse von und nach, Positionen mit eindeutiger Nummer, Artikel des Lagerkunden, Menge &gt; 0 und Auftragsart. Die
/// Rechenregel gehört Teil 1 (B-3). Das Original verbindet nur über die Positions-Nr.; doppelte Nummern vermischen Artikel (WF-P20).
/// </summary>
public sealed record CalculatePortalPrices(WmsPriceRequest Request) : IQuery<IReadOnlyList<WmsPriceLine>>;

/// <summary>Prüfung der Anfrage (400): Positionen vorhanden, höchstens 1'000, Nummern eindeutig, Artikel, Menge &gt; 0.</summary>
public sealed class CalculatePortalPricesValidator : AbstractValidator<CalculatePortalPrices>
{
    public CalculatePortalPricesValidator()
    {
        RuleFor(query => query.Request).NotNull().WithMessage("Die Anfrage der Preisberechnung fehlt.");
        When(query => query.Request is not null, () =>
        {
            RuleFor(query => query.Request.From).Must(Fits).WithMessage(
                $"Die Adresse «von» ist zu lang (höchstens {PortalCatalogLimits.MaxPriceTextLength} Zeichen je Feld).");
            RuleFor(query => query.Request.To).Must(Fits).WithMessage(
                $"Die Adresse «nach» ist zu lang (höchstens {PortalCatalogLimits.MaxPriceTextLength} Zeichen je Feld).");
            RuleFor(query => query.Request.Positions).NotNull().WithMessage("Die Positionen fehlen.");
            When(query => query.Request.Positions is not null, () =>
            {
                RuleFor(query => query.Request.Positions.Count)
                    .LessThanOrEqualTo(PortalCatalogLimits.MaxPricePositions)
                    .OverridePropertyName("Request.Positions")
                    .WithMessage($"Höchstens {PortalCatalogLimits.MaxPricePositions} Positionen je Berechnung.");
                RuleFor(query => query.Request.Positions)
                    .Must(positions => positions.All(position => position is not null))
                    .WithMessage("Eine Position ist leer.");
                RuleFor(query => query.Request.Positions)
                    .Must(positions => positions.Where(position => position is not null).Select(position => position.Position).Distinct().Count()
                        == positions.Count(position => position is not null))
                    .WithMessage("Jede Positions-Nummer darf nur einmal vorkommen.");
                RuleForEach(query => query.Request.Positions).ChildRules(position =>
                {
                    position.RuleFor(row => row.ItemId).NotEmpty().WithMessage("Bitte den Artikel der Position angeben.");
                    position.RuleFor(row => row.Quantity)
                        .GreaterThan(0m).WithMessage("Die Menge jeder Position muss grösser als 0 sein.")
                        .LessThanOrEqualTo(WmsValues.MaxQuantity).WithMessage("Die Menge der Position ist zu gross.");
                }).When(query => query.Request.Positions.All(position => position is not null));
            });
        });
    }

    private static bool Fits(WmsPriceAddress? address) =>
        address is null
        || new[] { address.Zip, address.City, address.Street }.All(text => (text ?? string.Empty).Length <= PortalCatalogLimits.MaxPriceTextLength);
}

/// <summary>Rechnet über <see cref="IWmsPriceCalculator"/> im Lagerkunden des Kontos; fremde Artikel lehnt Teil 1 ab (422).</summary>
public sealed class CalculatePortalPricesHandler(IPortalAccessGuard guard, IWmsPriceCalculator calculator)
    : IQueryHandler<CalculatePortalPrices, IReadOnlyList<WmsPriceLine>>
{
    public async Task<Result<IReadOnlyList<WmsPriceLine>>> Handle(CalculatePortalPrices request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.PricesCalculate);
        if (principal.IsFailed)
        {
            return principal.ToResult<IReadOnlyList<WmsPriceLine>>();
        }

        var positions = request.Request?.Positions ?? [];
        if (positions.Any(position => position is null) || positions.Select(position => position.Position).Distinct().Count() != positions.Count)
        {
            // WF-P20: doppelte Positions-Nummern würden Artikel vermischen; auch ohne vorgeschaltete Prüfung abgelehnt.
            return Result.Fail<IReadOnlyList<WmsPriceLine>>(new ValidationError("request.positions", "Jede Positions-Nummer darf nur einmal vorkommen."));
        }

        var empty = new WmsPriceAddress(string.Empty, string.Empty, string.Empty);
        var normalized = new WmsPriceRequest(request.Request?.From ?? empty, request.Request?.To ?? empty, positions);
        return await calculator.CalculateAsync(principal.Value.WmsClientId, normalized, cancellationToken).ConfigureAwait(false);
    }
}
