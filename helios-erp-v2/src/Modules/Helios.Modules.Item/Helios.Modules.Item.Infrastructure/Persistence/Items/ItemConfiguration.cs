using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Item.Infrastructure.Persistence.Items;

internal sealed class ItemConfiguration : IEntityTypeConfiguration<ItemDefinition>
{
    public void Configure(EntityTypeBuilder<ItemDefinition> builder)
    {
        builder.ToTable("items");

        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).IsGuidId();
        builder.Property(item => item.Version).IsRowVersionToken();

        builder.Property(item => item.Name).HasMaxLength(ItemDefinition.NameMaxLength).IsRequired();
        builder.Property(item => item.Description).HasMaxLength(ItemDefinition.DescriptionMaxLength).IsRequired();

        // Bezeichnung und Beschreibung je Sprache (Entscheid C-025). Die Spalten «name» und
        // «description» bleiben die deutschen Texte, damit keine Daten wandern; die übrigen
        // Sprachen stehen daneben und sind leer, wo der deutsche Text gilt.
        builder.Property(item => item.NameFr).HasMaxLength(ItemDefinition.NameMaxLength).IsRequired();
        builder.Property(item => item.NameIt).HasMaxLength(ItemDefinition.NameMaxLength).IsRequired();
        builder.Property(item => item.NameEn).HasMaxLength(ItemDefinition.NameMaxLength).IsRequired();
        builder.Property(item => item.DescriptionFr).HasMaxLength(ItemDefinition.DescriptionMaxLength).IsRequired();
        builder.Property(item => item.DescriptionIt).HasMaxLength(ItemDefinition.DescriptionMaxLength).IsRequired();
        builder.Property(item => item.DescriptionEn).HasMaxLength(ItemDefinition.DescriptionMaxLength).IsRequired();
        builder.Property(item => item.Number).HasMaxLength(ItemDefinition.NumberMaxLength).IsRequired();
        builder.Property(item => item.Number1).HasMaxLength(ItemDefinition.NumberMaxLength).IsRequired();
        builder.Property(item => item.Number2).HasMaxLength(ItemDefinition.NumberMaxLength).IsRequired();
        builder.Property(item => item.Number3).HasMaxLength(ItemDefinition.NumberMaxLength).IsRequired();
        builder.Property(item => item.Number4).HasMaxLength(ItemDefinition.NumberMaxLength).IsRequired();
        builder.Property(item => item.Manufacturer).HasMaxLength(ItemDefinition.ManufacturerMaxLength).IsRequired();

        builder.Property(item => item.GroupId).HasConversion(new GuidIdConverter<ItemGroupId>());
        builder.Property(item => item.CategoryId).HasConversion(new GuidIdConverter<ItemCategoryId>());
        builder.Property(item => item.UnitNumber).IsRequired();

        builder.Property(item => item.PurchasePrice).HasPrecision(10, 2).IsRequired();
        builder.Property(item => item.ValuePrice).HasPrecision(10, 2).IsRequired();
        builder.Property(item => item.Volume).HasPrecision(10, 2).IsRequired();
        builder.Property(item => item.MinQuantity).HasPrecision(10, 2).IsRequired();
        builder.Property(item => item.QuantityOnPallet).HasPrecision(10, 2).IsRequired();

        // Verweise auf andere Module: nur die Id, ohne Fremdschlüssel.
        builder.Property(item => item.LedgerAccountDomesticId);
        builder.Property(item => item.LedgerAccountExportId);
        builder.Property(item => item.VatCodeDomesticId);
        builder.Property(item => item.VatCodeExportId);
        builder.Property(item => item.EmployeeFunctionId);
        builder.Property(item => item.VehicleFunctionId);
        builder.Property(item => item.DepartmentId);

        builder.Property(item => item.IsDiscountAllowed).IsRequired();
        builder.Property(item => item.IsFlatPrice).IsRequired();
        builder.Property(item => item.IsOverwritable).IsRequired();
        builder.Property(item => item.HasSerialNumbers).IsRequired();
        builder.Property(item => item.IsWarehouseBox).IsRequired();
        builder.Property(item => item.PrintOnEmptyMaterialSlip).IsRequired();
        builder.Property(item => item.IsActive).IsRequired();

        builder.Property(item => item.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(item => item.ModifiedBy).HasMaxLength(100);
        builder.Property(item => item.DeletedBy).HasMaxLength(100);

        builder.Ignore(item => item.DomainEvents);

        // Gruppe und Kategorie gehören zum selben Modul. Sie werden nur als gelöscht markiert,
        // nie entfernt; der Fremdschlüssel schützt vor einem Verweis ins Leere.
        builder.HasOne<ItemGroup>()
            .WithMany()
            .HasForeignKey(item => item.GroupId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ItemCategory>()
            .WithMany()
            .HasForeignKey(item => item.CategoryId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Schlüssel des Altsystems: je Mandant eindeutig, nur für migrierte Zeilen gesetzt.
        builder.HasIndex(item => new { item.TenantId, item.LegacyId })
            .IsUnique()
            .HasFilter("legacy_id IS NOT NULL");

        // Liste und Auswahl lesen in der Reihenfolge der Artikelnummer. Die Nummer ist nicht
        // eindeutig: Hilfsartikel tragen im Altsystem dieselbe Nummer wie ihr Hauptartikel.
        builder.HasIndex(item => new { item.TenantId, item.Number });
    }
}
