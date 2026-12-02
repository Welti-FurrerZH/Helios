using System.Text.Json;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;

/// <summary>
/// Gemeinsame Bausteine der Tabellen des Mietkontos (Schema <c>warehouse</c>, Tabellen <c>rent_*</c>; Entwurf
/// Mietkonto 3). Namen in snake_case und die Abfragefilter (Mandant, gelöscht) setzt <c>HeliosDbContext</c>.
/// </summary>
internal static class RentalModelBuilding
{
    public const string NotDeletedFilter = "is_deleted = false";

    public const string LegacyIdFilter = "legacy_id IS NOT NULL";

    /// <summary>Spaltentyp der Id-Listen.</summary>
    public const string JsonColumnType = "jsonb";

    /// <summary>Höchstens so viele Ids in einer Abfrage mit <c>IN (…)</c> (V K-6).</summary>
    public const int MaxIdsPerQuery = 200;

    /// <summary>Höchstens so viele Zeilen liefert eine Abfrage mit <c>take</c>.</summary>
    public const int MaxTake = 1_000;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.General);

    /// <summary>Tabelle, Schlüssel, Versionsmarke (<c>xmin</c>) und Audit-Spalten einer Entität mit Mandant, Audit und Soft Delete.</summary>
    public static void ConfigureRentRow<TEntity, TId>(this EntityTypeBuilder<TEntity> builder, string tableName)
        where TEntity : AuditableEntity<TId>
        where TId : struct, IGuidStronglyTypedId<TId>
    {
        builder.ToTable(tableName);

        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).IsGuidId();
        builder.Property(entity => entity.Version).IsRowVersionToken();

        builder.Property(entity => entity.CreatedBy).HasMaxLength(RentalValues.AuditUserMaxLength).IsRequired();
        builder.Property(entity => entity.ModifiedBy).HasMaxLength(RentalValues.AuditUserMaxLength);
        builder.Property(entity => entity.DeletedBy).HasMaxLength(RentalValues.AuditUserMaxLength);

        builder.Ignore(entity => entity.DomainEvents);
    }

    /// <summary>Menge: <c>numeric(10,2)</c>, Pflicht.</summary>
    public static PropertyBuilder<decimal> IsQuantity(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(RentalValues.QuantityPrecision, RentalValues.QuantityScale).IsRequired();

    /// <summary>Betrag und Preis: <c>numeric(18,2)</c>, Pflicht.</summary>
    public static PropertyBuilder<decimal> IsMoney(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(RentalValues.MoneyPrecision, RentalValues.MoneyScale).IsRequired();

    /// <summary>Verweis auf eine Entität des Mietkontos als <c>uuid</c>.</summary>
    public static PropertyBuilder<TId> IsRentReference<TId>(this PropertyBuilder<TId> property)
        where TId : struct, IGuidStronglyTypedId<TId> =>
        property.HasConversion(new GuidIdConverter<TId>()).IsRequired();

    /// <summary>Optionaler Verweis auf eine Entität des Mietkontos als <c>uuid</c>.</summary>
    public static PropertyBuilder<TId?> IsOptionalRentReference<TId>(this PropertyBuilder<TId?> property)
        where TId : struct, IGuidStronglyTypedId<TId> =>
        property.HasConversion(new GuidIdConverter<TId>());

    /// <summary>
    /// Liste von Ids als <c>jsonb</c>-Feld (Entwurf 3.5 «JSON-Listen»): geschrieben und gelesen als Ganzes,
    /// verglichen nach Inhalt.
    /// </summary>
    public static PropertyBuilder<IReadOnlyList<TValue>> IsJsonList<TValue>(this PropertyBuilder<IReadOnlyList<TValue>> property)
    {
        var converter = new ValueConverter<IReadOnlyList<TValue>, string>(
            list => JsonSerializer.Serialize(list, JsonOptions),
            json => Deserialize<TValue>(json));

        var comparer = new ValueComparer<IReadOnlyList<TValue>>(
            (left, right) => (left ?? Array.Empty<TValue>()).SequenceEqual(right ?? Array.Empty<TValue>()),
            list => list.Aggregate(0, (hash, value) => HashCode.Combine(hash, value)),
            list => list.ToList());

        property.HasConversion(converter, comparer).HasColumnType(JsonColumnType).IsRequired();
        return property;
    }

    /// <summary>Liste typisierter Ids als <c>jsonb</c>-Feld mit den nackten Ids (wie <see cref="IsJsonList{TValue}"/>).</summary>
    public static PropertyBuilder<IReadOnlyList<TId>> IsJsonIdList<TId>(this PropertyBuilder<IReadOnlyList<TId>> property)
        where TId : struct, IGuidStronglyTypedId<TId>
    {
        var converter = new ValueConverter<IReadOnlyList<TId>, string>(
            list => SerializeIds(list),
            json => DeserializeIds<TId>(json));

        var comparer = new ValueComparer<IReadOnlyList<TId>>(
            (left, right) => (left ?? Array.Empty<TId>()).SequenceEqual(right ?? Array.Empty<TId>()),
            list => list.Aggregate(0, (hash, value) => HashCode.Combine(hash, value)),
            list => list.ToList());

        property.HasConversion(converter, comparer).HasColumnType(JsonColumnType).IsRequired();
        return property;
    }

    /// <summary>Teilt Ids in Abschnitte für <c>IN (…)</c> (ohne Doppel).</summary>
    public static IEnumerable<TId[]> InChunks<TId>(IEnumerable<TId> ids) => ids.Distinct().Chunk(MaxIdsPerQuery);

    /// <summary>Begrenzt <c>take</c> auf 1 bis <see cref="MaxTake"/>.</summary>
    public static int Take(int take) => Math.Clamp(take, 1, MaxTake);

    /// <summary>Audit-Name für das weiche Löschen.</summary>
    public static string Actor(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? AuditingInterceptor.SystemUser : currentUser.UserName;

    /// <summary>Hängt eine nicht verfolgte Instanz an; verfolgte ändert EF Core selbst.</summary>
    public static void UpdateTracked<TEntity>(DbContext context, TEntity entity)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (context.Entry(entity).State == EntityState.Detached)
        {
            context.Set<TEntity>().Update(entity);
        }
    }

    private static IReadOnlyList<TValue> Deserialize<TValue>(string json) =>
        string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<List<TValue>>(json, JsonOptions) ?? [];

    private static string SerializeIds<TId>(IReadOnlyList<TId> ids)
        where TId : struct, IGuidStronglyTypedId<TId> =>
        JsonSerializer.Serialize(ids.Select(id => id.Value).ToList(), JsonOptions);

    private static IReadOnlyList<TId> DeserializeIds<TId>(string json)
        where TId : struct, IGuidStronglyTypedId<TId> =>
        Deserialize<Guid>(json).Select(value => TId.From(value)).ToList();
}
