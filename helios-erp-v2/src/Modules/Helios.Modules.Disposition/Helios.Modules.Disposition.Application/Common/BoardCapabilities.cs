using FluentResults;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Disposition.Application.Common;

/// <summary>
/// Was die angeschlossenen Module und der Benutzer können (Vertrag M-7); was fehlt, blendet die
/// Oberfläche aus.
/// </summary>
/// <param name="Orders">Auftrag angeschlossen: Etappen, Zuteilen, Speichern. Ohne zeigt die Tafel nur Ressourcen und Ausfälle.</param>
/// <param name="Resources">Mitarbeiter angeschlossen: Ressourcen, Ausfälle, Funktionen, Agenturen.</param>
/// <param name="Names">Kunde, Adresse, Dossier und Systemverwaltung angeschlossen: Namen im Zeilenkopf.</param>
/// <param name="Proposal">Automatischer Besetzungsvorschlag («Disponieren»); nicht gebaut (Reg. C-058).</param>
/// <param name="Sms">SMS-Versand angeschlossen (Reg. C-054); ohne sind die Knöpfe ausgeblendet, die Felder bleiben.</param>
/// <param name="MobileTransfer">Übertragung an das Tablet angeschlossen (Reg. C-054).</param>
/// <param name="LeaveTypesVisible">Der Benutzer sieht die Art einer Absenz (R-31, Reg. C-053); sonst «Ausfall».</param>
public sealed record BoardCapabilitiesDto(
    bool Orders,
    bool Resources,
    bool Names,
    bool Proposal,
    bool Sms,
    bool MobileTransfer,
    bool LeaveTypesVisible);

/// <summary>
/// Fähigkeiten der Tafel (Route <c>GET api/v1/disposition/board/capabilities</c>, Paket D2). Verlangt
/// nur eine Anmeldung: Auch «Planung», «Agentur Bestellung» und die Listen richten sich danach.
/// </summary>
public sealed record GetBoardCapabilities : IQuery<BoardCapabilitiesDto>;

public sealed class GetBoardCapabilitiesHandler(
    IDispositionOrderGateway orders,
    IDispositionResourceDirectory resources,
    IDispositionNames names,
    ISmsDispatch sms,
    IMobilePaperTransfer mobileTransfer,
    ICurrentUser currentUser)
    : IQueryHandler<GetBoardCapabilities, BoardCapabilitiesDto>
{
    public Task<Result<BoardCapabilitiesDto>> Handle(GetBoardCapabilities query, CancellationToken cancellationToken)
    {
        var signedIn = DispositionPermissions.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return Task.FromResult<Result<BoardCapabilitiesDto>>(signedIn);
        }

        return Task.FromResult(Result.Ok(new BoardCapabilitiesDto(
            Orders: orders.IsAvailable,
            Resources: resources.IsAvailable,
            Names: names.IsAvailable,
            Proposal: false,
            Sms: sms.IsAvailable,
            MobileTransfer: mobileTransfer.IsAvailable,
            LeaveTypesVisible: DispositionPermissions.CanSeeLeaveTypes(currentUser))));
    }
}
