using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Tabelle warehouse.wms_items (Entwurf «WMS-Kern» 3.4): Kundenartikel. Die Nummer ist je Lagerkunde nicht eindeutig
// (übernommene Doppel bleiben; Prüfung WR-11 im Befehl).
internal sealed class WmsItemConfiguration : IEntityTypeConfiguration<WmsItem>
{
    public const string TableName = "wms_items";

    public void Configure(EntityTypeBuilder<WmsItem> builder)
    {
        builder.ConfigureWmsRow<WmsItem, WmsItemId>(TableName);

        builder.Property(item => item.ClientId).IsWmsReference();
        builder.Property(item => item.Number).IsWmsText(WmsValues.ItemNumberMaxLength);
        builder.Property(item => item.Number1).IsWmsText(WmsValues.ItemNumberMaxLength);
        builder.Property(item => item.Number2).IsWmsText(WmsValues.ItemNumberMaxLength);
        builder.Property(item => item.Number3).IsWmsText(WmsValues.ItemNumberMaxLength);
        builder.Property(item => item.Number4).IsWmsText(WmsValues.ItemNumberMaxLength);
        builder.Property(item => item.Name).IsWmsText(WmsValues.ItemNameMaxLength);
        builder.Property(item => item.Description).IsLongText();
        builder.Property(item => item.TranslationsJson).HasColumnName("translations").IsJson();
        builder.Property(item => item.GroupId).IsOptionalWmsReference();
        builder.Property(item => item.CategoryId).IsOptionalWmsReference();
        builder.Property(item => item.ManufacturerId).IsOptionalWmsReference();
        builder.Property(item => item.UnitNumber).IsRequired();
        builder.Property(item => item.Price).IsWmsMoney();
        builder.Property(item => item.Volume).IsWmsMeasure();
        builder.Property(item => item.Weight).HasPrecision(WmsValues.WeightPrecision, WmsValues.WeightScale).IsRequired();
        builder.Property(item => item.Length).IsWmsMeasure();
        builder.Property(item => item.Width).IsWmsMeasure();
        builder.Property(item => item.Height).IsWmsMeasure();
        builder.Property(item => item.MinQuantity).IsWmsQuantity();
        builder.Property(item => item.MaxQuantity).IsWmsQuantity();
        builder.Property(item => item.QuantityInBox).IsWmsQuantity();
        builder.Property(item => item.QuantityOnPallet).IsWmsQuantity();
        builder.Property(item => item.Color).IsWmsText(WmsValues.ShortTextMaxLength);
        builder.Property(item => item.Material).IsWmsText(WmsValues.ShortTextMaxLength);
        builder.Property(item => item.Owner).IsWmsText(WmsValues.ShortTextMaxLength);

        // Suche nach Nummer je Lagerkunde (WR-11; FindByNumber, Prüfung der Eindeutigkeit).
        builder.HasIndex(item => new { item.TenantId, item.ClientId, item.Number });

        // Artikel einer Gruppe bzw. Kategorie (Löschsperre WR-15, Listen).
        builder.HasIndex(item => new { item.TenantId, item.ClientId, item.GroupId });
        builder.HasIndex(item => new { item.TenantId, item.ClientId, item.CategoryId });

        // Artikel eines Herstellers (Löschsperre und Liste, WS).
        builder.HasIndex(item => new { item.TenantId, item.ClientId, item.ManufacturerId });

        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_item_groups (3.4).
internal sealed class WmsItemGroupConfiguration : IEntityTypeConfiguration<WmsItemGroup>
{
    public const string TableName = "wms_item_groups";

    public void Configure(EntityTypeBuilder<WmsItemGroup> builder)
    {
        builder.ConfigureWmsRow<WmsItemGroup, WmsItemGroupId>(TableName);

        builder.Property(group => group.ClientId).IsWmsReference();
        builder.Property(group => group.Number).IsWmsText(WmsValues.GroupNumberMaxLength);
        builder.Property(group => group.Name).IsWmsText(WmsValues.GroupNameMaxLength);
        builder.Property(group => group.TranslationsJson).HasColumnName("translations").IsJson();
        builder.Property(group => group.TypeNumber).IsRequired();
        builder.Property(group => group.IsAccessories).IsRequired();
        builder.Property(group => group.IsOrderable).IsRequired();
        builder.Property(group => group.SortOrder).IsRequired();

        builder.HasIndex(group => new { group.TenantId, group.ClientId });
        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_item_categories (3.4).
internal sealed class WmsItemCategoryConfiguration : IEntityTypeConfiguration<WmsItemCategory>
{
    public const string TableName = "wms_item_categories";

    public void Configure(EntityTypeBuilder<WmsItemCategory> builder)
    {
        builder.ConfigureWmsRow<WmsItemCategory, WmsItemCategoryId>(TableName);

        builder.Property(category => category.ClientId).IsWmsReference();
        builder.Property(category => category.Number).IsWmsText(WmsValues.GroupNumberMaxLength);
        builder.Property(category => category.Name).IsWmsText(WmsValues.GroupNameMaxLength);
        builder.Property(category => category.TranslationsJson).HasColumnName("translations").IsJson();

        builder.HasIndex(category => new { category.TenantId, category.ClientId });
        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_manufacturers (3.4).
internal sealed class WmsManufacturerConfiguration : IEntityTypeConfiguration<WmsManufacturer>
{
    public const string TableName = "wms_manufacturers";

    public void Configure(EntityTypeBuilder<WmsManufacturer> builder)
    {
        builder.ConfigureWmsRow<WmsManufacturer, WmsManufacturerId>(TableName);

        builder.Property(manufacturer => manufacturer.ClientId).IsWmsReference();
        builder.Property(manufacturer => manufacturer.Company).IsWmsText(WmsValues.NameMaxLength);
        builder.Property(manufacturer => manufacturer.Name).IsWmsText(WmsValues.NameMaxLength);
        builder.Property(manufacturer => manufacturer.Street1).IsWmsText(WmsValues.AddressLineMaxLength);
        builder.Property(manufacturer => manufacturer.Street2).IsWmsText(WmsValues.AddressLineMaxLength);
        builder.Property(manufacturer => manufacturer.City).IsWmsText(WmsValues.AddressLineMaxLength);
        builder.Property(manufacturer => manufacturer.PostalCode).IsWmsText(WmsValues.PostalCodeMaxLength);
        builder.Property(manufacturer => manufacturer.Phone).IsWmsText(WmsValues.AddressLineMaxLength);
        builder.Property(manufacturer => manufacturer.Fax).IsWmsText(WmsValues.AddressLineMaxLength);
        builder.Property(manufacturer => manufacturer.Email).IsWmsText(WmsValues.EmailMaxLength);
        builder.Property(manufacturer => manufacturer.Website).IsWmsText(WmsValues.AddressLineMaxLength);

        builder.HasIndex(manufacturer => new { manufacturer.TenantId, manufacturer.ClientId });
        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_item_pictures (3.5): Kopfzeilen der Bilder; Inhalt in wms_files.
internal sealed class WmsItemPictureConfiguration : IEntityTypeConfiguration<WmsItemPicture>
{
    public const string TableName = "wms_item_pictures";

    public void Configure(EntityTypeBuilder<WmsItemPicture> builder)
    {
        builder.ConfigureWmsRow<WmsItemPicture, WmsItemPictureId>(TableName);

        builder.Property(picture => picture.ItemId).IsWmsReference();
        builder.Property(picture => picture.FileId).IsWmsReference();
        builder.Property(picture => picture.FileName).IsWmsText(WmsValues.NameMaxLength);
        builder.Property(picture => picture.ContentType).IsWmsText(WmsValues.ContentTypeMaxLength);
        builder.Property(picture => picture.Description).IsLongText();
        builder.Property(picture => picture.PictureType).IsRequired();
        builder.Property(picture => picture.SortOrder).IsRequired();

        builder.HasIndex(picture => new { picture.TenantId, picture.ItemId });
        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_files (3.5): Inhalte (bytea), getrennt von den Kopfzeilen; nur anhängen.
internal sealed class WmsFileConfiguration : IEntityTypeConfiguration<WmsFile>
{
    public const string TableName = "wms_files";

    public void Configure(EntityTypeBuilder<WmsFile> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(file => file.Id);
        builder.Property(file => file.Id).IsGuidId();
        builder.Property(file => file.Content).IsRequired();
        builder.Property(file => file.ContentType).IsWmsText(WmsValues.ContentTypeMaxLength);
        builder.Property(file => file.SizeBytes).IsRequired();
        builder.Property(file => file.Sha256).HasMaxLength(WmsValues.Sha256Length).IsFixedLength().IsRequired();
        builder.ConfigureAppendAudit();
        builder.Ignore(file => file.DomainEvents);
    }
}
