using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Application.OfferCalculations;

// Kalkulation je Verkehrsträger (Reiter «International Kalkulation», Offerte-Entwurf 4.7). Jeder
// Befehl rechnet den ganzen Verkehrsträger neu und speichert ihn; die Zeile trägt ihre eigene
// Versionsmarke. Ein genehmigter oder nicht aktiver Verkehrsträger lehnt jede Änderung ab.

/// <summary>Prüft die Eingaben einer Kalkulationszeile, soweit es ohne Datenbank geht.</summary>
public sealed class OfferCalculationLineDataValidator : AbstractValidator<OfferCalculationLineData>
{
    public const string QuantityMessage = "Bitte eine Zahl mit höchstens zwei Nachkommastellen eingeben.";

    public const string PriceMessage = "Bitte eine Zahl mit höchstens vier Nachkommastellen eingeben.";

    public const string RateMessage = "Der Kurs ist nicht negativ und hat höchstens vier Nachkommastellen.";

    public OfferCalculationLineDataValidator()
    {
        RuleFor(data => data.Description).MaximumLength(OfferCalculationLine.DescriptionMaxLength);
        RuleFor(data => data.CalcCode).MaximumLength(OfferCalculationLine.CalcCodeMaxLength);
        RuleFor(data => data.ExchangeRate).Must(OfferCalculationLimits.IsRate).WithMessage(RateMessage);
        RuleFor(data => data.Quantity).Must(OfferCalculationLimits.IsQuantity).WithMessage(QuantityMessage);
        RuleFor(data => data.ActualQuantity).Must(OfferCalculationLimits.IsQuantity).WithMessage(QuantityMessage);
        RuleFor(data => data.PriceForeign).Must(OfferCalculationLimits.IsPrice).WithMessage(PriceMessage);
        RuleFor(data => data.Price).Must(OfferCalculationLimits.IsPrice).WithMessage(PriceMessage);
        RuleFor(data => data.SalesPrice).Must(OfferCalculationLimits.IsPrice).WithMessage(PriceMessage);
        RuleFor(data => data.AmountForeign).Must(OfferCalculationLimits.IsAmount).WithMessage(QuantityMessage);
        RuleFor(data => data.Amount).Must(OfferCalculationLimits.IsAmount).WithMessage(QuantityMessage);
        RuleFor(data => data.ActualAmount).Must(OfferCalculationLimits.IsAmount).WithMessage(QuantityMessage);
        RuleFor(data => data.MarginPercent).Must(OfferCalculationLimits.IsPercentInput).WithMessage(QuantityMessage);
    }
}

// ---------------------------------------------------------------------------
// Kalkulation aus einem Schema anlegen («Hinzufügen», CTX:797-829)
// ---------------------------------------------------------------------------

/// <summary>
/// Legt die Zeilen aus einem Kalkulationsschema an (<see cref="QuotationCalculationPlan.FromTemplate"/>);
/// nur für einen Verkehrsträger ohne Zeilen, und nur mit einem Schema, das für seinen Verkehrsträger gilt.
/// </summary>
public sealed record CreateOfferCalculation(Guid OfferId, Guid CarrierId, Guid TemplateId) : ICommand;

public sealed class CreateOfferCalculationValidator : AbstractValidator<CreateOfferCalculation>
{
    public CreateOfferCalculationValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.CarrierId).NotEmpty();
        RuleFor(command => command.TemplateId).NotEmpty().WithMessage("Bitte ein Kalkulationsschema wählen.");
    }
}

