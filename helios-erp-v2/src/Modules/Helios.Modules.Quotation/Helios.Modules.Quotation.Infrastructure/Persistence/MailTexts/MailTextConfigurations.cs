using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.MailTexts;

internal sealed class MailTextConfiguration : IEntityTypeConfiguration<MailText>
{
    public void Configure(EntityTypeBuilder<MailText> builder)
    {
        builder.ToTable("mail_texts", table =>
        {
            table.HasCheckConstraint("ck_mail_texts_sort_order", "sort_order >= 0");
            table.HasCheckConstraint("ck_mail_texts_days_back", "days_back >= 0");
            table.HasCheckConstraint("ck_mail_texts_discount_percent", "discount_percent >= 0 AND discount_percent <= 100");
        });

        builder.HasKey(mailText => mailText.Id);
        builder.Property(mailText => mailText.Id).IsGuidId();
        builder.Property(mailText => mailText.Version).IsRowVersionToken();

        builder.Property(mailText => mailText.Name).HasMaxLength(MailText.NameMaxLength).IsRequired();

        // Verwendung als Zahl wie im Altsystem (0 = allgemein, 10 = Nachfass-Mail zur Offerte).
        builder.Property(mailText => mailText.Usage).HasConversion<int>();
        builder.Property(mailText => mailText.DiscountPercent).HasPrecision(5, 2);

        builder.Property(mailText => mailText.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(mailText => mailText.ModifiedBy).HasMaxLength(100);
        builder.Property(mailText => mailText.DeletedBy).HasMaxLength(100);

        builder.Ignore(mailText => mailText.ActiveBlocks);
        builder.Ignore(mailText => mailText.DomainEvents);

        builder.HasMany(mailText => mailText.Blocks)
            .WithOne()
            .HasForeignKey(MailTextBlockConfiguration.MailTextIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Textblöcke gehören zum Aggregat und werden immer mitgeladen, auch die gelöschten:
        // Druckvorlagen verweisen weiterhin darauf.
        builder.Navigation(mailText => mailText.Blocks)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Liste der Maske und Auswahllisten: die nicht gelöschten Mailtexte einer Firma je Bereich.
        builder.HasIndex(mailText => new { mailText.TenantId, mailText.DepartmentId, mailText.SortOrder })
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(mailText => new { mailText.TenantId, mailText.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class MailTextBlockConfiguration : IEntityTypeConfiguration<MailTextBlock>
{
    /// <summary>Fremdschlüssel auf den Mailtext; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string MailTextIdProperty = "MailTextId";

    public void Configure(EntityTypeBuilder<MailTextBlock> builder)
    {
        builder.ToTable("mail_text_blocks", table =>
            table.HasCheckConstraint("ck_mail_text_blocks_sort_order", "sort_order >= 0"));

        builder.HasKey(block => block.Id);
        builder.Property(block => block.Id).IsGuidId();
        builder.Property<MailTextId>(MailTextIdProperty).HasConversion(new GuidIdConverter<MailTextId>());

        builder.Property(block => block.Title).HasMaxLength(MailTextBlock.TitleMaxLength).IsRequired();
        builder.Property(block => block.TitleFr).HasMaxLength(MailTextBlock.TitleMaxLength).IsRequired();
        builder.Property(block => block.TitleIt).HasMaxLength(MailTextBlock.TitleMaxLength).IsRequired();
        builder.Property(block => block.TitleEn).HasMaxLength(MailTextBlock.TitleMaxLength).IsRequired();

        // Formatierter Text mit Platzhaltern (geprüftes HTML-Bruchstück, docs/druck/formatierte-texte.md);
        // die Länge gilt für die gespeicherte Zeichenkette samt den Elementen der Formatierung.
        builder.Property(block => block.Body).HasMaxLength(MailTextBlock.BodyMaxLength).IsRequired();
        builder.Property(block => block.BodyFr).HasMaxLength(MailTextBlock.BodyMaxLength).IsRequired();
        builder.Property(block => block.BodyIt).HasMaxLength(MailTextBlock.BodyMaxLength).IsRequired();
        builder.Property(block => block.BodyEn).HasMaxLength(MailTextBlock.BodyMaxLength).IsRequired();

        builder.Property(block => block.DeletedBy).HasMaxLength(100);

        builder.Ignore(block => block.DomainEvents);

        // Bewusst kein Löschfilter: gelöschte Textblöcke werden mit ihrem Mailtext geladen.

        // Schlüssel des Altsystems (intMailTextDetailID): je Mailtext eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(MailTextIdProperty, nameof(MailTextBlock.LegacyId))
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
