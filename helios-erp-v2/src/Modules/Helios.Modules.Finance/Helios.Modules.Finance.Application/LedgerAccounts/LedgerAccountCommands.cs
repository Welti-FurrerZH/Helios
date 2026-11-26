using FluentResults;
using FluentValidation;
using Helios.Modules.Finance.Domain.LedgerAccounts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Finance.Application.LedgerAccounts;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt das Konto danach neu (GetLedgerAccount) und erhält die gültige Marke.
//
// Hinweis zu Typ und Bereich: Gespeichert werden die Nummer eines Werts des zentralen Typs
// «Kontoart» (Gruppenschlüssel 1152) und die Id eines Bereichs. Beide gehören zum Modul
// Systemverwaltung, das das Modul Finanzen nicht kennt; geprüft wird hier nur die Form (Nummer
// nicht negativ, Id nicht leer). Ob es Wert und Bereich gibt, kann erst ein
// modulübergreifender Vertrag prüfen.

// ---------------------------------------------------------------------------
// Buchungskonto anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateLedgerAccount(
    string AccountNumber,
    string? Description,
    int TypeNumber,
    Guid? DepartmentId) : ICommand<Guid>;

public sealed class CreateLedgerAccountValidator : AbstractValidator<CreateLedgerAccount>
{
    public CreateLedgerAccountValidator()
    {
        RuleFor(command => command.AccountNumber)
            .NotEmpty().WithMessage(LedgerAccountSupport.AccountNumberRequiredMessage)
            .MaximumLength(LedgerAccount.AccountNumberMaxLength);
        RuleFor(command => command.Description).MaximumLength(LedgerAccount.DescriptionMaxLength);
        RuleFor(command => command.TypeNumber)
            .GreaterThanOrEqualTo(0).WithMessage(LedgerAccountSupport.TypeNotNegativeMessage);
        RuleFor(command => command.DepartmentId)
            .Must(departmentId => departmentId != Guid.Empty).WithMessage(LedgerAccountSupport.DepartmentInvalidMessage);
    }
}

public sealed class CreateLedgerAccountHandler(
    ILedgerAccountRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateLedgerAccount, Guid>
{
    public async Task<Result<Guid>> Handle(CreateLedgerAccount command, CancellationToken cancellationToken)
    {
        var permission = LedgerAccountSupport.EnsurePermission(currentUser, LedgerAccountPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var duplicate = await LedgerAccountSupport.FindNumberConflictAsync(
            repository, command.AccountNumber, command.TypeNumber, command.DepartmentId, null, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail<Guid>(duplicate);
        }

        try
        {
            var account = LedgerAccount.Create(
                LedgerAccountId.New(),
                command.AccountNumber,
                command.Description,
                command.TypeNumber,
                command.DepartmentId);

            await repository.AddAsync(account, cancellationToken);
            return Result.Ok(account.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Buchungskonto ändern
// ---------------------------------------------------------------------------

public sealed record UpdateLedgerAccount(
    Guid Id,
    uint ExpectedVersion,
    string AccountNumber,
    string? Description,
    int TypeNumber,
    Guid? DepartmentId) : ICommand;

public sealed class UpdateLedgerAccountValidator : AbstractValidator<UpdateLedgerAccount>
{
    public UpdateLedgerAccountValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.AccountNumber)
            .NotEmpty().WithMessage(LedgerAccountSupport.AccountNumberRequiredMessage)
            .MaximumLength(LedgerAccount.AccountNumberMaxLength);
        RuleFor(command => command.Description).MaximumLength(LedgerAccount.DescriptionMaxLength);
        RuleFor(command => command.TypeNumber)
            .GreaterThanOrEqualTo(0).WithMessage(LedgerAccountSupport.TypeNotNegativeMessage);
        RuleFor(command => command.DepartmentId)
            .Must(departmentId => departmentId != Guid.Empty).WithMessage(LedgerAccountSupport.DepartmentInvalidMessage);
    }
}

public sealed class UpdateLedgerAccountHandler(
    ILedgerAccountRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateLedgerAccount>
{
    public async Task<Result> Handle(UpdateLedgerAccount command, CancellationToken cancellationToken)
    {
        var permission = LedgerAccountSupport.EnsurePermission(currentUser, LedgerAccountPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var account = await repository.GetByIdAsync(LedgerAccountId.From(command.Id), cancellationToken);
        if (account is null)
        {
            return Result.Fail(LedgerAccountSupport.AccountNotFound(command.Id));
        }

        if (account.Version != command.ExpectedVersion)
        {
            return Result.Fail(LedgerAccountSupport.ChangedByAnotherUser());
        }

        var duplicate = await LedgerAccountSupport.FindNumberConflictAsync(
            repository, command.AccountNumber, command.TypeNumber, command.DepartmentId, account.Id, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail(duplicate);
        }

        try
        {
            account.Change(command.AccountNumber, command.Description, command.TypeNumber, command.DepartmentId);

            repository.Update(account);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Buchungskonto löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteLedgerAccount(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteLedgerAccountValidator : AbstractValidator<DeleteLedgerAccount>
{
    public DeleteLedgerAccountValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteLedgerAccountHandler(
    ILedgerAccountRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteLedgerAccount>
{
    public async Task<Result> Handle(DeleteLedgerAccount command, CancellationToken cancellationToken)
    {
        var permission = LedgerAccountSupport.EnsurePermission(currentUser, LedgerAccountPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var account = await repository.GetByIdAsync(LedgerAccountId.From(command.Id), cancellationToken);
        if (account is null)
        {
            return Result.Fail(LedgerAccountSupport.AccountNotFound(command.Id));
        }

        if (account.Version != command.ExpectedVersion)
        {
            return Result.Fail(LedgerAccountSupport.ChangedByAnotherUser());
        }

        // Hinweis: Artikel und Zusatzleistungen, die auf das Konto verweisen, behalten ihren
        // Verweis (wie im Altsystem). Sobald die Masken «Artikel» und «Auftrag» gebaut sind,
        // gehört hier die Prüfung auf verwendende Datensätze hin.
        repository.Remove(account);
        return Result.Ok();
    }
}
