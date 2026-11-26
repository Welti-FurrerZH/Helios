using FluentResults;
using FluentValidation;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Application.DossierSteps;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Project.Application.DossierOrders;

// Reihenfolge in jedem Handler (Geschäftskern-Vertrag 1.2, S-1): (a) prüfen und über Ports lesen,
// (b) Schreibaufruf beim Auftrag über IDossierOrderGateway, (c) eigene Änderungen (Verknüpfung und
// Schritte). Vor (b) liegt nichts Eigenes offen, denn der Befehl des Auftrags speichert über die
// Unit of Work alle Kontexte mit. Scheitert (c) nach gelungenem (b), bleibt der Auftrag bestehen
// und erscheint «ohne Checkliste» (S-6); «Checkliste nachtragen» (EnsureDossierOrderLink) ergänzt sie.
//
// Rückgabewerte: Die Versionsmarken ändern sich erst beim Speichern nach dem Handler. Die Befehle
// liefern deshalb nur Ids; die Oberfläche lädt danach die Auftragsliste neu (ListDossierOrders).

// ---------------------------------------------------------------------------
// «Hinzufügen» (Altsystem: xsProjectManager.cs:2090-2116, usp_PROJ_InitNewProjectDetailStep)
// ---------------------------------------------------------------------------

/// <summary>
/// Legt im Dossier einen Auftrag an (R-20; Vertrag 1.5 und 2.3): als Abschrift der Offerte, wenn
/// das Dossier eine führt, sonst leer mit den Vorgaben des Dossiers. Der einzige Weg zu einem neuen
/// Auftrag in einem Dossier, auch aus der Maske «Auftrag» (Vertrag 2.8).
/// </summary>
/// <param name="DossierId">Das Dossier.</param>
/// <param name="ChecklistId">Auftrags-Checkliste (Pflicht): ohne «Projekt», Sparte des Dossiers (R-11).</param>
/// <returns>Die Id des neuen Auftrags.</returns>
public sealed record AddOrderToDossier(Guid DossierId, Guid ChecklistId) : ICommand<Guid>;

public sealed class AddOrderToDossierValidator : AbstractValidator<AddOrderToDossier>
{
    public AddOrderToDossierValidator()
    {
        RuleFor(command => command.DossierId).NotEmpty();
        RuleFor(command => command.ChecklistId).NotEmpty().WithMessage("Die Auftrags-Checkliste ist erforderlich.");
    }
}

