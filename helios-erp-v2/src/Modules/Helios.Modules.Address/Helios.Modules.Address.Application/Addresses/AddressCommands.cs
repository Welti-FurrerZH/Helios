using FluentResults;
using FluentValidation;
using Helios.Modules.Address.Domain.Addresses;
using Helios.Modules.Address.Domain.Countries;
using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Address.Application.Addresses;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Adresse danach neu (GetAddress) und erhält die gültige Marke.
//
// Eine Adresse wird mit ihren Kontaktpersonen als Ganzes gespeichert (Altsystem: SaveAddress
// schreibt tblAddress und tblAddressContact gemeinsam).

// ---------------------------------------------------------------------------
// Adresse anlegen (Altsystem: Menü Neu > Adresse, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateAddress(AddressInput Data) : ICommand<Guid>;

public sealed class CreateAddressValidator : AbstractValidator<CreateAddress>
{
    public CreateAddressValidator()
    {
        RuleFor(command => command.Data).NotNull().SetValidator(new AddressInputValidator());
    }
}

public sealed class CreateAddressHandler(
    IAddressEntryRepository repository,
    ISalutationRepository salutations,
    ICountryRepository countries,
    IFilterTermGroupRepository filterTerms,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<CreateAddress, Guid>
{
    public async Task<Result<Guid>> Handle(CreateAddress command, CancellationToken cancellationToken)
    {
        var permission = AddressSupport.EnsurePermission(currentUser, AddressPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var references = await AddressSupport.CheckReferencesAsync(command.Data, salutations, countries, filterTerms, cancellationToken);
        if (references.IsFailed)
        {
            return references;
        }

        if (command.Data.Contacts.Any(contact => contact.Id is { } id && id != Guid.Empty))
        {
            return Result.Fail<Guid>(new ValidationError("Data.Contacts", "Eine neue Adresse kann keine bestehende Kontaktperson tragen."));
        }

        // «Aktiv» setzt nur ein Administrator. Für alle anderen gilt beim Anlegen die Vorgabe.
        var input = AddressSupport.MayChangeActive(currentUser) ? command.Data : AddressSupport.WithDefaultActive(command.Data);

        try
        {
            // Die Nummer vergibt das System. Vergeben zwei gleichzeitige Anfragen dieselbe
            // Nummer, lässt der eindeutige Index nur eine zu; die zweite erhält einen Konflikt.
            var number = await repository.NextNumberAsync(cancellationToken);
            var address = AddressEntry.Create(AddressEntryId.New(), number, input.ToData());
            address.SyncContacts(input.ToContactChanges(), clock.UtcNow, AddressSupport.ActorName(currentUser));

            await repository.AddAsync(address, cancellationToken);
            return Result.Ok(address.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Adresse ändern
// ---------------------------------------------------------------------------

/// <param name="ExpectedVersion">Versionsmarke des Stands, auf dem die Änderung beruht.</param>
/// <param name="Data">Alle Angaben; Kontaktpersonen, die fehlen, werden gelöscht.</param>
public sealed record UpdateAddress(Guid Id, uint ExpectedVersion, AddressInput Data) : ICommand;

public sealed class UpdateAddressValidator : AbstractValidator<UpdateAddress>
{
    public UpdateAddressValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new AddressInputValidator());
    }
}

public sealed class UpdateAddressHandler(
    IAddressEntryRepository repository,
    ISalutationRepository salutations,
    ICountryRepository countries,
    IFilterTermGroupRepository filterTerms,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<UpdateAddress>
{
    public async Task<Result> Handle(UpdateAddress command, CancellationToken cancellationToken)
    {
        var permission = AddressSupport.EnsurePermission(currentUser, AddressPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var address = await repository.GetByIdAsync(AddressEntryId.From(command.Id), cancellationToken);
        if (address is null)
        {
            return Result.Fail(AddressSupport.AddressNotFound(command.Id));
        }

        if (address.Version != command.ExpectedVersion)
        {
            return Result.Fail(AddressSupport.ChangedByAnotherUser());
        }

        var references = await AddressSupport.CheckReferencesAsync(command.Data, salutations, countries, filterTerms, cancellationToken);
        if (references.IsFailed)
        {
            return references;
        }

        // «Aktiv» der Adresse und ihrer Kontaktpersonen ändert nur ein Administrator (wie im
        // Altsystem, dort aber nur in der Maske).
        var input = command.Data;
        if (!AddressSupport.MayChangeActive(currentUser))
        {
            var kept = AddressSupport.KeepActive(input, address);
            if (kept.IsFailed)
            {
                return Result.Fail(kept.Errors);
            }

            input = kept.Value;
        }

        try
        {
            // Zuerst die Kontaktpersonen: Sie werden als Ganzes geprüft, bevor etwas geändert wird.
            address.SyncContacts(input.ToContactChanges(), clock.UtcNow, AddressSupport.ActorName(currentUser));
            address.Change(input.ToData());

            repository.Update(address);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Adresse löschen (bleibt als Historie erhalten; bestehende Verweise bleiben lesbar)
// ---------------------------------------------------------------------------

public sealed record DeleteAddress(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteAddressValidator : AbstractValidator<DeleteAddress>
{
    public DeleteAddressValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteAddressHandler(
    IAddressEntryRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteAddress>
{
    public async Task<Result> Handle(DeleteAddress command, CancellationToken cancellationToken)
    {
        var permission = AddressSupport.EnsurePermission(currentUser, AddressPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var address = await repository.GetByIdAsync(AddressEntryId.From(command.Id), cancellationToken);
        if (address is null)
        {
            return Result.Fail(AddressSupport.AddressNotFound(command.Id));
        }

        if (address.Version != command.ExpectedVersion)
        {
            return Result.Fail(AddressSupport.ChangedByAnotherUser());
        }

        // ====================================================================================
        // OFFEN – VERWENDUNG IN ANDEREN MODULEN (sobald es Kunde, Mitarbeiter, Offerte, Auftrag
        // und Rechnung gibt):
        // Das Altsystem löscht eine Adresse ohne Prüfung; Kunde und Dokumente behalten den
        // Verweis und zeigen eine Adresse, die in keiner Auswahl mehr steht. Dasselbe leistet
        // hier das Soft Delete zusammen mit GetAddressOption (liefert auch Gelöschte).
        // Zu entscheiden ist dann: Löschen ablehnen, solange ein Kunde auf die Adresse zeigt
        // (dafür meldet das Modul Kunde die Verwendung über eine Schnittstelle des gemeinsamen
        // Kerns), oder nur «Aktiv» entfernen.
        // ====================================================================================

        repository.Remove(address);
        return Result.Ok();
    }
}
