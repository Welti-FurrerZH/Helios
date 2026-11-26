using Helios.Modules.Tablet.Domain.Employees;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Tablet.Infrastructure.Persistence.Configurations;

// Tabellen des Schemas tablet (Entwurf 3.2). Gelöschte Zeilen und Zeilen anderer Mandanten blendet der
// Abfragefilter des Kontexts aus (HeliosDbContext); Namen in snake_case. Verweise auf Etappen,
// Benutzer und Sachen anderer Module nur als Id, ohne Fremdschlüssel.

/// <summary>Gemeinsame Felder der Tabellen des Moduls.</summary>
internal static class TabletConfigurationExtensions
{
    /// <summary>Schlüssel, Versionsmarke und Änderungsfelder einer Tabelle des Moduls.</summary>
    public static void ConfigureTabletEntity<T>(this EntityTypeBuilder<T> builder)
        where T : AuditableEntity<Guid>
    {
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).ValueGeneratedNever();
        builder.Property(entity => entity.Version).IsRowVersionToken();
        builder.Property(entity => entity.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(entity => entity.ModifiedBy).HasMaxLength(100);
        builder.Property(entity => entity.DeletedBy).HasMaxLength(100);
        builder.Ignore(entity => entity.DomainEvents);
    }
}

internal sealed class TabletRunConfiguration : IEntityTypeConfiguration<TabletRun>
{
    public const string TableName = "runs";

    /// <summary>Der Abendlauf entsteht je Mandant, Art und Tag genau einmal (5.1 Schritt 1).</summary>
    public const string ScheduledIndexName = "ux_runs_scheduled_day";

    public void Configure(EntityTypeBuilder<TabletRun> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_runs_kind", "kind BETWEEN 1 AND 6");
            table.HasCheckConstraint("ck_runs_trigger", "\"trigger\" IN (1, 2, 3)");
            table.HasCheckConstraint("ck_runs_state", "state BETWEEN 1 AND 4");
        });
        builder.ConfigureTabletEntity();

        builder.Property(run => run.RunNumber).IsRequired();
        builder.Property(run => run.Kind).IsRequired();
        builder.Property(run => run.Trigger).IsRequired();
        builder.Property(run => run.BusinessDate);
        builder.Property(run => run.State).IsRequired();
        builder.Property(run => run.StartedAt).IsRequired();
        builder.Property(run => run.FinishedAt);
        builder.Property(run => run.RequestedByUserId);
        builder.Property(run => run.Remarks).HasMaxLength(TabletRun.RemarksMaxLength).IsRequired();
        builder.Ignore(run => run.IsRunning);

        builder.HasIndex(run => run.RunNumber).IsUnique();
        builder.HasIndex(run => new { run.TenantId, run.Kind, run.BusinessDate })
            .HasDatabaseName(ScheduledIndexName)
            .IsUnique()
            .HasFilter("\"trigger\" = 1 AND business_date IS NOT NULL AND is_deleted = false");
        builder.HasIndex(run => new { run.TenantId, run.StartedAt });
        builder.HasIndex(run => new { run.TenantId, run.State });
    }
}

internal sealed class TabletOutboundFileConfiguration : IEntityTypeConfiguration<TabletOutboundFile>
{
    public const string TableName = "outbound_files";

    public void Configure(EntityTypeBuilder<TabletOutboundFile> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_outbound_files_kind", "file_kind BETWEEN 1 AND 4");
            table.HasCheckConstraint("ck_outbound_files_state", "state BETWEEN 1 AND 6");
        });
        builder.ConfigureTabletEntity();

        builder.Property(file => file.RunId).IsRequired();
        builder.Property(file => file.FileKind).IsRequired();
        builder.Property(file => file.FileNumber).IsRequired();
        builder.Property(file => file.FileName).HasMaxLength(TabletOutboundFile.FileNameMaxLength).IsRequired();
        builder.Property(file => file.Content).HasColumnType("bytea");
        builder.Property(file => file.ContentHash).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(file => file.SizeBytes).IsRequired();
        builder.Property(file => file.ElementCount).IsRequired();
        builder.Property(file => file.IsDryRun).IsRequired();
        builder.Property(file => file.State).IsRequired();
        builder.Property(file => file.WrittenAt);
        builder.Property(file => file.PickedUpAt);
        builder.Property(file => file.LastSeenName).HasMaxLength(TabletOutboundFile.LastSeenNameMaxLength);
        builder.Property(file => file.ErrorText).HasMaxLength(TabletOutboundFile.ErrorTextMaxLength);

        builder.HasIndex(file => file.FileNumber).IsUnique();
        builder.HasIndex(file => file.FileName).IsUnique();
        // Zustand, dazu nach Datei-Nr. für die Liste «Hindateien» mit Filter (deckt auch den Zustand allein ab).
        builder.HasIndex(file => new { file.TenantId, file.State, file.FileNumber });
        builder.HasIndex(file => file.RunId);
        builder.HasIndex(file => new { file.TenantId, file.WrittenAt }).HasFilter("content IS NOT NULL");
    }
}

internal sealed class TabletTaskTransferConfiguration : IEntityTypeConfiguration<TabletTaskTransfer>
{
    public const string TableName = "task_transfers";

