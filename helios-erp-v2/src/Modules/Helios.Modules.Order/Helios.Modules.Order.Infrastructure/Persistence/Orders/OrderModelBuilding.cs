using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Order.Infrastructure.Persistence.Orders;

/// <summary>Gemeinsame Teile der Konfigurationen des Moduls Auftrag.</summary>
internal static class OrderModelBuilding
{
    /// <summary>Filter der eindeutigen Indizes, die nur unter nicht gelöschten Zeilen gelten.</summary>
    public const string NotDeletedFilter = "is_deleted = false";

    /// <summary>Filter des Index auf dem Schlüssel des Altsystems.</summary>
    public const string LegacyIdFilter = "legacy_id IS NOT NULL";

    /// <summary>
    /// Schlüssel, Versionsmarke (<c>xmin</c>) und Prüffelder einer eigenen Zeile mit eigener
    /// Versionsmarke (Entwurf Auftrag 3.1; Reg. A-009).
    /// </summary>
    public static void ConfigureRow<TEntity, TId>(this EntityTypeBuilder<TEntity> builder, string tableName)
        where TEntity : AuditableEntity<TId>
        where TId : struct, IGuidStronglyTypedId<TId>
    {
        builder.ToTable(tableName);

        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).IsGuidId();
        builder.Property(entity => entity.Version).IsRowVersionToken();

        builder.Property(entity => entity.CreatedBy).HasMaxLength(OrderValues.AuditUserMaxLength).IsRequired();
        builder.Property(entity => entity.ModifiedBy).HasMaxLength(OrderValues.AuditUserMaxLength);
        builder.Property(entity => entity.DeletedBy).HasMaxLength(OrderValues.AuditUserMaxLength);

        builder.Ignore(entity => entity.DomainEvents);
    }

    /// <summary>Geldbetrag <c>decimal(18,2)</c>.</summary>
    public static PropertyBuilder<decimal> IsMoney(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(OrderValues.MoneyPrecision, OrderValues.MoneyScale).IsRequired();

    /// <summary>Menge, Faktor oder Prozent <c>decimal(10,2)</c>.</summary>
    public static PropertyBuilder<decimal> IsQuantity(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(OrderValues.QuantityPrecision, OrderValues.QuantityScale).IsRequired();

    /// <summary>Kurs <c>decimal(18,6)</c>.</summary>
    public static PropertyBuilder<decimal> IsRate(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(OrderValues.RatePrecision, OrderValues.RateScale).IsRequired();

    /// <summary>Text mit Höchstlänge; leer ist die leere Zeichenkette, nie <c>null</c>.</summary>
    public static PropertyBuilder<string> IsText(this PropertyBuilder<string> property, int maxLength) =>
        property.HasMaxLength(maxLength).IsRequired();
}
