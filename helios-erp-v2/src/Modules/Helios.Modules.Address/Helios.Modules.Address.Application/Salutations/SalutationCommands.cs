using FluentResults;
using FluentValidation;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Address.Application.Salutations;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Anrede danach neu (GetSalutation) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// Anrede anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

/// <param name="Name">Anrede auf Deutsch.</param>
/// <param name="LetterForm">Briefanrede auf Deutsch.</param>
/// <param name="IsImpersonal">Unpersönliche Anrede: Briefanrede ohne Namen, keine Anrede im Adressblock.</param>
/// <param name="Translations">Übersetzungen (fr, it, en); leer, wenn es keine gibt.</param>
public sealed record CreateSalutation(
    string Name,
    string? LetterForm,
    bool IsImpersonal,
    IReadOnlyList<SalutationTranslationInput> Translations) : ICommand<Guid>, ISalutationInput;

public sealed class CreateSalutationValidator : SalutationInputValidator<CreateSalutation>;

public sealed class CreateSalutationHandler(
    ISalutationRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateSalutation, Guid>
{
    public async Task<Result<Guid>> Handle(CreateSalutation command, CancellationToken cancellationToken)
    {
        var permission = SalutationSupport.EnsurePermission(currentUser, SalutationPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        try
        {
            var salutation = Salutation.Create(
                SalutationId.New(),
                command.Name,
                command.LetterForm,
                command.IsImpersonal,
                SalutationSupport.ToTexts(command.Translations));

            await repository.AddAsync(salutation, cancellationToken);
            return Result.Ok(salutation.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Anrede ändern
// ---------------------------------------------------------------------------

/// <param name="ExpectedVersion">Versionsmarke des Stands, auf dem die Änderung beruht.</param>
/// <param name="Translations">Alle Übersetzungen; eine Sprache, die fehlt, verliert ihren Text.</param>
public sealed record UpdateSalutation(
    Guid Id,
    uint ExpectedVersion,
    string Name,
    string? LetterForm,
    bool IsImpersonal,
    IReadOnlyList<SalutationTranslationInput> Translations) : ICommand, ISalutationInput;

public sealed class UpdateSalutationValidator : SalutationInputValidator<UpdateSalutation>
{
    public UpdateSalutationValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class UpdateSalutationHandler(
    ISalutationRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateSalutation>
{
    public async Task<Result> Handle(UpdateSalutation command, CancellationToken cancellationToken)
    {
        var permission = SalutationSupport.EnsurePermission(currentUser, SalutationPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var salutation = await repository.GetByIdAsync(SalutationId.From(command.Id), cancellationToken);
        if (salutation is null)
        {
            return Result.Fail(SalutationSupport.SalutationNotFound(command.Id));
        }

        if (salutation.Version != command.ExpectedVersion)
        {
            return Result.Fail(SalutationSupport.ChangedByAnotherUser());
        }

        try
        {
            salutation.Change(
                command.Name,
                command.LetterForm,
                command.IsImpersonal,
                SalutationSupport.ToTexts(command.Translations));

            repository.Update(salutation);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Anrede löschen (bleibt als Historie erhalten; bestehende Verweise bleiben lesbar)
// ---------------------------------------------------------------------------

public sealed record DeleteSalutation(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteSalutationValidator : AbstractValidator<DeleteSalutation>
{
    public DeleteSalutationValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteSalutationHandler(
    ISalutationRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteSalutation>
{
    public async Task<Result> Handle(DeleteSalutation command, CancellationToken cancellationToken)
    {
        var permission = SalutationSupport.EnsurePermission(currentUser, SalutationPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var salutation = await repository.GetByIdAsync(SalutationId.From(command.Id), cancellationToken);
        if (salutation is null)
        {
            return Result.Fail(SalutationSupport.SalutationNotFound(command.Id));
        }

        if (salutation.Version != command.ExpectedVersion)
        {
            return Result.Fail(SalutationSupport.ChangedByAnotherUser());
        }

        repository.Remove(salutation);
        return Result.Ok();
    }
}
