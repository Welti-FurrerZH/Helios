using FluentResults;
using FluentValidation;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Finance.Application.Banks;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Bank danach neu (GetBank) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// Bank anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateBank(BankInput Bank) : ICommand<Guid>;

public sealed class CreateBankValidator : AbstractValidator<CreateBank>
{
    public CreateBankValidator()
    {
        this.ApplyBankRules(command => command.Bank);
    }
}

public sealed class CreateBankHandler(
    IBankRepository repository,
    ICurrencyDefinitionRepository currencies,
    ICurrentUser currentUser)
    : ICommandHandler<CreateBank, Guid>
{
    public async Task<Result<Guid>> Handle(CreateBank command, CancellationToken cancellationToken)
    {
        var permission = BankSupport.EnsurePermission(currentUser, BankPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var details = command.Bank.ToDetails();
        var currencyError = await BankSupport.FindCurrencyErrorAsync(currencies, details, cancellationToken);
        if (currencyError is not null)
        {
            return Result.Fail<Guid>(currencyError);
        }

        try
        {
            var bank = Bank.Create(BankId.New(), details);
            await BankSupport.ApplyInvoiceDefaultAsync(repository, bank, command.Bank.IsInvoiceDefault, cancellationToken);
            await repository.AddAsync(bank, cancellationToken);
            return Result.Ok(bank.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Bank ändern
// ---------------------------------------------------------------------------

public sealed record UpdateBank(Guid Id, uint ExpectedVersion, BankInput Bank) : ICommand;

public sealed class UpdateBankValidator : AbstractValidator<UpdateBank>
{
    public UpdateBankValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        this.ApplyBankRules(command => command.Bank);
    }
}

public sealed class UpdateBankHandler(
    IBankRepository repository,
    ICurrencyDefinitionRepository currencies,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateBank>
{
    public async Task<Result> Handle(UpdateBank command, CancellationToken cancellationToken)
    {
        var permission = BankSupport.EnsurePermission(currentUser, BankPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var bank = await repository.GetByIdAsync(BankId.From(command.Id), cancellationToken);
        if (bank is null)
        {
            return Result.Fail(BankSupport.BankNotFound(command.Id));
        }

        if (bank.Version != command.ExpectedVersion)
        {
            return Result.Fail(BankSupport.ChangedByAnotherUser());
        }

        var details = command.Bank.ToDetails();
        var currencyError = await BankSupport.FindCurrencyErrorAsync(currencies, details, cancellationToken);
        if (currencyError is not null)
        {
            return Result.Fail(currencyError);
        }

        try
        {
            bank.Change(details);
            await BankSupport.ApplyInvoiceDefaultAsync(repository, bank, command.Bank.IsInvoiceDefault, cancellationToken);
            repository.Update(bank);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Bank löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteBank(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteBankValidator : AbstractValidator<DeleteBank>
{
    public DeleteBankValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteBankHandler(
    IBankRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteBank>
{
    public async Task<Result> Handle(DeleteBank command, CancellationToken cancellationToken)
    {
        var permission = BankSupport.EnsurePermission(currentUser, BankPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var bank = await repository.GetByIdAsync(BankId.From(command.Id), cancellationToken);
        if (bank is null)
        {
            return Result.Fail(BankSupport.BankNotFound(command.Id));
        }

        if (bank.Version != command.ExpectedVersion)
        {
            return Result.Fail(BankSupport.ChangedByAnotherUser());
        }

        repository.Remove(bank);
        return Result.Ok();
    }
}
