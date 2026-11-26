using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Application.OfferPositions;

// Jeder Befehl dieses Pakets rechnet die Offerte neu (Entwurf 5.4) und speichert Positionen und
// Summen in einem Zug. Die Versionsmarken ändern sich erst beim Speichern nach dem Handler; der
// Aufrufer liest danach die Positionen bzw. die Summen neu (ListOfferPositions, GetOfferAmounts).

// ---------------------------------------------------------------------------
// Positionen hinzufügen (Original: Leiste «Auswahl», Dialoge selQuotationDetail1…7)
// ---------------------------------------------------------------------------

/// <summary>
/// Fügt einer Etappe je gewähltem Artikel eine Position der Art hinzu (Entwurf 5.4). Artikel,
/// die in der Etappe mit derselben Art schon stehen, werden übergangen. Preis nach Entwurf 4.1:
/// Preisliste der Offerte, sonst die des Kunden, sonst die Standardpreisliste von Bereich bzw.
/// Firma, am Offertdatum; ohne Preis 0.
/// </summary>
/// <param name="OfferId">Die Offerte.</param>
/// <param name="StageId">Die Etappe.</param>
/// <param name="Kind">Art des Unterreiters; bei «Miete» erhalten Artikel mit «Lagermiete» die Art 31.</param>
/// <param name="ItemIds">Die gewählten Artikel, höchstens 200.</param>
public sealed record AddOfferPositions(Guid OfferId, Guid StageId, PriceLineKind Kind, IReadOnlyList<Guid> ItemIds)
    : ICommand<OfferPositionsAdded>;

/// <summary>Ergebnis von <see cref="AddOfferPositions"/>.</summary>
/// <param name="PositionIds">Die neuen Positionen in der Reihenfolge der Artikel.</param>
/// <param name="SkippedItemIds">Artikel, die in der Etappe mit dieser Art schon standen.</param>
/// <param name="ItemIdsWithoutPrice">Artikel, für die die Preisfindung keinen Preis kennt (Preis 0).</param>
public sealed record OfferPositionsAdded(
    IReadOnlyList<Guid> PositionIds,
    IReadOnlyList<Guid> SkippedItemIds,
    IReadOnlyList<Guid> ItemIdsWithoutPrice);

public sealed class AddOfferPositionsValidator : AbstractValidator<AddOfferPositions>
{
    public AddOfferPositionsValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.StageId).NotEmpty();
        RuleFor(command => command.Kind).IsInEnum();
        RuleFor(command => command.ItemIds)
            .NotEmpty().WithMessage(OfferPositionRules.ItemsRequiredMessage)
            .Must(ids => ids is null || ids.Count <= OfferPositionRules.MaxItemsPerCall).WithMessage(OfferPositionRules.TooManyItemsMessage);
        RuleForEach(command => command.ItemIds).NotEmpty();
    }
}

