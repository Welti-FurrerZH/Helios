using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Quotation.Infrastructure.Persistence.Contracts;

internal sealed class ContractConfiguration : IEntityTypeConfiguration<Contract>
{
    public void Configure(EntityTypeBuilder<Contract> builder)
    {
        builder.ToTable("contracts", table =>
            table.HasCheckConstraint("ck_contracts_sort_order", "sort_order >= 0"));

        builder.HasKey(contract => contract.Id);
        builder.Property(contract => contract.Id).IsGuidId();
        builder.Property(contract => contract.Version).IsRowVersionToken();

        builder.Property(contract => contract.Name).HasMaxLength(Contract.NameMaxLength).IsRequired();

        builder.Property(contract => contract.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(contract => contract.ModifiedBy).HasMaxLength(100);
        builder.Property(contract => contract.DeletedBy).HasMaxLength(100);

        builder.Ignore(contract => contract.ActiveBlocks);
        builder.Ignore(contract => contract.DomainEvents);

        builder.HasMany(contract => contract.Blocks)
            .WithOne()
            .HasForeignKey(ContractBlockConfiguration.ContractIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Die Textblöcke gehören zum Aggregat und werden immer mitgeladen.
        builder.Navigation(contract => contract.Blocks)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        // Liste der Maske und Auswahllisten: die nicht gelöschten Verträge einer Firma nach Sortierung.
        builder.HasIndex(contract => new { contract.TenantId, contract.SortOrder })
            .HasFilter("is_deleted = false");

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(contract => new { contract.TenantId, contract.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}

internal sealed class ContractBlockConfiguration : IEntityTypeConfiguration<ContractBlock>
{
    /// <summary>Fremdschlüssel auf den Vertrag; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string ContractIdProperty = "ContractId";

    public void Configure(EntityTypeBuilder<ContractBlock> builder)
    {
        builder.ToTable("contract_blocks", table =>
            table.HasCheckConstraint("ck_contract_blocks_sort_order", "sort_order >= 0"));

        builder.HasKey(block => block.Id);
        builder.Property(block => block.Id).IsGuidId();
        builder.Property<ContractId>(ContractIdProperty).HasConversion(new GuidIdConverter<ContractId>());

        // Deutsch und die drei übrigen Systemsprachen stehen je in eigenen Spalten.
        builder.Property(block => block.Title).HasMaxLength(ContractBlock.TitleMaxLength).IsRequired();
        builder.Property(block => block.TitleFr).HasMaxLength(ContractBlock.TitleMaxLength).IsRequired();
        builder.Property(block => block.TitleIt).HasMaxLength(ContractBlock.TitleMaxLength).IsRequired();
        builder.Property(block => block.TitleEn).HasMaxLength(ContractBlock.TitleMaxLength).IsRequired();

        // Formatierter Text (geprüftes HTML-Bruchstück, docs/druck/formatierte-texte.md); die Länge
        // gilt für die gespeicherte Zeichenkette samt den Elementen der Formatierung.
        builder.Property(block => block.Text).HasMaxLength(ContractBlock.TextMaxLength).IsRequired();
        builder.Property(block => block.TextFr).HasMaxLength(ContractBlock.TextMaxLength).IsRequired();
        builder.Property(block => block.TextIt).HasMaxLength(ContractBlock.TextMaxLength).IsRequired();
        builder.Property(block => block.TextEn).HasMaxLength(ContractBlock.TextMaxLength).IsRequired();

        builder.Property(block => block.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(block => block.ModifiedBy).HasMaxLength(100);
        builder.Property(block => block.DeletedBy).HasMaxLength(100);

        builder.Ignore(block => block.DomainEvents);

        // Gelöschte Textblöcke bleiben als Historie in der Tabelle, werden aber nicht geladen.
        builder.HasQueryFilter(block => !block.IsDeleted);

        builder.HasIndex(ContractIdProperty, nameof(ContractBlock.SortOrder));

        // Schlüssel des Altsystems (intContractDetailID): je Vertrag eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(ContractIdProperty, nameof(ContractBlock.LegacyId))
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");
    }
}
