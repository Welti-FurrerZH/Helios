using Helios.Modules.Document.Domain.TextBlocks;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Document.Infrastructure.Persistence.TextBlocks;

internal sealed class TextBlockGroupConfiguration : IEntityTypeConfiguration<TextBlockGroup>
{
    public void Configure(EntityTypeBuilder<TextBlockGroup> builder)
    {
        builder.ToTable("text_block_groups", table =>
            table.HasCheckConstraint("ck_text_block_groups_sort_order", "sort_order >= 0"));

        builder.HasKey(group => group.Id);
        builder.Property(group => group.Id).IsGuidId();
        builder.Property(group => group.Version).IsRowVersionToken();

        // Der Bereich gehört zum Modul Systemverwaltung: nur die Id, kein Fremdschlüssel über
        // die Schemagrenze.
        builder.Property(group => group.DepartmentId);
        builder.Property(group => group.SortOrder);

        builder.Property(group => group.Name).HasMaxLength(TextBlockGroup.NameMaxLength).IsRequired();
        builder.Property(group => group.NameFr).HasMaxLength(TextBlockGroup.NameMaxLength).IsRequired();
        builder.Property(group => group.NameIt).HasMaxLength(TextBlockGroup.NameMaxLength).IsRequired();
        builder.Property(group => group.NameEn).HasMaxLength(TextBlockGroup.NameMaxLength).IsRequired();

        builder.Property(group => group.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(group => group.ModifiedBy).HasMaxLength(100);
        builder.Property(group => group.DeletedBy).HasMaxLength(100);

        builder.Ignore(group => group.ActiveBlocks);
        builder.Ignore(group => group.DomainEvents);

        builder.HasMany(group => group.Blocks)
            .WithOne()
            .HasForeignKey(TextBlockConfiguration.GroupIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Textblöcke gehören zum Aggregat und werden immer mitgeladen, auch die gelöschten.
        builder.Navigation(group => group.Blocks)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Auswahl für ein Dokument: Gruppen eines Bereichs und Gruppen ohne Bereich.
        builder.HasIndex(group => new { group.TenantId, group.DepartmentId });

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(group => new { group.TenantId, group.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class TextBlockConfiguration : IEntityTypeConfiguration<TextBlock>
{
    /// <summary>Fremdschlüssel auf die Gruppe; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string GroupIdProperty = "TextBlockGroupId";

    public void Configure(EntityTypeBuilder<TextBlock> builder)
    {
        builder.ToTable("text_blocks", table =>
            table.HasCheckConstraint("ck_text_blocks_sort_order", "sort_order >= 0"));

        builder.HasKey(block => block.Id);
        builder.Property(block => block.Id).IsGuidId();
        builder.Property<TextBlockGroupId>(GroupIdProperty).HasConversion(new GuidIdConverter<TextBlockGroupId>());
        builder.Property(block => block.Version).IsRowVersionToken();

        builder.Property(block => block.SortOrder);

        builder.Property(block => block.Title).HasMaxLength(TextBlock.TitleMaxLength).IsRequired();
        builder.Property(block => block.TitleFr).HasMaxLength(TextBlock.TitleMaxLength).IsRequired();
        builder.Property(block => block.TitleIt).HasMaxLength(TextBlock.TitleMaxLength).IsRequired();
        builder.Property(block => block.TitleEn).HasMaxLength(TextBlock.TitleMaxLength).IsRequired();

        // Der Text ist formatierter Text (geprüftes HTML-Bruchstück) ohne Längengrenze in der
        // Datenbank (Typ «text»); die Domäne begrenzt die gespeicherte Zeichenkette auf
        // TextBlock.TextMaxLength Zeichen je Sprache. Spalten und Typen sind dieselben wie zuvor
        // für den reinen Text.
        builder.Property(block => block.Text).IsRequired();
        builder.Property(block => block.TextFr).IsRequired();
        builder.Property(block => block.TextIt).IsRequired();
        builder.Property(block => block.TextEn).IsRequired();

        builder.Property(block => block.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(block => block.ModifiedBy).HasMaxLength(100);
        builder.Property(block => block.DeletedBy).HasMaxLength(100);

        builder.Ignore(block => block.DomainEvents);

        // Bewusst kein Löschfilter (die Entität ist nicht ISoftDeletable): Gelöschte Textblöcke
        // werden mit ihrer Gruppe geladen. Der Mandantenfilter gilt wie bei der Gruppe.

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(block => new { block.TenantId, block.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
