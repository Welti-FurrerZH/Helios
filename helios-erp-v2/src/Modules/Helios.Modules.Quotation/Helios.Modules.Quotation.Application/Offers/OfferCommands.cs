using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Application.Offers;

// Hinweis zu den Rückgabewerten: Die Versionsmarken ändern sich erst beim Speichern, das nach dem
// Handler geschieht. Befehle geben deshalb nur die Id zurück; der Aufrufer lädt die Offerte danach
// neu (GetOffer) und erhält die gültigen Marken.

// ---------------------------------------------------------------------------
// Neu (Entwurf 5.1)
// ---------------------------------------------------------------------------

/// <summary>
/// «Neu › Offerte»: legt eine Offerte mit Nummer, Status 1, Datum und Kontaktdatum heute, dem
/// Benutzer als Sachbearbeiter und Etappe 1 an. Wahlweise mit Kundenadresse (Aufruf aus der
/// Adressmaske).
/// </summary>
/// <param name="DepartmentId">Bereich; nur ein Administrator wählt ihn, sonst gilt der eigene.</param>
/// <param name="CustomerId">Kunde der Kundenadresse.</param>
/// <param name="AddressId">Kundenadresse.</param>
/// <param name="ContactId">Kontaktperson der Kundenadresse.</param>
/// <param name="Language">Sprache (der Kundenadresse); ohne Angabe Deutsch.</param>
public sealed record CreateOffer(
    Guid? DepartmentId = null,
    Guid? CustomerId = null,
    Guid? AddressId = null,
    Guid? ContactId = null,
    string? Language = null) : ICommand<Guid>;

public sealed class CreateOfferValidator : AbstractValidator<CreateOffer>
{
    public CreateOfferValidator()
    {
        RuleFor(command => command.Language)
            .Must(language => string.IsNullOrWhiteSpace(language) || Offer.NormalizeLanguage(language) is not null)
            .WithMessage(OfferMessages.LanguageInvalid);
    }
}

