using FluentResults;
using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Application.Common;

/// <summary>
/// Rechnet alle Positionen eines Auftrags und seine Summen neu und speichert sie (Entwurf Auftrag
/// 8.2; Umsetzung: Paket 4, <c>OrderRecalculator</c> mit <c>PriceCalculator.Calculate</c> des
/// gemeinsamen Rechenkerns). Aufrufer: jeder Befehl, der Kopfwerte der Rechnung (Währung, Kurs,
/// Rabatte, Pauschal-Modus) oder Positionen ändert (R-07, R-19; Vertrag 4.4).
/// </summary>
public interface IOrderRecalculator
{
    /// <summary>Rechnet den Auftrag neu; die Änderungen speichert die Befehlsklammer.</summary>
    /// <param name="orderId">Der Auftrag.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task RecalculateAsync(OrderEntryId orderId, CancellationToken cancellationToken);
}

/// <summary>
/// Prüft, ob der Benutzer den Auftrag ändern darf: Recht <see cref="OrderPermissions.Edit"/>,
/// Dossier nicht gesperrt (R-33; Vertrag 2.9 über <c>IDossierDirectory</c>) und Kunde nicht gesperrt
/// (R-34 über <c>ICustomerDirectory</c>). Umsetzung: Paket 3 (<c>OrderAccessGuard</c>).
/// </summary>
public interface IOrderAccessGuard
{
    /// <summary>Erfolg, wenn der Auftrag geändert werden darf; sonst der Grund als Fehler.</summary>
    /// <param name="order">Der Auftrag.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result> EnsureEditableAsync(OrderEntry order, CancellationToken cancellationToken);
}

/// <summary>
/// Führt den Referenzauftrag nach (Entwurf Auftrag 4.11, <c>ReferenceOrderSync</c>): nach jedem
/// Befehl an Etappe, Position, Adresse oder Bedarf im selben Speichervorgang den Auftrag mit
/// <c>SourceOrderId</c> = dieser Auftrag. Nötig erst mit dem Kopieren in einen anderen Bereich
/// (Frage 1, Reg. C-048); bis dahin gilt <see cref="NoReferenceOrderSync"/>.
/// </summary>
public interface IReferenceOrderSync
{
    /// <summary>Führt die Etappe und ihre Unterzeilen im Referenzauftrag nach.</summary>
    /// <param name="taskId">Die geänderte Etappe.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task SyncTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken);
}

/// <summary>
/// Umsetzung ohne Wirkung, solange es keine Referenzaufträge gibt (Entwurf 8.2: «Paket 1 liefert eine
/// Umsetzung ohne Wirkung»). Eingetragen mit <c>TryAddScoped</c>; die spätere Umsetzung ersetzt sie.
/// </summary>
public sealed class NoReferenceOrderSync : IReferenceOrderSync
{
    /// <inheritdoc />
    public Task SyncTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken) => Task.CompletedTask;
}
