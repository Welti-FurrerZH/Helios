using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Disposition.Application.Common.Ports;

/// <summary>
/// SMS an die Ressourcen einer Etappe (Entwurf Disposition 5.7; Reg. C-054). Der Dienst liegt nicht
/// vor: Ein Adapter folgt in einem eigenen Paket (D8). Bis dahin führt die Tafel die SMS-Felder der
/// Zuteilung (Status, Bemerkung, Mobil) vollständig mit und blendet die Knöpfe aus.
/// </summary>
public interface ISmsDispatch
{
    /// <summary><c>true</c>, wenn ein Anbieter angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Sendet die SMS der Etappe an eine Zuteilung oder, ohne Angabe, an alle Personen der Etappe.</summary>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="assignmentId">Die Zuteilung oder leer.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result> SendAsync(Guid taskId, Guid? assignmentId, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung (M-5): scheitert mit <c>integration.sms_dispatch.unavailable</c>.</summary>
public sealed class UnavailableSmsDispatch : ISmsDispatch
{
    /// <summary>Kurzname des Ports im Regelnamen des Fehlers.</summary>
    public const string PortName = "sms_dispatch";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result> SendAsync(Guid taskId, Guid? assignmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail(IntegrationErrors.Unavailable(PortName)));
}
