using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Document.Infrastructure.Persistence.PrintLayouts;

internal sealed class PrintLayoutConfiguration : IEntityTypeConfiguration<PrintLayout>
{
    public void Configure(EntityTypeBuilder<PrintLayout> builder)
    {
        builder.ToTable("print_layouts");

        builder.HasKey(layout => layout.Id);
        builder.Property(layout => layout.Id).IsGuidId();
        builder.Property(layout => layout.Version).IsRowVersionToken();

        // Bereich (Systemverwaltung): nur die Id, kein Fremdschlüssel über die Schemagrenze.
        builder.Property(layout => layout.DepartmentId);

        builder.Property(layout => layout.Name).HasMaxLength(PrintLayout.NameMaxLength).IsRequired();
        builder.Property(layout => layout.NameKey).HasMaxLength(PrintLayout.NameMaxLength).IsRequired();
        builder.Property(layout => layout.IsDefault).IsRequired();

        // Das Logo liegt in der Zeile (bytea); die Domäne begrenzt es auf 1 MB und prüft die Art.
        builder.Property(layout => layout.Logo);
        builder.Property(layout => layout.LogoContentType).HasMaxLength(20).IsRequired();
        builder.Property(layout => layout.LogoPixelWidth).IsRequired();
        builder.Property(layout => layout.LogoPixelHeight).IsRequired();
        builder.Ignore(layout => layout.HasLogo);

        builder.Property(layout => layout.LogoPosition).HasConversion<int>();
        builder.Property(layout => layout.LogoWidthMm).HasPrecision(5, 1);
        builder.Property(layout => layout.SenderLine).HasMaxLength(PrintLayout.SenderLineMaxLength).IsRequired();

        // Formatierter Text (geprüftes HTML-Bruchstück); die Domäne begrenzt Zeichen und Zeilen,
        // damit Briefkopf und Fusszeile auf eine Seite passen.
        builder.Property(layout => layout.HeaderText).HasMaxLength(PrintLayout.HeaderTextMaxLength).IsRequired();
        builder.Property(layout => layout.FooterText).HasMaxLength(PrintLayout.FooterTextMaxLength).IsRequired();

        builder.Property(layout => layout.MarginTopMm).HasPrecision(4, 1);
        builder.Property(layout => layout.MarginRightMm).HasPrecision(4, 1);
        builder.Property(layout => layout.MarginBottomMm).HasPrecision(4, 1);
        builder.Property(layout => layout.MarginLeftMm).HasPrecision(4, 1);
        builder.Property(layout => layout.AddressWindow).HasConversion<int>();
        builder.Property(layout => layout.FontName).HasMaxLength(PrintLayout.FontNameMaxLength).IsRequired();
        builder.Property(layout => layout.FontSizePt).HasPrecision(4, 1);
        builder.Property(layout => layout.ShowPageNumbers).IsRequired();

        builder.Property(layout => layout.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(layout => layout.ModifiedBy).HasMaxLength(100);
        builder.Property(layout => layout.DeletedBy).HasMaxLength(100);

        builder.Ignore(layout => layout.DomainEvents);

        // Eine Bezeichnung kommt unter den aktiven Layouts eines Mandanten je Bereich nur einmal vor,
        // ohne Rücksicht auf Gross- und Kleinschreibung. Zwei Indizes, weil ein leerer Bereich («alle
        // Bereiche») in einem eindeutigen Index nicht als gleich gälte.
        builder.HasIndex(layout => new { layout.TenantId, layout.DepartmentId, layout.NameKey })
            .IsUnique()
            .HasFilter("is_deleted = false AND department_id IS NOT NULL");
        builder.HasIndex(layout => new { layout.TenantId, layout.NameKey })
            .IsUnique()
            .HasFilter("is_deleted = false AND department_id IS NULL");

        // Höchstens eine Vorgabe je Bereich und eine für die Firma (Layout ohne Bereich). Der
        // Anwendungsfall prüft das vorher und meldet es verständlich; die Indizes sichern es gegen
        // zwei gleichzeitige Anfragen ab.
        builder.HasIndex(layout => new { layout.TenantId, layout.DepartmentId })
            .IsUnique()
            .HasFilter("is_deleted = false AND is_default = true AND department_id IS NOT NULL");
        builder.HasIndex(layout => layout.TenantId)
            .IsUnique()
            .HasFilter("is_deleted = false AND is_default = true AND department_id IS NULL");
    }
}
