using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Address.Infrastructure.Persistence.Salutations;

internal sealed class SalutationConfiguration : IEntityTypeConfiguration<Salutation>
{
    public void Configure(EntityTypeBuilder<Salutation> builder)
    {
        builder.ToTable("salutations");

        builder.HasKey(salutation => salutation.Id);
        builder.Property(salutation => salutation.Id).IsGuidId();
        builder.Property(salutation => salutation.Version).IsRowVersionToken();

        // Deutsch steht in name / letter_form, die Übersetzungen in name_fr, letter_form_fr usw.
        builder.Property(salutation => salutation.Name).HasMaxLength(Salutation.NameMaxLength).IsRequired();
        builder.Property(salutation => salutation.LetterForm).HasMaxLength(Salutation.LetterFormMaxLength).IsRequired();
        builder.Property(salutation => salutation.NameFr).HasMaxLength(Salutation.NameMaxLength).IsRequired();
        builder.Property(salutation => salutation.LetterFormFr).HasMaxLength(Salutation.LetterFormMaxLength).IsRequired();
        builder.Property(salutation => salutation.NameIt).HasMaxLength(Salutation.NameMaxLength).IsRequired();
        builder.Property(salutation => salutation.LetterFormIt).HasMaxLength(Salutation.LetterFormMaxLength).IsRequired();
        builder.Property(salutation => salutation.NameEn).HasMaxLength(Salutation.NameMaxLength).IsRequired();
        builder.Property(salutation => salutation.LetterFormEn).HasMaxLength(Salutation.LetterFormMaxLength).IsRequired();

        builder.Property(salutation => salutation.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(salutation => salutation.ModifiedBy).HasMaxLength(100);
        builder.Property(salutation => salutation.DeletedBy).HasMaxLength(100);

        builder.Ignore(salutation => salutation.DomainEvents);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(salutation => new { salutation.TenantId, salutation.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
