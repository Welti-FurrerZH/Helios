using FluentResults;
using FluentValidation;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.Agencies;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Agentur danach neu (GetAgency) und erhält die gültige Marke.

/// <summary>Eingaben der Maske «Agentur Kontakt», gemeinsam für Anlegen und Ändern.</summary>
/// <param name="Name">Name der Agentur (Feld «Agentur»); Pflicht.</param>
/// <param name="ContactName">Ansprechperson oder Namenszusatz (Feld «Name»).</param>
/// <param name="CountryId">Id eines Landes des Moduls Adresse; leer = kein Land.</param>
/// <param name="Email">Empfänger der Bestellungen; mehrere Adressen durch Strichpunkt oder Komma getrennt.</param>
/// <param name="MailText">Text der Bestell-Mail, reiner Text.</param>
/// <param name="SendTime">Versandzeit als <c>HH:mm</c>; leer = keine.</param>
/// <param name="DepartmentId">Id des Bereichs der Systemverwaltung; Pflicht.</param>
public sealed record AgencyInput(
    string Name,
    string? ContactName,
    string? Street,
    string? PostalCode,
    string? City,
    Guid? CountryId,
    string? Phone,
    string? Fax,
    string? Email,
    string? MailText,
    string? SendTime,
    bool IsActive,
    Guid? DepartmentId);

public sealed class AgencyInputValidator : AbstractValidator<AgencyInput>
{
    public AgencyInputValidator()
    {
        RuleFor(input => input.Name)
            .NotEmpty().WithMessage(AgencySupport.NameRequiredMessage)
            .MaximumLength(Agency.NameMaxLength);
        RuleFor(input => input.ContactName).MaximumLength(Agency.ContactNameMaxLength);
        RuleFor(input => input.Street).MaximumLength(Agency.StreetMaxLength);
        RuleFor(input => input.PostalCode).MaximumLength(Agency.PostalCodeMaxLength);
        RuleFor(input => input.City).MaximumLength(Agency.CityMaxLength);
        RuleFor(input => input.CountryId)
            .Must(id => id != Guid.Empty).WithMessage(AgencySupport.CountryInvalidMessage);
        RuleFor(input => input.Phone).MaximumLength(Agency.PhoneMaxLength);
        RuleFor(input => input.Fax).MaximumLength(Agency.PhoneMaxLength);
        RuleFor(input => input.Email)
            .MaximumLength(Agency.EmailMaxLength)
            .Must(AgencySupport.IsEmail).WithMessage(AgencySupport.EmailInvalidMessage);
        RuleFor(input => input.MailText).MaximumLength(Agency.MailTextMaxLength);
        RuleFor(input => input.SendTime)
            .Must(AgencySupport.IsSendTime).WithMessage(AgencySupport.SendTimeInvalidMessage);

        // Im Altsystem setzte die Maske den Bereich des Benutzers ein; ohne Bereich wäre die
        // Agentur in keiner Liste erschienen.
        RuleFor(input => input.DepartmentId)
            .Must(id => id is { } value && value != Guid.Empty).WithMessage(AgencySupport.DepartmentRequiredMessage);
    }
}

internal static class AgencyInputMapping
{
    /// <summary>Die Eingaben in der Form der Domäne. Die Versandzeit ist vom Validator bereits geprüft.</summary>
    public static AgencyDetails ToDetails(this AgencyInput input)
    {
        var sendTime = AgencySupport.TryParseSendTime(input.SendTime, out var parsed) ? parsed : null;

        return new AgencyDetails(
            input.Name,
            input.ContactName,
            input.Street,
            input.PostalCode,
            input.City,
            input.CountryId,
            input.Phone,
            input.Fax,
            input.Email,
            input.MailText,
            sendTime,
            input.IsActive,
            input.DepartmentId);
    }
}

// ---------------------------------------------------------------------------
// Agentur anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateAgency(AgencyInput Data) : ICommand<Guid>;

public sealed class CreateAgencyValidator : AbstractValidator<CreateAgency>
{
    public CreateAgencyValidator()
    {
        RuleFor(command => command.Data).NotNull().SetValidator(new AgencyInputValidator());
    }
}

