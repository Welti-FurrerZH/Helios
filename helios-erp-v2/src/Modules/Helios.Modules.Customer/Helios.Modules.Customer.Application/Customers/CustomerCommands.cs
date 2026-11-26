using FluentResults;
using FluentValidation;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Customer.Application.Customers;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim Speichern,
// das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück; der Aufrufer lädt den
// Kunden danach neu (GetCustomer) und erhält die gültige Marke.
//
// Hinweis zu den Verweisen: Adressen (Kunden-, Rechnungs-, Liefer- und Abholadresse), Bereich,
// Währung und Bank gehören zu anderen Modulen. Das
// Modul Kunden kennt sie nicht und prüft deshalb nicht, ob es sie gibt; die Maske bietet nur
// vorhandene Einträge an. Die Kundengruppe liegt im selben Modul und wird geprüft.

// ---------------------------------------------------------------------------
// Kunde anlegen (Altsystem: Menü Neu mit usp_CUST_NewCustomer, dann Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateCustomer(CustomerInput Data) : ICommand<Guid>;

public sealed class CreateCustomerValidator : AbstractValidator<CreateCustomer>
{
    public CreateCustomerValidator()
    {
        RuleFor(command => command.Data).NotNull().SetValidator(new CustomerInputValidator());
        RuleFor(command => command.Data.AddressId)
            .NotNull().WithMessage(CustomerSupport.AddressRequiredMessage)
            .When(command => command.Data is not null);
    }
}

public sealed class CreateCustomerHandler(
    ICustomerEntryRepository repository,
    ICustomerGroupRepository groups,
    ICurrentUser currentUser)
    : ICommandHandler<CreateCustomer, Guid>
{
    public async Task<Result<Guid>> Handle(CreateCustomer command, CancellationToken cancellationToken)
    {
        var permission = CustomerSupport.EnsurePermission(currentUser, CustomerPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var input = command.Data;
        if (input.AddressId is not { } addressId)
        {
            return Result.Fail<Guid>(new BusinessRuleError(CustomerSupport.AddressRequiredMessage));
        }

        var groupProblem = await CustomerSupport.FindGroupProblemAsync(groups, input.GroupId, null, cancellationToken);
        if (groupProblem is not null)
        {
            return Result.Fail<Guid>(groupProblem);
        }

        try
        {
            // Die Kundennummer vergibt der Server: eins mehr als die höchste. Vergeben zwei
            // Benutzer gleichzeitig dieselbe Nummer, weist der eindeutige Index den zweiten ab.
            var number = await repository.NextNumberAsync(cancellationToken);

            // «Aktiv» setzt nur ein Administrator. Für alle anderen gilt beim Anlegen die Vorgabe,
            // gleichgültig, was die Eingabe mitbringt.
            var data = CustomerSupport.ToData(input);
            if (!CustomerSupport.MayChangeActive(currentUser))
            {
                data = data with { IsActive = CustomerSupport.DefaultIsActive };
            }

            var customer = CustomerEntry.Create(CustomerEntryId.New(), number, data);
            customer.AssignAddress(addressId, input.AddressName, input.AddressNumber);

            await repository.AddAsync(customer, cancellationToken);
            return Result.Ok(customer.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Kunde ändern
// ---------------------------------------------------------------------------

public sealed record UpdateCustomer(Guid Id, uint ExpectedVersion, CustomerInput Data) : ICommand;

public sealed class UpdateCustomerValidator : AbstractValidator<UpdateCustomer>
{
    public UpdateCustomerValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new CustomerInputValidator());
    }
}

public sealed class UpdateCustomerHandler(
    ICustomerEntryRepository repository,
    ICustomerGroupRepository groups,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateCustomer>
{
    public async Task<Result> Handle(UpdateCustomer command, CancellationToken cancellationToken)
    {
        var permission = CustomerSupport.EnsurePermission(currentUser, CustomerPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var customer = await repository.GetByIdAsync(CustomerEntryId.From(command.Id), cancellationToken);
        if (customer is null)
        {
            return Result.Fail(CustomerSupport.CustomerNotFound(command.Id));
        }

        if (customer.Version != command.ExpectedVersion)
        {
            return Result.Fail(CustomerSupport.ChangedByAnotherUser());
        }

        var input = command.Data;

        // «Aktiv» ändert nur ein Administrator (wie im Altsystem, dort aber nur in der Maske).
        if (input.IsActive != customer.IsActive && !CustomerSupport.MayChangeActive(currentUser))
        {
            return Result.Fail(CustomerSupport.ActiveOnlyByAdministrator());
        }

        var groupProblem = await CustomerSupport.FindGroupProblemAsync(groups, input.GroupId, customer.GroupId, cancellationToken);
        if (groupProblem is not null)
        {
            return Result.Fail(groupProblem);
        }

        // Stand vor der Änderung: Scheitert der zweite Schritt, wird der erste zurückgenommen,
        // damit der geladene Kunde nicht halb geändert gespeichert wird.
        var before = customer.ToData();
        try
        {
            customer.Change(CustomerSupport.ToData(input));

            // Eine Adresse wird zugeordnet, solange der Kunde keine hat. Hat er eine, erneuert
            // derselbe Aufruf nur die Kopie von Name und Adressnummer (wenn die Eingabe sie
            // mitbringt); eine andere Adresse lehnt die Domäne ab.
            if ((input.AddressId ?? customer.AddressId) is { } addressId)
            {
                var sameAddress = customer.AddressId == addressId;
                var bringsCopy = !string.IsNullOrWhiteSpace(input.AddressName);
                if (!sameAddress || bringsCopy)
                {
                    customer.AssignAddress(addressId, input.AddressName, input.AddressNumber);
                }
            }

            repository.Update(customer);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            customer.Change(before);
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Kunde löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteCustomer(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteCustomerValidator : AbstractValidator<DeleteCustomer>
{
    public DeleteCustomerValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteCustomerHandler(
    ICustomerEntryRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteCustomer>
{
    public async Task<Result> Handle(DeleteCustomer command, CancellationToken cancellationToken)
    {
        var permission = CustomerSupport.EnsurePermission(currentUser, CustomerPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var customer = await repository.GetByIdAsync(CustomerEntryId.From(command.Id), cancellationToken);
        if (customer is null)
        {
            return Result.Fail(CustomerSupport.CustomerNotFound(command.Id));
        }

        if (customer.Version != command.ExpectedVersion)
        {
            return Result.Fail(CustomerSupport.ChangedByAnotherUser());
        }

        // Hinweis: Offerten, Aufträge, Rechnungen und Lagerkonten, die auf den Kunden verweisen,
        // behalten ihren Verweis und lesen ihn über GetCustomerOption weiter. Sobald diese Masken
        // gebaut sind, gehört hier die Prüfung auf offene Vorgänge hin.
        repository.Remove(customer);
        return Result.Ok();
    }
}