public sealed class AddOfferPositionsHandler(
    IOfferRepository offers,
    IOfferPositionRepository positions,
    IOfferItemCatalog catalog,
    IOfferPriceSource prices,
    OfferRecalculator recalculator,
    ICurrentUser currentUser)
    : ICommandHandler<AddOfferPositions, OfferPositionsAdded>
{
    public async Task<Result<OfferPositionsAdded>> Handle(AddOfferPositions command, CancellationToken cancellationToken)
    {
        var permission = OfferPositionSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (!OfferPositionRules.AddableKinds.Contains(command.Kind))
        {
            return Result.Fail<OfferPositionsAdded>(OfferPositionSupport.Rule(
                OfferPositionRules.KindNotAddable, "Positionen dieser Art lassen sich nicht hinzufügen."));
        }

        var loaded = await OfferPositionSupport.LoadEditableAsync(offers, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<OfferPositionsAdded>(loaded.Errors);
        }

        var offer = loaded.Value;
        var stage = offer.FindStage(OfferStageId.From(command.StageId));
        if (stage is null)
        {
            return Result.Fail<OfferPositionsAdded>(OfferPositionSupport.StageNotFound(command.StageId));
        }

        // (a) Lesen: Artikel, Preislisten und Preise, bevor sich etwas ändert (Vertrag S-1).
        var wanted = command.ItemIds.Distinct().ToList();
        var found = await catalog.GetItemsAsync(wanted, offer.Language, cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail<OfferPositionsAdded>(found.Errors);
        }

        var itemsById = found.Value.GroupBy(item => item.ItemId).ToDictionary(group => group.Key, group => group.First());
        var groupTypeNumber = PriceLineKinds.ToGroupTypeNumber(command.Kind);
        foreach (var itemId in wanted)
        {
            if (!itemsById.TryGetValue(itemId, out var item))
            {
                return Result.Fail<OfferPositionsAdded>(new NotFoundError("Artikel", itemId));
            }

            var itemError = CheckItem(item, groupTypeNumber);
            if (itemError is not null)
            {
                return Result.Fail<OfferPositionsAdded>(itemError);
            }
        }

        var existing = await positions.ListByOfferAsync(offer.Id, cancellationToken);
        var present = existing
            .Where(position => position.StageId == stage.Id.Value)
            .Select(position => (position.ItemId, position.Kind))
            .ToHashSet();

        var toAdd = new List<(OfferCatalogItem Item, PriceLineKind Kind)>();
        var skipped = new List<Guid>();
        foreach (var itemId in wanted)
        {
            var item = itemsById[itemId];
            var kind = PriceLineKinds.FromItemGroup(item.GroupTypeNumber, item.IsWarehouseRent);
            if (!present.Add((item.ItemId, kind)))
            {
                skipped.Add(itemId);
                continue;
            }

            toAdd.Add((item, kind));
        }

        var quotes = new Dictionary<Guid, OfferPriceQuote>();
        if (toAdd.Count > 0)
        {
            var priceLists = await PriceListsAsync(offer, cancellationToken);
            if (priceLists.IsFailed)
            {
                return Result.Fail<OfferPositionsAdded>(priceLists.Errors);
            }

            foreach (var (item, _) in toAdd)
            {
                var quote = await prices.FindPriceAsync(
                    new OfferPriceRequest(item.ItemId, offer.OfferDate, OfferPositionDefaults.Quantity, priceLists.Value.List, priceLists.Value.Fallback),
                    cancellationToken);
                if (quote.IsFailed)
                {
                    return Result.Fail<OfferPositionsAdded>(quote.Errors);
                }

                quotes[item.ItemId] = quote.Value;
            }
        }

        // (c) Eigene Änderungen.
        try
        {
            var terms = OfferPricingMapping.Terms(offer);
            var sortOrder = existing.Where(position => position.StageId == stage.Id.Value).Select(position => position.SortOrder).DefaultIfEmpty(0).Max();
            var added = new List<OfferPosition>();
            var withoutPrice = new List<Guid>();
            foreach (var (item, kind) in toAdd)
            {
                var quote = quotes[item.ItemId];
                if (!quote.HasPrice)
                {
                    withoutPrice.Add(item.ItemId);
                }

                var unitPrice = quote.HasPrice ? MoneyRounding.Round2(quote.UnitPrice) : 0m;
                var position = OfferPosition.Create(
                    OfferPositionId.New(),
                    offer.Id.Value,
                    stage.Id.Value,
                    kind,
                    ++sortOrder,
                    new OfferPositionItem(item.ItemId, item.Number, item.Name, item.UnitNumber, item.IsDiscountAllowed, item.IsFlatPrice, item.VatCodeDomesticId),
                    new OfferPositionValues(
                        OfferPositionDefaults.Quantity,
                        OfferPositionDefaults.Period(kind, stage.TimeFrom, stage.TimeTo),
                        unitPrice,
                        OfferPricingMapping.ForeignUnitPrice(unitPrice, terms),
                        0m));
                await positions.AddAsync(position, cancellationToken);
                added.Add(position);
            }

            if (added.Count > 0)
            {
                await recalculator.RecalculateAsync(offer, [.. existing, .. added], cancellationToken);
            }

            return Result.Ok(new OfferPositionsAdded(
                added.Select(position => position.Id.Value).ToList(),
                skipped,
                withoutPrice));
        }
        catch (DomainException exception)
        {
            return Result.Fail<OfferPositionsAdded>(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>Nur aktive Artikel der gewählten Art, keine Hilfsartikel (Entwurf 4.1; <c>usp_ITEM_GetItemList.sql:164-168</c>).</summary>
    private static BusinessRuleError? CheckItem(OfferCatalogItem item, int groupTypeNumber)
    {
        if (item.GroupTypeNumber != groupTypeNumber)
        {
            return OfferPositionSupport.Rule(
                OfferPositionRules.ItemKindMismatch,
                $"Der Artikel {item.Number} gehört nicht zu dieser Art.");
        }

        if (!item.IsActive)
        {
            return OfferPositionSupport.Rule(OfferPositionRules.ItemInactive, $"Der Artikel {item.Number} ist nicht aktiv.");
        }

        return item.IsHelperItem
            ? OfferPositionSupport.Rule(OfferPositionRules.HelperItem, $"Der Artikel {item.Number} ist ein Hilfsartikel und lässt sich nicht wählen.")
            : null;
    }

    /// <summary>
    /// Preisliste der Offerte, sonst die des Kunden (<c>usp_ITEM_GetItemList.sql:51-58</c>);
    /// dazu die Standardpreisliste von Bereich bzw. Firma (<c>udf_ITEM_GetItemPrice.sql:37</c>).
    /// Ein nicht mehr vorhandener Kunde hat keine Preisliste.
    /// </summary>
    private async Task<Result<(OfferPriceListRef List, OfferPriceListRef Fallback)>> PriceListsAsync(Offer offer, CancellationToken cancellationToken)
    {
        var list = new OfferPriceListRef(offer.PriceListId, null);
        if (!list.IsSet && offer.CustomerId is { } customerId)
        {
            var customer = await prices.GetCustomerPriceListAsync(customerId, cancellationToken);
            if (customer.IsSuccess)
            {
                list = customer.Value;
            }
            else if (!customer.HasError<NotFoundError>())
            {
                return Result.Fail<(OfferPriceListRef, OfferPriceListRef)>(customer.Errors);
            }
        }

        var fallback = await prices.GetFallbackPriceListAsync(offer.DepartmentId, cancellationToken);
        return fallback.IsFailed
            ? Result.Fail<(OfferPriceListRef, OfferPriceListRef)>(fallback.Errors)
            : Result.Ok((list, fallback.Value));
    }
}

// ---------------------------------------------------------------------------
// Position ändern (Zellen Menge, Stunden/Periode, Preis, Preis FW, Rabatt)
// ---------------------------------------------------------------------------

/// <summary>Eingaben einer Position beim Ändern.</summary>
/// <param name="Quantity">Menge.</param>
/// <param name="Period">Stunden bzw. Periode.</param>
/// <param name="UnitPrice">Preis in Hauswährung.</param>
/// <param name="UnitPriceForeign">
/// Preis in Fremdwährung, nur wenn der Benutzer ihn eingegeben hat: Dann gilt
/// <c>p = R2(pf × Kurs)</c> (Entwurf 4.5). Sonst leer: Der Preis in Fremdwährung folgt dem Preis.
/// </param>
/// <param name="DiscountPercent">Rabatt der Zeile; wirkt nur bei Gesamtrabatt 0 und rabattberechtigten Positionen (Entwurf 4.2).</param>
public sealed record OfferPositionInput(decimal Quantity, decimal Period, decimal UnitPrice, decimal? UnitPriceForeign, decimal DiscountPercent);

/// <summary>Ändert eine Position und rechnet die Offerte neu.</summary>
public sealed record UpdateOfferPosition(Guid OfferId, Guid PositionId, uint ExpectedVersion, OfferPositionInput Data) : ICommand;

public sealed class OfferPositionInputValidator : AbstractValidator<OfferPositionInput>
{
    public OfferPositionInputValidator()
    {
        RuleFor(input => input.Quantity)
            .Must(value => OfferPosition.HasValidDecimals(value) && Math.Abs(value) <= OfferPosition.QuantityMax)
            .WithMessage(OfferPositionRules.NumberMessage);
        RuleFor(input => input.Period)
            .Must(value => OfferPosition.HasValidDecimals(value) && Math.Abs(value) <= OfferPosition.QuantityMax)
            .WithMessage(OfferPositionRules.NumberMessage);
        RuleFor(input => input.UnitPrice)
            .Must(value => OfferPosition.HasValidDecimals(value) && Math.Abs(value) <= OfferPosition.UnitPriceMax)
            .WithMessage(OfferPositionRules.NumberMessage);
        RuleFor(input => input.UnitPriceForeign)
            .Must(value => value is not { } price || (OfferPosition.HasValidDecimals(price) && Math.Abs(price) <= OfferPosition.UnitPriceMax))
            .WithMessage(OfferPositionRules.NumberMessage);
        RuleFor(input => input.DiscountPercent)
            .InclusiveBetween(0m, 100m).WithMessage(OfferPositionRules.DiscountMessage)
            .Must(OfferPosition.HasValidDecimals).WithMessage(OfferPositionRules.DiscountMessage);
    }
}

public sealed class UpdateOfferPositionValidator : AbstractValidator<UpdateOfferPosition>
{
    public UpdateOfferPositionValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.PositionId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OfferPositionInputValidator());
    }
}

public sealed class UpdateOfferPositionHandler(
    IOfferRepository offers,
    IOfferPositionRepository positions,
    OfferRecalculator recalculator,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateOfferPosition>
{
    public async Task<Result> Handle(UpdateOfferPosition command, CancellationToken cancellationToken)
    {
        var permission = OfferPositionSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OfferPositionSupport.LoadEditableAsync(offers, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var offer = loaded.Value;
        var found = await OfferPositionSupport.LoadPositionAsync(positions, offer, command.PositionId, command.ExpectedVersion, cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail(found.Errors);
        }

        var position = found.Value;
        try
        {
            position.Change(Values(position, command.Data, OfferPricingMapping.Terms(offer)));
            var current = await positions.ListByOfferAsync(offer.Id, cancellationToken);
            await recalculator.RecalculateAsync(offer, WithPosition(current, position), cancellationToken);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>
    /// Preise nach Entwurf 4.5: Ein eingegebener Preis in Fremdwährung bestimmt den Preis
    /// (<c>p = R2(pf × k)</c>); ein geänderter Preis bestimmt den Preis in Fremdwährung
    /// (<c>pf = R2(p / k)</c>); bleibt der Preis, wie er war, bleibt auch der Preis in Fremdwährung.
    /// </summary>
    private static OfferPositionValues Values(OfferPosition position, OfferPositionInput input, OfferPricingTerms terms)
    {
        if (terms.HasForeignCurrency && input.UnitPriceForeign is { } foreign)
        {
            return new OfferPositionValues(input.Quantity, input.Period, OfferPricingMapping.HomeUnitPrice(foreign, terms), foreign, input.DiscountPercent);
        }

        var unitPriceForeign = input.UnitPrice == position.UnitPrice && terms.HasForeignCurrency
            ? position.UnitPriceForeign
            : OfferPricingMapping.ForeignUnitPrice(input.UnitPrice, terms);
        return new OfferPositionValues(input.Quantity, input.Period, input.UnitPrice, unitPriceForeign, input.DiscountPercent);
    }

    private static List<OfferPosition> WithPosition(IReadOnlyList<OfferPosition> current, OfferPosition position) =>
        current.Any(entry => ReferenceEquals(entry, position))
            ? [.. current]
            : [.. current.Where(entry => entry.Id != position.Id), position];
}

// ---------------------------------------------------------------------------
// Position löschen (sofort; Original: Löschen der Zeile speichert die ganze Offerte)
// ---------------------------------------------------------------------------

/// <summary>Löscht eine Position (bleibt als Historie erhalten) und rechnet die Offerte neu.</summary>
public sealed record RemoveOfferPosition(Guid OfferId, Guid PositionId, uint ExpectedVersion) : ICommand;

public sealed class RemoveOfferPositionValidator : AbstractValidator<RemoveOfferPosition>
{
    public RemoveOfferPositionValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.PositionId).NotEmpty();
    }
}

public sealed class RemoveOfferPositionHandler(
    IOfferRepository offers,
    IOfferPositionRepository positions,
    OfferRecalculator recalculator,
    ICurrentUser currentUser)
    : ICommandHandler<RemoveOfferPosition>
{
    public async Task<Result> Handle(RemoveOfferPosition command, CancellationToken cancellationToken)
    {
        // Eine Position zu löschen ist eine Änderung der Offerte (Original: Unterliste der Maske).
        var permission = OfferPositionSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OfferPositionSupport.LoadEditableAsync(offers, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var offer = loaded.Value;
        var found = await OfferPositionSupport.LoadPositionAsync(positions, offer, command.PositionId, command.ExpectedVersion, cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail(found.Errors);
        }

        var position = found.Value;
        try
        {
            var remaining = (await positions.ListByOfferAsync(offer.Id, cancellationToken)).Where(entry => entry.Id != position.Id).ToList();
            positions.Remove(position);
            await recalculator.RecalculateAsync(offer, remaining, cancellationToken);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Rabatt für alle Zeilen einer Art setzen (Leiste «Rabatt (%)» mit «berechnen», QM:1207-1225)
// ---------------------------------------------------------------------------

/// <summary>
/// Setzt den Rabatt aller Positionen eines Unterreiters der Etappe («Miete» samt Lagermiete) und
/// rechnet neu. Nicht für Gebühren; bei einem Gesamtrabatt ≠ 0 ohne Wirkung, weil dann der
/// Gesamtrabatt gilt (Entwurf 4.2). Gibt die Anzahl der betroffenen Positionen zurück.
/// </summary>
public sealed record SetOfferPositionsDiscount(Guid OfferId, Guid StageId, PriceLineKind Kind, decimal Percent) : ICommand<int>;

public sealed class SetOfferPositionsDiscountValidator : AbstractValidator<SetOfferPositionsDiscount>
{
    public SetOfferPositionsDiscountValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.StageId).NotEmpty();
        RuleFor(command => command.Kind).IsInEnum();
        RuleFor(command => command.Percent)
            .InclusiveBetween(0m, 100m).WithMessage(OfferPositionRules.DiscountMessage)
            .Must(OfferPosition.HasValidDecimals).WithMessage(OfferPositionRules.DiscountMessage);
    }
}

public sealed class SetOfferPositionsDiscountHandler(
    IOfferRepository offers,
    IOfferPositionRepository positions,
    OfferRecalculator recalculator,
    ICurrentUser currentUser)
    : ICommandHandler<SetOfferPositionsDiscount, int>
{
    public async Task<Result<int>> Handle(SetOfferPositionsDiscount command, CancellationToken cancellationToken)
    {
        var permission = OfferPositionSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (command.Kind == PriceLineKind.Fee)
        {
            // Gebühren haben keine Rabattspalte (CTX:1797-1803); das Original übergeht das Raster 4 (QM:1212).
            return Result.Fail<int>(OfferPositionSupport.Rule(OfferPositionRules.FeeWithoutDiscount, "Für Gebühren gibt es keinen Rabatt der Zeile."));
        }

        var loaded = await OfferPositionSupport.LoadEditableAsync(offers, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<int>(loaded.Errors);
        }

        var offer = loaded.Value;
        if (offer.FindStage(OfferStageId.From(command.StageId)) is null)
        {
            return Result.Fail<int>(OfferPositionSupport.StageNotFound(command.StageId));
        }

        try
        {
            var kinds = OfferPositionRules.KindsOfTab(command.Kind);
            var current = await positions.ListByOfferAsync(offer.Id, cancellationToken);
            var affected = current.Where(position => position.StageId == command.StageId && kinds.Contains(position.Kind)).ToList();
            foreach (var position in affected)
            {
                position.ChangeDiscountPercent(command.Percent);
            }

            await recalculator.RecalculateAsync(offer, current, cancellationToken);
            return Result.Ok(affected.Count);
        }
        catch (DomainException exception)
        {
            return Result.Fail<int>(BusinessRuleError.FromException(exception));
        }
    }
}