    public void Configure(EntityTypeBuilder<TabletTaskTransfer> builder)
    {
        builder.ToTable(TableName);
        builder.ConfigureTabletEntity();

        builder.Property(transfer => transfer.TaskId).IsRequired();
        builder.Property(transfer => transfer.ExternalOrderId).HasMaxLength(ExternalOrderId.MaxLength).IsRequired();
        builder.Property(transfer => transfer.OrderNumber).IsRequired();
        builder.Property(transfer => transfer.TaskNumber).IsRequired();
        builder.Property(transfer => transfer.PendingFileId);
        builder.Property(transfer => transfer.LastSentFileId);
        builder.Property(transfer => transfer.LastSentAt);
        builder.Property(transfer => transfer.LastSentHash).HasMaxLength(64);
        builder.Property(transfer => transfer.SendCount).IsRequired();
        builder.Property(transfer => transfer.LastReturnMessageId);
        builder.Property(transfer => transfer.LastReturnAt);
        builder.Property(transfer => transfer.ReturnCount).IsRequired();
        builder.Property(transfer => transfer.LastError).HasMaxLength(TabletTaskTransfer.LastErrorMaxLength);
        builder.Ignore(transfer => transfer.IsPending);

        builder.HasIndex(transfer => new { transfer.TenantId, transfer.TaskId }).IsUnique().HasFilter("is_deleted = false");
        builder.HasIndex(transfer => new { transfer.TenantId, transfer.ExternalOrderId }).IsUnique().HasFilter("is_deleted = false");
        builder.HasIndex(transfer => new { transfer.TenantId, transfer.PendingFileId }).HasFilter("pending_file_id IS NOT NULL");
    }
}

internal sealed class TabletTransferEventConfiguration : IEntityTypeConfiguration<TabletTransferEvent>
{
    public const string TableName = "transfer_events";

    public void Configure(EntityTypeBuilder<TabletTransferEvent> builder)
    {
        builder.ToTable(TableName, table => table.HasCheckConstraint("ck_transfer_events_kind", "kind BETWEEN 1 AND 9"));
        builder.ConfigureTabletEntity();

        builder.Property(entry => entry.RunId).IsRequired();
        builder.Property(entry => entry.TaskId);
        builder.Property(entry => entry.ExternalOrderId).HasMaxLength(ExternalOrderId.MaxLength);
        builder.Property(entry => entry.OccurredAt).IsRequired();
        builder.Property(entry => entry.Kind).IsRequired();
        builder.Property(entry => entry.Text).HasMaxLength(TabletTransferEvent.TextMaxLength).IsRequired();
        builder.Property(entry => entry.Rule).HasMaxLength(TabletTransferEvent.RuleMaxLength);

        // Dialog «Transferstatus»: Ereignisse einer Etappe (Entwurf 3.2).
        builder.HasIndex(entry => new { entry.TenantId, entry.TaskId, entry.OccurredAt });
        builder.HasIndex(entry => new { entry.RunId, entry.OccurredAt });
    }
}

internal sealed class TabletExternalKeyConfiguration : IEntityTypeConfiguration<TabletExternalKey>
{
    public const string TableName = "external_keys";

    public void Configure(EntityTypeBuilder<TabletExternalKey> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_external_keys_kind", "kind BETWEEN 1 AND 4");
            table.HasCheckConstraint("ck_external_keys_key", "external_key > 0 AND (kind NOT IN (1, 2) OR external_key < 100000)");
        });
        builder.ConfigureTabletEntity();

        builder.Property(key => key.Kind).IsRequired();
        builder.Property(key => key.EntityId).IsRequired();
        builder.Property(key => key.ExternalKey).IsRequired();
        builder.Property(key => key.IsLegacy).IsRequired();

        builder.HasIndex(key => new { key.TenantId, key.Kind, key.EntityId }).IsUnique();
        builder.HasIndex(key => new { key.TenantId, key.Kind, key.ExternalKey }).IsUnique();
    }
}

internal sealed class TabletKeyCounterConfiguration : IEntityTypeConfiguration<TabletKeyCounter>
{
    public const string TableName = "key_counters";

    public void Configure(EntityTypeBuilder<TabletKeyCounter> builder)
    {
        builder.ToTable(TableName, table => table.HasCheckConstraint("ck_key_counters_kind", "kind BETWEEN 1 AND 4"));
        builder.ConfigureTabletEntity();

        builder.Property(counter => counter.Kind).IsRequired();
        builder.Property(counter => counter.NextValue).IsRequired();

        builder.HasIndex(counter => new { counter.TenantId, counter.Kind }).IsUnique();
    }
}

internal sealed class KnownEmployeeNumberConfiguration : IEntityTypeConfiguration<KnownEmployeeNumber>
{
    public const string TableName = "known_employee_numbers";

    public void Configure(EntityTypeBuilder<KnownEmployeeNumber> builder)
    {
        builder.ToTable(TableName);
        builder.ConfigureTabletEntity();

        builder.Property(known => known.Number).IsRequired();
        builder.Property(known => known.FirstSentAt).IsRequired();
        builder.Property(known => known.LastSentAt).IsRequired();

        builder.HasIndex(known => new { known.TenantId, known.Number }).IsUnique();
    }
}
