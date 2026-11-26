using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Application.Offers;

// Etappen und Etappenadressen (Entwurf 5.3): Jede Zeile wird für sich und sofort gespeichert und
// trägt ihre eigene Versionsmarke. Eine Änderung an ihr ändert die Versionsmarke des Kopfs nicht.

/// <summary>Gemeinsamer Ablauf der Befehle auf Etappen: Recht, Offerte laden, Schreibschutz.</summary>
internal static class OfferStageSupport
{
    public static async Task<Result<Offer>> LoadEditableAsync(
        IOfferRepository offers,
        ICurrentUser currentUser,
        Guid offerId,
        CancellationToken cancellationToken)
    {
        var permission = OfferSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await offers.GetWithStagesAsync(OfferId.From(offerId), cancellationToken);
        if (offer is null)
        {
            return Result.Fail<Offer>(OfferSupport.OfferNotFound(offerId));
        }

        var editable = OfferGuard.EnsureEditable(offer);
        return editable.IsFailed ? Result.Fail<Offer>(editable.Errors) : Result.Ok(offer);
    }

    public static Result<OfferStage> FindStage(Offer offer, Guid stageId, uint? expectedVersion)
    {
        var stage = offer.FindStage(OfferStageId.From(stageId));
        if (stage is null)
        {
            return Result.Fail<OfferStage>(OfferSupport.StageNotFound(stageId));
        }

        return expectedVersion is { } version && stage.Version != version
            ? Result.Fail<OfferStage>(OfferSupport.StageChanged())
            : Result.Ok(stage);
    }

    public static Result<OfferStageAddress> FindAddress(Offer offer, Guid stageId, Guid addressId, uint expectedVersion)
    {
        var stage = FindStage(offer, stageId, expectedVersion: null);
        if (stage.IsFailed)
        {
            return Result.Fail<OfferStageAddress>(stage.Errors);
        }

        var address = stage.Value.Addresses.FirstOrDefault(candidate => candidate.Id.Value == addressId);
        if (address is null)
        {
            return Result.Fail<OfferStageAddress>(OfferSupport.AddressNotFound(addressId));
        }

        return address.Version != expectedVersion
            ? Result.Fail<OfferStageAddress>(OfferSupport.AddressChanged())
            : Result.Ok(address);
    }
}

// ---------------------------------------------------------------------------
// Etappe anlegen, ändern, löschen, kopieren
// ---------------------------------------------------------------------------

/// <summary>Legt eine Etappe an («Neu» der Liste «Bestellung»); ihre Nummer ist die höchste + 1.</summary>
public sealed record AddOfferStage(Guid OfferId, OfferStageData Data) : ICommand<Guid>;

public sealed class AddOfferStageValidator : AbstractValidator<AddOfferStage>
{
    public AddOfferStageValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OfferStageDataValidator());
    }
}

