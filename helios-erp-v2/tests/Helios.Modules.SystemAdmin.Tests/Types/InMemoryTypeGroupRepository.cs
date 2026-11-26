using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Types;

/// <summary>
/// Datenzugriff der Maske «Typen» im Speicher. Verhält sich wie der echte Speicher: sichtbar
/// ist nur, was zur Firma der Anfrage gehört und nicht gelöscht ist; ein neuer Typ erhält beim
/// Hinzufügen die Firma der Anfrage; Löschen markiert die Zeile nur. Die Werte eines Typs
/// werden immer alle geliefert, auch die gelöschten.
/// </summary>
internal sealed class InMemoryTypeGroupRepository(TenantId company, IDateTimeProvider clock) : ITypeGroupRepository
{
    /// <summary>Name, den der Speicher beim Löschen einträgt (Anmeldename von <c>StubCurrentUser</c>).</summary>
    public const string Actor = "a.admin";

    /// <summary>Alle Zeilen der Tabelle, auch gelöschte und solche anderer Firmen.</summary>
    public List<TypeGroup> Rows { get; } = [];

    /// <summary>Anzahl der Aufrufe von <see cref="Update"/>.</summary>
    public int Updates { get; private set; }

    private IEnumerable<TypeGroup> Visible =>
        Rows.Where(group => !group.IsDeleted && group.TenantId == company.Value);

    /// <summary>Legt einen Typ unmittelbar in der Tabelle ab; ohne Angabe in der Firma der Anfrage.</summary>
    public TypeGroup Seed(int key, string name, TenantId? inCompany = null)
    {
        var group = TypeGroup.Create(TypeGroupId.New(), key, name);
        group.SetTenant(inCompany ?? company);
        Rows.Add(group);
        return group;
    }

    public Task<IReadOnlyList<TypeGroup>> ListAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<TypeGroup> result = [.. Visible];
        return Task.FromResult(result);
    }

    public Task<TypeGroup?> GetByIdAsync(TypeGroupId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible.FirstOrDefault(group => group.Id == id));

    public Task<TypeGroup?> FindByKeyAsync(int key, CancellationToken cancellationToken = default) =>
        Task.FromResult(Visible.FirstOrDefault(group => group.Key == key));

    public Task<int> NextKeyAsync(CancellationToken cancellationToken = default)
    {
        // Wie der echte Speicher: auch gelöschte Typen der Firma zählen mit.
        var highest = Rows
            .Where(group => group.TenantId == company.Value)
            .Select(group => group.Key)
            .DefaultIfEmpty(0)
            .Max();
        return Task.FromResult(Math.Max(highest, TypeGroup.FirstNewKey - 1) + 1);
    }

    public Task AddAsync(TypeGroup group, CancellationToken cancellationToken = default)
    {
        // Wie der Speicher-Interceptor: eine neue Zeile erhält die Firma der Anfrage.
        if (group.TenantId == Guid.Empty)
        {
            group.SetTenant(company);
        }

        Rows.Add(group);
        return Task.CompletedTask;
    }

    public void Update(TypeGroup group) => Updates++;

    public void Remove(TypeGroup group) => group.MarkDeleted(clock.UtcNow, Actor);
}
