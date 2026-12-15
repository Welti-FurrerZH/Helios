using Helios.Modules.Warehouse.Domain.Wms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Tabelle warehouse.wms_price_models (Entwurf «WMS-Kern» 3.10): Wurzel je Lagerkunde mit Stufen, Stufengruppen, Preisen.
internal sealed class WmsPriceModelConfiguration : IEntityTypeConfiguration<WmsPriceModel>
{
    public const string TableName = "wms_price_models";

    public void Configure(EntityTypeBuilder<WmsPriceModel> builder)
    {
        builder.ConfigureWmsRow<WmsPriceModel, WmsPriceModelId>(TableName);

        builder.Property(model => model.ClientId).IsWmsReference();
        builder.Property(model => model.Description).IsWmsText(WmsValues.GroupNameMaxLength);
        builder.Property(model => model.Revision).IsRequired();

        builder.HasMany(model => model.Steps)
            .WithOne()
            .HasForeignKey(step => step.ModelId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(model => model.Steps).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(model => model.StepGroups)
            .WithOne()
            .HasForeignKey(group => group.ModelId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(model => model.StepGroups).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(model => model.Prices)
            .WithOne()
            .HasForeignKey(price => price.ModelId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(model => model.Prices).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Höchstens ein Preismodell je Lagerkunde unter nicht gelöschten (W5, Nachprüfung WS); ein zweites gleichzeitiges
        // Anlegen endet als Konflikt (409).
        builder.HasIndex(model => new { model.TenantId, model.ClientId }).IsUnique().HasFilter(WmsModelBuilding.NotDeletedFilter);

        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_price_steps (3.10).
internal sealed class WmsPriceStepConfiguration : IEntityTypeConfiguration<WmsPriceStep>
{
    public const string TableName = "wms_price_steps";

    public void Configure(EntityTypeBuilder<WmsPriceStep> builder)
    {
        builder.ConfigureWmsRow<WmsPriceStep, WmsPriceStepId>(TableName);

        builder.Property(step => step.ModelId).IsWmsReference();
        builder.Property(step => step.LineTypeNumber).IsRequired();
        builder.Property(step => step.Description).IsWmsText(WmsValues.GroupNameMaxLength);
        builder.Property(step => step.SortOrder).IsRequired();

        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_price_step_groups (3.10).
internal sealed class WmsPriceStepGroupConfiguration : IEntityTypeConfiguration<WmsPriceStepGroup>
{
    public const string TableName = "wms_price_step_groups";

    public void Configure(EntityTypeBuilder<WmsPriceStepGroup> builder)
    {
        builder.ConfigureWmsGuidRow(TableName);

        builder.Property(group => group.ModelId).IsWmsReference();
        builder.Property(group => group.LineTypeNumber).IsRequired();
        builder.Property(group => group.StepId).IsWmsReference();
        builder.Property(group => group.ParentStepId).IsOptionalWmsReference();
        builder.Property(group => group.Description).IsWmsText(WmsValues.GroupNameMaxLength);

        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_prices (3.10): ein Preis je Kategorie, Distanz und Stufe unter nicht gelöschten.
internal sealed class WmsPriceConfiguration : IEntityTypeConfiguration<WmsPrice>
{
    public const string TableName = "wms_prices";

    public void Configure(EntityTypeBuilder<WmsPrice> builder)
    {
        builder.ConfigureWmsGuidRow(TableName);

        builder.Property(price => price.ModelId).IsWmsReference();
        builder.Property(price => price.CategoryId).IsWmsReference();
        builder.Property(price => price.DistanceId).IsWmsReference();
        builder.Property(price => price.StepId).IsWmsReference();
        builder.Property(price => price.Price).IsWmsMoney();

        builder.HasIndex(price => new { price.ModelId, price.CategoryId, price.DistanceId, price.StepId })
            .IsUnique()
            .HasFilter(WmsModelBuilding.NotDeletedFilter);

        builder.HasLegacyIndex();
    }
}

// Tabelle warehouse.wms_price_distances (3.10): Distanzen je Lagerkunde.
internal sealed class WmsPriceDistanceConfiguration : IEntityTypeConfiguration<WmsPriceDistance>
{
    public const string TableName = "wms_price_distances";

    public void Configure(EntityTypeBuilder<WmsPriceDistance> builder)
    {
        builder.ConfigureWmsRow<WmsPriceDistance, WmsPriceDistanceId>(TableName);

        builder.Property(distance => distance.ClientId).IsWmsReference();
        builder.Property(distance => distance.Description).IsWmsText(WmsValues.GroupNameMaxLength);
        builder.Property(distance => distance.KmFrom).IsWmsMeasure();
        builder.Property(distance => distance.KmTo).IsWmsMeasure();
        builder.Property(distance => distance.ShowInPortal).IsRequired();

        builder.HasIndex(distance => new { distance.TenantId, distance.ClientId });
        builder.HasLegacyIndex();
    }
}
