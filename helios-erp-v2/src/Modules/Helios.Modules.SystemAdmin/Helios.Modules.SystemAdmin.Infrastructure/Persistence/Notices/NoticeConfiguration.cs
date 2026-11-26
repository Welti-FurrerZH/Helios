using Helios.Modules.SystemAdmin.Domain.Notices;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Notices;

internal sealed class NoticeConfiguration : IEntityTypeConfiguration<Notice>
{
    public void Configure(EntityTypeBuilder<Notice> builder)
    {
        builder.ToTable("notices");

        builder.HasKey(notice => notice.Id);
        builder.Property(notice => notice.Id).IsGuidId();
        builder.Property(notice => notice.Version).IsRowVersionToken();

        builder.Property(notice => notice.Title).HasMaxLength(Notice.TitleMaxLength).IsRequired();
        builder.Property(notice => notice.Text).HasMaxLength(Notice.TextMaxLength).IsRequired();

        builder.Property(notice => notice.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(notice => notice.ModifiedBy).HasMaxLength(100);
        builder.Property(notice => notice.DeletedBy).HasMaxLength(100);

        builder.Ignore(notice => notice.DomainEvents);

        // Startseite: die nicht gelöschten Mitteilungen einer Firma in der Reihenfolge «Sortierung».
        builder.HasIndex(notice => new { notice.TenantId, notice.SortOrder })
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: je Firma eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(notice => new { notice.TenantId, notice.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
