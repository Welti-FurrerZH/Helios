using System.Text.Json;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>Gemeinsame Bausteine der Konfigurationsklassen des Moduls Rechnung (Entwurf 3, 8.3).</summary>
internal static class InvoiceModelBuilding
{
    /// <summary>Filter eindeutiger Indizes: nur nicht gelöschte Zeilen.</summary>
    public const string NotDeletedFilter = "is_deleted = false";

    /// <summary>Filter des eindeutigen Index auf dem Schlüssel des Altsystems.</summary>
    public const string LegacyIdFilter = "legacy_id IS NOT NULL";

    /// <summary>Spaltentyp der Momentaufnahmen.</summary>
    public const string JsonColumnType = "jsonb";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.General);

    /// <summary>
    /// Tabelle, Schlüssel, Versionsmarke (Systemspalte <c>xmin</c>) und Audit-Spalten einer Entität mit
    /// Mandant, Audit und Soft Delete.
    /// </summary>
    public static void ConfigureRow<TEntity, TId>(this EntityTypeBuilder<TEntity> builder, string tableName)
        where TEntity : AuditableEntity<TId>
        where TId : struct, IGuidStronglyTypedId<TId>
    {
        builder.ToTable(tableName);

        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).IsGuidId();
        builder.Property(entity => entity.Version).IsRowVersionToken();

        builder.Property(entity => entity.CreatedBy).HasMaxLength(InvoiceValues.AuditUserMaxLength).IsRequired();
        builder.Property(entity => entity.ModifiedBy).HasMaxLength(InvoiceValues.AuditUserMaxLength);
        builder.Property(entity => entity.DeletedBy).HasMaxLength(InvoiceValues.AuditUserMaxLength);

        builder.Ignore(entity => entity.DomainEvents);
    }

    /// <summary>Betrag: <c>numeric(18,2)</c>, Pflicht.</summary>
    public static PropertyBuilder<decimal> IsMoney(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(InvoiceValues.MoneyPrecision, InvoiceValues.MoneyScale).IsRequired();

    /// <summary>Prozentsatz: <c>numeric(5,2)</c>, Pflicht.</summary>
    public static PropertyBuilder<decimal> IsPercent(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(InvoiceValues.PercentPrecision, InvoiceValues.PercentScale).IsRequired();

    /// <summary>Periode und Menge der Mietperiode: <c>numeric(10,2)</c>, Pflicht.</summary>
    public static PropertyBuilder<decimal> IsPeriod(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(InvoiceValues.PeriodPrecision, InvoiceValues.PeriodScale).IsRequired();

    /// <summary>Text mit Höchstlänge, Pflicht (leer = leere Zeichenfolge).</summary>
    public static PropertyBuilder<string> IsText(this PropertyBuilder<string> property, int maxLength) =>
        property.HasMaxLength(maxLength).IsRequired();

    /// <summary>Verweis auf eine Rechnung als <c>uuid</c>.</summary>
    public static PropertyBuilder<InvoiceDocumentId> IsInvoiceReference(this PropertyBuilder<InvoiceDocumentId> property) =>
        property.HasConversion(new GuidIdConverter<InvoiceDocumentId>()).IsRequired();

    /// <summary>
    /// Momentaufnahme als <c>jsonb</c>: Der Datensatz wird als Ganzes geschrieben und gelesen; verglichen
    /// wird sein JSON (die Datensätze tragen Listen, deren Gleichheit sonst die der Verweise wäre).
    /// </summary>
    public static PropertyBuilder<TSnapshot?> IsJsonSnapshot<TSnapshot>(this PropertyBuilder<TSnapshot?> property)
        where TSnapshot : class
    {
        var converter = new ValueConverter<TSnapshot?, string?>(
            snapshot => snapshot == null ? null : JsonSerializer.Serialize(snapshot, JsonOptions),
            json => string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<TSnapshot>(json, JsonOptions));

        var comparer = new ValueComparer<TSnapshot?>(
            (left, right) => Json(left) == Json(right),
            snapshot => Json(snapshot).GetHashCode(StringComparison.Ordinal),
            snapshot => snapshot == null ? null : JsonSerializer.Deserialize<TSnapshot>(Json(snapshot), JsonOptions));

        property.HasConversion(converter, comparer).HasColumnType(JsonColumnType);
        return property;
    }

    private static string Json<TSnapshot>(TSnapshot? snapshot)
        where TSnapshot : class =>
        snapshot == null ? string.Empty : JsonSerializer.Serialize(snapshot, JsonOptions);
}
