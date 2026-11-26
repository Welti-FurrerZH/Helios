using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Finance.Infrastructure.Persistence;

internal sealed class CurrencyDefinitionConfiguration : IEntityTypeConfiguration<CurrencyDefinition>
{
    public void Configure(EntityTypeBuilder<CurrencyDefinition> builder)
    {
        builder.ToTable("currencies", table =>
            table.HasCheckConstraint("ck_currencies_validity", "valid_from <= valid_to"));

        builder.HasKey(currency => currency.Id);
        builder.Property(currency => currency.Id).IsGuidId();
        builder.Property(currency => currency.Version).IsRowVersionToken();

        builder.Property(currency => currency.Name).HasMaxLength(CurrencyDefinition.NameMaxLength).IsRequired();
        builder.Property(currency => currency.IsoCode).HasMaxLength(CurrencyDefinition.IsoCodeMaxLength).IsRequired();
        builder.Property(currency => currency.Symbol).HasMaxLength(CurrencyDefinition.SymbolMaxLength).IsRequired();
        builder.Property(currency => currency.Rate).HasPrecision(10, ExchangeRate.RateDecimals);

        builder.Property(currency => currency.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(currency => currency.ModifiedBy).HasMaxLength(100);
        builder.Property(currency => currency.DeletedBy).HasMaxLength(100);

        builder.Ignore(currency => currency.ActiveRates);
        builder.Ignore(currency => currency.DomainEvents);

        builder.HasMany(currency => currency.Rates)
            .WithOne()
            .HasForeignKey(ExchangeRateConfiguration.CurrencyIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Kursperioden gehören zum Aggregat und werden immer mitgeladen.
        builder.Navigation(currency => currency.Rates)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(currency => new { currency.TenantId, currency.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Ein ISO-Code kommt unter den aktiven Währungen eines Mandanten nur einmal vor.
        builder.HasIndex(currency => new { currency.TenantId, currency.IsoCode })
            .IsUnique()
            .HasFilter("is_deleted = false AND iso_code <> ''");
    }
}

internal sealed class ExchangeRateConfiguration : IEntityTypeConfiguration<ExchangeRate>
{
    /// <summary>Fremdschlüssel auf die Währung; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string CurrencyIdProperty = "CurrencyId";

    public void Configure(EntityTypeBuilder<ExchangeRate> builder)
    {
        builder.ToTable("exchange_rates", table =>
            table.HasCheckConstraint("ck_exchange_rates_validity", "valid_from <= valid_to"));

        builder.HasKey(rate => rate.Id);
        builder.Property(rate => rate.Id).IsGuidId();
        builder.Property<CurrencyDefinitionId>(CurrencyIdProperty).HasConversion(new GuidIdConverter<CurrencyDefinitionId>());
        builder.Property(rate => rate.Version).IsRowVersionToken();

        builder.Property(rate => rate.Label).HasMaxLength(ExchangeRate.LabelMaxLength).IsRequired();
        builder.Property(rate => rate.Rate).HasPrecision(10, ExchangeRate.RateDecimals);

        builder.Property(rate => rate.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(rate => rate.ModifiedBy).HasMaxLength(100);
        builder.Property(rate => rate.DeletedBy).HasMaxLength(100);

        builder.Ignore(rate => rate.Validity);
        builder.Ignore(rate => rate.DomainEvents);

        // Gelöschte Perioden bleiben als Historie in der Tabelle, werden aber nicht geladen.
        builder.HasQueryFilter(rate => !rate.IsDeleted);

        builder.HasIndex(CurrencyIdProperty, nameof(ExchangeRate.ValidFrom));
        builder.HasIndex(rate => rate.LegacyId).HasFilter("legacy_id IS NOT NULL");
    }
}
