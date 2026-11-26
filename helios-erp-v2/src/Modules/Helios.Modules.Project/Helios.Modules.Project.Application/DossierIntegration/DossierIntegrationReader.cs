namespace Helios.Modules.Project.Application.DossierIntegration;

/// <summary>Die beiden Kennzeichen einer Projektcheckliste, die die Serienrechnung liest.</summary>
public sealed record ChecklistSerialInvoiceFlags(Guid ChecklistId, bool IsSerialInvoice, bool IsPreliminaryPayment);

/// <summary>
/// Abfragen für das Angebot nach aussen, die das Repository des Dossiers nicht bietet. Alle
/// Methoden lesen nur Daten des aktuellen Mandanten, auch gelöschte Zeilen, und verfolgen nichts.
/// </summary>
public interface IDossierIntegrationReader
{
    /// <summary>Kennzeichen der Checklisten mit diesen Ids, auch gelöschter (wie das Original); unbekannte fehlen.</summary>
    Task<IReadOnlyList<ChecklistSerialInvoiceFlags>> FindChecklistFlagsAsync(
        IReadOnlyCollection<Guid> checklistIds,
        CancellationToken cancellationToken = default);

    /// <summary>Alte Dossierschlüssel (<c>tblProject.intProjectID</c>) zur Id, auch gelöschter Dossiers; unbekannte fehlen.</summary>
    Task<IReadOnlyDictionary<int, Guid>> ResolveLegacyIdsAsync(
        IReadOnlyCollection<int> legacyIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Anzahl der Dossiers, die seit <paramref name="since"/> angelegt oder geändert wurden, auch
    /// gelöschter; dieselbe Auswahl wie <c>IDossierRepository.ListChangedSinceAsync</c>.
    /// </summary>
    Task<int> CountChangedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default);
}
