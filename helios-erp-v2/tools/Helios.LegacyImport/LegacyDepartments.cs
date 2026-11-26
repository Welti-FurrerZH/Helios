using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

/// <summary>Gemeinsame Zuordnung der Bereiche für die Übernahmen: alter Schlüssel → neue Id.</summary>
public static class LegacyDepartments
{
    /// <summary>
    /// Bereiche des Mandanten, die aus dem Altsystem stammen: alter Schlüssel
    /// (<c>intCompDepID</c>) → neue Id. Gelöschte Bereiche gehören dazu.
    /// </summary>
    public static async Task<IReadOnlyDictionary<int, Guid>> LoadAsync(
        SystemAdminDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var departments = await context.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId && department.LegacyId != null)
            .Select(department => new { LegacyId = department.LegacyId!.Value, department.Id })
            .ToListAsync(cancellationToken);

        return departments.ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value);
    }
}
