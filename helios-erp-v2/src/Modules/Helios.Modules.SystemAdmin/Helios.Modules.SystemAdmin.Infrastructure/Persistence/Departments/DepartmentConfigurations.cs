using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence.Types;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Departments;

internal sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("departments", table =>
            table.HasCheckConstraint("ck_departments_number", "number >= 0"));

        builder.HasKey(department => department.Id);
        builder.Property(department => department.Id).IsGuidId();
        builder.Property(department => department.Version).IsRowVersionToken();

        builder.Property(department => department.Abbreviation).HasMaxLength(Department.AbbreviationMaxLength).IsRequired();
        builder.Property(department => department.Name).HasMaxLength(Department.NameMaxLength).IsRequired();
        builder.Property(department => department.Email).HasMaxLength(Department.EmailMaxLength).IsRequired();

        // Die Preisliste gehört zum Modul Artikel (anderes Schema): bewusst ohne Fremdschlüssel.
        builder.Property(department => department.PriceListId);

        // Verzeichnisse sind Einstellungen und bleiben reiner Text (meist UNC-Pfade eines Dateiservers).
        builder.Property(department => department.DocumentPath).HasMaxLength(Department.PathMaxLength).IsRequired();
        builder.Property(department => department.TemplatePath).HasMaxLength(Department.PathMaxLength).IsRequired();
        builder.Property(department => department.SavePath).HasMaxLength(Department.PathMaxLength).IsRequired();

        builder.Property(department => department.FirstPageTray).HasMaxLength(Department.TrayMaxLength).IsRequired();
        builder.Property(department => department.OtherPagesTray).HasMaxLength(Department.TrayMaxLength).IsRequired();
        builder.Property(department => department.HighValueQuotationText)
            .HasMaxLength(Department.HighValueQuotationTextMaxLength)
            .IsRequired();

        // Deutsch steht in eigenen Spalten, die übrigen Sprachen gemeinsam in text_translations.
        builder.Property(department => department.DocumentHeader).HasMaxLength(Department.DocumentHeaderMaxLength).IsRequired();
        builder.Property(department => department.Terms).HasMaxLength(Department.TermsMaxLength).IsRequired();
        builder.Property(department => department.DocumentFooter).HasMaxLength(Department.DocumentFooterMaxLength).IsRequired();
        builder.Property(department => department.PrintName).HasMaxLength(Department.PrintNameMaxLength).IsRequired();
        builder.Property(department => department.City).HasMaxLength(Department.CityMaxLength).IsRequired();
        builder.Property(department => department.Remarks).HasMaxLength(Department.RemarksMaxLength).IsRequired();

        // Texte der übrigen Sprachen als JSON-Objekt { "Sprache.Feld": "Text" }, z. B. "fr.terms".
        // Umwandlung und Vergleich sind dieselben wie bei den Übersetzungen der Typen.
        builder.Property(department => department.TextTranslations)
            .HasConversion(new TranslationsConverter(), new TranslationsComparer())
            .HasColumnType("jsonb")
            .IsRequired();

        builder.Property(department => department.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(department => department.ModifiedBy).HasMaxLength(100);
        builder.Property(department => department.DeletedBy).HasMaxLength(100);

        builder.Ignore(department => department.ActiveBranches);
        builder.Ignore(department => department.ActiveLocations);
        builder.Ignore(department => department.DomainEvents);

        builder.HasMany(department => department.Branches)
            .WithOne()
            .HasForeignKey(DepartmentBranchConfiguration.DepartmentIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(department => department.Locations)
            .WithOne()
            .HasForeignKey(DepartmentLocationConfiguration.DepartmentIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Sparten und Standorte gehören zum Aggregat und werden immer mitgeladen, auch die
        // gelöschten: Projekte, Aufträge und Rechnungen verweisen weiterhin darauf.
        builder.Navigation(department => department.Branches)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();
        builder.Navigation(department => department.Locations)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Liste der Maske und Auswahllisten: die nicht gelöschten Bereiche einer Firma nach Nummer.
        // Bewusst nicht eindeutig: Bereiche mit gleicher Nummer teilen sich im Altsystem einen Nummernkreis.
        builder.HasIndex(department => new { department.TenantId, department.Number })
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: je Firma eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(department => new { department.TenantId, department.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class DepartmentBranchConfiguration : IEntityTypeConfiguration<DepartmentBranch>
{
    /// <summary>Fremdschlüssel auf den Bereich; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string DepartmentIdProperty = "DepartmentId";

    public void Configure(EntityTypeBuilder<DepartmentBranch> builder)
    {
        builder.ToTable("department_branches", table =>
            table.HasCheckConstraint("ck_department_branches_number", "number >= 0"));

        builder.HasKey(branch => branch.Id);
        builder.Property(branch => branch.Id).IsGuidId();
        builder.Property<DepartmentId>(DepartmentIdProperty).HasConversion(new GuidIdConverter<DepartmentId>());

        builder.Property(branch => branch.Name).HasMaxLength(DepartmentBranch.NameMaxLength).IsRequired();
        builder.Property(branch => branch.Notes).HasMaxLength(DepartmentBranch.NotesMaxLength).IsRequired();

        builder.Property(branch => branch.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(branch => branch.ModifiedBy).HasMaxLength(100);
        builder.Property(branch => branch.DeletedBy).HasMaxLength(100);

        builder.Ignore(branch => branch.DomainEvents);

        // Bewusst kein Löschfilter: gelöschte Sparten werden mit ihrem Bereich geladen.

        // Schlüssel des Altsystems (intCompDepBraID): je Bereich eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(DepartmentIdProperty, nameof(DepartmentBranch.LegacyId))
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class DepartmentLocationConfiguration : IEntityTypeConfiguration<DepartmentLocation>
{
    /// <summary>Fremdschlüssel auf den Bereich; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string DepartmentIdProperty = "DepartmentId";

    public void Configure(EntityTypeBuilder<DepartmentLocation> builder)
    {
        builder.ToTable("department_locations", table =>
            table.HasCheckConstraint("ck_department_locations_number", "number >= 0"));

        builder.HasKey(location => location.Id);
        builder.Property(location => location.Id).IsGuidId();
        builder.Property<DepartmentId>(DepartmentIdProperty).HasConversion(new GuidIdConverter<DepartmentId>());

        builder.Property(location => location.Abbreviation).HasMaxLength(DepartmentLocation.AbbreviationMaxLength).IsRequired();
        builder.Property(location => location.Name).HasMaxLength(DepartmentLocation.NameMaxLength).IsRequired();
        builder.Property(location => location.Notes).HasMaxLength(DepartmentLocation.NotesMaxLength).IsRequired();

        builder.Property(location => location.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(location => location.ModifiedBy).HasMaxLength(100);
        builder.Property(location => location.DeletedBy).HasMaxLength(100);

        builder.Ignore(location => location.DomainEvents);

        // Bewusst kein Löschfilter: gelöschte Standorte werden mit ihrem Bereich geladen.

        // Schlüssel des Altsystems (intCompDepLocID): je Bereich eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(DepartmentIdProperty, nameof(DepartmentLocation.LegacyId))
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
