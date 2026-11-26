using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Document.Infrastructure.Persistence.TextDocuments;

internal sealed class TextDocumentGroupConfiguration : IEntityTypeConfiguration<TextDocumentGroup>
{
    public void Configure(EntityTypeBuilder<TextDocumentGroup> builder)
    {
        builder.ToTable("text_document_groups", table =>
            table.HasCheckConstraint("ck_text_document_groups_sort_order", "sort_order >= 0"));

        builder.HasKey(group => group.Id);
        builder.Property(group => group.Id).IsGuidId();
        builder.Property(group => group.Version).IsRowVersionToken();

        // Der Bereich gehört zum Modul Systemverwaltung: nur die Id, kein Fremdschlüssel über
        // die Schemagrenze.
        builder.Property(group => group.DepartmentId);
        builder.Property(group => group.SortOrder);

        builder.Property(group => group.Name).HasMaxLength(TextDocumentGroup.NameMaxLength).IsRequired();

        builder.Property(group => group.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(group => group.ModifiedBy).HasMaxLength(100);
        builder.Property(group => group.DeletedBy).HasMaxLength(100);

        builder.Ignore(group => group.ActiveDocuments);
        builder.Ignore(group => group.DomainEvents);

        builder.HasMany(group => group.Documents)
            .WithOne()
            .HasForeignKey(TextDocumentConfiguration.GroupIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Dokumente gehören zum Aggregat und werden immer mitgeladen, auch die gelöschten.
        builder.Navigation(group => group.Documents)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Auswahl für einen Vorgang: Gruppen eines Bereichs und Gruppen ohne Bereich.
        builder.HasIndex(group => new { group.TenantId, group.DepartmentId });

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(group => new { group.TenantId, group.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class TextDocumentConfiguration : IEntityTypeConfiguration<TextDocument>
{
    /// <summary>Fremdschlüssel auf die Gruppe; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string GroupIdProperty = "TextDocumentGroupId";

    public void Configure(EntityTypeBuilder<TextDocument> builder)
    {
        builder.ToTable("text_documents", table =>
        {
            table.HasCheckConstraint("ck_text_documents_sort_order", "sort_order >= 0");
            table.HasCheckConstraint("ck_text_documents_language", "language IS NULL OR language IN ('de', 'fr', 'it', 'en')");
        });

        builder.HasKey(document => document.Id);
        builder.Property(document => document.Id).IsGuidId();
        builder.Property<TextDocumentGroupId>(GroupIdProperty).HasConversion(new GuidIdConverter<TextDocumentGroupId>());
        builder.Property(document => document.Version).IsRowVersionToken();

        builder.Property(document => document.SortOrder);

        // Leer heisst «alle Sprachen».
        builder.Property(document => document.Language).HasMaxLength(2);

        builder.Property(document => document.Description).HasMaxLength(TextDocument.DescriptionMaxLength).IsRequired();
        builder.Property(document => document.PathPart).HasMaxLength(TextDocument.PathPartMaxLength).IsRequired();
        builder.Property(document => document.FileName).HasMaxLength(TextDocument.FileNameMaxLength).IsRequired();
        builder.Property(document => document.SourceDirectory).HasMaxLength(TextDocument.SourceDirectoryMaxLength).IsRequired();
        builder.Property(document => document.FirstPageTray).HasMaxLength(TextDocument.TrayMaxLength).IsRequired();
        builder.Property(document => document.OtherPagesTray).HasMaxLength(TextDocument.TrayMaxLength).IsRequired();

        builder.Property(document => document.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(document => document.ModifiedBy).HasMaxLength(100);
        builder.Property(document => document.DeletedBy).HasMaxLength(100);

        builder.Ignore(document => document.RelativePath);
        builder.Ignore(document => document.DomainEvents);

        // Bewusst kein Löschfilter (die Entität ist nicht ISoftDeletable): Gelöschte Dokumente
        // werden mit ihrer Gruppe geladen. Der Mandantenfilter gilt wie bei der Gruppe.

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(document => new { document.TenantId, document.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
