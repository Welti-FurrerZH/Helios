using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Companies;

/// <summary>
/// Datenzugriff der Maske «Firma» im Speicher. Verhält sich wie der echte Speicher: gefunden
/// wird die Firma mit der verlangten Id, sofern sie nicht gelöscht ist.
/// </summary>
internal sealed class InMemoryCompanyRepository : ICompanyRepository
{
    /// <summary>Alle Zeilen der Tabelle, auch gelöschte.</summary>
    public List<Company> Rows { get; } = [];

    /// <summary>Anzahl der Aufrufe von <see cref="Update"/>.</summary>
    public int Updates { get; private set; }

    /// <summary>Anzahl der Lesezugriffe.</summary>
    public int Reads { get; private set; }

    /// <summary>Legt eine Firma unmittelbar in der Tabelle ab.</summary>
    public Company Seed(TenantId id, string name = "Muster Umzüge AG", bool isLoginAllowed = true)
    {
        var company = Company.Create(id, name, isLoginAllowed);
        Rows.Add(company);
        return company;
    }

    public Task<Company?> GetAsync(TenantId id, CancellationToken cancellationToken = default)
    {
        Reads++;
        return Task.FromResult(Rows.FirstOrDefault(company => !company.IsDeleted && company.Id == id));
    }

    public void Update(Company company) => Updates++;
}
