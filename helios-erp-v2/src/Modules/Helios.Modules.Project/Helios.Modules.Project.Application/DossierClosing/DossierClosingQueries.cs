using FluentResults;
using FluentValidation;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Application.DossierClosing;

// ---------------------------------------------------------------------------
// Abschlussprüfung (Dialog «Projekt schliessen»; Altsystem usp_PROJ_GetMaxDateForClosing)
// ---------------------------------------------------------------------------

/// <summary>
/// Stand der Abschlussprüfung: heutiges und frühestes Abschlussdatum, offenes Mietartikelkonto,
/// ob die Fakten vollständig sind und was der Benutzer darf. Verlangt das Leserecht der Maske.
/// </summary>
public sealed record GetDossierClosing(Guid DossierId) : IQuery<DossierClosingDto>;

public sealed class GetDossierClosingValidator : AbstractValidator<GetDossierClosing>
{
    public GetDossierClosingValidator()
    {
        RuleFor(query => query.DossierId).NotEmpty();
    }
}

public sealed class GetDossierClosingHandler(
    IDossierRepository repository,
    IDossierClosingFacts closingFacts,
    IDossierUserReader users,
    ICurrentUser currentUser)
    : IQueryHandler<GetDossierClosing, DossierClosingDto>
{
    public async Task<Result<DossierClosingDto>> Handle(GetDossierClosing query, CancellationToken cancellationToken)
    {
        var permission = DossierSupport.EnsurePermission(currentUser, DossierPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var dossier = await repository.FindIncludingDeletedAsync(DossierId.From(query.DossierId), cancellationToken);
        if (dossier is null || dossier.IsDeleted)
        {
            return Result.Fail<DossierClosingDto>(DossierSupport.DossierNotFound(query.DossierId));
        }

        var facts = await closingFacts.GetAsync(dossier.Id.Value, cancellationToken);
        var rights = await DossierClosingSupport.RightsAsync(currentUser, users, cancellationToken);

        // Ein inaktives Dossier ist nur lesbar (Register C-046, vorläufig); das Datum bleibt sichtbar.
        return Result.Ok(new DossierClosingDto(
            dossier.ClosingDate,
            DossierClosingRules.EarliestClosingDate(facts),
            DossierClosingRules.HasOpenRentItems(facts),
            facts.IsComplete,
            dossier.IsActive && rights.MaySet,
            dossier.IsActive && rights.MayChange,
            dossier.Version));
    }
}

// ---------------------------------------------------------------------------
// Sperrzustand für die Oberflächen von Auftrag und Rechnung (verlangt nur eine Anmeldung)
// ---------------------------------------------------------------------------

/// <summary>
/// Sperrzustand eines Dossiers (Vertrag 2.3, 2.9): gesperrt, sobald es inaktiv ist oder sein
/// Abschlussdatum vor heute liegt (A-Dos-09). Ein gelöschtes Dossier gilt als nicht vorhanden.
/// </summary>
public sealed record GetDossierLockState(Guid DossierId) : IQuery<DossierLockStateDto>;

public sealed class GetDossierLockStateValidator : AbstractValidator<GetDossierLockState>
{
    public GetDossierLockStateValidator()
    {
        RuleFor(query => query.DossierId).NotEmpty();
    }
}

public sealed class GetDossierLockStateHandler(
    IDossierRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<GetDossierLockState, DossierLockStateDto>
{
    public async Task<Result<DossierLockStateDto>> Handle(GetDossierLockState query, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var dossier = await repository.FindIncludingDeletedAsync(DossierId.From(query.DossierId), cancellationToken);
        return dossier is null || dossier.IsDeleted
            ? Result.Fail<DossierLockStateDto>(DossierSupport.DossierNotFound(query.DossierId))
            : Result.Ok(new DossierLockStateDto(dossier.Id.Value, dossier.IsLockedOn(clock.Today), dossier.IsActive, dossier.ClosingDate));
    }
}
