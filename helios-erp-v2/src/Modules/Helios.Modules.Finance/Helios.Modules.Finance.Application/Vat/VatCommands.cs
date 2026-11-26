using FluentResults;
using FluentValidation;
using Helios.Modules.Finance.Domain.Vat;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Finance.Application.Vat;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt den Code danach neu (GetVatCode) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// MwSt.-Code anlegen (Altsystem: Menü Neu > MwSt., Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateVatCode(string Name, string? VatKey) : ICommand<Guid>;

public sealed class CreateVatCodeValidator : AbstractValidator<CreateVatCode>
{
    public CreateVatCodeValidator()
    {
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage("Die Bezeichnung ist erforderlich.")
            .MaximumLength(VatCode.NameMaxLength);
        RuleFor(command => command.VatKey).MaximumLength(VatCode.VatKeyMaxLength);
    }
}

public sealed class CreateVatCodeHandler(
    IVatCodeRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateVatCode, Guid>
{
    public async Task<Result<Guid>> Handle(CreateVatCode command, CancellationToken cancellationToken)
    {
        var permission = VatSupport.EnsurePermission(currentUser, VatPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        try
        {
            var code = VatCode.Create(VatCodeId.New(), command.Name, command.VatKey);

            await repository.AddAsync(code, cancellationToken);
            return Result.Ok(code.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// MwSt.-Code ändern
// ---------------------------------------------------------------------------

public sealed record UpdateVatCode(Guid Id, uint ExpectedVersion, string Name, string? VatKey) : ICommand;

public sealed class UpdateVatCodeValidator : AbstractValidator<UpdateVatCode>
{
    public UpdateVatCodeValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage("Die Bezeichnung ist erforderlich.")
            .MaximumLength(VatCode.NameMaxLength);
        RuleFor(command => command.VatKey).MaximumLength(VatCode.VatKeyMaxLength);
    }
}

public sealed class UpdateVatCodeHandler(
    IVatCodeRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateVatCode>
{
    public async Task<Result> Handle(UpdateVatCode command, CancellationToken cancellationToken)
    {
        var permission = VatSupport.EnsurePermission(currentUser, VatPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var code = await repository.GetByIdAsync(VatCodeId.From(command.Id), cancellationToken);
        if (code is null)
        {
            return Result.Fail(VatSupport.VatCodeNotFound(command.Id));
        }

        if (code.Version != command.ExpectedVersion)
        {
            return Result.Fail(VatSupport.ChangedByAnotherUser("Der MwSt.-Code"));
        }

        try
        {
            code.Change(command.Name, command.VatKey);

            repository.Update(code);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// MwSt.-Code löschen (bleibt mit seinen Sätzen als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteVatCode(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteVatCodeValidator : AbstractValidator<DeleteVatCode>
{
    public DeleteVatCodeValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteVatCodeHandler(
    IVatCodeRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteVatCode>
{
    public async Task<Result> Handle(DeleteVatCode command, CancellationToken cancellationToken)
    {
        var permission = VatSupport.EnsurePermission(currentUser, VatPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var code = await repository.GetByIdAsync(VatCodeId.From(command.Id), cancellationToken);
        if (code is null)
        {
            return Result.Fail(VatSupport.VatCodeNotFound(command.Id));
        }

        if (code.Version != command.ExpectedVersion)
        {
            return Result.Fail(VatSupport.ChangedByAnotherUser("Der MwSt.-Code"));
        }

        code.RemoveAllRates(clock.UtcNow, VatSupport.ActorName(currentUser));
        repository.Remove(code);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// MwSt.-Satz hinzufügen (Altsystem: Menü Neu > MwSt. Detail)
// ---------------------------------------------------------------------------

public sealed record AddVatRate(
    Guid VatCodeId,
    string? Label,
    string? VatKey,
    decimal Percentage,
    DateOnly ValidFrom,
    DateOnly ValidTo) : ICommand<Guid>;

public sealed class AddVatRateValidator : AbstractValidator<AddVatRate>
{
    public AddVatRateValidator()
    {
        RuleFor(command => command.VatCodeId).NotEmpty();
        RuleFor(command => command.Label).MaximumLength(VatRate.LabelMaxLength);
        RuleFor(command => command.VatKey).MaximumLength(VatCode.VatKeyMaxLength);
        RuleFor(command => command.Percentage).ValidPercentage();
        RuleFor(command => command.ValidTo)
            .GreaterThanOrEqualTo(command => command.ValidFrom).WithMessage(VatRules.ValidityMessage);
    }
}

public sealed class AddVatRateHandler(
    IVatCodeRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<AddVatRate, Guid>
{
    public async Task<Result<Guid>> Handle(AddVatRate command, CancellationToken cancellationToken)
    {
        var permission = VatSupport.EnsurePermission(currentUser, VatPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var code = await repository.GetByIdAsync(VatCodeId.From(command.VatCodeId), cancellationToken);
        if (code is null)
        {
            return Result.Fail<Guid>(VatSupport.VatCodeNotFound(command.VatCodeId));
        }

        try
        {
            var rate = code.AddRate(
                VatRateId.New(),
                command.Label,
                command.VatKey,
                command.Percentage,
                command.ValidFrom,
                command.ValidTo);

            repository.Update(code);
            return Result.Ok(rate.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// MwSt.-Satz ändern
// ---------------------------------------------------------------------------

public sealed record UpdateVatRate(
    Guid VatCodeId,
    Guid RateId,
    uint ExpectedVersion,
    string? Label,
    string? VatKey,
    decimal Percentage,
    DateOnly ValidFrom,
    DateOnly ValidTo) : ICommand;

public sealed class UpdateVatRateValidator : AbstractValidator<UpdateVatRate>
{
    public UpdateVatRateValidator()
    {
        RuleFor(command => command.VatCodeId).NotEmpty();
        RuleFor(command => command.RateId).NotEmpty();
        RuleFor(command => command.Label).MaximumLength(VatRate.LabelMaxLength);
        RuleFor(command => command.VatKey).MaximumLength(VatCode.VatKeyMaxLength);
        RuleFor(command => command.Percentage).ValidPercentage();
        RuleFor(command => command.ValidTo)
            .GreaterThanOrEqualTo(command => command.ValidFrom).WithMessage(VatRules.ValidityMessage);
    }
}

public sealed class UpdateVatRateHandler(
    IVatCodeRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateVatRate>
{
    public async Task<Result> Handle(UpdateVatRate command, CancellationToken cancellationToken)
    {
        var permission = VatSupport.EnsurePermission(currentUser, VatPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var code = await repository.GetByIdAsync(VatCodeId.From(command.VatCodeId), cancellationToken);
        if (code is null)
        {
            return Result.Fail(VatSupport.VatCodeNotFound(command.VatCodeId));
        }

        var rateId = VatRateId.From(command.RateId);
        var existing = code.ActiveRates.FirstOrDefault(rate => rate.Id == rateId);
        if (existing is null)
        {
            return Result.Fail(VatSupport.VatRateNotFound(command.RateId));
        }

        if (existing.Version != command.ExpectedVersion)
        {
            return Result.Fail(VatSupport.ChangedByAnotherUser("Der MwSt.-Satz"));
        }

        try
        {
            code.ChangeRate(
                rateId,
                command.Label,
                command.VatKey,
                command.Percentage,
                command.ValidFrom,
                command.ValidTo);

            repository.Update(code);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// MwSt.-Satz löschen (bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteVatRate(Guid VatCodeId, Guid RateId, uint ExpectedVersion) : ICommand;

public sealed class DeleteVatRateValidator : AbstractValidator<DeleteVatRate>
{
    public DeleteVatRateValidator()
    {
        RuleFor(command => command.VatCodeId).NotEmpty();
        RuleFor(command => command.RateId).NotEmpty();
    }
}

public sealed class DeleteVatRateHandler(
    IVatCodeRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteVatRate>
{
    public async Task<Result> Handle(DeleteVatRate command, CancellationToken cancellationToken)
    {
        var permission = VatSupport.EnsurePermission(currentUser, VatPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var code = await repository.GetByIdAsync(VatCodeId.From(command.VatCodeId), cancellationToken);
        if (code is null)
        {
            return Result.Fail(VatSupport.VatCodeNotFound(command.VatCodeId));
        }

        var rateId = VatRateId.From(command.RateId);
        var existing = code.ActiveRates.FirstOrDefault(rate => rate.Id == rateId);
        if (existing is null)
        {
            return Result.Fail(VatSupport.VatRateNotFound(command.RateId));
        }

        if (existing.Version != command.ExpectedVersion)
        {
            return Result.Fail(VatSupport.ChangedByAnotherUser("Der MwSt.-Satz"));
        }

        code.RemoveRate(rateId, clock.UtcNow, VatSupport.ActorName(currentUser));
        repository.Update(code);
        return Result.Ok();
    }
}