public sealed class AddOrderToDossierHandler(
    IDossierRepository dossiers,
    IDossierOrderRepository links,
    IDossierOrderGateway gateway,
    IDossierCustomerReader customers,
    IProjectChecklistRepository checklists,
    IDossierStepService steps,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<AddOrderToDossierHandler> logger)
    : ICommandHandler<AddOrderToDossier, Guid>
{
    public async Task<Result<Guid>> Handle(AddOrderToDossier command, CancellationToken cancellationToken)
    {
        var permission = DossierSupport.EnsurePermission(currentUser, DossierPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (!gateway.IsAvailable)
        {
            return Result.Fail<Guid>(DossierOrderSupport.GatewayUnavailable());
        }

        // (a) Prüfen: Sperre und Kunde (R-24), Checkliste (R-11).
        var loaded = await DossierOrderSupport.LoadOpenDossierAsync(dossiers, customers, command.DossierId, clock.Today, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        var dossier = loaded.Value;
        if (await DossierOrderSupport.CheckOrderChecklistAsync(checklists, dossier, command.ChecklistId, cancellationToken) is { } rejected)
        {
            return Result.Fail<Guid>(rejected);
        }

        // (b) Der Auftrag entsteht im Modul Aufträge, aus der Offerte des Dossiers, wenn es eine führt.
        var created = await gateway.CreateAsync(dossier.Id.Value, dossier.QuotationId, cancellationToken);
        if (created.IsFailed)
        {
            return created;
        }

        // (c) Verknüpfung und Schritte der Auftrags-Checkliste.
        var linked = await DossierOrderSupport.LinkNewOrderAsync(links, steps, dossier, created.Value, command.ChecklistId, cancellationToken);
        if (linked.IsFailed)
        {
            logger.LogWarning(
                "Der Auftrag {OrderId} ist im Dossier {DossierId} entstanden, seine Checkliste aber nicht.",
                created.Value,
                dossier.Id.Value);
            return DossierOrderSupport.OrderCreatedWithoutLink(linked.Errors);
        }

        return Result.Ok(created.Value);
    }
}

// ---------------------------------------------------------------------------
// «Kopieren» (Altsystem: dlgCopyOrder, xsProjectManager.cs:2147-2212, usp_ORDE_CopyOrder)
// ---------------------------------------------------------------------------

/// <summary>
/// Kopiert einen Auftrag des Dossiers in dasselbe Dossier (R-21), wahlweise als Unterauftrag der
/// Quelle. Kopiert wird immer im Bereich und in der Sparte des Dossiers; das Kopieren in einen
/// anderen Bereich gibt es vorerst nicht (Register C-048, vorläufige Antwort).
/// </summary>
/// <param name="DossierId">Das Dossier, in dem die Quelle liegt.</param>
/// <param name="SourceOrderId">Der zu kopierende Auftrag.</param>
/// <param name="ChecklistId">Auftrags-Checkliste der Kopie (Pflicht, R-11).</param>
/// <param name="AsSubOrder">«Unterauftrag»: die Kopie wird ein Unterauftrag der Quelle.</param>
/// <returns>Die Id der Kopie.</returns>
public sealed record CopyOrderInDossier(Guid DossierId, Guid SourceOrderId, Guid ChecklistId, bool AsSubOrder) : ICommand<Guid>;

public sealed class CopyOrderInDossierValidator : AbstractValidator<CopyOrderInDossier>
{
    public CopyOrderInDossierValidator()
    {
        RuleFor(command => command.DossierId).NotEmpty();
        RuleFor(command => command.SourceOrderId).NotEmpty();
        RuleFor(command => command.ChecklistId).NotEmpty().WithMessage("Die Auftrags-Checkliste ist erforderlich.");
    }
}

public sealed class CopyOrderInDossierHandler(
    IDossierRepository dossiers,
    IDossierOrderRepository links,
    IDossierOrderGateway gateway,
    IDossierCustomerReader customers,
    IProjectChecklistRepository checklists,
    IDossierStepService steps,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<CopyOrderInDossierHandler> logger)
    : ICommandHandler<CopyOrderInDossier, Guid>
{
    public async Task<Result<Guid>> Handle(CopyOrderInDossier command, CancellationToken cancellationToken)
    {
        var permission = DossierSupport.EnsurePermission(currentUser, DossierPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (!gateway.IsAvailable)
        {
            return Result.Fail<Guid>(DossierOrderSupport.GatewayUnavailable());
        }

        var loaded = await DossierOrderSupport.LoadOpenDossierAsync(dossiers, customers, command.DossierId, clock.Today, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        var dossier = loaded.Value;
        if (await DossierOrderSupport.CheckOrderChecklistAsync(checklists, dossier, command.ChecklistId, cancellationToken) is { } rejected)
        {
            return Result.Fail<Guid>(rejected);
        }

        // Die Quelle muss laut Auftrag in diesem Dossier liegen.
        var orders = await DossierOrderSupport.ListLiveOrdersAsync(gateway, dossier.Id, cancellationToken);
        if (orders.IsFailed)
        {
            return Result.Fail<Guid>(orders.Errors);
        }

        if (orders.Value.All(order => order.OrderId != command.SourceOrderId))
        {
            return Result.Fail<Guid>(DossierOrderSupport.OrderNotInDossier(command.SourceOrderId));
        }

        // (b) Bereich und Sparte des Dossiers (Vertrag 2.4, CopyOrder); der Auftrag lehnt einen
        // anderen Bereich als den der Quelle bis zur Antwort auf C-048 ab.
        var copied = await gateway.CopyAsync(command.SourceOrderId, dossier.DepartmentId, dossier.BranchId, command.AsSubOrder, cancellationToken);
        if (copied.IsFailed)
        {
            return copied;
        }

        var linked = await DossierOrderSupport.LinkNewOrderAsync(links, steps, dossier, copied.Value, command.ChecklistId, cancellationToken);
        if (linked.IsFailed)
        {
            logger.LogWarning(
                "Die Kopie {OrderId} ist im Dossier {DossierId} entstanden, ihre Checkliste aber nicht.",
                copied.Value,
                dossier.Id.Value);
            return DossierOrderSupport.OrderCreatedWithoutLink(linked.Errors);
        }

        return Result.Ok(copied.Value);
    }
}

// ---------------------------------------------------------------------------
// «Löschen» (Altsystem: xsProjectManager.cs:2118-2145, usp_ORDE_DeleteOrder)
// ---------------------------------------------------------------------------

/// <summary>
/// Löscht einen Auftrag des Dossiers (R-22). Ob er löschbar ist, entscheidet der Auftrag; lehnt er
/// ab, bleibt alles. Sonst werden Verknüpfung und Schritte mitgelöscht. Unteraufträge bleiben
/// bestehen und stehen danach auf oberster Ebene.
/// </summary>
/// <param name="DossierId">Das Dossier.</param>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="ExpectedOrderVersion">Versionsmarke des Auftrags aus der Auftragsliste (Vertrag 2.3, W-19).</param>
public sealed record RemoveOrderFromDossier(Guid DossierId, Guid OrderId, uint ExpectedOrderVersion) : ICommand;

public sealed class RemoveOrderFromDossierValidator : AbstractValidator<RemoveOrderFromDossier>
{
    public RemoveOrderFromDossierValidator()
    {
        RuleFor(command => command.DossierId).NotEmpty();
        RuleFor(command => command.OrderId).NotEmpty();
    }
}

public sealed class RemoveOrderFromDossierHandler(
    IDossierRepository dossiers,
    IDossierOrderRepository links,
    IDossierOrderGateway gateway,
    IDossierCustomerReader customers,
    IDossierStepService steps,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<RemoveOrderFromDossier>
{
    public async Task<Result> Handle(RemoveOrderFromDossier command, CancellationToken cancellationToken)
    {
        // Wie im Original das Löschrecht der Maske (PM:1356).
        var permission = DossierSupport.EnsurePermission(currentUser, DossierPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (!gateway.IsAvailable)
        {
            return Result.Fail(DossierOrderSupport.GatewayUnavailable());
        }

        var loaded = await DossierOrderSupport.LoadOpenDossierAsync(dossiers, customers, command.DossierId, clock.Today, cancellationToken);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var orders = await DossierOrderSupport.ListLiveOrdersAsync(gateway, loaded.Value.Id, cancellationToken);
        if (orders.IsFailed)
        {
            return orders.ToResult();
        }

        if (orders.Value.All(order => order.OrderId != command.OrderId))
        {
            return Result.Fail(DossierOrderSupport.OrderNotInDossier(command.OrderId));
        }

        // (b) Der Auftrag entscheidet (Etappenstatus, Versionsmarke) und meldet einen Fehler (F-15).
        var deleted = await gateway.DeleteAsync(command.OrderId, command.ExpectedOrderVersion, cancellationToken);
        if (deleted.IsFailed)
        {
            return deleted;
        }

        // (c) Verknüpfung und Schritte, wo immer die Verknüpfung liegt.
        await DossierOrderSupport.RemoveLinkAsync(links, steps, command.OrderId, cancellationToken);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// «Transfer» (Altsystem: dlgTransferOrder, xsProjectManager.cs:2268-2333, usp_ORDE_TransferOrder)
// ---------------------------------------------------------------------------

/// <summary>
/// Verschiebt Aufträge samt Unteraufträgen aller Ebenen in ein anderes Dossier (R-23; Vertrag 2.5):
/// nur mit dem Kennzeichen «Auftragstransfer»; Quelle und Ziel nicht gesperrt. Bereich und Sparte der
/// Aufträge bleiben. Verknüpfungen und Schritte aller verschobenen Aufträge folgen ins Ziel.
/// </summary>
/// <param name="DossierId">Das Dossier, in dem die Aufträge liegen.</param>
/// <param name="OrderIds">Die gewählten Aufträge.</param>
/// <param name="TargetDossierId">Das Zieldossier; ungleich der Quelle.</param>
public sealed record TransferDossierOrders(Guid DossierId, IReadOnlyList<Guid> OrderIds, Guid TargetDossierId) : ICommand;

public sealed class TransferDossierOrdersValidator : AbstractValidator<TransferDossierOrders>
{
    public TransferDossierOrdersValidator()
    {
        RuleFor(command => command.DossierId).NotEmpty();
        RuleFor(command => command.TargetDossierId).NotEmpty().WithMessage("Das Zieldossier ist erforderlich.");
        RuleFor(command => command.OrderIds)
            .NotEmpty().WithMessage("Wählen Sie mindestens einen Auftrag.")
            .Must(ids => ids is null || ids.Count <= DossierOrderSupport.MaxOrderIds)
            .WithMessage($"Höchstens {DossierOrderSupport.MaxOrderIds} Aufträge auf einmal.");
        RuleForEach(command => command.OrderIds).NotEmpty();
    }
}

public sealed class TransferDossierOrdersHandler(
    IDossierRepository dossiers,
    IDossierOrderRepository links,
    IDossierOrderGateway gateway,
    IDossierCustomerReader customers,
    IDossierUserReader users,
    IDossierStepService steps,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<TransferDossierOrders>
{
    public async Task<Result> Handle(TransferDossierOrders command, CancellationToken cancellationToken)
    {
        var permission = DossierSupport.EnsurePermission(currentUser, DossierPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (!gateway.IsAvailable)
        {
            return Result.Fail(DossierOrderSupport.GatewayUnavailable());
        }

        if (command.TargetDossierId == command.DossierId)
        {
            return Result.Fail(DossierSupport.Rule(
                DossierOrderSupport.TransferSameDossierRule,
                "Das Zieldossier muss ein anderes Dossier sein."));
        }

        // Kennzeichen «Auftragstransfer» des angemeldeten Benutzers (PM:1407-1421; A-Dos-02).
        var allowed = await EnsureTransferFlagAsync(cancellationToken);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var source = await DossierOrderSupport.LoadOpenDossierAsync(dossiers, customers, command.DossierId, clock.Today, cancellationToken);
        if (source.IsFailed)
        {
            return source.ToResult();
        }

        var target = await dossiers.GetByIdAsync(DossierId.From(command.TargetDossierId), cancellationToken);
        if (target is null)
        {
            return Result.Fail(DossierSupport.DossierNotFound(command.TargetDossierId));
        }

        if (target.IsLockedOn(clock.Today))
        {
            return Result.Fail(DossierSupport.Rule(
                DossierOrderSupport.TargetLockedRule,
                "Das Zieldossier ist inaktiv oder abgeschlossen; dorthin lassen sich keine Aufträge verschieben."));
        }

        var wanted = command.OrderIds.Distinct().ToList();
        var orders = await DossierOrderSupport.ListLiveOrdersAsync(gateway, source.Value.Id, cancellationToken);
        if (orders.IsFailed)
        {
            return orders.ToResult();
        }

        var inDossier = orders.Value.Select(order => order.OrderId).ToHashSet();
        var missing = wanted.Where(orderId => !inDossier.Contains(orderId)).ToList();
        if (missing.Count > 0)
        {
            return Result.Fail(DossierOrderSupport.OrderNotInDossier(missing[0]));
        }

        // (b) Der Auftrag verschiebt sich und alle Unteraufträge und meldet alle verschobenen Ids.
        var moved = await gateway.MoveAsync(wanted, target.Id.Value, cancellationToken);
        if (moved.IsFailed)
        {
            return moved.ToResult();
        }

        // (c) Verknüpfungen und Schritte aller gemeldeten Aufträge (Vertrag 2.5, «Transfer»).
        var all = moved.Value.Concat(wanted).Distinct().ToList();
        return await DossierOrderSupport.MoveLinksAsync(links, steps, all, target.Id, cancellationToken);
    }

    private async Task<Result> EnsureTransferFlagAsync(CancellationToken cancellationToken)
    {
        if (!users.IsAvailable)
        {
            return Result.Fail(IntegrationErrors.Unavailable(DossierSupport.UserReaderPort));
        }

        var user = currentUser.Id is { IsEmpty: false } id ? await users.FindAsync(id.Value, cancellationToken) : null;
        if (user is { CanTransferOrders: true })
        {
            return Result.Ok();
        }

        var error = new ForbiddenError("«Transfer» darf nur, wer das Kennzeichen «Auftragstransfer» trägt.");
        error.WithMetadata("flag", "CanTransferOrders");
        return Result.Fail(error);
    }
}

// ---------------------------------------------------------------------------
// «Checkliste nachtragen» und Verknüpfung umhängen (Vertrag 1.2 S-6, 2.3; Entwurf 6.5)
// ---------------------------------------------------------------------------

/// <summary>
/// Legt die Verknüpfung eines Auftrags an, der laut Auftrag in diesem Dossier liegt, oder hängt eine
/// in einem anderen Dossier liegende samt Schritten hierher um. Mit <see cref="ChecklistId"/> wird
/// die Auftrags-Checkliste gesetzt und die Schritte werden auf sie gebracht; ohne bleibt eine
/// bestehende Checkliste, wie sie ist. Wiederholbar: derselbe Aufruf ein zweites Mal ändert nichts.
/// </summary>
/// <param name="DossierId">Das Dossier.</param>
/// <param name="OrderId">Der Auftrag; muss laut Auftrag in diesem Dossier liegen.</param>
/// <param name="ChecklistId">Auftrags-Checkliste (R-11); <c>null</c> = die bisherige behalten bzw. keine.</param>
/// <returns>Die Id der Verknüpfung (für die Auftrags-Checkliste, <c>ListDossierSteps</c>).</returns>
public sealed record EnsureDossierOrderLink(Guid DossierId, Guid OrderId, Guid? ChecklistId) : ICommand<Guid>;

public sealed class EnsureDossierOrderLinkValidator : AbstractValidator<EnsureDossierOrderLink>
{
    public EnsureDossierOrderLinkValidator()
    {
        RuleFor(command => command.DossierId).NotEmpty();
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ChecklistId).Must(id => id != Guid.Empty).WithMessage("Die Checkliste ist ungültig.");
    }
}

public sealed class EnsureDossierOrderLinkHandler(
    IDossierRepository dossiers,
    IDossierOrderRepository links,
    IDossierOrderGateway gateway,
    IProjectChecklistRepository checklists,
    IDossierStepService steps,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<EnsureDossierOrderLink, Guid>
{
    public async Task<Result<Guid>> Handle(EnsureDossierOrderLink command, CancellationToken cancellationToken)
    {
        var permission = DossierSupport.EnsurePermission(currentUser, DossierPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (!gateway.IsAvailable)
        {
            return Result.Fail<Guid>(DossierOrderSupport.GatewayUnavailable());
        }

        // Gesperrtes Dossier: wie die Auftragsleiste (R-24). Der Kunde zählt hier nicht: Nachtragen
        // ändert keinen Auftrag, es ergänzt nur die eigene Verknüpfung.
        var loaded = await DossierOrderSupport.LoadOpenDossierAsync(dossiers, null, command.DossierId, clock.Today, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        var dossier = loaded.Value;
        var orders = await DossierOrderSupport.ListLiveOrdersAsync(gateway, dossier.Id, cancellationToken);
        if (orders.IsFailed)
        {
            return Result.Fail<Guid>(orders.Errors);
        }

        if (orders.Value.All(order => order.OrderId != command.OrderId))
        {
            return Result.Fail<Guid>(DossierOrderSupport.OrderNotInDossier(command.OrderId));
        }

        if (command.ChecklistId is { } checklistId
            && await DossierOrderSupport.CheckOrderChecklistAsync(checklists, dossier, checklistId, cancellationToken) is { } rejected)
        {
            return Result.Fail<Guid>(rejected);
        }

        try
        {
            var link = await links.FindByOrderAsync(command.OrderId, cancellationToken);
            if (link is null)
            {
                var created = DossierOrder.Create(DossierOrderId.New(), dossier.Id, command.OrderId, command.ChecklistId);
                await links.AddAsync(created, cancellationToken);
                var reset = await steps.ResetAsync(dossier.Id, created.Id, command.ChecklistId, cancellationToken);
                if (reset.IsFailed)
                {
                    return Result.Fail<Guid>(reset.Errors);
                }

                return Result.Ok(created.Id.Value);
            }

            var changed = await Relink(link, dossier, command.ChecklistId, cancellationToken);
            if (changed.IsFailed)
            {
                return Result.Fail<Guid>(changed.Errors);
            }

            return Result.Ok(link.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>
    /// Eine bestehende Verknüpfung: hierher umhängen und, wenn verlangt, die Checkliste setzen.
    /// </summary>
    /// <remarks>
    /// Die Schritte einer Ebene liest der Dienst aus der Datenbank, also im gespeicherten Dossier.
    /// Liegt die Verknüpfung noch in einem anderen Dossier, werden die Schritte deshalb nicht in einem
    /// Zug umgehängt und neu geplant: Mit einer anderen Checkliste fallen die bisherigen Schritte weg
    /// (ihre Punkte gehören nicht zur neuen Checkliste) und die neuen entstehen gleich hier; mit
    /// derselben Checkliste wandern die Schritte mit, wie sie sind.
    /// </remarks>
    private async Task<Result> Relink(DossierOrder link, Dossier dossier, Guid? checklistId, CancellationToken cancellationToken)
    {
        var checklistChanges = checklistId is not null && checklistId != link.ChecklistId;
        if (link.DossierId != dossier.Id)
        {
            link.MoveTo(dossier.Id);
            links.Update(link);
            if (!checklistChanges)
            {
                // Keine oder dieselbe Checkliste: Die Schritte wandern mit, wie sie sind. Fehlende
                // Punkte ergänzt ein zweiter Aufruf, wenn die Verknüpfung hier gespeichert ist.
                await steps.MoveAsync([link.Id], dossier.Id, cancellationToken);
                return Result.Ok();
            }

            // Andere Checkliste: Die bisherigen Schritte fallen weg, die neuen entstehen gleich hier.
            await steps.RemoveAsync([link.Id], cancellationToken);
            link.AssignChecklist(checklistId);
            return await steps.ResetAsync(dossier.Id, link.Id, checklistId, cancellationToken);
        }

        // Ohne Angabe bleibt die bisherige Checkliste samt Schritten.
        if (checklistId is null)
        {
            return Result.Ok();
        }

        if (checklistChanges)
        {
            link.AssignChecklist(checklistId);
            links.Update(link);
        }

        // Dieselbe Checkliste ergänzt nur fehlende Schritte und behält die Kennzeichen (R-12).
        return await steps.ResetAsync(dossier.Id, link.Id, checklistId, cancellationToken);
    }
}

// ---------------------------------------------------------------------------
// Für Lager-Schnittstellen und Mietartikel-Transfer vorgemerkt (Vertrag 2.3; Entwurf 6.5)
// ---------------------------------------------------------------------------

/// <summary>
/// Löscht die Verknüpfung eines Auftrags samt Schritten (Soft Delete). Folgebefehl ohne Route für
/// andere Module (Vertrag M-9: nur Anmeldung); wiederholbar (S-3).
/// </summary>
/// <param name="OrderId">Der Auftrag.</param>
public sealed record RemoveDossierOrderLink(Guid OrderId) : ICommand;

public sealed class RemoveDossierOrderLinkValidator : AbstractValidator<RemoveDossierOrderLink>
{
    public RemoveDossierOrderLinkValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
    }
}

public sealed class RemoveDossierOrderLinkHandler(
    IDossierOrderRepository links,
    IDossierStepService steps,
    ICurrentUser currentUser)
    : ICommandHandler<RemoveDossierOrderLink>
{
    public async Task<Result> Handle(RemoveDossierOrderLink command, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        await DossierOrderSupport.RemoveLinkAsync(links, steps, command.OrderId, cancellationToken);
        return Result.Ok();
    }
}

/// <summary>
/// Hängt die Verknüpfungen dieser Aufträge samt Schritten ins Zieldossier um, nachdem der Auftrag
/// sie verschoben hat. Folgebefehl ohne Route für andere Module (Vertrag M-9: nur Anmeldung);
/// wiederholbar (S-3). Aufträge ohne Verknüpfung bleiben ohne.
/// </summary>
/// <param name="OrderIds">Die verschobenen Aufträge.</param>
/// <param name="TargetDossierId">Das Dossier, in dem die Aufträge jetzt liegen.</param>
public sealed record MoveDossierOrderLinks(IReadOnlyList<Guid> OrderIds, Guid TargetDossierId) : ICommand;

public sealed class MoveDossierOrderLinksValidator : AbstractValidator<MoveDossierOrderLinks>
{
    public MoveDossierOrderLinksValidator()
    {
        RuleFor(command => command.TargetDossierId).NotEmpty();
        RuleFor(command => command.OrderIds)
            .NotEmpty()
            .Must(ids => ids is null || ids.Count <= DossierOrderSupport.MaxOrderIds)
            .WithMessage($"Höchstens {DossierOrderSupport.MaxOrderIds} Aufträge auf einmal.");
        RuleForEach(command => command.OrderIds).NotEmpty();
    }
}

public sealed class MoveDossierOrderLinksHandler(
    IDossierRepository dossiers,
    IDossierOrderRepository links,
    IDossierStepService steps,
    ICurrentUser currentUser)
    : ICommandHandler<MoveDossierOrderLinks>
{
    public async Task<Result> Handle(MoveDossierOrderLinks command, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Die Wahrheit liegt beim Auftrag: Die Verknüpfung folgt ihm auch in ein gesperrtes Dossier.
        var target = await dossiers.GetByIdAsync(DossierId.From(command.TargetDossierId), cancellationToken);
        if (target is null)
        {
            return Result.Fail(DossierSupport.DossierNotFound(command.TargetDossierId));
        }

        return await DossierOrderSupport.MoveLinksAsync(
            links,
            steps,
            command.OrderIds.Distinct().ToList(),
            target.Id,
            cancellationToken);
    }
}
