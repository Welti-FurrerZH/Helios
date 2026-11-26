using System.Globalization;
using System.Linq.Expressions;
using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Application.OfferCalculations;

// Verkehrsträger einer Offerte (Reiter «International», Offerte-Entwurf 3.5). Jeder Verkehrsträger
// wird für sich und sofort gespeichert. Befehle geben nur die Id zurück; die Steuerung lädt den
// Verkehrsträger danach neu und erhält so die gültige Versionsmarke.

/// <summary>Prüft die Angaben eines Verkehrsträgers, soweit es ohne Datenbank geht.</summary>
public sealed class OfferCarrierDataValidator : AbstractValidator<OfferCarrierData>
{
    public OfferCarrierDataValidator()
    {
        RuleFor(data => data.SortOrder).GreaterThanOrEqualTo(0);
        RuleFor(data => data.CarrierTypeNumber).GreaterThanOrEqualTo(0).WithMessage("Der Verkehrsträger ist ungültig.");
        RuleFor(data => data.Description).MaximumLength(OfferCalculationLimits.CarrierDescriptionMaxLength);
        foreach (var text in new Expression<Func<OfferCarrierData, string?>>[]
                 {
                     data => data.Duration, data => data.Airline, data => data.ShipName, data => data.Awb,
                     data => data.BillOfLadingNo, data => data.SealNo, data => data.ContainerNo, data => data.EtsCity,
                     data => data.EtaCity, data => data.ChargeableWeightText, data => data.MotorVehicleText,
                 })
        {
            RuleFor(text).MaximumLength(OfferCalculationLimits.TextMaxLength);
        }

        foreach (var measure in new Expression<Func<OfferCarrierData, decimal>>[]
                 {
                     data => data.VolumeM3, data => data.VolumeCuft, data => data.WeightCuft, data => data.WeightKg, data => data.WeightLbs,
                 })
        {
            RuleFor(measure).Must(OfferCalculationLimits.IsMeasure)
                .WithMessage("Bitte eine Zahl von 0 bis 99'999'999.99 mit höchstens zwei Nachkommastellen eingeben.");
        }

        RuleFor(data => data.CollisCount).GreaterThanOrEqualTo(0);
        RuleFor(data => data.LiftvanCount).GreaterThanOrEqualTo(0);
        RuleFor(data => data.SkyboxCount).GreaterThanOrEqualTo(0);
    }
}

// ---------------------------------------------------------------------------
// Verkehrsträger anlegen («Neu», CTX:84-100)
// ---------------------------------------------------------------------------

/// <summary>Legt einen Verkehrsträger an. Eine Sortierung von 0 ergibt «Anzahl + 1».</summary>
public sealed record AddOfferCarrier(Guid OfferId, OfferCarrierData Data) : ICommand<Guid>;

public sealed class AddOfferCarrierValidator : AbstractValidator<AddOfferCarrier>
{
    public AddOfferCarrierValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OfferCarrierDataValidator());
    }
}

