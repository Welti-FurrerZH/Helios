using Helios.Modules.Warehouse.Domain.Rental;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;

/// <summary>Tabelle <c>warehouse.rent_accounts</c> (Entwurf Mietkonto 3.1, 3.6).</summary>
internal sealed class RentAccountConfiguration : IEntityTypeConfiguration<RentAccount>
{
    public const string TableName = "rent_accounts";

    /// <summary>Je Mandant, Kunde und Art höchstens ein nicht gelöschtes Konto.</summary>
    public const string CustomerKindIndexName = "ux_rent_accounts_customer_kind";

    public void Configure(EntityTypeBuilder<RentAccount> builder)
    {
        builder.ConfigureRentRow<RentAccount, RentAccountId>(TableName);

        builder.Property(account => account.CustomerId).IsRequired();
        builder.Property(account => account.Kind).IsRequired();
        builder.Property(account => account.DepartmentId);
        builder.Property(account => account.LegacyId);

        builder.HasIndex(account => new { account.TenantId, account.CustomerId, account.Kind }, CustomerKindIndexName)
            .IsUnique()
            .HasFilter(RentalModelBuilding.NotDeletedFilter);

        builder.HasIndex(account => new { account.TenantId, account.LegacyId })
            .IsUnique()
            .HasFilter(RentalModelBuilding.LegacyIdFilter);
    }
}

/// <summary>Tabelle <c>warehouse.rent_account_lines</c> (Entwurf 3.2, 3.6).</summary>
internal sealed class RentAccountLineConfiguration : IEntityTypeConfiguration<RentAccountLine>
{
    public const string TableName = "rent_account_lines";

    /// <summary>Suche der Maske: offene Positionen nach Auftragsdatum absteigend (R-24).</summary>
    public const string OpenByOrderDateIndexName = "ix_rent_account_lines_open_order_date";

    /// <summary>Konten mit nicht ausgeglichenen Positionen (Saldo-Status 1, R-23).</summary>
    public const string UnsettledByAccountIndexName = "ix_rent_account_lines_unsettled_account";

    /// <summary>Nicht geschlossene Positionen nach Id (Abgleich R-27; Periodenquelle).</summary>
    public const string OpenByIdIndexName = "ix_rent_account_lines_open_id";

    /// <summary>Kandidaten des Laufs «automatisch schliessen» (R-46).</summary>
    public const string AutoCloseIndexName = "ix_rent_account_lines_auto_close";

    /// <summary>Positionen für «Bestand» des Mietverlaufs (R-51).</summary>
    public const string HistoryIndexName = "ix_rent_account_lines_history";

    public const string OpenFilter = "is_closed = false";

    public const string UnsettledFilter = "quantity <> returned_quantity";

    public const string AutoCloseFilter =
        "position_id IS NOT NULL AND item_group_type_number = 3 AND is_warehouse_rent = false "
        + "AND has_serial_numbers = false AND quantity > returned_quantity";

    public const string HistoryFilter =
        "is_closed = false AND position_id IS NOT NULL AND item_group_type_number = 3 "
        + "AND is_warehouse_rent = false AND quantity > returned_quantity";

