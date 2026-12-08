using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;

/// <summary>
/// Gemeinsame Bausteine der Tabellen des Kundenlagers (Schema <c>warehouse</c>; Entwurf Kundenlager 3.6, 3.7).
/// Namen in snake_case und die Abfragefilter (Mandant, gelöscht) setzt <c>HeliosDbContext</c>.
/// </summary>
internal static class CustomerStorageModelBuilding
{
    public const string NotDeletedFilter = "is_deleted = false";

    public const string LegacyIdFilter = "legacy_id IS NOT NULL";

    /// <summary>Spaltentyp der aufbewahrten Fine-Art- und Zollfelder.</summary>
    public const string JsonColumnType = "jsonb";

    /// <summary>Höchstens so viele Ids in einer Abfrage mit <c>IN (…)</c> (V K-6).</summary>
    public const int MaxIdsPerQuery = 200;

    /// <summary>Höchstens so viele Zeilen liefert ein Block einer Abfrage nach Ort oder Zeile.</summary>
    public const int MaxRowsPerQuery = 20_000;

    /// <summary>Tabelle, Schlüssel, Versionsmarke (<c>xmin</c>) und Audit-Spalten.</summary>
    public static void ConfigureStorageRow<TEntity, TId>(this EntityTypeBuilder<TEntity> builder, string tableName)
        where TEntity : AuditableEntity<TId>
        where TId : struct, IGuidStronglyTypedId<TId>
    {
        builder.ToTable(tableName);

        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).IsGuidId();
        builder.Property(entity => entity.Version).IsRowVersionToken();

        builder.Property(entity => entity.CreatedBy).HasMaxLength(CustomerStorageValues.AuditUserMaxLength).IsRequired();
        builder.Property(entity => entity.ModifiedBy).HasMaxLength(CustomerStorageValues.AuditUserMaxLength);
        builder.Property(entity => entity.DeletedBy).HasMaxLength(CustomerStorageValues.AuditUserMaxLength);

        builder.Ignore(entity => entity.DomainEvents);
    }

    /// <summary>Menge: <c>numeric(10,2)</c>, Pflicht.</summary>
    public static PropertyBuilder<decimal> IsGoodsQuantity(this PropertyBuilder<decimal> property) =>
        property.HasPrecision(CustomerStorageValues.QuantityPrecision, CustomerStorageValues.Scale).IsRequired();

    /// <summary>Optionaler Lagerort als <c>uuid</c>.</summary>
    public static PropertyBuilder<StorageLocationId?> IsOptionalLocation(this PropertyBuilder<StorageLocationId?> property) =>
        property.HasConversion(new GuidIdConverter<StorageLocationId>());

    /// <summary>Teilt Ids in Abschnitte für <c>IN (…)</c> (ohne Doppel).</summary>
    public static IEnumerable<TId[]> InChunks<TId>(IEnumerable<TId> ids) => ids.Distinct().Chunk(MaxIdsPerQuery);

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

    /// <summary>Scheitert, wenn ein Block mehr Zeilen liefert als erlaubt.</summary>
    public static void EnsureWithinLimit(int count, string what)
    {
        if (count > MaxRowsPerQuery)
        {
            throw new InvalidOperationException($"{what}: mehr als {MaxRowsPerQuery} Zeilen in einem Block.");
        }
    }
}

/// <summary>Tabelle <c>warehouse.customer_goods</c> (Entwurf Kundenlager 3.6, 3.7).</summary>
internal sealed class CustomerGoodConfiguration : IEntityTypeConfiguration<CustomerGood>
{
    public const string TableName = "customer_goods";

    /// <summary>Güter an einem Ort (R-KL-19).</summary>
    public const string StoredAtIndexName = "ix_customer_goods_location";

    /// <summary>Güter einer Lagermiete-Zeile (R-KL-16).</summary>
    public const string LineIndexName = "ix_customer_goods_rent_account_line";
    public const string OwnerSearchIndexName = "ix_customer_goods_owner_trgm";
    public const string DescriptionSearchIndexName = "ix_customer_goods_description_trgm";

    public const string LocationFilter = "location_id IS NOT NULL";

    public const string LineFilter = "rent_account_line_id IS NOT NULL";

