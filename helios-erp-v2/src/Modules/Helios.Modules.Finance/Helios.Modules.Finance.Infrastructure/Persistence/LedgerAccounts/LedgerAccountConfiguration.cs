using Helios.Modules.Finance.Domain.LedgerAccounts;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Finance.Infrastructure.Persistence.LedgerAccounts;

internal sealed class LedgerAccountConfiguration : IEntityTypeConfiguration<LedgerAccount>
{
    public void Configure(EntityTypeBuilder<LedgerAccount> builder)
    {
        builder.ToTable("ledger_accounts");

        builder.HasKey(account => account.Id);
        builder.Property(account => account.Id).IsGuidId();
        builder.Property(account => account.Version).IsRowVersionToken();

        builder.Property(account => account.AccountNumber).HasMaxLength(LedgerAccount.AccountNumberMaxLength).IsRequired();
        builder.Property(account => account.Description).HasMaxLength(LedgerAccount.DescriptionMaxLength).IsRequired();
        builder.Property(account => account.TypeNumber).IsRequired();

        // Id eines Bereichs der Systemverwaltung; bewusst ohne Fremdschlüssel (anderes Modul, anderes Schema).
        builder.Property(account => account.DepartmentId);

        builder.Property(account => account.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(account => account.ModifiedBy).HasMaxLength(100);
        builder.Property(account => account.DeletedBy).HasMaxLength(100);

        builder.Ignore(account => account.DomainEvents);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(account => new { account.TenantId, account.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Eine Kontonummer kommt unter den aktiven Konten eines Bereichs und Typs nur einmal vor.
        // Leere Kontonummern gibt es nur bei migrierten Altdaten; sie sind ausgenommen. Weil NULL
        // in einem eindeutigen Index nie als gleich gilt, sichert ein zweiter Index die Konten
        // ohne Bereich. Der erste Index dient zugleich den Auswahllisten, die nach Bereich filtern.
        builder.HasIndex(account => new { account.TenantId, account.DepartmentId, account.TypeNumber, account.AccountNumber })
            .IsUnique()
            .HasFilter("is_deleted = false AND account_number <> '' AND department_id IS NOT NULL");

        builder.HasIndex(account => new { account.TenantId, account.TypeNumber, account.AccountNumber })
            .IsUnique()
            .HasFilter("is_deleted = false AND account_number <> '' AND department_id IS NULL");
    }
}
