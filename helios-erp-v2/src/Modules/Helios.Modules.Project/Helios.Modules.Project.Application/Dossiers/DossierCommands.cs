using FluentResults;
using FluentValidation;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Project.Application.Dossiers;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim Speichern,
// das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück; der Aufrufer lädt das
// Dossier danach neu (GetDossier) und erhält die gültige Marke.
//
// Hinweis zu den Ports: Kunde, Sparte und Benutzer liegen in anderen Modulen und werden über die
// Ports aus Common/Ports gelesen (Geschäftskern-Vertrag 1). Fehlt ein Adapter, lehnen die Befehle
// mit «nicht verfügbar» ab, statt ungeprüft zu speichern.

// ---------------------------------------------------------------------------
// «Dossier aktivieren» (Altsystem: xsProjectManager.cs:1754-1787, usp_PROJ_NO_GetProjectNo)
// ---------------------------------------------------------------------------

/// <summary>
/// Legt ein Dossier an und vergibt seine Nummer (Entwurf 5, «Dossier aktivieren»; R-01 bis R-06).
/// Vorher lebt das Dossier nur in der Maske; danach ist der Kopf gesperrt (R-07).
/// </summary>
/// <param name="DepartmentId">Bereich; ein anderer als der eigene nur für Administratoren (R-02).</param>
/// <param name="BranchId">Sparte; muss zum Bereich gehören und liefert die Sparten-Nummer der Dossiernummer.</param>
/// <param name="CustomerId">Kunde: aktiv, nicht gesperrt, nicht gelöscht (R-04).</param>
/// <param name="OrderDate">Bestelldatum; Jahr und Monat gehen in die Nummer.</param>
/// <param name="QuotationId">Offerte, falls gewählt; nur mit angeschlossenem Modul Offerten (Vertrag P-6).</param>
public sealed record CreateDossier(
    Guid DepartmentId,
    Guid BranchId,
    Guid CustomerId,
    string Name1,
    string? Name2,
    string? Name3,
    DateOnly OrderDate,
    Guid ResponsibleUserId,
    Guid ConsultantUserId,
    Guid SalesUserId,
    Guid? QuotationId) : ICommand<Guid>;

public sealed class CreateDossierValidator : AbstractValidator<CreateDossier>
{
    public CreateDossierValidator()
    {
        RuleFor(command => command.DepartmentId).NotEmpty().WithMessage("Der Bereich ist erforderlich.");
        RuleFor(command => command.BranchId).NotEmpty().WithMessage("Die Sparte ist erforderlich.");
        RuleFor(command => command.CustomerId).NotEmpty().WithMessage("Der Kunde ist erforderlich.");
        RuleFor(command => command.OrderDate).NotEmpty().WithMessage("Das Bestelldatum ist erforderlich.");
        RuleFor(command => command.ResponsibleUserId).NotEmpty().WithMessage("Der Sachbearbeiter ist erforderlich.");
        RuleFor(command => command.ConsultantUserId).NotEmpty().WithMessage("Der Berater/Vermittler ist erforderlich.");
        RuleFor(command => command.SalesUserId).NotEmpty().WithMessage("Der Verkäufer ist erforderlich.");
        RuleFor(command => command.QuotationId).Must(id => id != Guid.Empty).WithMessage("Die Offerte ist ungültig.");

        RuleFor(command => command.Name1)
            .Must(name => Dossier.NormalizeName(name).Length > 0).WithMessage("Die Bezeichnung (Zeile 1) ist erforderlich.")
            .Must(name => Dossier.NormalizeName(name).Length <= Dossier.NameMaxLength).WithMessage(NameTooLong(1));
        RuleFor(command => command.Name2)
            .Must(name => Dossier.NormalizeName(name).Length <= Dossier.NameMaxLength).WithMessage(NameTooLong(2));
        RuleFor(command => command.Name3)
            .Must(name => Dossier.NormalizeName(name).Length <= Dossier.NameMaxLength).WithMessage(NameTooLong(3));
    }

    private static string NameTooLong(int line) =>
        $"Die Bezeichnung (Zeile {line}) darf höchstens {Dossier.NameMaxLength} Zeichen lang sein.";
}

