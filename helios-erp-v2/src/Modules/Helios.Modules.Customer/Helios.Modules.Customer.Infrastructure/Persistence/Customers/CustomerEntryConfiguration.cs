using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Customer.Infrastructure.Persistence.Customers;

internal sealed class CustomerEntryConfiguration : IEntityTypeConfiguration<CustomerEntry>
{
    public void Configure(EntityTypeBuilder<CustomerEntry> builder)
    {
        builder.ToTable("customers", table =>
        {
            table.HasCheckConstraint("ck_customers_number", "number >= 0");
            table.HasCheckConstraint("ck_customers_discount_percent", "discount_percent >= 0 AND discount_percent <= 100");
        });

        builder.HasKey(customer => customer.Id);
        builder.Property(customer => customer.Id).IsGuidId();
        builder.Property(customer => customer.Version).IsRowVersionToken();

        builder.Property(customer => customer.Number).IsRequired();
        builder.Property(customer => customer.Name).HasMaxLength(CustomerEntry.NameMaxLength).IsRequired();
        builder.Property(customer => customer.AddressNumber).IsRequired();

        // Adresse, Bereich, Währung, Bank und Preisliste gehören zu anderen Modulen (andere Schemas):
        // bewusst ohne Fremdschlüssel.
        builder.Property(customer => customer.AddressId);
        builder.Property(customer => customer.InvoiceAddressId);
        builder.Property(customer => customer.DeliveryAddressId);
        builder.Property(customer => customer.PickupAddressId);
        builder.Property(customer => customer.CurrencyId);
        builder.Property(customer => customer.SecondCurrencyId);
        builder.Property(customer => customer.BankId);
        builder.Property(customer => customer.PriceListId);
        builder.Property(customer => customer.DepartmentId);

        builder.Property(customer => customer.GroupId).HasConversion(new GuidIdConverter<CustomerGroupId>());

        builder.Property(customer => customer.DiscountPercent).HasPrecision(10, 2).IsRequired();
        builder.Property(customer => customer.Remarks).HasMaxLength(CustomerEntry.RemarksMaxLength).IsRequired();
        builder.Property(customer => customer.CostCenter).HasMaxLength(CustomerEntry.CostCenterMaxLength).IsRequired();

        // Die Bewilligungen stehen als Liste von Typnummern in der Zeile (PostgreSQL integer[]).
        // Das Altsystem führt sie in einer eigenen Tabelle (tblCustomerLicense), die leer ist.
        builder.Property(customer => customer.LicenseTypeNumbers).HasColumnType("integer[]").IsRequired();

        builder.Property(customer => customer.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(customer => customer.ModifiedBy).HasMaxLength(100);
        builder.Property(customer => customer.DeletedBy).HasMaxLength(100);

        builder.Ignore(customer => customer.DomainEvents);

        // Die Kundengruppe liegt im selben Modul: echter Verweis. Gelöschte Gruppen bleiben als
        // Zeilen erhalten, der Verweis bleibt gültig.
        builder.HasOne<CustomerGroup>()
            .WithMany()
            .HasForeignKey(customer => customer.GroupId)
            .OnDelete(DeleteBehavior.Restrict);

        // Die Kundennummer ist unter den nicht gelöschten Kunden eines Mandanten eindeutig;
        // 0 heisst «ohne Nummer» (nur Altdaten) und darf mehrfach vorkommen.
        builder.HasIndex(customer => new { customer.TenantId, customer.Number })
            .IsUnique()
            .HasFilter("is_deleted = false AND number > 0");

        // Für die Liste: sortiert nach Name und Kundennummer.
        builder.HasIndex(customer => new { customer.TenantId, customer.Name, customer.Number });

        // «Welche Kunden hat diese Adresse?» (Maske «Adresse», Auswahl anderer Masken).
        builder.HasIndex(customer => new { customer.TenantId, customer.AddressId });

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(customer => new { customer.TenantId, customer.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
