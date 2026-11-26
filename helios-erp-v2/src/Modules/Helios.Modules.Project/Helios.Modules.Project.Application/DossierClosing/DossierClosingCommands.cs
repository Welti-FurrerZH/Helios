using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Application.DossierClosing;

// ---------------------------------------------------------------------------
// «Projekt schliessen» (Altsystem: dlgCloseProject, xsProjectManager.cs:1789-1867)
// ---------------------------------------------------------------------------

/// <summary>
/// Setzt, ändert oder entfernt das Abschlussdatum eines Dossiers (Entwurf 5, «Abschliessen»;
/// R-26 bis R-29). <c>null</c> öffnet das Dossier wieder. Nach dem Abschlussdatum sind neue
/// Aufträge und Rechnungen gesperrt (Vertrag 2.9).
/// </summary>
/// <param name="ExpectedVersion">Versionsmarke des Stands, auf dem die Eingabe beruht.</param>
/// <param name="ClosingDate">Das neue Abschlussdatum; <c>null</c> = entfernen (wieder öffnen).</param>
public sealed record SetDossierClosingDate(Guid DossierId, uint ExpectedVersion, DateOnly? ClosingDate) : ICommand;

public sealed class SetDossierClosingDateValidator : AbstractValidator<SetDossierClosingDate>
{
    /// <summary>Im Altsystem steht der 01.01.1900 für «kein Datum» (<c>xsProjectManager.cs:1393</c>).</summary>
    private static readonly DateOnly LegacyEmptyDate = new(1900, 1, 1);

    public SetDossierClosingDateValidator()
    {
        RuleFor(command => command.DossierId).NotEmpty();
        RuleFor(command => command.ClosingDate)
            .Must(date => date is null || date > LegacyEmptyDate)
            .WithMessage("Das Abschlussdatum ist ungültig.");
    }
}

public sealed class SetDossierClosingDateHandler(
    IDossierRepository repository,
    IDossierOrderRepository dossierOrders,
    IDossierClosingFacts closingFacts,
    IDossierUserReader users,
    ICurrentUser currentUser)
    : ICommandHandler<SetDossierClosingDate>
{
    public async Task<Result> Handle(SetDossierClosingDate command, CancellationToken cancellationToken)
    {
        var permission = DossierSupport.EnsurePermission(currentUser, DossierPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var dossier = await repository.GetByIdAsync(DossierId.From(command.DossierId), cancellationToken);
        if (dossier is null)
        {
            return Result.Fail(DossierSupport.DossierNotFound(command.DossierId));
        }

        if (dossier.Version != command.ExpectedVersion)
        {
            return Result.Fail(DossierSupport.ChangedByAnotherUser());
        }

        // Dasselbe Datum noch einmal: nichts zu tun.
        if (dossier.ClosingDate == command.ClosingDate)
        {
            return Result.Ok();
        }

        // R-29: das erste Datum mit «close», jede spätere Änderung mit «changeclosing».
        var hasClosingDate = dossier.ClosingDate is not null;
        var rights = await DossierClosingSupport.RightsAsync(currentUser, users, cancellationToken);
        if (!rights.MayModify(hasClosingDate))
        {
            return Result.Fail(Forbidden(hasClosingDate));
        }

        // Ein inaktives Dossier ist nur lesbar (Register C-046, vorläufig).
        if (!dossier.IsActive)
        {
            return Result.Fail(DossierSupport.Rule(
                DossierClosingSupport.InactiveRule,
                "Das Dossier ist inaktiv; sein Abschlussdatum lässt sich erst ändern, wenn es wieder aktiv ist."));
        }

        // Wieder öffnen braucht keine Prüfung.
        if (command.ClosingDate is { } closingDate)
        {
            // (a) Prüfen und über den Port lesen (Vertrag S-1); ohne Prüfergebnis kein Abschluss (A-Dos-07).
            var facts = await closingFacts.GetAsync(dossier.Id.Value, cancellationToken);
            var linkedOrders = facts.OrdersKnown ? 0 : (await dossierOrders.ListByDossierAsync(dossier.Id, cancellationToken)).Count;
            var problem = DossierClosingRules.Check(closingDate, facts, DossierClosingRules.HasOrders(facts, linkedOrders));
            if (problem != DossierClosingProblem.None)
            {
                return Result.Fail(Problem(problem, closingDate, facts));
            }
        }

        try
        {
            dossier.SetClosingDate(command.ClosingDate);
            repository.Update(dossier);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }

    private static ForbiddenError Forbidden(bool hasClosingDate)
    {
        var error = new ForbiddenError(hasClosingDate
            ? "Ein bestehendes Abschlussdatum ändern oder entfernen darf nur, wer das Recht dazu oder das Kennzeichen «Kann Kunde sperren» hat."
            : "Ein Abschlussdatum setzen darf nur, wer das Recht dazu oder das Kennzeichen «Kann Kunde sperren» hat.");
        error.WithMetadata("permission", hasClosingDate ? DossierPermissions.ChangeClosing : DossierPermissions.Close);
        return error;
    }

    private static IError Problem(DossierClosingProblem problem, DateOnly closingDate, DossierClosingFacts facts) =>
        problem switch
        {
            DossierClosingProblem.FactsIncomplete => DossierSupport.Rule(
                DossierClosingSupport.FactsIncompleteRule,
                "Das Dossier hat Aufträge. Solange Aufträge, Rechnungen und Mietkonto nicht vollständig angeschlossen sind, lässt sich nur ein Dossier ohne Aufträge abschliessen."),
            DossierClosingProblem.OpenRentItems => DossierSupport.Rule(
                DossierClosingSupport.OpenRentItemsRule,
                "Das Dossier kann aktuell nicht geschlossen werden: Offenes Mietartikelkonto."),
            _ => TooEarly(closingDate, facts),
        };

    /// <summary>R-28 mit der Meldung des Originals; als Feldfehler, damit die Maske ihn am Datum zeigt.</summary>
    private static ValidationError TooEarly(DateOnly closingDate, DossierClosingFacts facts)
    {
        var earliest = DossierClosingRules.EarliestClosingDate(facts)?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        var error = new ValidationError(
            nameof(SetDossierClosingDate.ClosingDate),
            "Das Dossier kann aktuell nicht auf dieses Datum geschlossen werden. Mögliche Gründe sind offene Bestellungen und offene Rechnungen. "
                + $"Frühestes Abschlussdatum ist: {earliest}.",
            closingDate);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, DossierClosingSupport.BeforeEarliestRule);
        return error;
    }
}
