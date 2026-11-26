using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Tablet.Application.Common.Ports;

/// <summary>
/// Gibt einen Anhang in eine allgemeine Dokumentablage zur Etappe (Entwurf 6.1, 6.4). Ein Anbieter ist
/// nicht gebaut: Bis dahin liegen die Anhänge in <c>tablet.attachments</c>; Paket X6 legt sie unter
/// «Dokumente» ab (Reg. C-073).
/// </summary>
public interface ITabletDocumentSink
{
    /// <summary><c>true</c>, wenn ein Anbieter angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Legt die Datei zur Etappe ab; Rückgabe: Id des Dokuments.</summary>
    Task<Result<Guid>> StoreAsync(Guid taskId, string fileName, string mediaType, byte[] content, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: scheitert mit <c>integration.tablet_document_sink.unavailable</c>.</summary>
public sealed class UnavailableTabletDocumentSink : ITabletDocumentSink
{
    /// <summary>Kurzname des Ports im Regelnamen des Fehlers.</summary>
    public const string PortName = "tablet_document_sink";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<Guid>> StoreAsync(Guid taskId, string fileName, string mediaType, byte[] content, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<Guid>(IntegrationErrors.Unavailable(PortName)));
}
