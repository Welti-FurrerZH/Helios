using FluentResults;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Tablet.Application.Common.Ports;

// Port Tablet -> Auftrag, Schreiben (Entwurf 6.1, 6.2). Der Adapter ruft die Befehle
// SetTaskTransferStatus und ApplyTabletReturn (Paket X2). Das Modul Tablet speichert keine Stunden,
// Liefermengen oder Status: Es schreibt ausschliesslich über diesen Port.

/// <summary>Änderung des Übertragungsstatus einer Etappe (Befehl <c>SetTaskTransferStatus</c>).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OnlyIfIn">Gesetzt wird nur, wenn der heutige Wert darin liegt; leer oder <c>null</c> = immer.</param>
/// <param name="NewStatus">Neuer Wert (5, 9 oder 54; <c>TabletTransferStatuses</c>).</param>
public sealed record TabletStatusChange(Guid TaskId, IReadOnlyList<int>? OnlyIfIn, int NewStatus);

/// <summary>Eine Ist-Zeile der Buchung (Eingabe von <c>ApplyTabletReturn</c>).</summary>
/// <param name="AssignmentId">Zuteilung; leer ohne.</param>
/// <param name="ResourceKind">1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="ResourceId">Die Ressource.</param>
/// <param name="FunctionId">Funktion; leer ohne.</param>
/// <param name="DateFrom">Datum von.</param>
/// <param name="DateTo">Datum bis.</param>
/// <param name="TimeFrom">Zeit von; leer ohne.</param>
/// <param name="TimeTo">Zeit bis; leer ohne.</param>
/// <param name="Hours">Stunden; nur Personen (XF-16: Fahrzeugzeilen setzen keine Stunden).</param>
/// <param name="Kilometres">Kilometer; nur Fahrzeuge.</param>
/// <param name="BreakHours">Pause; <c>null</c> = gespeicherte Pause bleibt.</param>
public sealed record TabletBookingResource(
    Guid? AssignmentId,
    int ResourceKind,
    Guid ResourceId,
    Guid? FunctionId,
    DateOnly DateFrom,
    DateOnly DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    decimal? Hours,
    decimal? Kilometres,
    decimal? BreakHours);

/// <summary>Liefermenge eines Artikels (XR-28; die Liefermenge wird gesetzt, nicht erhöht).</summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Quantity">Summe der Liefermengen der Datei.</param>
/// <param name="PositionId">Position der Etappe mit dem Artikel; leer, wenn eine neue entsteht.</param>
public sealed record TabletBookingMaterial(Guid ItemId, decimal Quantity, Guid? PositionId);

/// <summary>Eine Buchung (Befehl <c>ApplyTabletReturn</c>); wiederholbar: derselbe Inhalt ändert nichts.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="Resources">Ist-Zeilen (XR-22 bis XR-25).</param>
/// <param name="Materials">Liefermengen (XR-28).</param>
/// <param name="RaiseStatus">Etappe auf 30 heben (<c>RaiseStatusOnReturn</c>; Reg. C-075: nein).</param>
public sealed record TabletBooking(
    Guid TaskId,
    IReadOnlyList<TabletBookingResource> Resources,
    IReadOnlyList<TabletBookingMaterial> Materials,
    bool RaiseStatus)
{
    /// <summary>Bildet die Buchung aus dem Ergebnis des <see cref="ReturnPlanner"/>.</summary>
    public static TabletBooking FromPlan(TabletReturnPlan plan, bool raiseStatus)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return new TabletBooking(
            plan.TaskId,
            plan.Resources.Select(row => new TabletBookingResource(
                row.AssignmentId,
                row.ResourceKind,
                row.ResourceId,
                row.FunctionId,
                row.DateFrom,
                row.DateTo,
                row.TimeFrom,
                row.TimeTo,
                row.Hours,
                row.Kilometres,
                row.BreakHours)).ToList(),
            plan.Materials.Select(material => new TabletBookingMaterial(material.ItemId, material.Quantity, material.PositionId)).ToList(),
            raiseStatus);
    }
}

/// <summary>Ergebnis einer Buchung.</summary>
/// <param name="ReportId">Die Rückmeldung der Etappe.</param>
/// <param name="ChangedRows">Zahl geänderter oder angelegter Zeilen.</param>
/// <param name="Warnings">Warnungen als Regelnamen (z. B. verrechnete Zeile unverändert).</param>
public sealed record TabletBookingResult(Guid ReportId, int ChangedRows, IReadOnlyList<string> Warnings);

/// <summary>Schreibt Übertragungsstatus und Rückmeldung in das Modul Auftrag.</summary>
public interface ITabletOrderWriter
{
    /// <summary><c>true</c>, wenn ein Adapter angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Setzt den Übertragungsstatus (nur, wenn der heutige Wert passt); Rückgabe: Zahl der geänderten Etappen.</summary>
    Task<Result<int>> SetTransferStatusAsync(IReadOnlyList<TabletStatusChange> changes, CancellationToken cancellationToken);

    /// <summary>Verbucht Stunden, Kilometer, Pause, Liefermengen und setzt Status 54, in einer Klammer (5.5 Schritt 6).</summary>
    Task<Result<TabletBookingResult>> ApplyReturnAsync(TabletBooking booking, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: Schreiben scheitert mit <c>integration.tablet_order_writer.unavailable</c>.</summary>
public sealed class UnavailableTabletOrderWriter : ITabletOrderWriter
{
    /// <summary>Kurzname des Ports im Regelnamen des Fehlers.</summary>
    public const string PortName = "tablet_order_writer";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<int>> SetTransferStatusAsync(IReadOnlyList<TabletStatusChange> changes, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<int>(IntegrationErrors.Unavailable(PortName)));

    /// <inheritdoc />
    public Task<Result<TabletBookingResult>> ApplyReturnAsync(TabletBooking booking, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<TabletBookingResult>(IntegrationErrors.Unavailable(PortName)));
}