public sealed class CreateDossierHandler(
    IDossierRepository repository,
    IDossierNumberAllocator numbers,
    IDossierCustomerReader customers,
    IDossierBranchReader branches,
    IDossierUserReader users,
    IDossierQuotationReader quotations,
    IDossierQuotationWriter quotationWriter,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<CreateDossierHandler> logger)
    : ICommandHandler<CreateDossier, Guid>
{
    public async Task<Result<Guid>> Handle(CreateDossier command, CancellationToken cancellationToken)
    {
        var permission = DossierSupport.EnsurePermission(currentUser, DossierPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (!users.IsAvailable || !branches.IsAvailable || !customers.IsAvailable)
        {
            return Result.Fail<Guid>(DossierSupport.Unavailable(
                !users.IsAvailable ? DossierSupport.UserReaderPort
                : !branches.IsAvailable ? DossierSupport.BranchReaderPort
                : DossierSupport.CustomerReaderPort));
        }

        // Ohne Modul Offerten nimmt das Dossier keine Offerte an (Vertrag 2.5, P-6): ein Eingabefehler.
        if (command.QuotationId is not null && !quotations.IsAvailable)
        {
            return Result.Fail<Guid>(new ValidationError(
                nameof(CreateDossier.QuotationId),
                "Offerten sind noch nicht angeschlossen; ein Dossier lässt sich vorerst nur ohne Offerte anlegen.",
                command.QuotationId));
        }

        // (a) Prüfen und über Ports lesen (Vertrag S-1). Die drei Zuständigen und – für R-02 – der
        // angemeldete Benutzer kommen mit einer einzigen Abfrage.
        var isAdministrator = DossierSupport.IsAdministrator(currentUser);
        var userIds = new List<Guid> { command.ResponsibleUserId, command.ConsultantUserId, command.SalesUserId };
        if (!isAdministrator && currentUser.Id is { IsEmpty: false } ownId)
        {
            userIds.Add(ownId.Value);
        }

        var found = await DossierSupport.LoadUsersAsync(users, userIds, cancellationToken);

        // R-02: Bereich = Bereich des Benutzers; einen anderen wählt nur der Administrator.
        if (!isAdministrator)
        {
            var ownDepartment = DossierSupport.OwnDepartment(currentUser, found);
            if (ownDepartment is null)
            {
                return Result.Fail<Guid>(new ForbiddenError(
                    "Ihrem Benutzer ist in dieser Firma kein Bereich zugeordnet; ein Dossier legt dann nur ein Administrator an."));
            }

            if (ownDepartment != command.DepartmentId)
            {
                return Result.Fail<Guid>(new ForbiddenError(
                    "Ein Dossier in einem anderen Bereich als dem eigenen legt nur ein Administrator an."));
            }
        }

        // R-03: Sachbearbeiter, Berater/Vermittler, Verkäufer.
        var responsibleProblem = DossierSupport.CheckResponsibles(
            found, command.ResponsibleUserId, command.ConsultantUserId, command.SalesUserId);
        if (responsibleProblem is not null)
        {
            return Result.Fail<Guid>(responsibleProblem);
        }

        // Die Sparte gehört zum Bereich, ist nicht gelöscht und liefert die Nummer für die Dossiernummer.
        var branch = await branches.FindAsync(command.DepartmentId, command.BranchId, cancellationToken);
        if (DossierSupport.CheckBranch(branch) is { } branchProblem)
        {
            return Result.Fail<Guid>(branchProblem);
        }

        // R-04: Kunde aktiv, nicht gesperrt, nicht gelöscht; Name und Nummer als Anzeigekopie.
        var customer = await customers.FindAsync(command.CustomerId, cancellationToken);
        if (DossierSupport.CheckCustomer(customer) is { } customerProblem)
        {
            return Result.Fail<Guid>(customerProblem);
        }

        DossierQuotationInfo? quotation = null;
        if (command.QuotationId is { } quotationId)
        {
            quotation = await quotations.FindAsync(quotationId, cancellationToken);
            if (DossierSupport.CheckQuotation(quotation, command.DepartmentId) is { } quotationProblem)
            {
                return Result.Fail<Guid>(quotationProblem);
            }
        }

        // (c) Eigene Änderungen. Die Nummer vergibt der Zähler ausserhalb der Speicherung (V-06);
        // scheitert danach etwas, bleibt sie unbenutzt.
        Dossier dossier;
        try
        {
            var prefix = DossierNumber.Prefix(command.OrderDate, branch!.BranchNumber);
            var header = new DossierHeader(
                command.DepartmentId,
                command.BranchId,
                command.CustomerId,
                customer!.Name,
                customer.Number,
                command.Name1,
                command.Name2,
                command.Name3,
                command.OrderDate,
                command.ResponsibleUserId,
                command.ConsultantUserId,
                command.SalesUserId,
                quotation?.Id,
                quotation?.Number);

            var serial = await numbers.NextSerialAsync(prefix, cancellationToken);
            dossier = Dossier.Open(DossierId.New(), DossierNumber.Compose(prefix, serial), header, clock.Today);
            await repository.AddAsync(dossier, cancellationToken);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }

        // Nachmeldung als letzter Schritt (Vertrag S-2; R-05a): Trägt die Offerte keinen Kunden,
        // erhält sie den des Dossiers. Scheitert das, gilt das Dossier trotzdem.
        if (quotation is { CustomerId: null } && quotationWriter.IsAvailable)
        {
            var assigned = await quotationWriter.AssignCustomerAsync(quotation.Id, command.CustomerId, cancellationToken);
            if (assigned.IsFailed)
            {
                logger.LogWarning(
                    "Die Offerte {QuotationId} hat den Kunden des neuen Dossiers {DossierId} nicht erhalten.",
                    quotation.Id,
                    dossier.Id.Value);
            }
        }

        return Result.Ok(dossier.Id.Value);
    }
}

// ---------------------------------------------------------------------------
// «Zuständigkeit ändern» (Altsystem: dlgChangeResponsibility, xsProjectManager.cs:1962-2019)
// ---------------------------------------------------------------------------

/// <summary>Setzt die drei Zuständigen neu (R-08): nur der Administrator, alle drei Pflicht.</summary>
/// <param name="ExpectedVersion">Versionsmarke des Stands, auf dem die Eingabe beruht.</param>
public sealed record ChangeDossierResponsibility(
    Guid Id,
    uint ExpectedVersion,
    Guid ResponsibleUserId,
    Guid ConsultantUserId,
    Guid SalesUserId) : ICommand;

public sealed class ChangeDossierResponsibilityValidator : AbstractValidator<ChangeDossierResponsibility>
{
    public ChangeDossierResponsibilityValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.ResponsibleUserId).NotEmpty().WithMessage("Der Sachbearbeiter ist erforderlich.");
        RuleFor(command => command.ConsultantUserId).NotEmpty().WithMessage("Der Berater/Vermittler ist erforderlich.");
        RuleFor(command => command.SalesUserId).NotEmpty().WithMessage("Der Verkäufer ist erforderlich.");
    }
}

