using FluentResults;
using FluentValidation;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Finance.Application.Currencies;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Währung danach neu (GetCurrency) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// Währung anlegen (Altsystem: Menü Neu > Währung, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateCurrency(
    string Name,
    string? IsoCode,
    string? Symbol,
    bool IsBaseCurrency,
    decimal Rate,
    DateOnly ValidFrom,
    DateOnly ValidTo) : ICommand<Guid>;

public sealed class CreateCurrencyValidator : AbstractValidator<CreateCurrency>
{
    public CreateCurrencyValidator()
    {
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage("Die Bezeichnung ist erforderlich.")
            .MaximumLength(CurrencyDefinition.NameMaxLength);
        RuleFor(command => command.IsoCode).MaximumLength(CurrencyDefinition.IsoCodeMaxLength);
        RuleFor(command => command.Symbol).MaximumLength(CurrencyDefinition.SymbolMaxLength);
        RuleFor(command => command.Rate).ValidRate();
        RuleFor(command => command.ValidTo)
            .GreaterThanOrEqualTo(command => command.ValidFrom).WithMessage(CurrencyRules.ValidityMessage);
    }
}

public sealed class CreateCurrencyHandler(
    ICurrencyDefinitionRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateCurrency, Guid>
{
    public async Task<Result<Guid>> Handle(CreateCurrency command, CancellationToken cancellationToken)
    {
        var permission = CurrencySupport.EnsurePermission(currentUser, FinancePermissions.Currencies.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var duplicate = await CurrencySupport.FindIsoCodeConflictAsync(repository, command.IsoCode, null, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail<Guid>(duplicate);
        }

        try
        {
            var currency = CurrencyDefinition.Create(
                CurrencyDefinitionId.New(),
                command.Name,
                command.IsoCode,
                command.Symbol,
                command.IsBaseCurrency,
                command.Rate,
                command.ValidFrom,
                command.ValidTo);

            // Genau eine Hauswährung: die bisherige gibt das Kennzeichen im selben Speichervorgang ab.
            await CurrencySupport.ReleaseOtherBaseCurrenciesAsync(repository, currency, cancellationToken);
            await repository.AddAsync(currency, cancellationToken);
            return Result.Ok(currency.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Währung ändern
// ---------------------------------------------------------------------------

public sealed record UpdateCurrency(
    Guid Id,
    uint ExpectedVersion,
    string Name,
    string? IsoCode,
    string? Symbol,
    bool IsBaseCurrency,
    decimal Rate,
    DateOnly ValidFrom,
    DateOnly ValidTo) : ICommand;

public sealed class UpdateCurrencyValidator : AbstractValidator<UpdateCurrency>
{
    public UpdateCurrencyValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage("Die Bezeichnung ist erforderlich.")
            .MaximumLength(CurrencyDefinition.NameMaxLength);
        RuleFor(command => command.IsoCode).MaximumLength(CurrencyDefinition.IsoCodeMaxLength);
        RuleFor(command => command.Symbol).MaximumLength(CurrencyDefinition.SymbolMaxLength);
        RuleFor(command => command.Rate).ValidRate();
        RuleFor(command => command.ValidTo)
            .GreaterThanOrEqualTo(command => command.ValidFrom).WithMessage(CurrencyRules.ValidityMessage);
    }
}

public sealed class UpdateCurrencyHandler(
    ICurrencyDefinitionRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateCurrency>
{
    public async Task<Result> Handle(UpdateCurrency command, CancellationToken cancellationToken)
    {
        var permission = CurrencySupport.EnsurePermission(currentUser, FinancePermissions.Currencies.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var currency = await repository.GetByIdAsync(CurrencyDefinitionId.From(command.Id), cancellationToken);
        if (currency is null)
        {
            return Result.Fail(CurrencySupport.CurrencyNotFound(command.Id));
        }

        if (currency.Version != command.ExpectedVersion)
        {
            return Result.Fail(CurrencySupport.ChangedByAnotherUser("Die Währung"));
        }

        var duplicate = await CurrencySupport.FindIsoCodeConflictAsync(repository, command.IsoCode, currency.Id, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail(duplicate);
        }

        try
        {
            currency.Change(
                command.Name,
                command.IsoCode,
                command.Symbol,
                command.IsBaseCurrency,
                command.Rate,
                command.ValidFrom,
                command.ValidTo);

            // Genau eine Hauswährung: die bisherige gibt das Kennzeichen im selben Speichervorgang ab.
            // Das Abwählen des Kennzeichens weist die Domäne oben mit einer Meldung ab.
            await CurrencySupport.ReleaseOtherBaseCurrenciesAsync(repository, currency, cancellationToken);
            repository.Update(currency);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Währung löschen (bleibt mit ihren Kursperioden als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteCurrency(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteCurrencyValidator : AbstractValidator<DeleteCurrency>
{
    public DeleteCurrencyValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteCurrencyHandler(
    ICurrencyDefinitionRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteCurrency>
{
    public async Task<Result> Handle(DeleteCurrency command, CancellationToken cancellationToken)
    {
        var permission = CurrencySupport.EnsurePermission(currentUser, FinancePermissions.Currencies.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var currency = await repository.GetByIdAsync(CurrencyDefinitionId.From(command.Id), cancellationToken);
        if (currency is null)
        {
            return Result.Fail(CurrencySupport.CurrencyNotFound(command.Id));
        }

        if (currency.Version != command.ExpectedVersion)
        {
            return Result.Fail(CurrencySupport.ChangedByAnotherUser("Die Währung"));
        }

        try
        {
            // Die Hauswährung lässt sich nicht löschen (Entscheid C-005).
            currency.EnsureCanBeDeleted();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        currency.RemoveAllRates(clock.UtcNow, CurrencySupport.ActorName(currentUser));
        repository.Remove(currency);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Kursperiode hinzufügen (Altsystem: Menü Neu > Kurs)
// ---------------------------------------------------------------------------

public sealed record AddExchangeRate(
    Guid CurrencyId,
    string? Label,
    decimal Rate,
    DateOnly ValidFrom,
    DateOnly ValidTo) : ICommand<Guid>;

public sealed class AddExchangeRateValidator : AbstractValidator<AddExchangeRate>
{
    public AddExchangeRateValidator()
    {
        RuleFor(command => command.CurrencyId).NotEmpty();
        RuleFor(command => command.Label).MaximumLength(ExchangeRate.LabelMaxLength);
        RuleFor(command => command.Rate).ValidRate();
        RuleFor(command => command.ValidTo)
            .GreaterThanOrEqualTo(command => command.ValidFrom).WithMessage(CurrencyRules.ValidityMessage);
    }
}

public sealed class AddExchangeRateHandler(
    ICurrencyDefinitionRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<AddExchangeRate, Guid>
{
    public async Task<Result<Guid>> Handle(AddExchangeRate command, CancellationToken cancellationToken)
    {
        var permission = CurrencySupport.EnsurePermission(currentUser, FinancePermissions.Currencies.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var currency = await repository.GetByIdAsync(CurrencyDefinitionId.From(command.CurrencyId), cancellationToken);
        if (currency is null)
        {
            return Result.Fail<Guid>(CurrencySupport.CurrencyNotFound(command.CurrencyId));
        }

        try
        {
            var rate = currency.AddRate(
                ExchangeRateId.New(),
                CurrencySupport.LabelOrDefault(command.Label, currency),
                command.Rate,
                command.ValidFrom,
                command.ValidTo);

            repository.Update(currency);
            return Result.Ok(rate.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Kursperiode ändern
// ---------------------------------------------------------------------------

public sealed record UpdateExchangeRate(
    Guid CurrencyId,
    Guid RateId,
    uint ExpectedVersion,
    string? Label,
    decimal Rate,
    DateOnly ValidFrom,
    DateOnly ValidTo) : ICommand;

public sealed class UpdateExchangeRateValidator : AbstractValidator<UpdateExchangeRate>
{
    public UpdateExchangeRateValidator()
    {
        RuleFor(command => command.CurrencyId).NotEmpty();
        RuleFor(command => command.RateId).NotEmpty();
        RuleFor(command => command.Label).MaximumLength(ExchangeRate.LabelMaxLength);
        RuleFor(command => command.Rate).ValidRate();
        RuleFor(command => command.ValidTo)
            .GreaterThanOrEqualTo(command => command.ValidFrom).WithMessage(CurrencyRules.ValidityMessage);
    }
}

public sealed class UpdateExchangeRateHandler(
    ICurrencyDefinitionRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateExchangeRate>
{
    public async Task<Result> Handle(UpdateExchangeRate command, CancellationToken cancellationToken)
    {
        var permission = CurrencySupport.EnsurePermission(currentUser, FinancePermissions.Currencies.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var currency = await repository.GetByIdAsync(CurrencyDefinitionId.From(command.CurrencyId), cancellationToken);
        if (currency is null)
        {
            return Result.Fail(CurrencySupport.CurrencyNotFound(command.CurrencyId));
        }

        var rateId = ExchangeRateId.From(command.RateId);
        var existing = currency.ActiveRates.FirstOrDefault(rate => rate.Id == rateId);
        if (existing is null)
        {
            return Result.Fail(new NotFoundError("Kursperiode", command.RateId));
        }

        if (existing.Version != command.ExpectedVersion)
        {
            return Result.Fail(CurrencySupport.ChangedByAnotherUser("Die Kursperiode"));
        }

        try
        {
            currency.ChangeRate(
                rateId,
                CurrencySupport.LabelOrDefault(command.Label, currency),
                command.Rate,
                command.ValidFrom,
                command.ValidTo);

            repository.Update(currency);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Kursperiode löschen (bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteExchangeRate(Guid CurrencyId, Guid RateId, uint ExpectedVersion) : ICommand;

public sealed class DeleteExchangeRateValidator : AbstractValidator<DeleteExchangeRate>
{
    public DeleteExchangeRateValidator()
    {
        RuleFor(command => command.CurrencyId).NotEmpty();
        RuleFor(command => command.RateId).NotEmpty();
    }
}

public sealed class DeleteExchangeRateHandler(
    ICurrencyDefinitionRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteExchangeRate>
{
    public async Task<Result> Handle(DeleteExchangeRate command, CancellationToken cancellationToken)
    {
        var permission = CurrencySupport.EnsurePermission(currentUser, FinancePermissions.Currencies.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var currency = await repository.GetByIdAsync(CurrencyDefinitionId.From(command.CurrencyId), cancellationToken);
        if (currency is null)
        {
            return Result.Fail(CurrencySupport.CurrencyNotFound(command.CurrencyId));
        }

        var rateId = ExchangeRateId.From(command.RateId);
        var existing = currency.ActiveRates.FirstOrDefault(rate => rate.Id == rateId);
        if (existing is null)
        {
            return Result.Fail(new NotFoundError("Kursperiode", command.RateId));
        }

        if (existing.Version != command.ExpectedVersion)
        {
            return Result.Fail(CurrencySupport.ChangedByAnotherUser("Die Kursperiode"));
        }

        currency.RemoveRate(rateId, clock.UtcNow, CurrencySupport.ActorName(currentUser));
        repository.Update(currency);
        return Result.Ok();
    }
}
