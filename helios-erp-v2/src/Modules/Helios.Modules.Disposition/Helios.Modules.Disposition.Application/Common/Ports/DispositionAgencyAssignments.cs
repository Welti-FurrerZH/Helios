using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Disposition.Application.Common.Ports;

// Port Disposition → Auftrag für die Maske «Agentur Bestellung» (Entwurf Disposition 8.2, 5.5).
// DispoAgencyAssignment trägt dieselben Felder wie AgencyAssignmentDto des Auftrags (mit G-5).

/// <summary>Eine Zuteilung einer Agentur-Ressource (Arten 3 und 4) mit Etappe, Auftrag und Adressen.</summary>
public sealed record DispoAgencyAssignment
{
    public required DispoAssignment Assignment { get; init; }
    public required Guid OrderId { get; init; }
    public required int OrderNumber { get; init; }
    public required string OrderTitle { get; init; }
    public Guid? CustomerId { get; init; }
    public required Guid TaskId { get; init; }
    public required int TaskNumber { get; init; }
    public required string TaskName { get; init; }
    public required DateOnly TaskDateFrom { get; init; }
    public DateOnly? TaskDateTo { get; init; }
    public Guid? SchedulingDepartmentId { get; init; }
    public required IReadOnlyList<DispoTaskAddress> Addresses { get; init; }

    /// <summary>Status der Etappe (G-5); R-40 verlangt 25 bis 29.</summary>
    public int TaskStatus { get; init; }

    /// <summary>Dossier des Auftrags (G-5).</summary>
    public Guid? DossierId { get; init; }
}

/// <summary>Arbeitspapier einer Etappe als Mail-Anhang der Agentur-Bestellung (R-42).</summary>
public enum DispoPaperKind
{
    /// <summary>«Auftragsschein» der Etappe.</summary>
    OrderSlip = 1,

    /// <summary>«Lieferschein» der Etappe.</summary>
    DeliveryNote = 2,
}

/// <summary>Ein fertiges Arbeitspapier.</summary>
/// <param name="Content">Die Bytes der PDF-Datei.</param>
/// <param name="FileName">Vorgeschlagener Dateiname.</param>
public sealed record DispoPaper(byte[] Content, string FileName);

/// <summary>Zugang der Maske «Agentur Bestellung» zu den Zuteilungen und Arbeitspapieren des Auftrags.</summary>
public interface IDispositionAgencyAssignments
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Zuteilungen der Agenturmitarbeiter und Agenturfahrzeuge auf Etappen im Zeitraum (höchstens
    /// 92 Tage), auf Wunsch nur eines Dispositionsbereichs. Den Status der Etappe (R-40) filtert der
    /// Aufrufer.
    /// </summary>
    /// <param name="from">Erster Tag.</param>
    /// <param name="to">Letzter Tag (eingeschlossen).</param>
    /// <param name="departmentId">Nur dieser Dispositionsbereich, sonst alle.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyList<DispoAgencyAssignment>>> ListAsync(DateOnly from, DateOnly to, Guid? departmentId, CancellationToken cancellationToken);

    /// <summary>
    /// Bindet Zuteilungen an eine Agentur-Bestellung oder löst sie (<paramref name="agencyOrderId"/>
    /// leer). Nachmeldung nach dem eigenen Speichern (Vertrag S-2); wiederholbar. Der Adapter teilt
    /// über 200 Ids selbst auf.
    /// </summary>
    /// <param name="assignmentIds">Die Zuteilungen; ohne Ids geschieht nichts.</param>
    /// <param name="agencyOrderId">Die Bestellung oder leer.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result> LinkAsync(IReadOnlyCollection<Guid> assignmentIds, Guid? agencyOrderId, CancellationToken cancellationToken);

    /// <summary>Erzeugt ein Arbeitspapier der Etappe als PDF, ohne den Druck zu vermerken.</summary>
    /// <param name="orderId">Der Auftrag.</param>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="kind">Das Papier.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<DispoPaper>> BuildPaperAsync(Guid orderId, Guid taskId, DispoPaperKind kind, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung (M-5): leere Liste, Binden ohne Wirkung; ein Arbeitspapier scheitert mit
/// <c>integration.disposition_agency_assignments.unavailable</c> (die Mail geht dann ohne
/// Arbeitspapiere, mit Warnung).
/// </summary>
public sealed class UnavailableDispositionAgencyAssignments : IDispositionAgencyAssignments
{
    /// <summary>Kurzname des Ports im Regelnamen des Fehlers.</summary>
    public const string PortName = "disposition_agency_assignments";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<DispoAgencyAssignment>>> ListAsync(DateOnly from, DateOnly to, Guid? departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<DispoAgencyAssignment>>([]));

    /// <inheritdoc />
    public Task<Result> LinkAsync(IReadOnlyCollection<Guid> assignmentIds, Guid? agencyOrderId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());

    /// <inheritdoc />
    public Task<Result<DispoPaper>> BuildPaperAsync(Guid orderId, Guid taskId, DispoPaperKind kind, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<DispoPaper>(IntegrationErrors.Unavailable(PortName)));
}
