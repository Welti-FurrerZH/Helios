using Helios.Modules.SystemAdmin.Domain.Notices;

namespace Helios.Modules.SystemAdmin.Application.Notices;

/// <summary>
/// Datenzugriff der internen Mitteilungen. Alle Methoden arbeiten in der Firma der laufenden
/// Anfrage: Mitteilungen anderer Firmen und logisch gelöschte Zeilen gelten als nicht vorhanden.
/// </summary>
public interface INoticeRepository
{
    /// <summary>Alle Mitteilungen der Firma, unsortiert.</summary>
    Task<IReadOnlyList<Notice>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Die Mitteilungen der Firma, die am angegebenen Tag auf der Startseite erscheinen
    /// (<see cref="Notice.IsVisibleOn"/>), unsortiert.
    /// </summary>
    Task<IReadOnlyList<Notice>> ListVisibleOnAsync(DateOnly day, CancellationToken cancellationToken = default);

    /// <summary>Lädt eine Mitteilung zum Ändern; <c>null</c>, wenn es sie in der Firma nicht gibt.</summary>
    Task<Notice?> GetByIdAsync(NoticeId id, CancellationToken cancellationToken = default);

    Task AddAsync(Notice notice, CancellationToken cancellationToken = default);

    /// <summary>Meldet eine geladene Mitteilung als geändert.</summary>
    void Update(Notice notice);

    /// <summary>Löscht die Mitteilung logisch. Die Zeile bleibt in der Datenbank.</summary>
    void Remove(Notice notice);
}
