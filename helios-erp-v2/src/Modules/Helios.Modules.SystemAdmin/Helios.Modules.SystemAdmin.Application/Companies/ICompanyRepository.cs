using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Companies;

/// <summary>
/// Datenzugriff der Maske «Firma». Die Firma steht über den Mandanten; welche Firma gelesen
/// wird, bestimmt deshalb allein der Aufrufer – die Handler übergeben stets die Firma des
/// angemeldeten Benutzers.
/// </summary>
public interface ICompanyRepository
{
    /// <summary>Lädt die Firma zum Lesen oder Ändern; <c>null</c>, wenn es sie nicht gibt oder sie gelöscht ist.</summary>
    Task<Company?> GetAsync(TenantId id, CancellationToken cancellationToken = default);

    /// <summary>Meldet eine geladene Firma als geändert.</summary>
    void Update(Company company);
}
