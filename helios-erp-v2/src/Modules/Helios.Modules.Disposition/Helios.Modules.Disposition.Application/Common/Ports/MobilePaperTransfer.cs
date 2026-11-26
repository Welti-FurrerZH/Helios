using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Disposition.Application.Common.Ports;

/// <summary>
/// Übertragung des Arbeitspapiers einer Etappe an das Tablet («Mobil transfer», Entwurf Disposition
/// 5.7; Reg. C-054). Der Dienst liegt nicht vor: Ein Adapter folgt in einem eigenen Paket (D8). Bis
/// dahin zeigt die Tafel den Übertragungsstatus und blendet die Knöpfe aus.
/// </summary>
public interface IMobilePaperTransfer
{
    /// <summary><c>true</c>, wenn ein Anbieter angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Überträgt das Arbeitspapier der Etappe an eine Zuteilung oder, ohne Angabe, an den Teamleiter.</summary>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="assignmentId">Die Zuteilung oder leer.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result> SendAsync(Guid taskId, Guid? assignmentId, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung (M-5): scheitert mit <c>integration.mobile_paper_transfer.unavailable</c>.</summary>
public sealed class UnavailableMobilePaperTransfer : IMobilePaperTransfer
{
    /// <summary>Kurzname des Ports im Regelnamen des Fehlers.</summary>
    public const string PortName = "mobile_paper_transfer";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result> SendAsync(Guid taskId, Guid? assignmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail(IntegrationErrors.Unavailable(PortName)));
}
