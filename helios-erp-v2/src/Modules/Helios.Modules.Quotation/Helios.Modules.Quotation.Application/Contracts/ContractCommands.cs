using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Application.Contracts;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt den Vertrag danach neu (GetContract) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// Vertrag anlegen (Altsystem: Menü Neu > Gruppe bzw. Neu > Textblock, Speichern)
// ---------------------------------------------------------------------------

/// <summary>Legt einen Vertrag samt den mitgegebenen Textblöcken an.</summary>
public sealed record CreateContract(ContractInput Data) : ICommand<Guid>;

public sealed class CreateContractValidator : AbstractValidator<CreateContract>
{
    public CreateContractValidator()
    {
        RuleFor(command => command.Data).NotNull().SetValidator(new ContractInputValidator());
    }
}

public sealed class CreateContractHandler(
    IContractRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<CreateContract, Guid>
{
    public async Task<Result<Guid>> Handle(CreateContract command, CancellationToken cancellationToken)
    {
        var permission = ContractSupport.EnsurePermission(currentUser, ContractPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        try
        {
            var contract = Contract.Create(
                ContractId.New(),
                command.Data.SortOrder,
                command.Data.Name,
                command.Data.DepartmentId);

            // Ein neuer Vertrag hat noch keine Textblöcke: Eine Id in der Eingabe kann nur falsch sein.
            var blockError = ContractSupport.CheckBlocks(contract, command.Data, currentUser);
            if (blockError is not null)
            {
                return Result.Fail<Guid>(blockError);
            }

            ContractSupport.ApplyBlocks(contract, command.Data, clock.UtcNow, ContractSupport.ActorName(currentUser));

            await repository.AddAsync(contract, cancellationToken);
            return Result.Ok(contract.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Vertrag ändern (Altsystem: Speichern; Gruppe und Textblöcke in einem Zug)
// ---------------------------------------------------------------------------

/// <summary>
/// Ändert den Vertrag und seine Textblöcke. Textblöcke, die in der Eingabe fehlen, werden
/// gelöscht; dafür ist zusätzlich das Löschrecht nötig.
/// </summary>
public sealed record UpdateContract(Guid Id, uint ExpectedVersion, ContractInput Data) : ICommand;

public sealed class UpdateContractValidator : AbstractValidator<UpdateContract>
{
    public UpdateContractValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new ContractInputValidator());
    }
}

public sealed class UpdateContractHandler(
    IContractRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<UpdateContract>
{
    public async Task<Result> Handle(UpdateContract command, CancellationToken cancellationToken)
    {
        var permission = ContractSupport.EnsurePermission(currentUser, ContractPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var contract = await repository.GetByIdAsync(ContractId.From(command.Id), cancellationToken);
        if (contract is null)
        {
            return Result.Fail(ContractSupport.ContractNotFound(command.Id));
        }

        if (contract.Version != command.ExpectedVersion)
        {
            return Result.Fail(ContractSupport.ChangedByAnotherUser());
        }

        // Erst prüfen, dann ändern: Eine abgelehnte Eingabe lässt den geladenen Vertrag unberührt.
        var blockError = ContractSupport.CheckBlocks(contract, command.Data, currentUser);
        if (blockError is not null)
        {
            return Result.Fail(blockError);
        }

        try
        {
            contract.Change(command.Data.SortOrder, command.Data.Name, command.Data.DepartmentId);
            ContractSupport.ApplyBlocks(contract, command.Data, clock.UtcNow, ContractSupport.ActorName(currentUser));

            repository.Update(contract);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Vertrag löschen (bleibt mit seinen Textblöcken als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteContract(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteContractValidator : AbstractValidator<DeleteContract>
{
    public DeleteContractValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteContractHandler(
    IContractRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteContract>
{
    public async Task<Result> Handle(DeleteContract command, CancellationToken cancellationToken)
    {
        var permission = ContractSupport.EnsurePermission(currentUser, ContractPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var contract = await repository.GetByIdAsync(ContractId.From(command.Id), cancellationToken);
        if (contract is null)
        {
            return Result.Fail(ContractSupport.ContractNotFound(command.Id));
        }

        if (contract.Version != command.ExpectedVersion)
        {
            return Result.Fail(ContractSupport.ChangedByAnotherUser());
        }

        // ===================================================================================
        // OFFEN – LÖSCHSPERRE «VERTRAG WIRD NOCH VERWENDET»
        // Die Maske «Vorlage» (Altsystem tblTemplate.intContractID / intContractDetailID) verweist
        // auf einen Vertrag und einen seiner Textblöcke. Sobald es die Vorlagen gibt, gehört HIER
        // (und beim Löschen eines einzelnen Textblocks in ContractSupport.CheckBlocks) die Prüfung
        // hin, ob noch eine Vorlage darauf verweist; dann ein ConflictError mit der Anzahl. Das
        // Altsystem prüft das nicht: Eine Vorlage druckt dann stillschweigend keinen Vertragstext.
        // ===================================================================================
        contract.RemoveAllBlocks(clock.UtcNow, ContractSupport.ActorName(currentUser));
        repository.Remove(contract);
        return Result.Ok();
    }
}