public sealed class CreateOfferHandler(
    IOfferRepository offers,
    IOfferNumberAllocator numbers,
    IOfferDepartmentDirectory departments,
    IOfferUserContext users,
    IOfferJournal journal,
    OfferCreationDefaults defaults,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<CreateOffer, Guid>
{
    public async Task<Result<Guid>> Handle(CreateOffer command, CancellationToken cancellationToken)
    {
        var permission = OfferSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (currentUser.Id is not { } userId)
        {
            return Result.Fail<Guid>(OfferSupport.Rule(
                "quotation.offer.no_user",
                "Eine Offerte legt ein angemeldeter Benutzer an; er wird ihr Sachbearbeiter."));
        }

        // Bereich: der eigene; ein Administrator darf einen anderen wählen (Quotation.resolved.xml:279-280).
        var isAdministrator = OfferSupport.IsAdministrator(currentUser);
        var ownDepartment = await users.GetDepartmentIdAsync(userId.Value, cancellationToken);
        var wanted = command.DepartmentId is { } chosen && chosen != Guid.Empty ? chosen : (Guid?)null;
        if (!isAdministrator && wanted is not null && wanted != ownDepartment)
        {
            return Result.Fail<Guid>(ForbiddenError.MissingPermission(OfferPermissions.Administrator));
        }

        var departmentId = wanted ?? ownDepartment;
        if (departmentId is not { } department)
        {
            return Result.Fail<Guid>(OfferSupport.Rule(
                "quotation.offer.no_department",
                isAdministrator ? OfferMessages.DepartmentRequired : OfferMessages.NoDepartment));
        }

        var lookup = await departments.GetAsync(department, cancellationToken);
        if (lookup.IsFailed)
        {
            return Result.Fail<Guid>(lookup.Errors);
        }

        if (lookup.Value.IsDeleted)
        {
            return Result.Fail<Guid>(OfferSupport.Rule(
                "quotation.offer.department_deleted",
                "Der Bereich ist gelöscht; darin lassen sich keine Offerten mehr anlegen."));
        }

        var consultant = defaults.ConsultantUserLegacyId is { } consultantLegacyId
            ? await users.FindUserIdByLegacyIdAsync(consultantLegacyId, cancellationToken)
            : null;
        var sales = defaults.SalesUserLegacyId is { } salesLegacyId
            ? await users.FindUserIdByLegacyIdAsync(salesLegacyId, cancellationToken)
            : null;

        var today = clock.Today;
        var data = new OfferData
        {
            OfferDate = today,
            FirstContactDate = today,
            DepartmentId = department,
            ClerkUserId = userId.Value,
            ConsultantUserId = consultant,
            SalesUserId = sales,
            CustomerId = command.CustomerId,
            AddressId = command.AddressId,
            ContactId = command.ContactId,
            Language = Offer.NormalizeLanguage(command.Language) ?? Offer.DefaultLanguage,
        };

        try
        {
            // Die Nummer wird beim Anlegen gezogen; scheitert das Speichern, bleibt eine Lücke (Entwurf 3.7).
            var number = await numbers.NextAsync(lookup.Value.Abbreviation, today.Year, cancellationToken);
            var offer = Offer.Create(data, number, OfferId.New());

            // Etappe 1 mit dem heutigen Datum (Quotation.resolved.xml:73-75). Das Original legt keine an;
            // ohne Etappe ist dort der untere Teil der Maske gesperrt.
            offer.AddStage(new OfferStageData(string.Empty, string.Empty, today, null, null, null, string.Empty, false));

            await offers.AddAsync(offer, cancellationToken);
            await journal.RecordAsync(offer.Id, OfferEventKind.Created, $"Offerte {offer.Number} angelegt", cancellationToken);
            return Result.Ok(offer.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Speichern des Kopfs (Entwurf 5.2)
// ---------------------------------------------------------------------------

/// <summary>Ändert Kopf und Texte mit der Versionsmarke, auf der die Eingaben beruhen.</summary>
public sealed record UpdateOffer(Guid Id, uint ExpectedVersion, OfferData Data) : ICommand;

public sealed class UpdateOfferValidator : AbstractValidator<UpdateOffer>
{
    public UpdateOfferValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OfferDataValidator());
    }
}

public sealed class UpdateOfferHandler(
    IOfferRepository offers,
    IOfferDepartmentDirectory departments,
    IEnumerable<IOfferRecalculator> recalculators,
    IOfferJournal journal,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateOffer>
{
    public async Task<Result> Handle(UpdateOffer command, CancellationToken cancellationToken)
    {
        var permission = OfferSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await offers.GetWithStagesAsync(OfferId.From(command.Id), cancellationToken);
        if (offer is null)
        {
            return Result.Fail(OfferSupport.OfferNotFound(command.Id));
        }

        if (offer.Version != command.ExpectedVersion)
        {
            return Result.Fail(OfferSupport.OfferChanged());
        }

        var editable = OfferGuard.EnsureEditable(offer);
        if (editable.IsFailed)
        {
            return editable;
        }

        var data = command.Data;
        var departmentChanged = data.DepartmentId != offer.DepartmentId;
        if (departmentChanged && !OfferSupport.IsAdministrator(currentUser))
        {
            var error = ForbiddenError.MissingPermission(OfferPermissions.Administrator);
            error.WithMetadata("property", "Data.DepartmentId");
            return Result.Fail(error);
        }

        var departmentCheck = await CheckDepartmentAsync(offer, data, departmentChanged, cancellationToken);
        if (departmentCheck.IsFailed)
        {
            return departmentCheck;
        }

        var previousStatus = offer.StatusNumber;
        var previousDate = offer.OfferDate;
        try
        {
            offer.Change(data);
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        offers.Update(offer);
        if (offer.StatusNumber != previousStatus)
        {
            await journal.RecordAsync(offer.Id, OfferEventKind.StatusChanged, StatusChange(previousStatus, offer.StatusNumber), cancellationToken);
        }

        // Stichtag der Preise und MwSt.-Sätze ist das Offertdatum (C-037): Ein neues Datum rechnet neu.
        if (offer.OfferDate != previousDate)
        {
            await OfferSupport.RecalculateAsync(recalculators, offer.Id, cancellationToken);
        }

        return Result.Ok();
    }

    internal static string StatusChange(int from, int to) =>
        string.Create(CultureInfo.InvariantCulture, $"Status {from} → {to}");

    /// <summary>
    /// Ein neuer Bereich muss bestehen und darf nicht gelöscht sein; eine neu gewählte Sparte muss zum
    /// Bereich gehören. Ohne angeschlossene Systemverwaltung wird das nicht geprüft.
    /// </summary>
    private async Task<Result> CheckDepartmentAsync(Offer offer, OfferData data, bool departmentChanged, CancellationToken cancellationToken)
    {
        var branchChanged = data.BranchId != offer.BranchId;
        if (!departments.IsAvailable || (!departmentChanged && !branchChanged))
        {
            return Result.Ok();
        }

        var lookup = await departments.GetAsync(data.DepartmentId, cancellationToken);
        if (lookup.IsFailed)
        {
            return Result.Fail(lookup.Errors);
        }

        if (departmentChanged && lookup.Value.IsDeleted)
        {
            return Result.Fail(OfferSupport.Rule("quotation.offer.department_deleted", "Der gewählte Bereich ist gelöscht."));
        }

        if (data.BranchId is { } branchId && branchId != Guid.Empty
            && !lookup.Value.Branches.Any(branch => branch.Id == branchId && (!branch.IsDeleted || branchId == offer.BranchId)))
        {
            return Result.Fail(OfferSupport.Rule("quotation.offer.branch_invalid", "Die Sparte gehört nicht zum Bereich der Offerte."));
        }

        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Agenten (Reiter «International»; eigener Befehl, Ergänzung zu 8.1)
// ---------------------------------------------------------------------------

/// <summary>Ändert die drei Agenten mit der Versionsmarke des Kopfs.</summary>
public sealed record ChangeOfferAgents(Guid Id, uint ExpectedVersion, OfferAgentsData Data) : ICommand;

public sealed class ChangeOfferAgentsValidator : AbstractValidator<ChangeOfferAgents>
{
    public ChangeOfferAgentsValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull();
    }
}

public sealed class ChangeOfferAgentsHandler(IOfferRepository offers, ICurrentUser currentUser) : ICommandHandler<ChangeOfferAgents>
{
    public async Task<Result> Handle(ChangeOfferAgents command, CancellationToken cancellationToken)
    {
        var permission = OfferSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await offers.GetWithStagesAsync(OfferId.From(command.Id), cancellationToken);
        if (offer is null)
        {
            return Result.Fail(OfferSupport.OfferNotFound(command.Id));
        }

        if (offer.Version != command.ExpectedVersion)
        {
            return Result.Fail(OfferSupport.OfferChanged());
        }

        var editable = OfferGuard.EnsureEditable(offer);
        if (editable.IsFailed)
        {
            return editable;
        }

        offer.ChangeAgents(command.Data);
        offers.Update(offer);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Statuswechsel (Entwurf 5.6; auch bei einer umgewandelten Offerte)
// ---------------------------------------------------------------------------

/// <summary>Wechselt den Status von Hand; Ablehnungsgrund und -text nur bei Status 11.</summary>
public sealed record ChangeOfferStatus(
    Guid OfferId,
    int StatusNumber,
    int? DeclineReasonNumber,
    string? DeclineText,
    uint ExpectedVersion) : ICommand;

public sealed class ChangeOfferStatusValidator : AbstractValidator<ChangeOfferStatus>
{
    public ChangeOfferStatusValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.StatusNumber).GreaterThan(0).WithMessage(OfferMessages.TypeInvalid);
        RuleFor(command => command.DeclineText).MaximumLength(Offer.DeclineTextMaxLength);
    }
}

public sealed class ChangeOfferStatusHandler(IOfferRepository offers, IOfferJournal journal, ICurrentUser currentUser)
    : ICommandHandler<ChangeOfferStatus>
{
    public async Task<Result> Handle(ChangeOfferStatus command, CancellationToken cancellationToken)
    {
        var permission = OfferSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await offers.GetWithStagesAsync(OfferId.From(command.OfferId), cancellationToken);
        if (offer is null)
        {
            return Result.Fail(OfferSupport.OfferNotFound(command.OfferId));
        }

        if (offer.Version != command.ExpectedVersion)
        {
            return Result.Fail(OfferSupport.OfferChanged());
        }

        var previous = offer.StatusNumber;
        try
        {
            offer.ChangeStatus(command.StatusNumber, command.DeclineReasonNumber, command.DeclineText);
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        offers.Update(offer);
        if (offer.StatusNumber != previous)
        {
            await journal.RecordAsync(offer.Id, OfferEventKind.StatusChanged, UpdateOfferHandler.StatusChange(previous, offer.StatusNumber), cancellationToken);
        }

        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Löschen (Entwurf 5.6, Vertrag 2.2)
// ---------------------------------------------------------------------------

/// <summary>
/// Löscht die Offerte (weich). Verweigert, wenn ein Auftrag aus ihr entstand, wenn sie Ursprung
/// einer Nachfass-Kopie ist oder wenn eine weitere Löschsperre (<see cref="IOfferDeletionGuard"/>,
/// z. B. ein Dossier) widerspricht. Das Original prüft nichts davon.
/// </summary>
public sealed record DeleteOffer(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteOfferValidator : AbstractValidator<DeleteOffer>
{
    public DeleteOfferValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteOfferHandler(
    IOfferRepository offers,
    IEnumerable<IOfferDeletionGuard> guards,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteOffer>
{
    public async Task<Result> Handle(DeleteOffer command, CancellationToken cancellationToken)
    {
        var permission = OfferSupport.EnsurePermission(currentUser, OfferPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await offers.GetWithStagesAsync(OfferId.From(command.Id), cancellationToken);
        if (offer is null)
        {
            return Result.Fail(OfferSupport.OfferNotFound(command.Id));
        }

        if (offer.Version != command.ExpectedVersion)
        {
            return Result.Fail(OfferSupport.OfferChanged());
        }

        // Ein Auftrag besteht, solange OrderedAt gesetzt ist (MarkOfferOrdered/ReleaseOfferOrder, Vertrag 2.2).
        if (offer.IsOrdered)
        {
            return Result.Fail(OfferSupport.Rule(
                "quotation.offer.ordered",
                "Aus dieser Offerte ist ein Auftrag entstanden; sie lässt sich nicht löschen."));
        }

        if (await offers.HasFollowUpCopiesAsync(offer.Id, cancellationToken))
        {
            return Result.Fail(OfferSupport.Rule(
                "quotation.offer.has_follow_up_copies",
                "Diese Offerte ist der Ursprung einer Nachfass-Kopie; sie lässt sich nicht löschen."));
        }

        foreach (var guard in guards)
        {
            var allowed = await guard.CanDeleteAsync(offer.Id, cancellationToken);
            if (allowed.IsFailed)
            {
                return allowed;
            }
        }

        offers.Remove(offer);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Neue Kopie anlegen (Entwurf 5.5)
// ---------------------------------------------------------------------------

/// <summary>«Neu › Neue Kopie anlegen»: liefert die Id der Kopie. Auch bei einer umgewandelten Offerte möglich.</summary>
public sealed record CopyOffer(Guid Id) : ICommand<Guid>;

public sealed class CopyOfferValidator : AbstractValidator<CopyOffer>
{
    public CopyOfferValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class CopyOfferHandler(
    IOfferRepository offers,
    IOfferCopier copier,
    IOfferUserContext users,
    ICurrentUser currentUser)
    : ICommandHandler<CopyOffer, Guid>
{
    public async Task<Result<Guid>> Handle(CopyOffer command, CancellationToken cancellationToken)
    {
        var permission = OfferSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await offers.GetWithStagesAsync(OfferId.From(command.Id), cancellationToken);
        if (offer is null)
        {
            return Result.Fail<Guid>(OfferSupport.OfferNotFound(command.Id));
        }

        // Die Kopie entsteht im Bereich der Quelle; wer nicht Administrator ist, legt nur im eigenen an.
        if (!OfferSupport.IsAdministrator(currentUser))
        {
            var own = currentUser.Id is { } userId ? await users.GetDepartmentIdAsync(userId.Value, cancellationToken) : null;
            if (own != offer.DepartmentId)
            {
                return Result.Fail<Guid>(OfferSupport.Rule(
                    "quotation.offer.copy_other_department",
                    "Diese Offerte gehört zu einem anderen Bereich; eine Kopie davon legt ein Administrator an."));
            }
        }

        try
        {
            var copy = await copier.CopyAsync(offer.Id, OfferCopyMode.Manual, cancellationToken);
            return Result.Ok(copy.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}
