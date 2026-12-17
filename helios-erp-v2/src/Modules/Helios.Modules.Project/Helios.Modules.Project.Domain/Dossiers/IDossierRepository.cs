using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Domain.Dossiers;

/// <summary>
/// Einschränkungen der Dossiersuche. Alle Angaben gelten gemeinsam (UND); was fehlt, schränkt
/// nicht ein. Gesucht wird nur über die Felder des Dossiers (Entwurf F-09, A-Dos-11).
/// </summary>
public sealed record DossierSearchCriteria
{
    public Guid? DepartmentId { get; init; }

    public Guid? BranchId { get; init; }

    /// <summary>
    /// Mit <see cref="BranchId"/>: auch Dossiers ohne Sparte (Auswahl der Schnellerfassung des WMS, WR-M31: ein Dossier
    /// ohne Sparte bleibt wählbar). Ohne <see cref="BranchId"/> ohne Wirkung.
    /// </summary>
    public bool IncludeWithoutBranch { get; init; }

    /// <summary>Dossiernummer von (einschliesslich).</summary>
    public long? NumberFrom { get; init; }

    /// <summary>Dossiernummer bis (einschliesslich).</summary>
    public long? NumberTo { get; init; }

    /// <summary>Teiltext der Bezeichnung (Zeile 1), ohne Rücksicht auf Gross- und Kleinschreibung.</summary>
    public string? Name { get; init; }

    /// <summary>Nur Dossiers eines dieser Kunden; eine leere Liste schränkt nicht ein.</summary>
    public IReadOnlyCollection<Guid>? CustomerIds { get; init; }

    public Guid? ResponsibleUserId { get; init; }

    public Guid? ConsultantUserId { get; init; }

    /// <summary><c>true</c> = nur aktive, <c>false</c> = nur inaktive (wie das Original), <c>null</c> = alle.</summary>
    public bool? IsActive { get; init; }

    /// <summary>Nur Dossiers, die an diesem Tag offen sind: Abschlussdatum leer oder nicht vor diesem Tag.</summary>
    public DateOnly? OpenOn { get; init; }

    /// <summary>Nur Dossiers mit diesen Ids (Ergebnis der Suche über Auftrag und Rechnung).</summary>
    public IReadOnlyCollection<DossierId>? Ids { get; init; }

    /// <summary>
    /// Freie Suche der Auswahlliste: Jedes Wort muss in einer Bezeichnung oder im Kundennamen
    /// vorkommen, oder es ist der Anfang der Dossiernummer (Punkte erlaubt) oder die Kundennummer.
    /// </summary>
    public string? Text { get; init; }
}

/// <summary>
/// Zugriff auf Dossiers. Implementierungen liefern nur Dossiers des aktuellen Mandanten; gelöschte
/// nur dort, wo es ausdrücklich verlangt ist.
/// </summary>
public interface IDossierRepository : IRepository<Dossier, DossierId>
{
    /// <summary>Ein Dossier des Mandanten, auch wenn es gelöscht ist; nicht verfolgt und nur zum Lesen.</summary>
    Task<Dossier?> FindIncludingDeletedAsync(DossierId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sucht nicht gelöschte Dossiers, sortiert nach Nummer absteigend (ohne Nummer zuletzt), dann
    /// nach Erstellungsdatum und Id absteigend, und liefert die verlangte Seite; nur zum Lesen.
    /// </summary>
    Task<(IReadOnlyList<Dossier> Items, int TotalCount)> SearchAsync(
        DossierSearchCriteria criteria,
        int skip,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>Die Dossiers mit diesen Ids in einer Abfrage; nur zum Lesen. Unbekannte Ids fehlen.</summary>
    Task<IReadOnlyList<Dossier>> ListByIdsAsync(
        IReadOnlyCollection<DossierId> ids,
        bool includeDeleted,
        CancellationToken cancellationToken = default);

    /// <summary>Die nicht gelöschten Dossiers, die diese Offerte führen, nach Nummer absteigend; nur zum Lesen.</summary>
    Task<IReadOnlyList<Dossier>> ListByQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die Dossiers, die seit <paramref name="since"/> angelegt oder geändert wurden (auch
    /// gelöschte), aufsteigend nach dem Zeitpunkt der letzten Änderung und der Id; nur zum Lesen.
    /// </summary>
    Task<IReadOnlyList<Dossier>> ListChangedSinceAsync(
        DateTimeOffset since,
        int skip,
        int take,
        CancellationToken cancellationToken = default);
}