public sealed class CreateAgencyHandler(
    IAgencyRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateAgency, Guid>
{
    public async Task<Result<Guid>> Handle(CreateAgency command, CancellationToken cancellationToken)
    {
        var permission = AgencySupport.EnsurePermission(currentUser, AgencyPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var agencies = await repository.ListAsync(cancellationToken);

        var duplicate = AgencySupport.FindNameConflict(agencies, command.Data.Name, command.Data.DepartmentId, null);
        if (duplicate is not null)
        {
            return Result.Fail<Guid>(duplicate);
        }

        try
        {
            var agency = Agency.Create(AgencyId.New(), command.Data.ToDetails());

            await repository.AddAsync(agency, cancellationToken);
            return Result.Ok(agency.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Agentur ändern
// ---------------------------------------------------------------------------

public sealed record UpdateAgency(Guid Id, uint ExpectedVersion, AgencyInput Data) : ICommand;

public sealed class UpdateAgencyValidator : AbstractValidator<UpdateAgency>
{
    public UpdateAgencyValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new AgencyInputValidator());
    }
}

public sealed class UpdateAgencyHandler(
    IAgencyRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateAgency>
{
    public async Task<Result> Handle(UpdateAgency command, CancellationToken cancellationToken)
    {
        var permission = AgencySupport.EnsurePermission(currentUser, AgencyPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var agency = await repository.GetByIdAsync(AgencyId.From(command.Id), cancellationToken);
        if (agency is null)
        {
            return Result.Fail(AgencySupport.AgencyNotFound(command.Id));
        }

        if (agency.Version != command.ExpectedVersion)
        {
            return Result.Fail(AgencySupport.ChangedByAnotherUser());
        }

        var agencies = await repository.ListAsync(cancellationToken);

        var duplicate = AgencySupport.FindNameConflict(agencies, command.Data.Name, command.Data.DepartmentId, agency.Id);
        if (duplicate is not null)
        {
            return Result.Fail(duplicate);
        }

        // Agenturmitarbeiter und Agenturfahrzeuge tragen selbst einen Bereich. Wechselte die Agentur
        // den Bereich, blieben sie im alten zurück, und die Bestellung fände sie nicht mehr. Eine
        // migrierte Agentur ohne Bereich darf ihren ersten Bereich erhalten.
        if (agency.DepartmentId is not null && command.Data.DepartmentId != agency.DepartmentId)
        {
            var users = await AgencySupport.FindUsesAsync(repository, agency.Id, cancellationToken);
            if (users is not null)
            {
                return Result.Fail(new ConflictError(
                    $"Die Agentur ist noch {users} zugeordnet; ihr Bereich kann deshalb nicht gewechselt werden. "
                    + "Bitte zuerst in den Masken «Agenturmitarbeiter» und «Agenturfahrzeug» eine andere Agentur zuweisen."));
            }
        }

        try
        {
            agency.Change(command.Data.ToDetails());

            repository.Update(agency);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Agentur löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteAgency(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteAgencyValidator : AbstractValidator<DeleteAgency>
{
    public DeleteAgencyValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteAgencyHandler(
    IAgencyRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteAgency>
{
    public async Task<Result> Handle(DeleteAgency command, CancellationToken cancellationToken)
    {
        var permission = AgencySupport.EnsurePermission(currentUser, AgencyPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var agency = await repository.GetByIdAsync(AgencyId.From(command.Id), cancellationToken);
        if (agency is null)
        {
            return Result.Fail(AgencySupport.AgencyNotFound(command.Id));
        }

        if (agency.Version != command.ExpectedVersion)
        {
            return Result.Fail(AgencySupport.ChangedByAnotherUser());
        }

        // Eine Agentur, auf die noch verwiesen wird, wird nicht gelöscht. Das Altsystem löschte ohne
        // Prüfung; Agenturmitarbeiter und Agenturfahrzeuge zeigten dann auf eine gelöschte Agentur.
        var users = await AgencySupport.FindUsesAsync(repository, agency.Id, cancellationToken);
        if (users is not null)
        {
            return Result.Fail(new ConflictError(
                $"Die Agentur ist noch {users} zugeordnet und kann nicht gelöscht werden. "
                + "Bitte zuerst in den Masken «Agenturmitarbeiter» und «Agenturfahrzeug» eine andere Agentur zuweisen."));
        }

        // Hinweis: Bestellungen, die auf die Agentur verweisen, behalten ihren Verweis (wie im
        // Altsystem). Sobald die Maske «Agentur Bestellung» gebaut ist, gehört hier die Prüfung
        // auf Verwendung hin.
        repository.Remove(agency);
        return Result.Ok();
    }
}