public sealed class ChangeDossierResponsibilityHandler(
    IDossierRepository repository,
    IDossierUserReader users,
    ICurrentUser currentUser)
    : ICommandHandler<ChangeDossierResponsibility>
{
    public async Task<Result> Handle(ChangeDossierResponsibility command, CancellationToken cancellationToken)
    {
        var permission = DossierSupport.EnsureAdministrator(currentUser, "Zuständigkeit ändern");
        if (permission.IsFailed)
        {
            return permission;
        }

        if (!users.IsAvailable)
        {
            return Result.Fail(DossierSupport.Unavailable(DossierSupport.UserReaderPort));
        }

        var dossier = await repository.GetByIdAsync(DossierId.From(command.Id), cancellationToken);
        if (dossier is null)
        {
            return Result.Fail(DossierSupport.DossierNotFound(command.Id));
        }

        if (dossier.Version != command.ExpectedVersion)
        {
            return Result.Fail(DossierSupport.ChangedByAnotherUser());
        }

        // R-03 gilt für neu gewählte Benutzer; wer bleibt, bleibt (A-Dos-13).
        var found = await DossierSupport.LoadUsersAsync(
            users,
            [command.ResponsibleUserId, command.ConsultantUserId, command.SalesUserId],
            cancellationToken);
        var problem = DossierSupport.CheckResponsibles(
            found, command.ResponsibleUserId, command.ConsultantUserId, command.SalesUserId, dossier);
        if (problem is not null)
        {
            return Result.Fail(problem);
        }

        try
        {
            dossier.ChangeResponsibility(command.ResponsibleUserId, command.ConsultantUserId, command.SalesUserId);
            repository.Update(dossier);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// «Aktiv» (Altsystem: Kontrollkästchen im Kopf, nur Administrator, xsProjectManager.cs:1285-1297)
// ---------------------------------------------------------------------------

/// <summary>
/// Schaltet «Aktiv» (R-09): nur der Administrator. Ein inaktives Dossier bleibt lesbar und lässt
/// sich wieder aktivieren (A-Dos-10).
/// </summary>
public sealed record SetDossierActive(Guid Id, uint ExpectedVersion, bool IsActive) : ICommand;

public sealed class SetDossierActiveValidator : AbstractValidator<SetDossierActive>
{
    public SetDossierActiveValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class SetDossierActiveHandler(
    IDossierRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<SetDossierActive>
{
    public async Task<Result> Handle(SetDossierActive command, CancellationToken cancellationToken)
    {
        var permission = DossierSupport.EnsureAdministrator(currentUser, "Aktiv");
        if (permission.IsFailed)
        {
            return permission;
        }

        var dossier = await repository.GetByIdAsync(DossierId.From(command.Id), cancellationToken);
        if (dossier is null)
        {
            return Result.Fail(DossierSupport.DossierNotFound(command.Id));
        }

        if (dossier.Version != command.ExpectedVersion)
        {
            return Result.Fail(DossierSupport.ChangedByAnotherUser());
        }

        if (dossier.IsActive == command.IsActive)
        {
            return Result.Ok();
        }

        dossier.SetActive(command.IsActive);
        repository.Update(dossier);
        return Result.Ok();
    }
}
