using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.CalculationTemplates;

internal sealed class CalculationTemplateConfiguration : IEntityTypeConfiguration<CalculationTemplate>
{
    public void Configure(EntityTypeBuilder<CalculationTemplate> builder)
    {
        builder.ToTable("calculation_templates", table =>
            table.HasCheckConstraint("ck_calculation_templates_carrier_type_number", "carrier_type_number >= 0"));

        builder.HasKey(template => template.Id);
        builder.Property(template => template.Id).IsGuidId();
        builder.Property(template => template.Version).IsRowVersionToken();

        builder.Property(template => template.Name).HasMaxLength(CalculationTemplate.NameMaxLength).IsRequired();

        builder.Property(template => template.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(template => template.ModifiedBy).HasMaxLength(100);
        builder.Property(template => template.DeletedBy).HasMaxLength(100);

        builder.Ignore(template => template.ActiveLines);
        builder.Ignore(template => template.DomainEvents);

        builder.HasMany(template => template.Lines)
            .WithOne()
            .HasForeignKey(CalculationTemplateLineConfiguration.TemplateIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Zeilen gehören zum Aggregat und werden immer mitgeladen.
        builder.Navigation(template => template.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Auswahlliste der Offerte: die nicht gelöschten Schemas einer Firma je Verkehrsträger.
        builder.HasIndex(template => new { template.TenantId, template.CarrierTypeNumber })
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(template => new { template.TenantId, template.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class CalculationTemplateLineConfiguration : IEntityTypeConfiguration<CalculationTemplateLine>
{
    /// <summary>Fremdschlüssel auf das Schema; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string TemplateIdProperty = "CalculationTemplateId";

    public void Configure(EntityTypeBuilder<CalculationTemplateLine> builder)
    {
        // Die Obergrenze 997 hält die Plätze 998 («Profit») und 999 («Total») der Offerte frei.
        builder.ToTable("calculation_template_lines", table =>
            table.HasCheckConstraint("ck_calculation_template_lines_sort_order", "sort_order >= 0 AND sort_order <= 997"));

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).IsGuidId();
        builder.Property<CalculationTemplateId>(TemplateIdProperty).HasConversion(new GuidIdConverter<CalculationTemplateId>());

        builder.Property(line => line.Description).HasMaxLength(CalculationTemplateLine.DescriptionMaxLength).IsRequired();
        builder.Property(line => line.CalcCode).HasMaxLength(CalculationTemplateLine.CalcCodeMaxLength).IsRequired();
        builder.Property(line => line.Price).HasPrecision(18, CalculationTemplateLine.PriceDecimals);
        builder.Property(line => line.SalesPrice).HasPrecision(18, CalculationTemplateLine.PriceDecimals);

        builder.Property(line => line.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(line => line.ModifiedBy).HasMaxLength(100);
        builder.Property(line => line.DeletedBy).HasMaxLength(100);

        builder.Ignore(line => line.DomainEvents);

        // Gelöschte Zeilen bleiben als Historie in der Tabelle, werden aber nicht geladen.
        builder.HasQueryFilter(line => !line.IsDeleted);

        builder.HasIndex(TemplateIdProperty, nameof(CalculationTemplateLine.SortOrder));

        // Schlüssel des Altsystems (intCalculationDID): je Schema eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(TemplateIdProperty, nameof(CalculationTemplateLine.LegacyId))
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