    public void Configure(EntityTypeBuilder<RentAccountLine> builder)
    {
        builder.ConfigureRentRow<RentAccountLine, RentAccountLineId>(TableName);

        builder.Property(line => line.AccountId).IsRentReference();
        builder.Property(line => line.ItemId).IsRequired();
        builder.Property(line => line.OrderId).IsRequired();
        builder.Property(line => line.TaskId).IsRequired();
        builder.Property(line => line.PositionId);
        builder.Property(line => line.Quantity).IsQuantity();
        builder.Property(line => line.ReturnedQuantity).IsQuantity();
        builder.Property(line => line.EnteredAt).IsRequired();
        builder.Property(line => line.IsClosed).IsRequired();
        builder.Property(line => line.ClosedReason);
        builder.Property(line => line.ClosedAt);
        builder.Property(line => line.ClosedByInvoiceId);
        builder.Property(line => line.LastInvoicedThrough);
        builder.Property(line => line.LastInvoiceId);
        builder.Property(line => line.LegacyBilledThrough);
        builder.Property(line => line.ItemGroupTypeNumber).IsRequired();
        builder.Property(line => line.IsWarehouseRent).IsRequired();
        builder.Property(line => line.HasSerialNumbers).IsRequired();
        builder.Property(line => line.OrderNumber).IsRequired();
        builder.Property(line => line.OrderDate).IsRequired();
        builder.Property(line => line.TaskNumber).IsRequired();
        builder.Property(line => line.DossierId);
        builder.Property(line => line.DossierNumber);
        builder.Property(line => line.DepartmentId).IsRequired();
        builder.Property(line => line.BranchId);
        builder.Property(line => line.SchedulingDepartmentId);
        builder.Property(line => line.IsOrderDeleted).IsRequired();
        builder.Property(line => line.TransferredFromOrderId);
        builder.Property(line => line.TransferredAt);
        builder.Property(line => line.LegacyId);
        builder.Property(line => line.EntryCount).IsRequired();
        builder.Property(line => line.SaleCount).IsRequired();

        // Reg. C-091: «Festpreis je Periode», numeric(18,2), leer = Menge × Preis.
        builder.Property(line => line.FixedPricePerPeriod).HasPrecision(RentalValues.MoneyPrecision, RentalValues.MoneyScale);

        builder.Ignore(line => line.Balance);
        builder.Ignore(line => line.Reference);
        builder.Ignore(line => line.Item);
        builder.Ignore(line => line.EntriesInOrder);

        // Eine Position gehört zu genau einem Konto desselben Moduls.
        builder.HasOne<RentAccount>()
            .WithMany()
            .HasForeignKey(line => line.AccountId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Das Journal gehört zur Position; es wird nur auf Wunsch geladen (1,6 Mio. Zeilen).
        builder.HasMany(line => line.Entries)
            .WithOne()
            .HasForeignKey(entry => entry.LineId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(line => line.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(line => new { line.TenantId, line.LegacyId })
            .IsUnique()
            .HasFilter(RentalModelBuilding.LegacyIdFilter);
        // Konto zuerst (Entwurf 3.6: tenant, account_id): Der Index dient so auch dem Fremdschlüssel, und EF legt
        // keinen zweiten Index nur auf account_id an. Die Suche nennt immer Mandant und Konto.
        builder.HasIndex(line => new { line.AccountId, line.TenantId });
        builder.HasIndex(line => new { line.TenantId, line.OrderId });
        builder.HasIndex(line => new { line.TenantId, line.TaskId, line.ItemId });
        builder.HasIndex(line => new { line.TenantId, line.ItemId });
        // Maske Mietkonto (W2, MM): Suche nach Bereich bzw. Dispositionsbereich (R-21) mit Saldo-Status 2 oder 3.
        builder.HasIndex(line => new { line.TenantId, line.DepartmentId }, "ix_rent_account_lines_department");
        builder.HasIndex(line => new { line.TenantId, line.SchedulingDepartmentId }, "ix_rent_account_lines_scheduling_department")
            .HasFilter("scheduling_department_id IS NOT NULL");
        builder.HasIndex(line => new { line.TenantId, line.DossierNumber });
        builder.HasIndex(line => new { line.TenantId, line.OrderNumber });
        builder.HasIndex(line => new { line.TenantId, line.OrderDate }, OpenByOrderDateIndexName)
            .IsDescending(false, true)
            .HasFilter(OpenFilter);
        builder.HasIndex(line => new { line.TenantId, line.AccountId }, UnsettledByAccountIndexName)
            .HasFilter(UnsettledFilter);

        // Zusätzlich (Läufe ohne Volltabellenlesen, Entwurf 3.6 «Nachtläufe»): je nach Id geblättert.
        builder.HasIndex(line => new { line.TenantId, line.Id }, OpenByIdIndexName)
            .HasFilter(OpenFilter);
        builder.HasIndex(line => new { line.TenantId, line.Id }, AutoCloseIndexName)
            .HasFilter(AutoCloseFilter);
        builder.HasIndex(line => new { line.TenantId, line.Id }, HistoryIndexName)
            .HasFilter(HistoryFilter);
    }
}

/// <summary>Tabelle <c>warehouse.rent_journal_entries</c> (Entwurf 3.3, 3.6).</summary>
internal sealed class RentJournalEntryConfiguration : IEntityTypeConfiguration<RentJournalEntry>
{
    public const string TableName = "rent_journal_entries";

    /// <summary>Noch nicht im Mietverlauf erfasste Verkäufe und automatische Rücknahmen (R-52).</summary>
    public const string UnrecordedSalesIndexName = "ix_rent_journal_entries_unrecorded_sales";

    public const string UnrecordedSalesFilter = "is_recorded_in_history = false AND kind IN (3, 4)";

    /// <summary>Wiederholung einer Lagerbuchung (R-04).</summary>
    public const string MovementIndexName = "ix_rent_journal_entries_movement";

    public const string MovementFilter = "movement_id IS NOT NULL";

    public void Configure(EntityTypeBuilder<RentJournalEntry> builder)
    {
        builder.ConfigureRentRow<RentJournalEntry, RentJournalEntryId>(TableName);

        builder.Property(entry => entry.LineId).IsRentReference();
        builder.Property(entry => entry.MoveType).IsRequired();
        builder.Property(entry => entry.Kind).IsRequired();
        builder.Property(entry => entry.Quantity).IsQuantity();
        builder.Property(entry => entry.ItemId).IsRequired();
        builder.Property(entry => entry.PositionId);

        // Übernommene Texte sind nvarchar(max) und bleiben ungekürzt; neue höchstens 1'000 Zeichen (Domäne).
        builder.Property(entry => entry.Text).IsRequired();
        builder.Property(entry => entry.ValueDate).IsRequired();
        builder.Property(entry => entry.MovedAt).IsRequired();
        builder.Property(entry => entry.Source).IsRequired();
        builder.Property(entry => entry.MovementId);
        builder.Property(entry => entry.IsRecordedInHistory).IsRequired();
        builder.Property(entry => entry.HistoryRunId).IsOptionalRentReference();
        builder.Property(entry => entry.LegacyId);

        builder.Ignore(entry => entry.SignedQuantity);
        builder.Ignore(entry => entry.IsReturn);

        builder.HasIndex(entry => new { entry.TenantId, entry.LegacyId })
            .IsUnique()
            .HasFilter(RentalModelBuilding.LegacyIdFilter);
        builder.HasIndex(entry => new { entry.LineId, entry.ValueDate });
        builder.HasIndex(entry => new { entry.TenantId, entry.LineId }, UnrecordedSalesIndexName)
            .HasFilter(UnrecordedSalesFilter);
        builder.HasIndex(entry => new { entry.TenantId, entry.MovementId }, MovementIndexName)
            .HasFilter(MovementFilter);
    }
}
