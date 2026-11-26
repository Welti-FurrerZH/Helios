using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Replacements;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Replacements;

internal sealed class UserReplacementConfiguration : IEntityTypeConfiguration<UserReplacement>
{
    public void Configure(EntityTypeBuilder<UserReplacement> builder)
    {
        // Niemand vertritt sich selbst; die Domäne prüft dasselbe (UserReplacement.Create).
        builder.ToTable(
            "user_replacements",
            table => table.HasCheckConstraint("ck_user_replacements_not_self", "user_id <> represented_user_id"));

        builder.HasKey(replacement => replacement.Id);
        builder.Property(replacement => replacement.Id).IsGuidId();
        builder.Property(replacement => replacement.Version).IsRowVersionToken();

        builder.Property(replacement => replacement.UserId).HasConversion(new GuidIdConverter<UserId>());
        builder.Property(replacement => replacement.RepresentedUserId).HasConversion(new GuidIdConverter<UserId>());

        builder.Property(replacement => replacement.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(replacement => replacement.ModifiedBy).HasMaxLength(100);
        builder.Property(replacement => replacement.DeletedBy).HasMaxLength(100);

        builder.Ignore(replacement => replacement.DomainEvents);

        // Beide Seiten verweisen auf den Benutzer. Benutzer werden nur logisch gelöscht; ein
        // physisches Löschen mit abhängigen Zeilen ist ausgeschlossen.
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(replacement => replacement.UserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(replacement => replacement.RepresentedUserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Dasselbe Paar kommt je Firma unter den nicht gelöschten Zeilen nur einmal vor. Der
        // Index dient zugleich der Abfrage «wen vertritt der Benutzer?».
        builder.HasIndex(replacement => new { replacement.TenantId, replacement.UserId, replacement.RepresentedUserId })
            .IsUnique()
            .HasFilter("is_deleted = false");

        // Gegenrichtung: «wer vertritt den Benutzer?».
        builder.HasIndex(replacement => new { replacement.TenantId, replacement.RepresentedUserId });

        // Schlüssel des Altsystems: je Firma eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(replacement => new { replacement.TenantId, replacement.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