public sealed class AddOfferCarrierHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    ICurrentUser currentUser)
    : ICommandHandler<AddOfferCarrier, Guid>
{
    public async Task<Result<Guid>> Handle(AddOfferCarrier command, CancellationToken cancellationToken)
    {
        var permission = OfferCalculationSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await OfferCalculationSupport.LoadEditableOfferAsync(offers, command.OfferId, cancellationToken);
        if (offer.IsFailed)
        {
            return Result.Fail<Guid>(offer.Errors);
        }

        try
        {
            var existing = await carriers.ListByOfferAsync(offer.Value.Id, cancellationToken);
            var data = command.Data.SortOrder > 0 ? command.Data : command.Data with { SortOrder = existing.Count + 1 };
            var carrier = OfferCarrier.Create(OfferCarrierId.New(), offer.Value.Id, data);
            await carriers.AddAsync(carrier, cancellationToken);
            return Result.Ok(carrier.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Verkehrsträger ändern
// ---------------------------------------------------------------------------

public sealed record UpdateOfferCarrier(Guid OfferId, Guid CarrierId, uint ExpectedVersion, OfferCarrierData Data) : ICommand;

public sealed class UpdateOfferCarrierValidator : AbstractValidator<UpdateOfferCarrier>
{
    public UpdateOfferCarrierValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.CarrierId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OfferCarrierDataValidator());
    }
}

public sealed class UpdateOfferCarrierHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    IOfferCalculationSources sources,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateOfferCarrier>
{
    public async Task<Result> Handle(UpdateOfferCarrier command, CancellationToken cancellationToken)
    {
        var permission = OfferCalculationSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await OfferCalculationSupport.LoadEditableOfferAsync(offers, command.OfferId, cancellationToken);
        if (offer.IsFailed)
        {
            return Result.Fail(offer.Errors);
        }

        var carrier = await OfferCalculationSupport.LoadCarrierAsync(carriers, command.OfferId, command.CarrierId, cancellationToken);
        if (carrier.IsFailed)
        {
            return Result.Fail(carrier.Errors);
        }

        if (carrier.Value.Version != command.ExpectedVersion)
        {
            return Result.Fail(OfferCalculationSupport.CarrierChanged());
        }

        try
        {
            carrier.Value.Change(command.Data);

            // «Aktiv» und die Summen hängen nicht zusammen; gerechnet wird trotzdem, damit gespeicherte
            // Summen nach jeder Änderung zu den Positionen passen.
            await OfferCalculationSupport.RecalculateAsync(sources, carrier.Value, offer.Value.OfferDate, cancellationToken);
            carriers.Update(carrier.Value);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Verkehrsträger löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record RemoveOfferCarrier(Guid OfferId, Guid CarrierId, uint ExpectedVersion) : ICommand;

public sealed class RemoveOfferCarrierValidator : AbstractValidator<RemoveOfferCarrier>
{
    public RemoveOfferCarrierValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.CarrierId).NotEmpty();
    }
}

public sealed class RemoveOfferCarrierHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    ICurrentUser currentUser)
    : ICommandHandler<RemoveOfferCarrier>
{
    public async Task<Result> Handle(RemoveOfferCarrier command, CancellationToken cancellationToken)
    {
        var permission = OfferCalculationSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await OfferCalculationSupport.LoadEditableOfferAsync(offers, command.OfferId, cancellationToken);
        if (offer.IsFailed)
        {
            return Result.Fail(offer.Errors);
        }

        var carrier = await OfferCalculationSupport.LoadCarrierAsync(carriers, command.OfferId, command.CarrierId, cancellationToken);
        if (carrier.IsFailed)
        {
            return Result.Fail(carrier.Errors);
        }

        if (carrier.Value.Version != command.ExpectedVersion)
        {
            return Result.Fail(OfferCalculationSupport.CarrierChanged());
        }

        if (carrier.Value.IsApproved)
        {
            return Result.Fail(OfferCalculationSupport.Rule(
                "quotation.offer_carrier.approved",
                "Ein genehmigter Verkehrsträger lässt sich nicht löschen. Zuerst «genehmigt» aufheben."));
        }

        carriers.Remove(carrier.Value);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// «Kopieren Verkehrsträger mit Kalkulation» (Menü Bearbeiten › Erweitert, CTX:1414)
// ---------------------------------------------------------------------------

/// <summary>Kopiert einen Verkehrsträger samt Kalkulation in dieselbe Offerte, hinter alle anderen; die Kopie ist nicht genehmigt.</summary>
public sealed record CopyOfferCarrier(Guid OfferId, Guid CarrierId) : ICommand<Guid>;

public sealed class CopyOfferCarrierValidator : AbstractValidator<CopyOfferCarrier>
{
    public CopyOfferCarrierValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.CarrierId).NotEmpty();
    }
}

public sealed class CopyOfferCarrierHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    IOfferCalculationSources sources,
    ICurrentUser currentUser)
    : ICommandHandler<CopyOfferCarrier, Guid>
{
    public async Task<Result<Guid>> Handle(CopyOfferCarrier command, CancellationToken cancellationToken)
    {
        var permission = OfferCalculationSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await OfferCalculationSupport.LoadEditableOfferAsync(offers, command.OfferId, cancellationToken);
        if (offer.IsFailed)
        {
            return Result.Fail<Guid>(offer.Errors);
        }

        var source = await OfferCalculationSupport.LoadCarrierAsync(carriers, command.OfferId, command.CarrierId, cancellationToken);
        if (source.IsFailed)
        {
            return Result.Fail<Guid>(source.Errors);
        }

        try
        {
            var existing = await carriers.ListByOfferAsync(offer.Value.Id, cancellationToken);
            var sortOrder = existing.Count == 0 ? 1 : existing.Max(carrier => carrier.SortOrder) + 1;
            var copy = source.Value.CopyWithCalculation(OfferCarrierId.New(), sortOrder);
            await OfferCalculationSupport.RecalculateAsync(sources, copy, offer.Value.OfferDate, cancellationToken);
            await carriers.AddAsync(copy, cancellationToken);
            return Result.Ok(copy.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// «genehmigt» setzen oder aufheben (Freigabe, Entwurf 4.7)
// ---------------------------------------------------------------------------

/// <summary>
/// Setzt oder hebt «genehmigt» auf. Erlaubt, wenn die Freigabegrenze des Benutzers im Bereich der
/// Offerte mindestens Verkauf + Zusätze des frisch gerechneten Verkehrsträgers beträgt.
/// </summary>
public sealed record ApproveOfferCarrier(Guid OfferId, Guid CarrierId, bool IsApproved) : ICommand;

public sealed class ApproveOfferCarrierValidator : AbstractValidator<ApproveOfferCarrier>
{
    public ApproveOfferCarrierValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.CarrierId).NotEmpty();
    }
}

public sealed class ApproveOfferCarrierHandler(
    IOfferCalculationOffers offers,
    IOfferCarrierRepository carriers,
    IOfferCalculationSources sources,
    IOfferApprovalLimits approvalLimits,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<ApproveOfferCarrier>
{
    /// <summary>Kurzname des Ports im Fehler «nicht verfügbar».</summary>
    public const string PortName = "offer_approval_limits";

    public async Task<Result> Handle(ApproveOfferCarrier command, CancellationToken cancellationToken)
    {
        var permission = OfferCalculationSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (!approvalLimits.IsAvailable)
        {
            return Result.Fail(IntegrationErrors.Unavailable(PortName));
        }

        if (currentUser.Id is not { IsEmpty: false } userId)
        {
            return Result.Fail(new UnauthorizedError());
        }

        var offer = await OfferCalculationSupport.LoadEditableOfferAsync(offers, command.OfferId, cancellationToken);
        if (offer.IsFailed)
        {
            return Result.Fail(offer.Errors);
        }

        var carrier = await OfferCalculationSupport.LoadCarrierAsync(carriers, command.OfferId, command.CarrierId, cancellationToken);
        if (carrier.IsFailed)
        {
            return Result.Fail(carrier.Errors);
        }

        if (carrier.Value.IsApproved == command.IsApproved)
        {
            return Result.Ok();
        }

        // Geprüft wird gegen den Stand von jetzt, nicht gegen den, den die Oberfläche zuletzt sah.
        await OfferCalculationSupport.RecalculateAsync(sources, carrier.Value, offer.Value.OfferDate, cancellationToken);

        var limit = await approvalLimits.GetLimitAsync(userId.Value, offer.Value.DepartmentId, cancellationToken);
        if (limit.IsFailed)
        {
            return Result.Fail(limit.Errors);
        }

        if (!OfferCostCalculator.MayApprove(limit.Value, carrier.Value.SalesAmount, carrier.Value.ExtrasSalesAmount))
        {
            var amount = carrier.Value.ApprovalAmount.ToString("F2", CultureInfo.InvariantCulture);
            return Result.Fail(OfferCalculationSupport.Rule(
                "quotation.offer_carrier.approval_limit",
                limit.Value is null
                    ? "Sie haben für Offerten dieses Bereichs keine Freigabegrenze; «genehmigt» lässt sich nicht ändern."
                    : $"Ihre Freigabegrenze reicht für diesen Verkehrsträger nicht aus (Verkauf und Zusätze {amount})."));
        }

        carrier.Value.SetApproval(command.IsApproved, userId.Value, clock.UtcNow);
        carriers.Update(carrier.Value);
        return Result.Ok();
    }
}
