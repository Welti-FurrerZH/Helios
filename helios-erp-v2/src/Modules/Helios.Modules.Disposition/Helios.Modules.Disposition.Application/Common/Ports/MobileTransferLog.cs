using FluentResults;

namespace Helios.Modules.Disposition.Application.Common.Ports;

/// <summary>
/// Port Disposition → Tablet: das Protokoll der Übertragung einer Etappe für den Dialog
/// «Transferstatus» der Tafel (Entwurf XOR 6.3, 8.4; Original <c>xsp_MOBJ_GetLogAndError</c>). Der
/// Adapter des Hosts ruft <c>ListTaskTransferEvents(taskId)</c> des Moduls Tablet und übernimmt dessen
/// Zeilen Feld für Feld.
/// </summary>
public interface IMobileTransferLog
{
    /// <summary><c>true</c>, wenn ein Anbieter angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Die Ereignisse der Etappe, jüngste zuerst (höchstens 200).</summary>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyList<MobileTransferLogRow>>> ListAsync(Guid taskId, CancellationToken cancellationToken);
}

/// <summary>Eine Zeile des Dialogs «Transferstatus» in der Reihenfolge der Spalten des Originals.</summary>
/// <param name="RunNumber">Spalte «ID»: Nummer des Laufs; 0 ohne.</param>
/// <param name="OrderNumber">Spalte «Auftrags-Nr.»: Kennung auf dem Tablet («300-00001-A1»).</param>
/// <param name="OccurredAt">Spalte «Datum» (UTC).</param>
/// <param name="Remarks">Spalte «Bemerkung».</param>
/// <param name="Kind">Spalte «Typ» («gesendet», «nicht gesendet», «abgeholt», …).</param>
/// <param name="Error">Spalte «Fehler»: Grund als Text; leer ohne.</param>
public sealed record MobileTransferLogRow(int RunNumber, string OrderNumber, DateTime OccurredAt, string Remarks, string Kind, string Error);

/// <summary>
/// Ersatz-Umsetzung (M-5), solange die Schnittstelle zum Tablet nicht angeschlossen ist: ein leeres
/// Protokoll, kein Fehler.
/// </summary>
public sealed class UnavailableMobileTransferLog : IMobileTransferLog
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "mobile_transfer_log";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<MobileTransferLogRow>>> ListAsync(Guid taskId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<MobileTransferLogRow>>([]));
}
