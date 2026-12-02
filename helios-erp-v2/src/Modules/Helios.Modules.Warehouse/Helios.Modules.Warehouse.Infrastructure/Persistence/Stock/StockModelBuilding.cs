using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

// Gemeinsame Bausteine der Tabellen des Lagerkerns (Schema warehouse). Namen in snake_case und die
// Abfragefilter (Mandant, gelöscht) setzt HeliosDbContext.
internal static class StockModelBuilding
{
    public const string NotDeletedFilter = "is_deleted = false";

    public const string LegacyIdFilter = "legacy_id IS NOT NULL";

    /// <summary>Höchstens so viele Ids in einer Abfrage mit <c>IN (…)</c>.</summary>
    public const int MaxIdsPerQuery = 500;

    /// <summary>Höchstens so viele Orte lädt ein Baum (heute rund 1'000).</summary>
    public const int MaxStructureRows = 50_000;

    public static PropertyBuilder<decimal> IsQuantity(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(WarehouseValues.QuantityPrecision, WarehouseValues.Scale).IsRequired();

    public static PropertyBuilder<decimal?> IsQuantity(this PropertyBuilder<decimal?> property) =>
        property.HasPrecision(WarehouseValues.QuantityPrecision, WarehouseValues.Scale);

    public static PropertyBuilder<decimal> IsMeasure(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(WarehouseValues.MeasurePrecision, WarehouseValues.Scale).IsRequired();

    public static PropertyBuilder<string> IsText(this PropertyBuilder<string> property, int maxLength) =>
        property.HasMaxLength(maxLength).IsRequired();

    /// <summary>Audit-Spalten einer Zeile ohne weiches Löschen.</summary>
    public static void ConfigureAudit<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : class, IAuditable
    {
        builder.Property(entity => entity.CreatedBy).HasMaxLength(WarehouseValues.AuditUserMaxLength).IsRequired();
        builder.Property(entity => entity.ModifiedBy).HasMaxLength(WarehouseValues.AuditUserMaxLength);
    }

    /// <summary>Teilt eine Liste von Ids in Abschnitte für <c>IN (…)</c> (ohne Doppel).</summary>
    public static IEnumerable<TId[]> InChunks<TId>(IEnumerable<TId> ids) =>
        ids.Distinct().Chunk(MaxIdsPerQuery);
}
