using FluentResults;

namespace Helios.Modules.Quotation.Application.Common.Ports;

/// <summary>
/// Freigabegrenze eines Benutzers für Offerten (Port; Anbieter: Systemverwaltung,
/// <c>GetApprovalLimit</c> mit dem Modul «Offerte», Altsystem Anwendung 78). Benutzt von Paket 3
/// der Offerte: «genehmigt» am Verkehrsträger (Offerte-Entwurf 4.7).
/// </summary>
public interface IOfferApprovalLimits
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die Grenze des Benutzers im Bereich der Offerte; <c>null</c> heisst «keine Grenze»: Der
    /// Benutzer darf nichts freigeben.
    /// </summary>
    /// <param name="userId">Der Benutzer, der freigeben will (der angemeldete).</param>
    /// <param name="departmentId">Bereich der Offerte; <c>null</c> für eine Offerte ohne Bereich.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<decimal?>> GetLimitAsync(Guid userId, Guid? departmentId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (Vertrag M-5): keine Grenze. Die
/// Kalkulation bleibt benutzbar; «genehmigt» lässt sich nicht setzen.
/// </summary>
public sealed class UnavailableOfferApprovalLimits : IOfferApprovalLimits
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<decimal?>> GetLimitAsync(Guid userId, Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<decimal?>(null));
}