public sealed class AddOfferStageHandler(IOfferRepository offers, ICurrentUser currentUser) : ICommandHandler<AddOfferStage, Guid>
{
    public async Task<Result<Guid>> Handle(AddOfferStage command, CancellationToken cancellationToken)
    {
        var loaded = await OfferStageSupport.LoadEditableAsync(offers, currentUser, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        try
        {
            var stage = loaded.Value.AddStage(command.Data);
            offers.Update(loaded.Value);
            return Result.Ok(stage.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>Ändert eine Etappe mit der Versionsmarke der Zeile.</summary>
public sealed record UpdateOfferStage(Guid OfferId, Guid StageId, uint ExpectedVersion, OfferStageData Data) : ICommand;

public sealed class UpdateOfferStageValidator : AbstractValidator<UpdateOfferStage>
{
    public UpdateOfferStageValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.StageId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OfferStageDataValidator());
    }
}

public sealed class UpdateOfferStageHandler(
    IOfferRepository offers,
    IEnumerable<IOfferRecalculator> recalculators,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateOfferStage>
{
    public async Task<Result> Handle(UpdateOfferStage command, CancellationToken cancellationToken)
    {
        var loaded = await OfferStageSupport.LoadEditableAsync(offers, currentUser, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var offer = loaded.Value;
        var stage = OfferStageSupport.FindStage(offer, command.StageId, command.ExpectedVersion);
        if (stage.IsFailed)
        {
            return Result.Fail(stage.Errors);
        }

        // «Optionen» kann zählen oder nicht (C-038, Schalter des Rechenkerns): ein Wechsel rechnet neu.
        var wasOption = stage.Value.IsOption;
        try
        {
            offer.ChangeStage(stage.Value.Id, command.Data);
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        offers.Update(offer);
        if (stage.Value.IsOption != wasOption)
        {
            await OfferSupport.RecalculateAsync(recalculators, offer.Id, cancellationToken);
        }

        return Result.Ok();
    }
}

/// <summary>
/// Löscht eine Etappe samt Adressen (sofort, wie <c>mode="SaveAfterDelete"</c> des Originals); die
/// Pakete 2 und 3 löschen Positionen und Zuordnungen der Kalkulation, danach wird neu gerechnet.
/// Die letzte Etappe lässt sich nicht löschen.
/// </summary>
public sealed record RemoveOfferStage(Guid OfferId, Guid StageId, uint ExpectedVersion) : ICommand;

public sealed class RemoveOfferStageValidator : AbstractValidator<RemoveOfferStage>
{
    public RemoveOfferStageValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.StageId).NotEmpty();
    }
}

public sealed class RemoveOfferStageHandler(
    IOfferRepository offers,
    IEnumerable<IOfferStructureParticipant> participants,
    IEnumerable<IOfferRecalculator> recalculators,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<RemoveOfferStage>
{
    public async Task<Result> Handle(RemoveOfferStage command, CancellationToken cancellationToken)
    {
        var loaded = await OfferStageSupport.LoadEditableAsync(offers, currentUser, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var offer = loaded.Value;
        var stage = OfferStageSupport.FindStage(offer, command.StageId, command.ExpectedVersion);
        if (stage.IsFailed)
        {
            return Result.Fail(stage.Errors);
        }

        try
        {
            offer.RemoveStage(stage.Value.Id, clock.UtcNow, OfferSupport.ActorName(currentUser));
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        offers.Update(offer);
        foreach (var participant in participants)
        {
            await participant.StageRemovedAsync(offer.Id, stage.Value.Id, cancellationToken);
        }

        await OfferSupport.RecalculateAsync(recalculators, offer.Id, cancellationToken);
        return Result.Ok();
    }
}

/// <summary>
/// «Kopiert die ausgewählten Bestellungen mit allen Untereinträgen»: neue Etappe mit Adressen; die
/// Positionen kopiert Paket 2. Liefert die Id der neuen Etappe.
/// </summary>
public sealed record CopyOfferStage(Guid OfferId, Guid StageId) : ICommand<Guid>;

public sealed class CopyOfferStageValidator : AbstractValidator<CopyOfferStage>
{
    public CopyOfferStageValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.StageId).NotEmpty();
    }
}

public sealed class CopyOfferStageHandler(
    IOfferRepository offers,
    IEnumerable<IOfferStructureParticipant> participants,
    IEnumerable<IOfferRecalculator> recalculators,
    ICurrentUser currentUser)
    : ICommandHandler<CopyOfferStage, Guid>
{
    public async Task<Result<Guid>> Handle(CopyOfferStage command, CancellationToken cancellationToken)
    {
        var loaded = await OfferStageSupport.LoadEditableAsync(offers, currentUser, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        var offer = loaded.Value;
        var source = OfferStageSupport.FindStage(offer, command.StageId, expectedVersion: null);
        if (source.IsFailed)
        {
            return Result.Fail<Guid>(source.Errors);
        }

        OfferStage copy;
        try
        {
            copy = offer.CopyStage(source.Value.Id);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }

        offers.Update(offer);
        foreach (var participant in participants)
        {
            await participant.StageCopiedAsync(offer.Id, source.Value.Id, copy.Id, cancellationToken);
        }

        await OfferSupport.RecalculateAsync(recalculators, offer.Id, cancellationToken);
        return Result.Ok(copy.Id.Value);
    }
}

// ---------------------------------------------------------------------------
// Etappenadresse anlegen, ändern, löschen
// ---------------------------------------------------------------------------

/// <summary>Legt eine Lade- oder Abladeadresse an; ihre «Nr.» ist die höchste der Etappe + 1.</summary>
public sealed record AddOfferStageAddress(Guid OfferId, Guid StageId, OfferStageAddressData Data) : ICommand<Guid>;

public sealed class AddOfferStageAddressValidator : AbstractValidator<AddOfferStageAddress>
{
    public AddOfferStageAddressValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.StageId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OfferStageAddressDataValidator());
    }
}

public sealed class AddOfferStageAddressHandler(IOfferRepository offers, ICurrentUser currentUser)
    : ICommandHandler<AddOfferStageAddress, Guid>
{
    public async Task<Result<Guid>> Handle(AddOfferStageAddress command, CancellationToken cancellationToken)
    {
        var loaded = await OfferStageSupport.LoadEditableAsync(offers, currentUser, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        var offer = loaded.Value;
        var stage = OfferStageSupport.FindStage(offer, command.StageId, expectedVersion: null);
        if (stage.IsFailed)
        {
            return Result.Fail<Guid>(stage.Errors);
        }

        try
        {
            var address = offer.AddStageAddress(stage.Value.Id, command.Data);
            offers.Update(offer);
            return Result.Ok(address.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>Ändert eine Etappenadresse mit der Versionsmarke der Zeile.</summary>
public sealed record UpdateOfferStageAddress(Guid OfferId, Guid StageId, Guid AddressId, uint ExpectedVersion, OfferStageAddressData Data) : ICommand;

public sealed class UpdateOfferStageAddressValidator : AbstractValidator<UpdateOfferStageAddress>
{
    public UpdateOfferStageAddressValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.StageId).NotEmpty();
        RuleFor(command => command.AddressId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OfferStageAddressDataValidator());
    }
}

public sealed class UpdateOfferStageAddressHandler(IOfferRepository offers, ICurrentUser currentUser)
    : ICommandHandler<UpdateOfferStageAddress>
{
    public async Task<Result> Handle(UpdateOfferStageAddress command, CancellationToken cancellationToken)
    {
        var loaded = await OfferStageSupport.LoadEditableAsync(offers, currentUser, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var offer = loaded.Value;
        var address = OfferStageSupport.FindAddress(offer, command.StageId, command.AddressId, command.ExpectedVersion);
        if (address.IsFailed)
        {
            return Result.Fail(address.Errors);
        }

        try
        {
            offer.ChangeStageAddress(address.Value.Id, command.Data);
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        offers.Update(offer);
        return Result.Ok();
    }
}

/// <summary>Löscht eine Etappenadresse sofort; sie bleibt als Historie erhalten.</summary>
public sealed record RemoveOfferStageAddress(Guid OfferId, Guid StageId, Guid AddressId, uint ExpectedVersion) : ICommand;

public sealed class RemoveOfferStageAddressValidator : AbstractValidator<RemoveOfferStageAddress>
{
    public RemoveOfferStageAddressValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.StageId).NotEmpty();
        RuleFor(command => command.AddressId).NotEmpty();
    }
}

public sealed class RemoveOfferStageAddressHandler(IOfferRepository offers, ICurrentUser currentUser, IDateTimeProvider clock)
    : ICommandHandler<RemoveOfferStageAddress>
{
    public async Task<Result> Handle(RemoveOfferStageAddress command, CancellationToken cancellationToken)
    {
        var loaded = await OfferStageSupport.LoadEditableAsync(offers, currentUser, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var offer = loaded.Value;
        var address = OfferStageSupport.FindAddress(offer, command.StageId, command.AddressId, command.ExpectedVersion);
        if (address.IsFailed)
        {
            return Result.Fail(address.Errors);
        }

        offer.RemoveStageAddress(address.Value.Id, clock.UtcNow, OfferSupport.ActorName(currentUser));
        offers.Update(offer);
        return Result.Ok();
    }
}
