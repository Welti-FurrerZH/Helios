using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Application.CalculationTemplates;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt das Schema danach neu (GetCalculationTemplate) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// Schema anlegen (Altsystem: Neu, Speichern; auch «Schema kopieren»)
// ---------------------------------------------------------------------------

/// <summary>Legt ein Kalkulationsschema samt den mitgegebenen Zeilen an.</summary>
public sealed record CreateCalculationTemplate(CalculationTemplateInput Data) : ICommand<Guid>;

public sealed class CreateCalculationTemplateValidator : AbstractValidator<CreateCalculationTemplate>
{
    public CreateCalculationTemplateValidator()
    {
        RuleFor(command => command.Data).NotNull().SetValidator(new CalculationTemplateInputValidator());
    }
}

public sealed class CreateCalculationTemplateHandler(
    ICalculationTemplateRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<CreateCalculationTemplate, Guid>
{
    public async Task<Result<Guid>> Handle(CreateCalculationTemplate command, CancellationToken cancellationToken)
    {
        var permission = CalculationTemplateSupport.EnsurePermission(currentUser, CalculationTemplatePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        try
        {
            var template = CalculationTemplate.Create(
                CalculationTemplateId.New(),
                command.Data.Name,
                command.Data.CarrierTypeNumber);

            // Ein neues Schema hat noch keine Zeilen: Eine Id in der Eingabe kann nur falsch sein.
            var lineError = CalculationTemplateSupport.CheckLines(template, command.Data, currentUser);
            if (lineError is not null)
            {
                return Result.Fail<Guid>(lineError);
            }

            CalculationTemplateSupport.ApplyLines(
                template,
                command.Data,
                clock.UtcNow,
                CalculationTemplateSupport.ActorName(currentUser));

            await repository.AddAsync(template, cancellationToken);
            return Result.Ok(template.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Schema ändern (Altsystem: Speichern; Schema und Zeilen in einem Zug)
// ---------------------------------------------------------------------------

/// <summary>
/// Ändert das Schema und seine Zeilen. Zeilen, die in der Eingabe fehlen, werden gelöscht;
/// dafür ist zusätzlich das Löschrecht nötig.
/// </summary>
public sealed record UpdateCalculationTemplate(Guid Id, uint ExpectedVersion, CalculationTemplateInput Data) : ICommand;

public sealed class UpdateCalculationTemplateValidator : AbstractValidator<UpdateCalculationTemplate>
{
    public UpdateCalculationTemplateValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new CalculationTemplateInputValidator());
    }
}

public sealed class UpdateCalculationTemplateHandler(
    ICalculationTemplateRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<UpdateCalculationTemplate>
{
    public async Task<Result> Handle(UpdateCalculationTemplate command, CancellationToken cancellationToken)
    {
        var permission = CalculationTemplateSupport.EnsurePermission(currentUser, CalculationTemplatePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var template = await repository.GetByIdAsync(CalculationTemplateId.From(command.Id), cancellationToken);
        if (template is null)
        {
            return Result.Fail(CalculationTemplateSupport.TemplateNotFound(command.Id));
        }

        if (template.Version != command.ExpectedVersion)
        {
            return Result.Fail(CalculationTemplateSupport.ChangedByAnotherUser());
        }

        // Erst prüfen, dann ändern: Eine abgelehnte Eingabe lässt das geladene Schema unberührt.
        var lineError = CalculationTemplateSupport.CheckLines(template, command.Data, currentUser);
        if (lineError is not null)
        {
            return Result.Fail(lineError);
        }

        try
        {
            template.Change(command.Data.Name, command.Data.CarrierTypeNumber);
            CalculationTemplateSupport.ApplyLines(
                template,
                command.Data,
                clock.UtcNow,
                CalculationTemplateSupport.ActorName(currentUser));

            repository.Update(template);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Schema löschen (bleibt mit seinen Zeilen als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteCalculationTemplate(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteCalculationTemplateValidator : AbstractValidator<DeleteCalculationTemplate>
{
    public DeleteCalculationTemplateValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteCalculationTemplateHandler(
    ICalculationTemplateRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteCalculationTemplate>
{
    public async Task<Result> Handle(DeleteCalculationTemplate command, CancellationToken cancellationToken)
    {
        var permission = CalculationTemplateSupport.EnsurePermission(currentUser, CalculationTemplatePermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var template = await repository.GetByIdAsync(CalculationTemplateId.From(command.Id), cancellationToken);
        if (template is null)
        {
            return Result.Fail(CalculationTemplateSupport.TemplateNotFound(command.Id));
        }

        if (template.Version != command.ExpectedVersion)
        {
            return Result.Fail(CalculationTemplateSupport.ChangedByAnotherUser());
        }

        // Keine Löschsperre nötig: Die Offerte kopiert die Zeilen des Schemas beim «Hinzufügen» in
        // ihre eigene Kalkulation. Eine bestehende Kalkulation braucht das Schema danach nicht mehr;
        // ihr Verweis auf die Zeile des Schemas dient nur der Herkunft.
        template.RemoveAllLines(clock.UtcNow, CalculationTemplateSupport.ActorName(currentUser));
        repository.Remove(template);
        return Result.Ok();
    }
}
