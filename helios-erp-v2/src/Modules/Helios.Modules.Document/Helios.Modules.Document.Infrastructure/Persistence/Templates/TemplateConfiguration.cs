using Helios.Modules.Document.Domain.Templates;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Document.Infrastructure.Persistence.Templates;

internal sealed class TemplateConfiguration : IEntityTypeConfiguration<Template>
{
    public void Configure(EntityTypeBuilder<Template> builder)
    {
        builder.ToTable("templates");

        builder.HasKey(template => template.Id);
        builder.Property(template => template.Id).IsGuidId();
        builder.Property(template => template.Version).IsRowVersionToken();

        // Bereich (Systemverwaltung), Vertrag und Mailtext (Offerten), Dokument: nur die Id,
        // kein Fremdschlüssel über die Schemagrenze.
        builder.Property(template => template.DepartmentId);
        builder.Property(template => template.ContractId);
        builder.Property(template => template.ContractBlockId);
        builder.Property(template => template.MailTextId);
        builder.Property(template => template.MailTextBlockId);
        builder.Property(template => template.TextDocumentId);
        builder.Property(template => template.LegacyTextDocumentId);

        // Drucklayout (dasselbe Modul): nur die Id, kein Fremdschlüssel. Ein gelöschtes Layout bleibt
        // stehen; der Druck nimmt dann die Vorgabe.
        builder.Property(template => template.PrintLayoutId);

        builder.Property(template => template.Name).HasMaxLength(Template.NameMaxLength).IsRequired();
        builder.Property(template => template.NameKey).HasMaxLength(Template.NameMaxLength).IsRequired();
        builder.Property(template => template.Usage).HasConversion<int>();
        builder.Property(template => template.FileName).HasMaxLength(Template.FileNameMaxLength).IsRequired();

        // Die Texte sind formatierter Text (geprüftes HTML-Bruchstück) ohne Längengrenze in der
        // Datenbank (Typ «text»); die Domäne begrenzt die gespeicherte Zeichenkette auf
        // Template.TextMaxLength Zeichen je Sprache. Spalten und Typen sind dieselben wie zuvor
        // für den reinen Text.
        builder.Property(template => template.Body).IsRequired();
        builder.Property(template => template.BodyFr).IsRequired();
        builder.Property(template => template.BodyIt).IsRequired();
        builder.Property(template => template.BodyEn).IsRequired();
        builder.Property(template => template.Advertisement).IsRequired();
        builder.Property(template => template.AdvertisementFr).IsRequired();
        builder.Property(template => template.AdvertisementIt).IsRequired();
        builder.Property(template => template.AdvertisementEn).IsRequired();
        builder.Property(template => template.Footer).IsRequired();
        builder.Property(template => template.FooterFr).IsRequired();
        builder.Property(template => template.FooterIt).IsRequired();
        builder.Property(template => template.FooterEn).IsRequired();
        builder.Property(template => template.Closing).IsRequired();
        builder.Property(template => template.ClosingFr).IsRequired();
        builder.Property(template => template.ClosingIt).IsRequired();
        builder.Property(template => template.ClosingEn).IsRequired();

        builder.Property(template => template.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(template => template.ModifiedBy).HasMaxLength(100);
        builder.Property(template => template.DeletedBy).HasMaxLength(100);

        builder.Ignore(template => template.DomainEvents);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(template => new { template.TenantId, template.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Eine Bezeichnung kommt unter den aktiven Vorlagen eines Mandanten je Verwendung und
        // Bereich nur einmal vor, ohne Rücksicht auf Gross- und Kleinschreibung (name_key =
        // Bezeichnung in Grossbuchstaben). Zwei Indizes, weil ein leerer Bereich («alle
        // Bereiche») in einem eindeutigen Index nicht als gleich gälte.
        builder.HasIndex(template => new { template.TenantId, template.Usage, template.DepartmentId, template.NameKey })
            .IsUnique()
            .HasFilter("is_deleted = false AND department_id IS NOT NULL");
        builder.HasIndex(template => new { template.TenantId, template.Usage, template.NameKey })
            .IsUnique()
            .HasFilter("is_deleted = false AND department_id IS NULL");
    }
}
