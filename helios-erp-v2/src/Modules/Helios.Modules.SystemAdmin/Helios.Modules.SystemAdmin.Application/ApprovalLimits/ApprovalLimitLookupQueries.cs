using FluentResults;
using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.ApprovalLimits;

// Abfrage für andere Module (zuerst die Offerte). Sie wird über MediatR aufgerufen:
//
//   var result = await sender.Send(
//       new GetApprovalLimit(currentUser.Id!.Value, ApprovalModule.Quotation, quotation.DepartmentId),
//       cancellationToken);
//   if (result.IsSuccess && result.Value.Allows(carrier.SellAmount)) { /* «genehmigt» darf gesetzt werden */ }
//
// Berechtigung: Jeder angemeldete Benutzer liest seine eigene Grenze; die Grenzen anderer
// Benutzer liest nur, wer die Maske «Benutzerautorisierung» ansehen darf.
//
// Regel des Altsystems (Fundstellen an ApprovalLimit):
//   - Es gilt genau die Zeile für Modul, Benutzer und Bereich des Belegs. Der Bereich wird
//     auf Gleichheit verglichen; einen Eintrag «alle Bereiche» gibt es nicht. Eine Grenze
//     «ohne Bereich» gilt nur für Belege ohne Bereich, und ein Beleg ohne Bereich findet nur
//     sie.
//   - Ohne Zeile gibt es keine Grenze: der Benutzer darf nichts freigeben (Amount = null).
//   - Freigeben darf er, wenn der Betrag des Belegs kleiner oder gleich der Grenze ist.
//     Bei der Offerte ist das je Verkehrsträger dessen Verkaufsbetrag in der Firmenwährung
//     ohne Mehrwertsteuer (decAmountSell).
//   - Gesperrte, gelöschte oder nicht mehr zugeordnete Benutzer behalten ihre Zeile; das
//     Altsystem prüfte hier nichts, und anmelden können sie sich ohnehin nicht.
//
// Das Altsystem las die Grenze einmal beim Laden der Offerte und prüfte sie nur in der
// Oberfläche. Das Offertmodul muss beim Speichern von «genehmigt» auf dem Server prüfen,
// mit dem Bereich und dem Betrag des gespeicherten Belegs.

/// <summary>
/// Die wirksame Freigabegrenze eines Benutzers für ein Modul und den Bereich eines Belegs.
/// </summary>
/// <param name="UserId">Der Benutzer, der freigeben will.</param>
/// <param name="Module">Das Modul des Belegs.</param>
/// <param name="DepartmentId">Der Bereich des Belegs; <c>null</c>, wenn der Beleg keinen Bereich trägt.</param>
public sealed record GetApprovalLimit(UserId UserId, ApprovalModule Module, DepartmentId? DepartmentId)
    : IQuery<EffectiveApprovalLimit>;

public sealed class GetApprovalLimitHandler(
    IApprovalLimitRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetApprovalLimit, EffectiveApprovalLimit>
{
    public async Task<Result<EffectiveApprovalLimit>> Handle(GetApprovalLimit query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.TenantId is not { IsEmpty: false } || query.UserId.IsEmpty)
        {
            return Result.Fail<EffectiveApprovalLimit>(ForbiddenError.MissingPermission(ApprovalLimitPermissions.View));
        }

        if (!ApprovalLimitSupport.IsOwn(currentUser, query.UserId) && !currentUser.HasPermission(ApprovalLimitPermissions.View))
        {
            return Result.Fail<EffectiveApprovalLimit>(ForbiddenError.MissingPermission(ApprovalLimitPermissions.View));
        }

        // Ein unbekanntes Modul oder ein leerer Bereich hat keine Zeile: keine Grenze.
        if (!ApprovalModules.IsDefined(query.Module) || query.DepartmentId is { IsEmpty: true })
        {
            return Result.Ok(new EffectiveApprovalLimit(null));
        }

        var amount = await repository.FindAmountAsync(query.Module, query.UserId, query.DepartmentId, cancellationToken);
        return Result.Ok(new EffectiveApprovalLimit(amount));
    }
}