    public void Configure(EntityTypeBuilder<CustomerGood> builder)
    {
        builder.ConfigureStorageRow<CustomerGood, CustomerGoodId>(TableName);

        builder.Property(good => good.CustomerId).IsRequired();
        builder.Property(good => good.UniqueNumber).IsRequired();
        builder.Property(good => good.LabelNumber);
        builder.Property(good => good.IsCrate).IsRequired();

        // Altsystem nvarchar(max): Übernommenes bleibt ungekürzt; neue Texte begrenzt die Domäne.
        builder.Property(good => good.Description).IsRequired();
        builder.Property(good => good.Remarks).IsRequired();
        builder.Property(good => good.Owner).IsRequired();

        builder.Property(good => good.Quantity).IsGoodsQuantity();
        builder.Property(good => good.ReturnedQuantity).IsGoodsQuantity();
        builder.Property(good => good.NetWeight)
            .HasPrecision(CustomerStorageValues.WeightPrecision, CustomerStorageValues.Scale)
            .IsRequired();
        builder.Property(good => good.StoredSince);
        builder.Property(good => good.LocationId).IsOptionalLocation();
        builder.Property(good => good.RentAccountLineId).HasConversion(new GuidIdConverter<RentAccountLineId>());
        builder.Property(good => good.FineArtDetails).HasColumnType(CustomerStorageModelBuilding.JsonColumnType);
        builder.Property(good => good.LegacyId);

        builder.Ignore(good => good.IsStored);
        builder.Ignore(good => good.Balance);
        builder.Ignore(good => good.State);
        builder.Ignore(good => good.Caption);

        // «Nr.» je Mandant eindeutig, auch unter gelöschten (der Zähler zählt sie mit, 3.8).
        builder.HasIndex(good => new { good.TenantId, good.UniqueNumber }).IsUnique();

        // Etiketten-Nr. je Kunde (A-KL-16, kein eindeutiger Index: übernommene Doppel bleiben) und Liste je Kunde (R-KL-34).
        builder.HasIndex(good => new { good.TenantId, good.CustomerId, good.LabelNumber });

        // Teilwortsuche (ILIKE '%…%') nach Eigentümer und Bezeichnung: Trigramm-Indizes (Lager-Welle W3, KS/KG).
        builder.HasIndex(good => good.Owner, OwnerSearchIndexName)
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops")
            .HasFilter(CustomerStorageModelBuilding.NotDeletedFilter);
        builder.HasIndex(good => good.Description, DescriptionSearchIndexName)
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops")
            .HasFilter(CustomerStorageModelBuilding.NotDeletedFilter);

        builder.HasIndex(good => good.RentAccountLineId, LineIndexName).HasFilter(LineFilter);
        builder.HasIndex(good => good.LocationId, StoredAtIndexName).HasFilter(LocationFilter);

        builder.HasIndex(good => new { good.TenantId, good.LegacyId })
            .IsUnique()
            .HasFilter(CustomerStorageModelBuilding.LegacyIdFilter);
    }
}

/// <summary>Tabelle <c>warehouse.customer_goods_journal</c> (Entwurf Kundenlager 3.6, 3.7), nur anhängen.</summary>
internal sealed class GoodsJournalEntryConfiguration : IEntityTypeConfiguration<GoodsJournalEntry>
{
    public const string TableName = "customer_goods_journal";

    /// <summary>Journal eines Guts, jüngste zuerst; dient auch dem Fremdschlüssel.</summary>
    public const string GoodIndexName = "ix_customer_goods_journal_good_moved_at";

    /// <summary>Journalzeilen eines Auftrags.</summary>
    public const string OrderIndexName = "ix_customer_goods_journal_order";

    public const string OrderFilter = "order_id IS NOT NULL";

    public void Configure(EntityTypeBuilder<GoodsJournalEntry> builder)
    {
        builder.ConfigureStorageRow<GoodsJournalEntry, GoodsJournalEntryId>(TableName);

        builder.Property(entry => entry.GoodId).HasConversion(new GuidIdConverter<CustomerGoodId>()).IsRequired();
        builder.Property(entry => entry.OrderId);
        builder.Property(entry => entry.CustomerId);
        builder.Property(entry => entry.UserId);
        builder.Property(entry => entry.Movement).IsRequired();
        builder.Property(entry => entry.Quantity).IsGoodsQuantity();
        builder.Property(entry => entry.Text).IsRequired();
        builder.Property(entry => entry.ValueDate).IsRequired();
        builder.Property(entry => entry.MovedAt).IsRequired();
        builder.Property(entry => entry.FromLocationId).IsOptionalLocation();
        builder.Property(entry => entry.ToLocationId).IsOptionalLocation();
        builder.Property(entry => entry.FineArtDetails).HasColumnType(CustomerStorageModelBuilding.JsonColumnType);
        builder.Property(entry => entry.LegacyId);

        builder.Ignore(entry => entry.KnownMovement);

        // Einziger Fremdschlüssel des Kundenlagers: die Zeile gehört zu einem Gut desselben Moduls.
        builder.HasOne<CustomerGood>()
            .WithMany()
            .HasForeignKey(entry => entry.GoodId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(entry => new { entry.GoodId, entry.MovedAt }, GoodIndexName).IsDescending(false, true);
        builder.HasIndex(entry => entry.OrderId, OrderIndexName).HasFilter(OrderFilter);
        builder.HasIndex(entry => new { entry.TenantId, entry.LegacyId })
            .IsUnique()
            .HasFilter(CustomerStorageModelBuilding.LegacyIdFilter);
    }
}

/// <summary>Tabelle <c>warehouse.customer_storage_positions</c> (Entwurf Kundenlager 3.6, 3.7).</summary>
internal sealed class CustomerStoragePositionConfiguration : IEntityTypeConfiguration<CustomerStoragePosition>
{
    public const string TableName = "customer_storage_positions";

    /// <summary>Eine Lagermiete-Zeile je Position unter den nicht gelöschten (<c>usp_CUST_InitRentAccountCustWarehouse.sql:400</c>).</summary>
    public const string PositionIndexName = "ux_customer_storage_positions_position";

    public void Configure(EntityTypeBuilder<CustomerStoragePosition> builder)
    {
        builder.ConfigureStorageRow<CustomerStoragePosition, CustomerStoragePositionId>(TableName);

        builder.Property(position => position.PositionId).IsRequired();
        builder.Property(position => position.OrderId).IsRequired();
        builder.Property(position => position.LineId).HasConversion(new GuidIdConverter<RentAccountLineId>()).IsRequired();

        builder.HasIndex(position => new { position.TenantId, position.PositionId }, PositionIndexName)
            .IsUnique()
            .HasFilter(CustomerStorageModelBuilding.NotDeletedFilter);
        builder.HasIndex(position => new { position.TenantId, position.OrderId });
        builder.HasIndex(position => position.LineId);
    }
}
