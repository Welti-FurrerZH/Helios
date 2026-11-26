using Helios.Modules.SystemAdmin.Domain.Types;

namespace Helios.Modules.SystemAdmin.Application.Types;

/// <summary>
/// Datenzugriff auf Typen. Alle Methoden arbeiten in der Firma der laufenden Anfrage: Typen
/// anderer Firmen und logisch gelöschte Typen gelten als nicht vorhanden. Ein Typ wird immer
/// mit allen seinen Werten geladen, auch den gelöschten (deren Nummern bleiben belegt).
/// </summary>
public interface ITypeGroupRepository
{
    /// <summary>Alle Typen der Firma mit ihren Werten, unsortiert.</summary>
    Task<IReadOnlyList<TypeGroup>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Lädt einen Typ zum Ändern; <c>null</c>, wenn es ihn in der Firma nicht gibt.</summary>
    Task<TypeGroup?> GetByIdAsync(TypeGroupId id, CancellationToken cancellationToken = default);

    /// <summary>Liest einen Typ über seinen festen Schlüssel, nur zum Lesen.</summary>
    Task<TypeGroup?> FindByKeyAsync(int key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Nächster freier Schlüssel für einen neuen Typ: mindestens
    /// <see cref="TypeGroup.FirstNewKey"/> und höher als jeder Schlüssel der Firma, auch
    /// höher als die Schlüssel gelöschter Typen.
    /// </summary>
    Task<int> NextKeyAsync(CancellationToken cancellationToken = default);

    Task AddAsync(TypeGroup group, CancellationToken cancellationToken = default);

    /// <summary>Meldet einen geladenen Typ als geändert.</summary>
    void Update(TypeGroup group);

    /// <summary>Löscht den Typ logisch. Die Zeile und ihre Werte bleiben in der Datenbank.</summary>
    void Remove(TypeGroup group);
}
