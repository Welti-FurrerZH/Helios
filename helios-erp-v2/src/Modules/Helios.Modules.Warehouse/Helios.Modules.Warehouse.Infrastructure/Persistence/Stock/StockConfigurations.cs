using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

// Tabelle warehouse.stock_balances (Entwurf «Lager» 3.2): Versionsmarke (R-L36), kein weiches Löschen
// (eine leere Zeile wird entfernt, R-L23). Ort ohne Fremdschlüssel: Ein Ort wird nur weich gelöscht.
internal sealed class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
{
    public const string TableName = "stock_balances";

    public void Configure(EntityTypeBuilder<StockBalance> builder)
    {
        builder.ToTable(TableName, table =>
            table.HasCheckConstraint("ck_stock_balances_quantity", "quantity >= 0"));

        builder.HasKey(balance => balance.Id);
        builder.Property(balance => balance.Id).IsGuidId();
        builder.Property(balance => balance.Version).IsRowVersionToken();

        builder.Property(balance => balance.LocationId).IsGuidId();
        builder.Property(balance => balance.ItemId).IsRequired();
        builder.Property(balance => balance.Quantity).IsQuantity();
        builder.Property(balance => balance.StoredSince).IsRequired();
        builder.Property(balance => balance.LegacyDetailId);
        builder.ConfigureAudit();

        builder.Ignore(balance => balance.DomainEvents);
        builder.Ignore(balance => balance.IsEmpty);

        // Ein Bestand je Ort und Artikel.
        builder.HasIndex(balance => new { balance.TenantId, balance.LocationId, balance.ItemId }).IsUnique();

        // Bestand eines Artikels (Vorschlag R-L32, GetItemStock, Stichtag).
        builder.HasIndex(balance => new { balance.TenantId, balance.ItemId });
    }
}

// Tabelle warehouse.stock_movements (Entwurf «Lager» 3.3): nur anhängen; nur OrderSync, SyncNote und der
// Versuchszähler der Nachmeldung (SyncAttempts, LastSyncAttemptAt) ändern sich. Orte, Auftrag und
// Inventur ohne Fremdschlüssel (Momentaufnahme mit Pfad).
internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public const string TableName = "stock_movements";

    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_stock_movements_kind", "kind IN (1, 2, 3)");
            table.HasCheckConstraint("ck_stock_movements_order_sync", "order_sync IN (0, 1, 2, 3)");
        });

        builder.HasKey(movement => movement.Id);
        builder.Property(movement => movement.Id).IsGuidId();

        builder.Property(movement => movement.BookingId).IsRequired();
        builder.Property(movement => movement.LineNumber).IsRequired();
        builder.Property(movement => movement.Kind).IsRequired();
        builder.Property(movement => movement.ItemId).IsRequired();
        builder.Property(movement => movement.Quantity).IsQuantity();
        builder.Property(movement => movement.FromLocationId).HasConversion(new GuidIdConverter<StorageLocationId>());
        builder.Property(movement => movement.ToLocationId).HasConversion(new GuidIdConverter<StorageLocationId>());
        builder.Property(movement => movement.FromPath).IsText(WarehouseValues.PathMaxLength);
        builder.Property(movement => movement.ToPath).IsText(WarehouseValues.PathMaxLength);
        builder.Property(movement => movement.ValueDate).IsRequired();
        builder.Property(movement => movement.BookedAt).IsRequired();
        builder.Property(movement => movement.BookedByUserId);
        builder.Property(movement => movement.BookedByName).IsText(WarehouseValues.UserNameMaxLength);
        builder.Property(movement => movement.CustomerId);
        builder.Property(movement => movement.OrderId);
        builder.Property(movement => movement.TaskId);
        builder.Property(movement => movement.PositionId);
        builder.Property(movement => movement.IsReturn).IsRequired();
        builder.Property(movement => movement.Origin).IsRequired();
        builder.Property(movement => movement.InventoryRunId).HasConversion(new GuidIdConverter<InventoryRunId>());
        builder.Property(movement => movement.Text).IsText(WarehouseValues.MovementTextMaxLength);
        builder.Property(movement => movement.OrderSync).IsRequired();
        builder.Property(movement => movement.SyncNote).IsText(WarehouseValues.SyncNoteMaxLength);
        builder.Property(movement => movement.SyncAttempts).IsRequired().HasDefaultValue(0);
        builder.Property(movement => movement.LastSyncAttemptAt);
        builder.Property(movement => movement.LegacyId);
        builder.ConfigureAudit();

        builder.Ignore(movement => movement.DomainEvents);

        // Kontoblatt und Stichtag je Artikel (R-L50, R-L52); Art und Menge im Index, damit die Summen
        // und die Bewegungen nach dem Stichtag ohne Zugriff auf die Tabelle gelesen werden.
        builder.HasIndex(movement => new { movement.TenantId, movement.ItemId, movement.ValueDate })
            .IncludeProperties(movement => new { movement.Kind, movement.Quantity });

        // Journal nach Zeitraum.
        builder.HasIndex(movement => new { movement.TenantId, movement.ValueDate });

        // Journal eines Orts (Quelle oder Ziel; die Abfrage verbindet beide Indizes).
        builder.HasIndex(movement => new { movement.TenantId, movement.FromLocationId }).HasFilter("from_location_id IS NOT NULL");
        builder.HasIndex(movement => new { movement.TenantId, movement.ToLocationId }).HasFilter("to_location_id IS NOT NULL");

        // Bewegungen einer Auftragsposition und eines Auftrags.
        builder.HasIndex(movement => movement.PositionId).HasFilter("position_id IS NOT NULL");
        // Übernahme warehouse-stock (W2, LU): bricht ab, sobald eigene Bewegungen (nicht übernommen, Herkunft ≠ 9) bestehen.
        builder.HasIndex(movement => movement.TenantId, "ix_stock_movements_tenant_id_own").HasFilter("origin <> 9");
        builder.HasIndex(movement => new { movement.TenantId, movement.OrderId }).HasFilter("order_id IS NOT NULL");

        // Vorgang und Zeile: eine zweite Übermittlung bucht nicht doppelt (R-L35); dient auch der
        // Suche nach dem Vorgang (BookingExists, Beleg).
        builder.HasIndex(movement => new { movement.TenantId, movement.BookingId, movement.LineNumber }).IsUnique();

        // Offene Nachmeldungen an den Auftrag (Abgleich).
        builder.HasIndex(movement => new { movement.OrderSync, movement.BookedAt }).HasFilter("order_sync = 1");

        // Warteschlange des Abgleichs: die wenigsten Versuche zuerst, darin die ältesten; dient auch dem
        // Zählen der stehen gebliebenen Bewegungen (StockSyncQueue).
        builder.HasIndex(movement => new { movement.OrderSync, movement.SyncAttempts, movement.BookedAt }).HasFilter("order_sync = 1");

        // Schlüssel des Altsystems (intJournalID).
        builder.HasIndex(movement => new { movement.TenantId, movement.LegacyId })
            .IsUnique()
            .HasFilter(StockModelBuilding.LegacyIdFilter);
    }
}
