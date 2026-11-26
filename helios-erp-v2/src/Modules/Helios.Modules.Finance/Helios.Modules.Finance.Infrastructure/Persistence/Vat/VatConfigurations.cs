using Helios.Modules.Finance.Domain.Vat;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Finance.Infrastructure.Persistence.Vat;

internal sealed class VatCodeConfiguration : IEntityTypeConfiguration<VatCode>
{
    public void Configure(EntityTypeBuilder<VatCode> builder)
    {
        builder.ToTable("vat_codes");

        builder.HasKey(code => code.Id);
        builder.Property(code => code.Id).IsGuidId();
        builder.Property(code => code.Version).IsRowVersionToken();

        builder.Property(code => code.Name).HasMaxLength(VatCode.NameMaxLength).IsRequired();
        builder.Property(code => code.VatKey).HasMaxLength(VatCode.VatKeyMaxLength).IsRequired();

        builder.Property(code => code.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(code => code.ModifiedBy).HasMaxLength(100);
        builder.Property(code => code.DeletedBy).HasMaxLength(100);

        builder.Ignore(code => code.ActiveRates);
        builder.Ignore(code => code.DomainEvents);

        builder.HasMany(code => code.Rates)
            .WithOne()
            .HasForeignKey(VatRateConfiguration.VatCodeIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Sätze gehören zum Aggregat und werden immer mitgeladen.
        builder.Navigation(code => code.Rates)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(code => new { code.TenantId, code.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class VatRateConfiguration : IEntityTypeConfiguration<VatRate>
{
    /// <summary>Fremdschlüssel auf den MwSt.-Code; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string VatCodeIdProperty = "VatCodeId";

    public void Configure(EntityTypeBuilder<VatRate> builder)
    {
        builder.ToTable("vat_rates", table =>
        {
            table.HasCheckConstraint("ck_vat_rates_validity", "valid_from <= valid_to");
            table.HasCheckConstraint("ck_vat_rates_percentage", "percentage >= 0 AND percentage <= 100");
        });

        builder.HasKey(rate => rate.Id);
        builder.Property(rate => rate.Id).IsGuidId();
        builder.Property<VatCodeId>(VatCodeIdProperty).HasConversion(new GuidIdConverter<VatCodeId>());
        builder.Property(rate => rate.Version).IsRowVersionToken();

        builder.Property(rate => rate.Label).HasMaxLength(VatRate.LabelMaxLength).IsRequired();
        builder.Property(rate => rate.VatKey).HasMaxLength(VatCode.VatKeyMaxLength).IsRequired();
        builder.Property(rate => rate.Percentage).HasPrecision(5, VatRate.PercentageDecimals);

        builder.Property(rate => rate.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(rate => rate.ModifiedBy).HasMaxLength(100);
        builder.Property(rate => rate.DeletedBy).HasMaxLength(100);

        builder.Ignore(rate => rate.Validity);
        builder.Ignore(rate => rate.DomainEvents);

        // Gelöschte Sätze bleiben als Historie in der Tabelle, werden aber nicht geladen.
        builder.HasQueryFilter(rate => !rate.IsDeleted);

        builder.HasIndex(VatCodeIdProperty, nameof(VatRate.ValidFrom));
        builder.HasIndex(rate => rate.LegacyId).HasFilter("legacy_id IS NOT NULL");
    }
}
