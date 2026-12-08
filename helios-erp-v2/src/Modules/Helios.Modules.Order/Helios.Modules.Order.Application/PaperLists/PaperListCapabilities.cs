using FluentResults;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.PaperLists;

/// <summary>
/// Was die Masken rund um den Materialschein über die Rechte hinaus wissen müssen (Entwurf
/// Materialschein 8.5): die Ansichten der Maske «Materialschein bearbeiten» (R-02, R-03), den eigenen
/// Bereich (L-12) und den Anschluss von Dossier und Artikelstamm. Verlangt eines der Rechte der vier
/// Masken.
/// </summary>
public sealed record GetPaperListCapabilities : IQuery<PaperListCapabilitiesDto>;

/// <summary>Antwort von <see cref="GetPaperListCapabilities"/>.</summary>
/// <param name="CanMarkReady">Ansicht Bereitstellen mit Speichern (<c>order.materialslips.edit</c>).</param>
/// <param name="CanSetLocation">Ansicht Standort (zusätzlich <c>disposition.board.edit</c>, R-02).</param>
/// <param name="OwnDepartmentId">Bereich des Benutzers; leer ohne Bereich oder ohne Systemverwaltung.</param>
/// <param name="IsDepartmentFixed">L-12: kein Administrator und eigener Bereich bekannt; «Auftragsscheine drucken» zeigt nur diesen Bereich.</param>
/// <param name="Dossiers">Das Dossier (P-2) ist angeschlossen: Dossier-Nr. und Filter «Dossier aktiv» wirken.</param>
/// <param name="EmptySlipItems">Der Artikelstamm ist angeschlossen: Der leere Schein hat eine Materialliste.</param>
public sealed record PaperListCapabilitiesDto(
    bool CanMarkReady,
    bool CanSetLocation,
    Guid? OwnDepartmentId,
    bool IsDepartmentFixed,
    bool Dossiers,
    bool EmptySlipItems);

public sealed class GetPaperListCapabilitiesHandler(
    IPaperListUsers users,
    IDossierDirectory dossiers,
    IEmptySlipItemCatalog catalog,
    ICurrentUser currentUser)
    : IQueryHandler<GetPaperListCapabilities, PaperListCapabilitiesDto>
{
    private static readonly string[] _maskPermissions =
    [
        PaperListPermissions.MaterialSlipsView,
        PaperListPermissions.MaterialSlipsEdit,
        PaperListPermissions.DeliveryNotesView,
        PaperListPermissions.DeliveryNotesEdit,
        PaperListPermissions.EmptyMaterialSlipsView,
        PaperListPermissions.OrderSlipsView,
        PaperListPermissions.OrderSlipsEdit,
    ];

    public async Task<Result<PaperListCapabilitiesDto>> Handle(GetPaperListCapabilities query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<PaperListCapabilitiesDto>(new UnauthorizedError());
        }

        if (!_maskPermissions.Any(currentUser.HasPermission))
        {
            return Result.Fail<PaperListCapabilitiesDto>(ForbiddenError.MissingPermission(PaperListPermissions.MaterialSlipsView));
        }

        var ownDepartmentId = await PaperListSupport.OwnDepartmentAsync(users, currentUser, cancellationToken).ConfigureAwait(false);
        return Result.Ok(new PaperListCapabilitiesDto(
            CanMarkReady: currentUser.HasPermission(PaperListPermissions.MaterialSlipsEdit),
            CanSetLocation: PaperListSupport.CanSetLocation(currentUser),
            OwnDepartmentId: ownDepartmentId,
            IsDepartmentFixed: ownDepartmentId is not null && !PaperListSupport.IsAdministrator(currentUser),
            Dossiers: dossiers.IsAvailable,
            EmptySlipItems: catalog.IsAvailable));
    }
}
