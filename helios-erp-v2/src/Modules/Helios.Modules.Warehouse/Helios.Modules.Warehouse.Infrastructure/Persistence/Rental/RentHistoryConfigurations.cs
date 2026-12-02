using Helios.Modules.Warehouse.Domain.Rental;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;

/// <summary>Tabelle <c>warehouse.rent_history_runs</c> (Entwurf Mietkonto 3.4, 3.6): ein Lauf je Mandant und Tag.</summary>
internal sealed class RentHistoryRunConfiguration : IEntityTypeConfiguration<RentHistoryRun>
{
    public const string TableName = "rent_history_runs";

    public const string RunDateIndexName = "ux_rent_history_runs_run_date";

    public void Configure(EntityTypeBuilder<RentHistoryRun> builder)
    {
        builder.ConfigureRentRow<RentHistoryRun, RentHistoryRunId>(TableName);

        builder.Property(run => run.RunDate).IsRequired();
        builder.Property(run => run.StartedAt).IsRequired();
        builder.Property(run => run.CompletedAt);
        builder.Property(run => run.EntryCount).IsRequired();
        builder.Property(run => run.Failed).IsRequired();
        builder.Property(run => run.Revision).IsRequired();

        builder.Ignore(run => run.IsFinished);

        // Die Einträge gehören zum Lauf; nur auf Wunsch geladen.
        builder.HasMany(run => run.Entries)
            .WithOne()
            .HasForeignKey(entry => entry.RunId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(run => run.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(run => new { run.TenantId, run.RunDate }, RunDateIndexName)
            .IsUnique()
            .HasFilter(RentalModelBuilding.NotDeletedFilter);
    }
}

/// <summary>Tabelle <c>warehouse.rent_history_entries</c> (Entwurf 3.4, 3.6).</summary>
internal sealed class RentHistoryEntryConfiguration : IEntityTypeConfiguration<RentHistoryEntry>
{
    public const string TableName = "rent_history_entries";

    /// <summary>Schlüssel der Projektbuchung eindeutig je Mandant, auch über gelöschte Einträge (R-54).</summary>
    public const string ExportKeyIndexName = "ux_rent_history_entries_export_key";

    /// <summary>Noch nicht übergebene Einträge nach Schlüssel (R-56).</summary>
    public const string PendingIndexName = "ix_rent_history_entries_pending";

    public const string PendingFilter = "exported_at IS NULL";

    public void Configure(EntityTypeBuilder<RentHistoryEntry> builder)
    {
        builder.ConfigureRentRow<RentHistoryEntry, RentHistoryEntryId>(TableName);

        builder.Property(entry => entry.RunId).IsRentReference();
        builder.Property(entry => entry.ExportKey).IsRequired();
        builder.Property(entry => entry.Kind).IsRequired();
        builder.Property(entry => entry.LineId).IsRentReference();
        builder.Property(entry => entry.JournalEntryId).IsOptionalRentReference();
        builder.Property(entry => entry.OrderId).IsRequired();
        builder.Property(entry => entry.OrderNumber).IsRequired();
        builder.Property(entry => entry.DossierId);
        builder.Property(entry => entry.DossierNumber);
        builder.Property(entry => entry.CustomerId).IsRequired();
        builder.Property(entry => entry.ItemId).IsRequired();
        builder.Property(entry => entry.Text).HasMaxLength(RentalValues.TextMaxLength).IsRequired();
        // Mengen, Preis und Betrag als numeric(18,2) wie im Entwurf 3.4.
        builder.Property(entry => entry.Quantity).IsMoney();
        builder.Property(entry => entry.ReturnedQuantity).IsMoney();
        builder.Property(entry => entry.Balance).IsMoney();
        builder.Property(entry => entry.UnitPrice).IsMoney();
        builder.Property(entry => entry.Amount).IsMoney();
        builder.Property(entry => entry.TaskDateFrom).IsRequired();
        builder.Property(entry => entry.ResponsibleUserId);
        builder.Property(entry => entry.DepartmentId).IsRequired();
        builder.Property(entry => entry.BranchId);
        builder.Property(entry => entry.ExportedAt);
        builder.Property(entry => entry.ExportReference).HasMaxLength(RentalValues.ExportReferenceMaxLength);

        builder.HasIndex(entry => new { entry.TenantId, entry.ExportKey }, ExportKeyIndexName).IsUnique();
        builder.HasIndex(entry => entry.RunId);
        builder.HasIndex(entry => new { entry.TenantId, entry.ExportKey }, PendingIndexName)
            .HasFilter(PendingFilter)
            .IncludeProperties(entry => new { entry.Kind, entry.TaskDateFrom, entry.CreatedAt, entry.DepartmentId, entry.RunId, entry.IsDeleted });
    }
}
