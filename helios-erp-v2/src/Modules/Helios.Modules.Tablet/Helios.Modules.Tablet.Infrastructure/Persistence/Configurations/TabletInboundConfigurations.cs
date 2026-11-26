using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Inbound;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Tablet.Infrastructure.Persistence.Configurations;

// Rückdateien mit Positionen, Infos und Anhängen (Entwurf 3.2). Positionen und Infos gehören zur
// Rückdatei und werden mit ihr geladen; Anhänge sind eigene Zeilen (Inhalt nur bei Bedarf).

internal sealed class TabletInboundMessageConfiguration : IEntityTypeConfiguration<TabletInboundMessage>
{
    public const string TableName = "inbound_messages";

    /// <summary>Fremdschlüssel der Unterzeilen; im Domänenmodell nicht sichtbar.</summary>
    public const string MessageIdProperty = "MessageId";

    public void Configure(EntityTypeBuilder<TabletInboundMessage> builder)
    {
        builder.ToTable(TableName, table => table.HasCheckConstraint("ck_inbound_messages_state", "state BETWEEN 1 AND 6"));
        builder.ConfigureTabletEntity();

        builder.Property(message => message.RunId).IsRequired();
        builder.Property(message => message.FileName).HasMaxLength(TabletInboundMessage.FileNameMaxLength).IsRequired();
        builder.Property(message => message.ContentHash).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(message => message.CompanyId).IsRequired();
        builder.Property(message => message.ExternalOrderId).HasMaxLength(ExternalOrderId.MaxLength).IsRequired();
        builder.Property(message => message.TaskId);
        builder.Property(message => message.State).IsRequired();
        builder.Property(message => message.Attempts).IsRequired();
        builder.Property(message => message.ReceivedAt).IsRequired();
        builder.Property(message => message.BookedAt);
        builder.Property(message => message.SignerName).HasMaxLength(TabletInboundMessage.SignerMaxLength);
        builder.Property(message => message.Signer2Name).HasMaxLength(TabletInboundMessage.SignerMaxLength);
        builder.Property(message => message.WorkStart);
        builder.Property(message => message.WorkEnd);
        builder.Property(message => message.RiskAnalysis);
        builder.Property(message => message.Warnings).HasMaxLength(TabletInboundMessage.WarningsMaxLength);
        builder.Property(message => message.LastError).HasMaxLength(TabletInboundMessage.ErrorMaxLength);
        builder.Ignore(message => message.CanRetry);

        builder.HasMany(message => message.Positions)
            .WithOne()
            .HasForeignKey(MessageIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(message => message.Positions).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(message => message.Infos)
            .WithOne()
            .HasForeignKey(MessageIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(message => message.Infos).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Dieselbe Datei wird nie zweimal verbucht (XR-21).
        builder.HasIndex(message => new { message.TenantId, message.ContentHash }).IsUnique();
        builder.HasIndex(message => new { message.TenantId, message.ExternalOrderId });
        builder.HasIndex(message => new { message.TenantId, message.State });
        builder.HasIndex(message => new { message.TenantId, message.TaskId, message.ReceivedAt }).HasFilter("task_id IS NOT NULL");

        // Liste «Rückmeldungen» der Maske ohne Filter, jüngste zuerst (ListTabletReturnMessages).
        builder.HasIndex(message => new { message.TenantId, message.ReceivedAt });
    }
}

internal sealed class TabletInboundPositionConfiguration : IEntityTypeConfiguration<TabletInboundPosition>
{
    public const string TableName = "inbound_positions";

    public void Configure(EntityTypeBuilder<TabletInboundPosition> builder)
    {
        builder.ToTable(TableName, table => table.HasCheckConstraint("ck_inbound_positions_state", "state BETWEEN 1 AND 4"));
        builder.HasKey(position => position.Id);
        builder.Property(position => position.Id).ValueGeneratedNever();
        builder.Property<Guid>(TabletInboundMessageConfiguration.MessageIdProperty).IsRequired();

        builder.Property(position => position.Sequence).IsRequired();
        builder.Property(position => position.PositionType).IsRequired();
        builder.Property(position => position.PosId);
        builder.Property(position => position.ItemKey).HasMaxLength(TabletInboundPosition.KeyMaxLength).IsRequired();
        builder.Property(position => position.ResourceKey).HasMaxLength(TabletInboundPosition.KeyMaxLength).IsRequired();
        builder.Property(position => position.Quantity).HasPrecision(12, 3).IsRequired();
        builder.Property(position => position.BreakHours).HasPrecision(12, 3);
        builder.Property(position => position.TimeFrom);
        builder.Property(position => position.TimeTo);
        builder.Property(position => position.State).IsRequired();
        builder.Property(position => position.Note).HasMaxLength(TabletInboundPosition.NoteMaxLength);
        builder.Ignore(position => position.DomainEvents);

        builder.HasIndex(TabletInboundMessageConfiguration.MessageIdProperty, nameof(TabletInboundPosition.Sequence)).IsUnique();
    }
}

internal sealed class TabletInboundInfoConfiguration : IEntityTypeConfiguration<TabletInboundInfo>
{
    public const string TableName = "inbound_infos";

    public void Configure(EntityTypeBuilder<TabletInboundInfo> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(info => info.Id);
        builder.Property(info => info.Id).ValueGeneratedNever();
        builder.Property<Guid>(TabletInboundMessageConfiguration.MessageIdProperty).IsRequired();

        builder.Property(info => info.Sequence).IsRequired();
        builder.Property(info => info.InfoType).IsRequired();
        builder.Property(info => info.Question).IsRequired();
        builder.Property(info => info.Answer);
        builder.Property(info => info.EmployeeNumber);
        builder.Property(info => info.AttachmentId);
        builder.Ignore(info => info.DomainEvents);

        builder.HasIndex(TabletInboundMessageConfiguration.MessageIdProperty, nameof(TabletInboundInfo.Sequence)).IsUnique();
    }
}

internal sealed class TabletAttachmentConfiguration : IEntityTypeConfiguration<TabletAttachment>
{
    public const string TableName = "attachments";

    public void Configure(EntityTypeBuilder<TabletAttachment> builder)
    {
        builder.ToTable(TableName, table => table.HasCheckConstraint("ck_attachments_kind", "kind IN (1, 2, 3)"));
        builder.ConfigureTabletEntity();

        builder.Property(attachment => attachment.MessageId).IsRequired();
        builder.Property(attachment => attachment.TaskId);
        builder.Property(attachment => attachment.Kind).IsRequired();
        builder.Property(attachment => attachment.FileName).HasMaxLength(TabletAttachment.FileNameMaxLength).IsRequired();
        builder.Property(attachment => attachment.MediaType).HasMaxLength(TabletAttachment.MediaTypeMaxLength).IsRequired();
        builder.Property(attachment => attachment.Content).HasColumnType("bytea").IsRequired();
        builder.Property(attachment => attachment.Sha256).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(attachment => attachment.SizeBytes).IsRequired();
        builder.Property(attachment => attachment.DocumentId);

        // Ein Anhang, der mit einer wiederholten Rückdatei erneut kommt, entsteht nicht doppelt.
        builder.HasIndex(attachment => new { attachment.TenantId, attachment.TaskId, attachment.Kind, attachment.Sha256 })
            .IsUnique()
            .HasFilter("task_id IS NOT NULL AND is_deleted = false");
        builder.HasIndex(attachment => attachment.MessageId);
    }
}
