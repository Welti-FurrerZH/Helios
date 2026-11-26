using FluentResults;
using FluentValidation;
using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Address.Application.FilterTerms;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb höchstens die Id zurück;
// der Aufrufer lädt die Gruppe danach neu (GetFilterTermGroup) und erhält die gültige Marke.
//
// Gruppen werden wie im Altsystem weder frei angelegt noch gelöscht: Die Maske «Adresse»
// kennt genau die Gruppen 1 («Kategorie») und 2 («Branche»). Fehlen sie (Mandant ohne
// übernommene Daten), legt CreateStandardFilterTermGroups sie an.

// ---------------------------------------------------------------------------
// Die beiden Gruppen der Maske «Adresse» anlegen, soweit sie fehlen
// ---------------------------------------------------------------------------

/// <summary>
/// Legt die Gruppen 1 («Kategorie») und 2 («Branche») an, soweit es sie im Mandanten noch nicht
/// gibt. Vorhandene Gruppen bleiben unberührt; der Befehl lässt sich gefahrlos wiederholen.
/// </summary>
public sealed record CreateStandardFilterTermGroups : ICommand;

public sealed class CreateStandardFilterTermGroupsHandler(
    IFilterTermGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateStandardFilterTermGroups>
{
    public async Task<Result> Handle(CreateStandardFilterTermGroups command, CancellationToken cancellationToken)
    {
        var permission = FilterTermSupport.EnsurePermission(currentUser, FilterTermPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        // Auch gelöschte Gruppen zählen: Ihre Nummer bleibt belegt.
        var existing = await repository.ListIncludingDeletedAsync(cancellationToken);

        foreach (var number in FilterTermGroup.StandardNumbers)
        {
            var present = existing.FirstOrDefault(group => group.Number == number);
            if (present is { IsDeleted: true })
            {
                return Result.Fail(new ConflictError(
                    $"Die Gruppe {number} ist gelöscht und kann hier nicht neu angelegt werden."));
            }

            if (present is not null)
            {
                continue;
            }

            try
            {
                var group = FilterTermGroup.Create(FilterTermGroupId.New(), number, FilterTermGroup.StandardNameOf(number));
                await repository.AddAsync(group, cancellationToken);
            }
            catch (DomainException exception)
            {
                return Result.Fail(BusinessRuleError.FromException(exception));
            }
        }

        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Gruppe ändern (nur der Name; die Nummer bleibt)
// ---------------------------------------------------------------------------

/// <param name="ExpectedVersion">Versionsmarke des Stands, auf dem die Änderung beruht.</param>
public sealed record UpdateFilterTermGroup(Guid Id, uint ExpectedVersion, string Name) : ICommand;

public sealed class UpdateFilterTermGroupValidator : AbstractValidator<UpdateFilterTermGroup>
{
    public UpdateFilterTermGroupValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(FilterTermRules.GroupNameRequiredMessage)
            .MaximumLength(FilterTermGroup.NameMaxLength);
    }
}

public sealed class UpdateFilterTermGroupHandler(
    IFilterTermGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateFilterTermGroup>
{
    public async Task<Result> Handle(UpdateFilterTermGroup command, CancellationToken cancellationToken)
    {
        var permission = FilterTermSupport.EnsurePermission(currentUser, FilterTermPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(FilterTermGroupId.From(command.Id), cancellationToken);
        if (group is null)
        {
            return Result.Fail(FilterTermSupport.GroupNotFound(command.Id));
        }

        if (group.Version != command.ExpectedVersion)
        {
            return Result.Fail(FilterTermSupport.ChangedByAnotherUser("Die Gruppe"));
        }

        try
        {
            group.Rename(command.Name);

            repository.Update(group);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Begriff hinzufügen (Altsystem: Menü Neu)
// ---------------------------------------------------------------------------

public sealed record AddFilterTerm(Guid GroupId, string Name) : ICommand<Guid>;

public sealed class AddFilterTermValidator : AbstractValidator<AddFilterTerm>
{
    public AddFilterTermValidator()
    {
        RuleFor(command => command.GroupId).NotEmpty();
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(FilterTermRules.TermNameRequiredMessage)
            .MaximumLength(FilterTerm.NameMaxLength);
    }
}

public sealed class AddFilterTermHandler(
    IFilterTermGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<AddFilterTerm, Guid>
{
    public async Task<Result<Guid>> Handle(AddFilterTerm command, CancellationToken cancellationToken)
    {
        var permission = FilterTermSupport.EnsurePermission(currentUser, FilterTermPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(FilterTermGroupId.From(command.GroupId), cancellationToken);
        if (group is null)
        {
            return Result.Fail<Guid>(FilterTermSupport.GroupNotFound(command.GroupId));
        }

        try
        {
            var term = group.AddTerm(FilterTermId.New(), command.Name);

            repository.Update(group);
            return Result.Ok(term.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Begriff ändern (der Text; die Id bleibt, Adressen zeigen danach den neuen Text)
// ---------------------------------------------------------------------------

/// <param name="ExpectedVersion">Versionsmarke des Begriffs, auf der die Änderung beruht.</param>
public sealed record UpdateFilterTerm(Guid GroupId, Guid TermId, uint ExpectedVersion, string Name) : ICommand;

public sealed class UpdateFilterTermValidator : AbstractValidator<UpdateFilterTerm>
{
    public UpdateFilterTermValidator()
    {
        RuleFor(command => command.GroupId).NotEmpty();
        RuleFor(command => command.TermId).NotEmpty();
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(FilterTermRules.TermNameRequiredMessage)
            .MaximumLength(FilterTerm.NameMaxLength);
    }
}

public sealed class UpdateFilterTermHandler(
    IFilterTermGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateFilterTerm>
{
    public async Task<Result> Handle(UpdateFilterTerm command, CancellationToken cancellationToken)
    {
        var permission = FilterTermSupport.EnsurePermission(currentUser, FilterTermPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(FilterTermGroupId.From(command.GroupId), cancellationToken);
        if (group is null)
        {
            return Result.Fail(FilterTermSupport.GroupNotFound(command.GroupId));
        }

        var termId = FilterTermId.From(command.TermId);
        var existing = group.ActiveTerms.FirstOrDefault(term => term.Id == termId);
        if (existing is null)
        {
            return Result.Fail(FilterTermSupport.TermNotFound(command.TermId));
        }

        if (existing.Version != command.ExpectedVersion)
        {
            return Result.Fail(FilterTermSupport.ChangedByAnotherUser("Der Filterbegriff"));
        }

        try
        {
            group.RenameTerm(termId, command.Name);

            repository.Update(group);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Begriff löschen (bleibt als Historie erhalten; Adressen zeigen ihn weiterhin)
// ---------------------------------------------------------------------------

public sealed record DeleteFilterTerm(Guid GroupId, Guid TermId, uint ExpectedVersion) : ICommand;

public sealed class DeleteFilterTermValidator : AbstractValidator<DeleteFilterTerm>
{
    public DeleteFilterTermValidator()
    {
        RuleFor(command => command.GroupId).NotEmpty();
        RuleFor(command => command.TermId).NotEmpty();
    }
}

public sealed class DeleteFilterTermHandler(
    IFilterTermGroupRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteFilterTerm>
{
    public async Task<Result> Handle(DeleteFilterTerm command, CancellationToken cancellationToken)
    {
        var permission = FilterTermSupport.EnsurePermission(currentUser, FilterTermPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(FilterTermGroupId.From(command.GroupId), cancellationToken);
        if (group is null)
        {
            return Result.Fail(FilterTermSupport.GroupNotFound(command.GroupId));
        }

        var termId = FilterTermId.From(command.TermId);
        var existing = group.ActiveTerms.FirstOrDefault(term => term.Id == termId);
        if (existing is null)
        {
            return Result.Fail(FilterTermSupport.TermNotFound(command.TermId));
        }

        if (existing.Version != command.ExpectedVersion)
        {
            return Result.Fail(FilterTermSupport.ChangedByAnotherUser("Der Filterbegriff"));
        }

        // ====================================================================================
        // OFFEN – VERWENDUNG IN ADRESSEN (sobald es die Maske «Adresse» gibt):
        // Hier ist zu prüfen, ob Adressen den Begriff noch tragen (Felder «Kategorie» und
        // «Branche»). Das Altsystem prüft nichts: Der Begriff verschwindet aus der Auswahl,
        // bleibt aber an den Adressen stehen und wird dort weiter angezeigt
        // (usp_ADDR_GetAddress liest tblTextFilter ohne dbStatus). Dasselbe leistet hier das
        // Soft Delete zusammen mit ListFilterTermOptions(IncludeDeleted: true).
        // Zu entscheiden ist dann: Löschen ablehnen, solange Adressen den Begriff tragen, oder
        // die Anzahl betroffener Adressen melden und mit Bestätigung löschen.
        // ====================================================================================

        group.RemoveTerm(termId, clock.UtcNow, FilterTermSupport.ActorName(currentUser));
        repository.Update(group);
        return Result.Ok();
    }
}
