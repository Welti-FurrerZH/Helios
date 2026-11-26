using FluentResults;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Application.OfferPositions;

/// <summary>Regelnamen und Meldungen des Pakets «Positionen, Preise, Summen», die Validatoren, Handler und Tests teilen.</summary>
public static class OfferPositionRules
{
    public const string KindNotAddable = "quotation.offer_position.kind_not_addable";
    public const string ItemKindMismatch = "quotation.offer_position.item_kind_mismatch";
    public const string ItemInactive = "quotation.offer_position.item_inactive";
    public const string HelperItem = "quotation.offer_position.helper_item";
    public const string FeeWithoutDiscount = "quotation.offer_position.fee_without_discount";
    public const string NoForeignCurrency = "quotation.offer_pricing.no_foreign_currency";
    public const string NoExchangeRate = "quotation.offer_pricing.no_exchange_rate";

    /// <summary>Höchstens so viele Artikel lassen sich in einem Zug einfügen (Vertrag K-6).</summary>
    public const int MaxItemsPerCall = 200;

    public const string ItemsRequiredMessage = "Bitte mindestens einen Artikel wählen.";
    public const string TooManyItemsMessage = "Höchstens 200 Artikel lassen sich in einem Zug einfügen.";
    public const string NumberMessage = "Bitte eine Zahl mit höchstens zwei Nachkommastellen eingeben.";
    public const string DiscountMessage = "Der Rabatt muss zwischen 0 und 100 % liegen und darf höchstens zwei Nachkommastellen haben.";

    /// <summary>
    /// Arten, deren Artikel sich einfügen lassen (die sechs Unterreiter des Originals,
    /// <c>CTX:1757-1840</c>). Lagermiete entsteht aus Miete; «Übrige» gibt es nur aus Altdaten.
    /// </summary>
    public static IReadOnlyList<PriceLineKind> AddableKinds { get; } =
    [
        PriceLineKind.Service,
        PriceLineKind.Sales,
        PriceLineKind.Rent,
        PriceLineKind.WarehouseRent,
        PriceLineKind.Fee,
        PriceLineKind.FlatNational,
        PriceLineKind.FlatInternational,
    ];

    /// <summary>
    /// Die Arten eines Unterreiters: «Miete» umfasst Miete und Lagermiete (Raster
    /// <c>dgrQuotationDetail3</c> des Originals zeigt alle Artikel der Art 3).
    /// </summary>
    public static IReadOnlyList<PriceLineKind> KindsOfTab(PriceLineKind kind) => kind switch
    {
        PriceLineKind.Rent => [PriceLineKind.Rent, PriceLineKind.WarehouseRent],
        _ => [kind],
    };
}

internal static class OfferPositionSupport
{
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static NotFoundError OfferNotFound(Guid id) => new("Offerte", id);

    public static NotFoundError StageNotFound(Guid id) => new("Etappe der Offerte", id);

    public static NotFoundError PositionNotFound(Guid id) => new("Position der Offerte", id);

    public static ConflictError PositionChangedByAnotherUser() =>
        new("Die Position wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static ConflictError OfferChangedByAnotherUser() =>
        new("Die Offerte wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    /// <summary>
    /// Lädt die Offerte mit ihren Etappen und prüft, dass sie sich ändern lässt
    /// (<see cref="OfferGuard.EnsureEditable"/>).
    /// </summary>
    public static async Task<Result<Offer>> LoadEditableAsync(IOfferRepository offers, Guid offerId, CancellationToken cancellationToken)
    {
        var offer = await offers.GetWithStagesAsync(OfferId.From(offerId), cancellationToken);
        if (offer is null)
        {
            return Result.Fail<Offer>(OfferNotFound(offerId));
        }

        var editable = OfferGuard.EnsureEditable(offer);
        return editable.IsFailed ? Result.Fail<Offer>(editable.Errors) : Result.Ok(offer);
    }

    /// <summary>Lädt eine Position und prüft, dass sie zur Offerte gehört und dem gelesenen Stand entspricht.</summary>
    public static async Task<Result<OfferPosition>> LoadPositionAsync(
        IOfferPositionRepository positions,
        Offer offer,
        Guid positionId,
        uint expectedVersion,
        CancellationToken cancellationToken)
    {
        var position = await positions.GetByIdAsync(OfferPositionId.From(positionId), cancellationToken);
        if (position is null || position.OfferId != offer.Id.Value)
        {
            return Result.Fail<OfferPosition>(PositionNotFound(positionId));
        }

        return position.Version == expectedVersion
            ? Result.Ok(position)
            : Result.Fail<OfferPosition>(PositionChangedByAnotherUser());
    }
}
