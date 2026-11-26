using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Document.Domain.PrintLayouts;

/// <summary>
/// Zugriff auf Drucklayouts. Implementierungen liefern nur Layouts des aktuellen Mandanten, die
/// nicht gelöscht sind.
/// </summary>
public interface IPrintLayoutRepository : IRepository<PrintLayout, PrintLayoutId>
{
    /// <summary>Alle nicht gelöschten Drucklayouts des Mandanten, unsortiert.</summary>
    Task<IReadOnlyList<PrintLayout>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Die Vorgabe eines Bereichs (<paramref name="departmentId"/> gesetzt) bzw. der Firma
    /// (<c>null</c>: das Layout ohne Bereich, das Vorgabe ist); <c>null</c>, wenn es keine gibt.
    /// </summary>
    Task<PrintLayout?> FindDefaultAsync(Guid? departmentId, CancellationToken cancellationToken = default);
}
