using Helios.Modules.Warehouse.Domain.Rental;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;

/// <summary>Tabelle <c>warehouse.rent_transfers</c> (Entwurf Mietkonto 3.5, 3.6).</summary>
internal sealed class RentTransferConfiguration : IEntityTypeConfiguration<RentTransfer>
{
    public const string TableName = "rent_transfers";

    public void Configure(EntityTypeBuilder<RentTransfer> builder)
    {
        builder.ConfigureRentRow<RentTransfer, RentTransferId>(TableName);

        builder.Property(transfer => transfer.SourceDossierId).IsRequired();
        builder.Property(transfer => transfer.TargetDossierId).IsRequired();
        builder.Property(transfer => transfer.State).IsRequired();
        builder.Property(transfer => transfer.MovedCount).IsRequired();
        builder.Property(transfer => transfer.Message).HasMaxLength(RentalValues.MessageMaxLength).IsRequired();
        builder.Property(transfer => transfer.Revision).IsRequired();

        builder.Ignore(transfer => transfer.NextOpenStep);

        builder.HasMany(transfer => transfer.Steps)
            .WithOne()
            .HasForeignKey(step => step.TransferId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(transfer => transfer.Steps).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(transfer => new { transfer.TenantId, transfer.SourceDossierId });
    }
}

/// <summary>Tabelle <c>warehouse.rent_transfer_steps</c> (Entwurf 3.5): je Transfer und Reihenfolge ein Schritt.</summary>
internal sealed class RentTransferStepConfiguration : IEntityTypeConfiguration<RentTransferStep>
{
    public const string TableName = "rent_transfer_steps";

    public void Configure(EntityTypeBuilder<RentTransferStep> builder)
    {
        builder.ConfigureRentRow<RentTransferStep, RentTransferStepId>(TableName);

        builder.Property(step => step.TransferId).IsRentReference();
        builder.Property(step => step.Sequence).IsRequired();
        builder.Property(step => step.SourceOrderId).IsRequired();
        builder.Property(step => step.NewOrderId).IsRequired();
        builder.Property(step => step.NewOrderNumber);
        builder.Property(step => step.LineIds).IsJsonIdList();
        builder.Property(step => step.PositionIds).IsJsonList();
        builder.Property(step => step.ChecklistId);
        builder.Property(step => step.State).IsRequired();
        builder.Property(step => step.Error).HasMaxLength(RentalValues.MessageMaxLength);
        builder.Property(step => step.MovedCount).IsRequired();

        builder.HasIndex(step => new { step.TransferId, step.Sequence })
            .IsUnique()
            .HasFilter(RentalModelBuilding.NotDeletedFilter);
    }
}
