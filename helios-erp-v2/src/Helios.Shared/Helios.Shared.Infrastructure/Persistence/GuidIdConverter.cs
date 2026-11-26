using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Helios.Shared.Infrastructure.Persistence;

/// <summary>Speichert eine Strongly Typed Id als <c>uuid</c>.</summary>
public sealed class GuidIdConverter<TId>() : ValueConverter<TId, Guid>(id => id.Value, value => Create(value))
    where TId : struct, IGuidStronglyTypedId<TId>
{
    // Statische abstrakte Member dürfen nicht direkt in einem Ausdrucksbaum stehen.
    private static TId Create(Guid value) => TId.From(value);
}

public static class EntityTypeBuilderExtensions
{
    /// <summary>
    /// Konfiguriert eine Strongly Typed Id als Schlüsselspalte. Die Id wird immer von der
    /// Anwendung vergeben; EF Core darf daraus nicht auf «bereits gespeichert» schliessen.
    /// </summary>
    public static PropertyBuilder<TId> IsGuidId<TId>(this PropertyBuilder<TId> property)
        where TId : struct, IGuidStronglyTypedId<TId> =>
        property.HasConversion(new GuidIdConverter<TId>()).ValueGeneratedNever();

    /// <summary>
    /// Bildet die Versionsmarke auf die PostgreSQL-Systemspalte <c>xmin</c> ab. Sie ändert sich
    /// bei jedem Schreibzugriff auf die Zeile und dient der Erkennung gleichzeitiger Änderungen.
    /// </summary>
    public static PropertyBuilder<uint> IsRowVersionToken(this PropertyBuilder<uint> property) =>
        property.IsRowVersion();
}
