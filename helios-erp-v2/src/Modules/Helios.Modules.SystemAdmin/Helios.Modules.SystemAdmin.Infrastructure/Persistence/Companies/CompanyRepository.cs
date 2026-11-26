using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Companies;

/// <summary>
/// Datenzugriff der Maske «Firma». Die Firma steht über den Mandanten und hat deshalb keinen
/// Mandantenfilter; der Löschfilter des Modells gilt. Welche Firma gelesen wird, bestimmt der
/// Aufrufer mit der Id.
/// </summary>
internal sealed class CompanyRepository(SystemAdminDbContext context) : ICompanyRepository
{
    /// <summary>Die Firma wird von EF Core verfolgt; geänderte Felder erkennt es beim Speichern selbst.</summary>
    public Task<Company?> GetAsync(TenantId id, CancellationToken cancellationToken = default) =>
        context.Companies
            .AsTracking()
            .FirstOrDefaultAsync(company => company.Id == id, cancellationToken);

    /// <summary>Nur eine nicht verfolgte Instanz muss angehängt werden.</summary>
    public void Update(Company company)
    {
        if (context.Entry(company).State == EntityState.Detached)
        {
            context.Companies.Update(company);
        }
    }
}