public sealed class CreateOfferCalculationHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    ICalculationTemplateRepository templates,
    IOfferCalculationSources sources,
    ICurrentUser currentUser)
    : ICommandHandler<CreateOfferCalculation>
{
    public async Task<Result> Handle(CreateOfferCalculation command, CancellationToken cancellationToken)
    {
        var loaded = await OfferCalculationCommandSupport.LoadAsync(offers, carriers, currentUser, command.OfferId, command.CarrierId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var (offer, carrier) = loaded.Value;
        var template = await templates.GetByIdAsync(CalculationTemplateId.From(command.TemplateId), cancellationToken);
        if (template is null)
        {
            return Result.Fail(OfferCalculationSupport.TemplateNotFound(command.TemplateId));
        }

        if (!template.AppliesTo(carrier.CarrierTypeNumber))
        {
            return Result.Fail(OfferCalculationSupport.Rule(
                "quotation.offer_calculation.template_not_applicable",
                "Das Kalkulationsschema gilt nicht für den Verkehrsträger dieser Zeile."));
        }

        return await OfferCalculationCommandSupport.ChangeAsync(sources, carriers, offer, carrier, cancellationToken, () =>
            carrier.AddCalculation(QuotationCalculationPlan.FromTemplate(template)));
    }
}

// ---------------------------------------------------------------------------
// «neue Zeile» (CTX:220-234)
// ---------------------------------------------------------------------------

/// <summary>Hängt eine Kostenzeile von Hand an; ohne Angaben eine leere, nicht inkludierte Zeile.</summary>
public sealed record AddOfferCalculationLine(Guid OfferId, Guid CarrierId, OfferCalculationLineData? Data = null) : ICommand<Guid>;

public sealed class AddOfferCalculationLineValidator : AbstractValidator<AddOfferCalculationLine>
{
    public AddOfferCalculationLineValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.CarrierId).NotEmpty();
        When(command => command.Data is not null, () =>
            RuleFor(command => command.Data!).SetValidator(new OfferCalculationLineDataValidator()));
    }
}

public sealed class AddOfferCalculationLineHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    IOfferCalculationSources sources,
    ICurrentUser currentUser)
    : ICommandHandler<AddOfferCalculationLine, Guid>
{
    public async Task<Result<Guid>> Handle(AddOfferCalculationLine command, CancellationToken cancellationToken)
    {
        var loaded = await OfferCalculationCommandSupport.LoadAsync(offers, carriers, currentUser, command.OfferId, command.CarrierId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        var (offer, carrier) = loaded.Value;
        var data = await OfferCalculationSupport.CompleteRateAsync(
            sources, command.Data ?? OfferCalculationLineData.Empty, offer.OfferDate, cancellationToken);
        if (data.IsFailed)
        {
            return Result.Fail<Guid>(data.Errors);
        }

        OfferCalculationLine? added = null;
        var changed = await OfferCalculationCommandSupport.ChangeAsync(sources, carriers, offer, carrier, cancellationToken, () =>
            added = carrier.AddLine(data.Value));
        return changed.IsFailed ? Result.Fail<Guid>(changed.Errors) : Result.Ok(added!.Id.Value);
    }
}

// ---------------------------------------------------------------------------
// Zeile ändern (jede Zelle für sich, sofort gespeichert)
// ---------------------------------------------------------------------------

/// <summary>
/// Ändert die Eingaben einer Zeile. Ist eine Währung gewählt und der Kurs 0, wird der Kurs am
/// Offertdatum gelesen (Entwurf 4.7). An «Profit» und «Total» gilt nur die Beschreibung.
/// </summary>
public sealed record UpdateOfferCalculationLine(
    Guid OfferId,
    Guid CarrierId,
    Guid LineId,
    uint ExpectedVersion,
    OfferCalculationLineData Data) : ICommand;

public sealed class UpdateOfferCalculationLineValidator : AbstractValidator<UpdateOfferCalculationLine>
{
    public UpdateOfferCalculationLineValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.CarrierId).NotEmpty();
        RuleFor(command => command.LineId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OfferCalculationLineDataValidator());
    }
}

public sealed class UpdateOfferCalculationLineHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    IOfferCalculationSources sources,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateOfferCalculationLine>
{
    public async Task<Result> Handle(UpdateOfferCalculationLine command, CancellationToken cancellationToken)
    {
        var loaded = await OfferCalculationCommandSupport.LoadAsync(offers, carriers, currentUser, command.OfferId, command.CarrierId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var (offer, carrier) = loaded.Value;
        var line = OfferCalculationCommandSupport.FindLine(carrier, command.LineId, command.ExpectedVersion);
        if (line.IsFailed)
        {
            return Result.Fail(line.Errors);
        }

        var data = await OfferCalculationSupport.CompleteRateAsync(sources, command.Data, offer.OfferDate, cancellationToken);
        if (data.IsFailed)
        {
            return Result.Fail(data.Errors);
        }

        return await OfferCalculationCommandSupport.ChangeAsync(sources, carriers, offer, carrier, cancellationToken, () =>
            carrier.ChangeLine(line.Value.Id, data.Value));
    }
}

// ---------------------------------------------------------------------------
// Zeile löschen (sofort, CTX:2321 «UserDeletedRows → Save»)
// ---------------------------------------------------------------------------

public sealed record RemoveOfferCalculationLine(Guid OfferId, Guid CarrierId, Guid LineId, uint ExpectedVersion) : ICommand;

public sealed class RemoveOfferCalculationLineValidator : AbstractValidator<RemoveOfferCalculationLine>
{
    public RemoveOfferCalculationLineValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.CarrierId).NotEmpty();
        RuleFor(command => command.LineId).NotEmpty();
    }
}

public sealed class RemoveOfferCalculationLineHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    IOfferCalculationSources sources,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<RemoveOfferCalculationLine>
{
    public async Task<Result> Handle(RemoveOfferCalculationLine command, CancellationToken cancellationToken)
    {
        var loaded = await OfferCalculationCommandSupport.LoadAsync(offers, carriers, currentUser, command.OfferId, command.CarrierId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var (offer, carrier) = loaded.Value;
        var line = OfferCalculationCommandSupport.FindLine(carrier, command.LineId, command.ExpectedVersion);
        if (line.IsFailed)
        {
            return Result.Fail(line.Errors);
        }

        return await OfferCalculationCommandSupport.ChangeAsync(sources, carriers, offer, carrier, cancellationToken, () =>
            carrier.RemoveLine(line.Value.Id, clock.UtcNow, OfferCalculationSupport.ActorName(currentUser)));
    }
}

// ---------------------------------------------------------------------------
// Etappen einer Zeile wählen (Dialog «Etappen», CM:408-449)
// ---------------------------------------------------------------------------

/// <summary>Setzt die Etappen, deren Positionen «Dienstleistung» bzw. «Verkauf» den Betrag der Zeile füllen.</summary>
public sealed record SetOfferCalculationLineStages(
    Guid OfferId,
    Guid CarrierId,
    Guid LineId,
    uint ExpectedVersion,
    IReadOnlyList<Guid> StageIds) : ICommand;

public sealed class SetOfferCalculationLineStagesValidator : AbstractValidator<SetOfferCalculationLineStages>
{
    public SetOfferCalculationLineStagesValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.CarrierId).NotEmpty();
        RuleFor(command => command.LineId).NotEmpty();
        RuleFor(command => command.StageIds).NotNull();
    }
}

public sealed class SetOfferCalculationLineStagesHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    IOfferCalculationSources sources,
    ICurrentUser currentUser)
    : ICommandHandler<SetOfferCalculationLineStages>
{
    public async Task<Result> Handle(SetOfferCalculationLineStages command, CancellationToken cancellationToken)
    {
        var loaded = await OfferCalculationCommandSupport.LoadAsync(offers, carriers, currentUser, command.OfferId, command.CarrierId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var (offer, carrier) = loaded.Value;
        var line = OfferCalculationCommandSupport.FindLine(carrier, command.LineId, command.ExpectedVersion);
        if (line.IsFailed)
        {
            return Result.Fail(line.Errors);
        }

        var known = offer.Stages.Select(stage => stage.Id.Value).ToHashSet();
        var unknown = command.StageIds.FirstOrDefault(id => !known.Contains(id));
        if (unknown != Guid.Empty || command.StageIds.Contains(Guid.Empty))
        {
            return Result.Fail(new NotFoundError("Etappe", unknown));
        }

        var stageIds = command.StageIds.Select(OfferStageId.From).ToList();
        return await OfferCalculationCommandSupport.ChangeAsync(sources, carriers, offer, carrier, cancellationToken, () =>
            carrier.SetLineStages(line.Value.Id, stageIds));
    }
}

// ---------------------------------------------------------------------------
// Handwert am Total («Marge %», «Marge CHF», «Gesamt CHF»; CM:949-1250)
// ---------------------------------------------------------------------------

/// <summary>Setzt die Gesamtmarge von Hand; der Wert 0 oder die Art «keine» hebt den Handwert auf.</summary>
public sealed record SetOfferCalculationMargin(Guid OfferId, Guid CarrierId, MarginOverrideKind Kind, decimal Value) : ICommand;

public sealed class SetOfferCalculationMarginValidator : AbstractValidator<SetOfferCalculationMargin>
{
    public SetOfferCalculationMarginValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.CarrierId).NotEmpty();
        RuleFor(command => command.Kind).IsInEnum().WithMessage("Die Art der Gesamtmarge ist ungültig.");
        RuleFor(command => command.Value)
            .Must((command, value) => command.Kind == MarginOverrideKind.Percent
                ? OfferCalculationLimits.IsPercentInput(value)
                : OfferCalculationLimits.IsAmount(value))
            .WithMessage(OfferCalculationLineDataValidator.QuantityMessage);
    }
}

public sealed class SetOfferCalculationMarginHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    IOfferCalculationSources sources,
    ICurrentUser currentUser)
    : ICommandHandler<SetOfferCalculationMargin>
{
    public async Task<Result> Handle(SetOfferCalculationMargin command, CancellationToken cancellationToken)
    {
        var loaded = await OfferCalculationCommandSupport.LoadAsync(offers, carriers, currentUser, command.OfferId, command.CarrierId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var (offer, carrier) = loaded.Value;
        return await OfferCalculationCommandSupport.ChangeAsync(sources, carriers, offer, carrier, cancellationToken, () =>
            carrier.SetMarginOverride(command.Kind, command.Value));
    }
}

/// <summary>Gemeinsamer Ablauf der Befehle an der Kalkulation.</summary>
internal static class OfferCalculationCommandSupport
{
    /// <summary>Prüft das Recht, lädt die änderbare Offerte und den Verkehrsträger.</summary>
    public static async Task<Result<(OfferCalculationOffer Offer, OfferCarrier Carrier)>> LoadAsync(
        IOfferCalculationOffers offers,
        IOfferCarrierRepository carriers,
        ICurrentUser currentUser,
        Guid offerId,
        Guid carrierId,
        CancellationToken ct)
    {
        var permission = OfferCalculationSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return Result.Fail<(OfferCalculationOffer, OfferCarrier)>(permission.Errors);
        }

        var offer = await OfferCalculationSupport.LoadEditableOfferAsync(offers, offerId, ct);
        if (offer.IsFailed)
        {
            return Result.Fail<(OfferCalculationOffer, OfferCarrier)>(offer.Errors);
        }

        var carrier = await OfferCalculationSupport.LoadCarrierAsync(carriers, offerId, carrierId, ct);
        return carrier.IsFailed
            ? Result.Fail<(OfferCalculationOffer, OfferCarrier)>(carrier.Errors)
            : Result.Ok((offer.Value, carrier.Value));
    }

    /// <summary>Die Zeile des Verkehrsträgers mit der erwarteten Versionsmarke.</summary>
    public static Result<OfferCalculationLine> FindLine(OfferCarrier carrier, Guid lineId, uint expectedVersion)
    {
        var line = carrier.FindLine(OfferCalculationLineId.From(lineId));
        if (line is null)
        {
            return Result.Fail<OfferCalculationLine>(OfferCalculationSupport.LineNotFound(lineId));
        }

        return line.Version == expectedVersion
            ? Result.Ok(line)
            : Result.Fail<OfferCalculationLine>(OfferCalculationSupport.LineChanged());
    }

    /// <summary>Führt die Änderung aus, rechnet neu und merkt den Verkehrsträger zum Speichern vor.</summary>
    public static async Task<Result> ChangeAsync(
        IOfferCalculationSources sources,
        IOfferCarrierRepository carriers,
        OfferCalculationOffer offer,
        OfferCarrier carrier,
        CancellationToken ct,
        Action change)
    {
        try
        {
            change();
            await OfferCalculationSupport.RecalculateAsync(sources, carrier, offer.OfferDate, ct);
            carriers.Update(carrier);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}
