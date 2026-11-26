using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Finance.Infrastructure.Persistence.Banks;

internal sealed class BankConfiguration : IEntityTypeConfiguration<Bank>
{
    public void Configure(EntityTypeBuilder<Bank> builder)
    {
        builder.ToTable("banks");

        builder.HasKey(bank => bank.Id);
        builder.Property(bank => bank.Id).IsGuidId();
        builder.Property(bank => bank.Version).IsRowVersionToken();

        builder.Property(bank => bank.Name).HasMaxLength(Bank.NameMaxLength).IsRequired();
        builder.Property(bank => bank.AccountHolder).HasMaxLength(Bank.AccountHolderMaxLength).IsRequired();
        builder.Property(bank => bank.Street).HasMaxLength(Bank.AddressLineMaxLength).IsRequired();
        builder.Property(bank => bank.AddressLine2).HasMaxLength(Bank.AddressLineMaxLength).IsRequired();
        builder.Property(bank => bank.PostalCode).HasMaxLength(Bank.PostalCodeMaxLength).IsRequired();
        builder.Property(bank => bank.City).HasMaxLength(Bank.CityMaxLength).IsRequired();
        builder.Property(bank => bank.Canton).HasMaxLength(Bank.CantonMaxLength).IsRequired();
        builder.Property(bank => bank.Phone).HasMaxLength(Bank.PhoneMaxLength).IsRequired();

        builder.Property(bank => bank.CurrencyId).HasConversion(new GuidIdConverter<CurrencyDefinitionId>());

        builder.Property(bank => bank.AccountNumber).HasMaxLength(Bank.AccountNumberMaxLength).IsRequired();
        builder.Property(bank => bank.Iban).HasMaxLength(Bank.IbanMaxLength).IsRequired();
        builder.Property(bank => bank.Bic).HasMaxLength(Bank.BicMaxLength).IsRequired();
        builder.Property(bank => bank.QrIban).HasMaxLength(Bank.IbanMaxLength).IsRequired();
        builder.Property(bank => bank.ReferenceCustomerId).HasMaxLength(Bank.ReferenceCustomerIdMaxLength).IsRequired();
        builder.Property(bank => bank.PostalAccountNumber).HasMaxLength(Bank.PostalAccountNumberMaxLength).IsRequired();

        // «Vorgabe für Rechnungen» (Reg. C-012); bestehende Zeilen tragen das Kennzeichen nicht.
        builder.Property(bank => bank.IsInvoiceDefault).IsRequired().HasDefaultValue(false);

        builder.Property(bank => bank.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(bank => bank.ModifiedBy).HasMaxLength(100);
        builder.Property(bank => bank.DeletedBy).HasMaxLength(100);

        builder.Ignore(bank => bank.IbanFormatted);
        builder.Ignore(bank => bank.QrIbanFormatted);
        builder.Ignore(bank => bank.DomainEvents);

        // Die Währung ist freiwillig. Eine Währung wird nie hart gelöscht (Soft Delete), der
        // Fremdschlüssel schützt deshalb nur vor einer Id, die es nie gab.
        builder.HasOne<CurrencyDefinition>()
            .WithMany()
            .HasForeignKey(bank => bank.CurrencyId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(bank => new { bank.TenantId, bank.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Die Rechnung sucht die Banken einer Währung (und die ohne Währung).
        builder.HasIndex(bank => new { bank.TenantId, bank.CurrencyId });
    }
}
