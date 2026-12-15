using System.Text.Json;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Gemeinsame Bausteine der Tabellen des WMS-Kerns (Schema warehouse; Entwurf «WMS-Kern» 3.3 bis 3.13). Namen in
// snake_case und die Abfragefilter (Mandant, gelöscht) setzt HeliosDbContext. Zwischen den Aggregaten gibt es keine
// Fremdschlüssel (weiches Löschen, Muster LK); nur Teile eines Aggregats hängen über einen Fremdschlüssel an der Wurzel.
internal static class WmsModelBuilding
{
    public const string NotDeletedFilter = "is_deleted = false";

    public const string LegacyIdFilter = "legacy_id IS NOT NULL";

    public const string JsonColumnType = "jsonb";

    /// <summary>Höchstens so viele Ids in einer Abfrage mit <c>IN (…)</c>.</summary>
    public const int MaxIdsPerQuery = 500;

    /// <summary>Höchstens so viele Zeilen liefert eine Liste ohne eigene Grenze.</summary>
    public const int MaxTake = 5_000;

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.General);

    /// <summary>Wurzel oder Teil mit eigener Id-Art: Schlüssel, Versionsmarke, Audit.</summary>
    public static void ConfigureWmsRow<TEntity, TId>(this EntityTypeBuilder<TEntity> builder, string tableName)
        where TEntity : AuditableEntity<TId>
        where TId : struct, IGuidStronglyTypedId<TId>
    {
        builder.ToTable(tableName);
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).IsGuidId();
        builder.ConfigureAuditableColumns<TEntity, TId>();
    }

    /// <summary>Teil mit <see cref="Guid"/> als Id: Schlüssel, Versionsmarke, Audit.</summary>
    public static void ConfigureWmsGuidRow<TEntity>(this EntityTypeBuilder<TEntity> builder, string tableName)
        where TEntity : AuditableEntity<Guid>
    {
        builder.ToTable(tableName);
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).ValueGeneratedNever();
        builder.ConfigureAuditableColumns<TEntity, Guid>();
    }

    /// <summary>Zeile nur zum Anhängen (ohne weiches Löschen und ohne Versionsmarke).</summary>
    public static void ConfigureAppendAudit<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : class, IAuditable
    {
        builder.Property(entity => entity.CreatedBy).HasMaxLength(WmsValues.AuditUserMaxLength).IsRequired();
        builder.Property(entity => entity.ModifiedBy).HasMaxLength(WmsValues.AuditUserMaxLength);
    }

    public static PropertyBuilder<TId> IsWmsReference<TId>(this PropertyBuilder<TId> property)
        where TId : struct, IGuidStronglyTypedId<TId> =>
        property.HasConversion(new GuidIdConverter<TId>()).IsRequired();

    public static PropertyBuilder<TId?> IsOptionalWmsReference<TId>(this PropertyBuilder<TId?> property)
        where TId : struct, IGuidStronglyTypedId<TId> =>
        property.HasConversion(new GuidIdConverter<TId>());

    public static PropertyBuilder<string> IsWmsText(this PropertyBuilder<string> property, int maxLength) =>
        property.HasMaxLength(maxLength).IsRequired();

    /// <summary>Text ohne Länge (<c>text</c>), Pflicht (leer erlaubt).</summary>
    public static PropertyBuilder<string> IsLongText(this PropertyBuilder<string> property) =>
        property.IsRequired();

    public static PropertyBuilder<string?> IsJson(this PropertyBuilder<string?> property) =>
        property.HasColumnType(JsonColumnType);

    public static PropertyBuilder<decimal> IsWmsQuantity(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(WmsValues.QuantityPrecision, WmsValues.Scale).IsRequired();

    public static PropertyBuilder<decimal?> IsWmsQuantity(this PropertyBuilder<decimal?> property) =>
        property.HasPrecision(WmsValues.QuantityPrecision, WmsValues.Scale);

    public static PropertyBuilder<decimal> IsWmsMeasure(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(WmsValues.MeasurePrecision, WmsValues.Scale).IsRequired();

    public static PropertyBuilder<decimal?> IsWmsMeasure(this PropertyBuilder<decimal?> property) =>
        property.HasPrecision(WmsValues.MeasurePrecision, WmsValues.Scale);

    public static PropertyBuilder<decimal> IsWmsMoney(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(WmsValues.MoneyPrecision, WmsValues.Scale).IsRequired();

    /// <summary>Eindeutiger Altschlüssel je Mandant (auch über gelöschte Zeilen).</summary>
    public static void HasLegacyIndex<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : class
    {
        builder.HasIndex(nameof(ITenantScoped.TenantId), "LegacyId")
            .IsUnique()
            .HasFilter(LegacyIdFilter);
    }

    /// <summary>Teilt eine Liste von Ids in Abschnitte für <c>IN (…)</c> (ohne Doppel).</summary>
    public static IEnumerable<TId[]> InChunks<TId>(IEnumerable<TId> ids) => ids.Distinct().Chunk(MaxIdsPerQuery);

    public static int Take(int take) => Math.Clamp(take, 1, MaxTake);

    /// <summary>Ändern geht nur an verfolgten Aggregaten (neue Teile würden sonst als geändert statt neu gespeichert).</summary>
    public static void EnsureTracked<TEntity>(DbContext context, TEntity entity)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (context.Entry(entity).State == EntityState.Detached)
        {
            throw new InvalidOperationException(
                $"{typeof(TEntity).Name} ist nicht geladen: Ändern geht nur an einem über das Repository geladenen Eintrag.");
        }
    }

    private static void ConfigureAuditableColumns<TEntity, TId>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : AuditableEntity<TId>
        where TId : notnull
    {
        builder.Property(entity => entity.Version).IsRowVersionToken();
        builder.Property(entity => entity.CreatedBy).HasMaxLength(WmsValues.AuditUserMaxLength).IsRequired();
        builder.Property(entity => entity.ModifiedBy).HasMaxLength(WmsValues.AuditUserMaxLength);
        builder.Property(entity => entity.DeletedBy).HasMaxLength(WmsValues.AuditUserMaxLength);
        builder.Ignore(entity => entity.DomainEvents);
    }
}
