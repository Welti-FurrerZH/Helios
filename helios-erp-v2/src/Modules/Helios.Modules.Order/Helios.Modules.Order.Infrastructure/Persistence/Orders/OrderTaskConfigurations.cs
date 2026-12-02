using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Order.Infrastructure.Persistence.Orders;

/// <summary>Etappe, Tabelle <c>orders.order_tasks</c> (Entwurf Auftrag 3.3, 3.8).</summary>
internal sealed class OrderTaskConfiguration : IEntityTypeConfiguration<OrderTask>
{
    public const string TableName = "order_tasks";

    public void Configure(EntityTypeBuilder<OrderTask> builder)
    {
        builder.ConfigureRow<OrderTask, OrderTaskId>(TableName);

        builder.Property(task => task.OrderId).HasConversion(new GuidIdConverter<OrderEntryId>()).IsRequired();
        builder.Property(task => task.Number).IsRequired();
        builder.Property(task => task.Status).IsRequired();
        builder.Property(task => task.Name).IsText(OrderTask.NameMaxLength);
        builder.Property(task => task.IsOption).IsRequired();
        builder.Property(task => task.DateFrom).IsRequired();
        builder.Property(task => task.DateTo);
        builder.Property(task => task.DateTimeText).IsText(OrderTask.DateTimeTextMaxLength);
        builder.Property(task => task.DepotTimeFrom);
        builder.Property(task => task.DepotTimeTo);
        builder.Property(task => task.CustomerTimeFrom);
        builder.Property(task => task.CustomerTimeTo);
        builder.Property(task => task.BreakHours).HasPrecision(OrderTask.BreakPrecision, OrderTask.BreakScale).IsRequired();
        builder.Property(task => task.InsuranceNumber).IsRequired();
        builder.Property(task => task.ShowInScheduling).IsRequired();
        builder.Property(task => task.SchedulingDepartmentId);
        builder.Property(task => task.IsLocked).IsRequired();
        builder.Property(task => task.IsTemporarilyScheduled).IsRequired();
        builder.Property(task => task.IsReturn).IsRequired();
        builder.Property(task => task.TransferStatus).IsRequired();
        builder.Property(task => task.LocationId);
        builder.Property(task => task.DispoLocationId);
        builder.Property(task => task.IsOpportunitySlip).IsRequired();
        builder.Property(task => task.PlannedDate);
        builder.Property(task => task.Description).IsText(OrderValues.RichTextMaxLength);
        builder.Property(task => task.Freight).IsText(OrderValues.RichTextMaxLength);
        builder.Property(task => task.Volume).IsText(OrderTask.TextMaxLength);
        builder.Property(task => task.DispoRemarks).IsText(OrderTask.TextMaxLength);
        builder.Property(task => task.HeavyItems).IsText(OrderTask.TextMaxLength);
        builder.Property(task => task.AuxiliaryMaterial).IsText(OrderTask.TextMaxLength);
        builder.Property(task => task.Assembly).IsText(OrderTask.TextMaxLength);
        builder.Property(task => task.Packing).IsText(OrderTask.TextMaxLength);
        builder.Property(task => task.Instructions).IsText(OrderTask.TextMaxLength);
        builder.Property(task => task.SourceTaskId).HasConversion(new GuidIdConverter<OrderTaskId>());
        builder.Property(task => task.LegacyId);

        builder.Ignore(task => task.IsEditable);
        builder.Ignore(task => task.IsDeletable);

        builder.HasOne<OrderEntry>()
            .WithMany()
            .HasForeignKey(task => task.OrderId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrderTask>()
            .WithMany()
            .HasForeignKey(task => task.SourceTaskId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Entwurf 3.8: Nummer je Auftrag eindeutig unter nicht gelöschten Etappen.
        builder.HasIndex(task => new { task.OrderId, task.Number })
            .IsUnique()
            .HasFilter(OrderModelBuilding.NotDeletedFilter);

        builder.HasIndex(task => new { task.TenantId, task.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);

        // Für die Disposition.
        builder.HasIndex(task => new { task.TenantId, task.DateFrom });
        builder.HasIndex(task => new { task.SchedulingDepartmentId, task.DateFrom });

        // Schnittstelle zum Tablet (Entwurf XOR 6.2): nur die wenigen markierten Etappen (Übertragungsstatus 1).
        builder.HasIndex(task => new { task.TenantId, task.DateFrom }, Tablet.OrderTabletRegistration.MarkedIndexName)
            .HasFilter(Tablet.OrderTabletRegistration.MarkedIndexFilter);
    }
}

/// <summary>Position, Tabelle <c>orders.order_positions</c> (Entwurf Auftrag 3.4, 3.8).</summary>
internal sealed class OrderPositionConfiguration : IEntityTypeConfiguration<OrderPosition>
{
    public const string TableName = "order_positions";

    public void Configure(EntityTypeBuilder<OrderPosition> builder)
    {
        builder.ConfigureRow<OrderPosition, OrderPositionId>(TableName);

        builder.Property(position => position.OrderId).HasConversion(new GuidIdConverter<OrderEntryId>()).IsRequired();
        builder.Property(position => position.TaskId).HasConversion(new GuidIdConverter<OrderTaskId>()).IsRequired();
        builder.Property(position => position.Sequence).IsRequired();
        builder.Property(position => position.ItemId).IsRequired();
        builder.Property(position => position.ItemNumber).IsText(OrderPosition.ItemNumberMaxLength);
        builder.Property(position => position.ItemName).IsText(OrderPosition.ItemNameMaxLength);
        builder.Property(position => position.UnitNumber).IsRequired();
        builder.Property(position => position.GroupTypeNumber).IsRequired();
        builder.Property(position => position.IsWarehouseRent).IsRequired();
        builder.Property(position => position.IsDiscountAllowed).IsRequired();
        builder.Property(position => position.IsFlatPrice).IsRequired();
        builder.Property(position => position.VatCodeId);
        builder.Property(position => position.Quantity).IsQuantity();
        builder.Property(position => position.Factor).IsQuantity();
        builder.Property(position => position.GrossFactor).IsQuantity();
        builder.Property(position => position.DeliveredQuantity).IsQuantity();
        builder.Property(position => position.UnitPrice).IsMoney();
        builder.Property(position => position.UnitPriceForeign).IsMoney();
        builder.Property(position => position.DiscountPercent).IsQuantity();
        builder.Property(position => position.NetAmount).IsMoney();
        builder.Property(position => position.Discount1Amount).IsMoney();
        builder.Property(position => position.Discount2Amount).IsMoney();
        builder.Property(position => position.Discount3Amount).IsMoney();
        builder.Property(position => position.Discount4Amount).IsMoney();
        builder.Property(position => position.TotalAmount).IsMoney();
        builder.Property(position => position.NetAmountForeign).IsMoney();
        builder.Property(position => position.Discount1AmountForeign).IsMoney();
        builder.Property(position => position.Discount2AmountForeign).IsMoney();
        builder.Property(position => position.Discount3AmountForeign).IsMoney();
        builder.Property(position => position.Discount4AmountForeign).IsMoney();
        builder.Property(position => position.TotalAmountForeign).IsMoney();
        builder.Property(position => position.Status).IsRequired();
        builder.Property(position => position.InvoiceId);
        builder.Property(position => position.OrderTypeNumber).IsRequired();
        builder.Property(position => position.Room).IsText(OrderPosition.RoomMaxLength);
        builder.Property(position => position.SourcePositionId).HasConversion(new GuidIdConverter<OrderPositionId>());
        builder.Property(position => position.LegacyId);

        builder.Ignore(position => position.Kind);
        builder.Ignore(position => position.HomeAmounts);
        builder.Ignore(position => position.ForeignAmounts);

        builder.HasOne<OrderEntry>()
            .WithMany()
            .HasForeignKey(position => position.OrderId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrderTask>()
            .WithMany()
            .HasForeignKey(position => position.TaskId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrderPosition>()
            .WithMany()
            .HasForeignKey(position => position.SourcePositionId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(position => new { position.TenantId, position.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);

        builder.HasIndex(position => position.TaskId);
        builder.HasIndex(position => position.OrderId);
        builder.HasIndex(position => position.InvoiceId);
        builder.HasIndex(position => new { position.TenantId, position.TaskId }, Warehouse.OrderWarehouseRegistration.ReadyForWarehouseIndexName).HasFilter(Warehouse.OrderWarehouseRegistration.ReadyForWarehouseIndexFilter);
        builder.HasIndex(position => position.OrderId, CustomerStorage.OrderCustomerStorageRegistration.WarehouseRentIndexName).HasFilter(CustomerStorage.OrderCustomerStorageRegistration.WarehouseRentIndexFilter);
    }
}

/// <summary>Adresse einer Etappe, Tabelle <c>orders.order_task_addresses</c> (Entwurf Auftrag 3.5).</summary>
internal sealed class OrderTaskAddressConfiguration : IEntityTypeConfiguration<OrderTaskAddress>
{
    public const string TableName = "order_task_addresses";

    public void Configure(EntityTypeBuilder<OrderTaskAddress> builder)
    {
        builder.ConfigureRow<OrderTaskAddress, OrderTaskAddressId>(TableName);

        builder.Property(address => address.TaskId).HasConversion(new GuidIdConverter<OrderTaskId>()).IsRequired();
        builder.Property(address => address.SortOrder).IsRequired();
        builder.Property(address => address.Kind).IsRequired();
        builder.Property(address => address.Company).IsText(OrderTaskAddress.TextMaxLength);
        builder.Property(address => address.Name).IsText(OrderTaskAddress.TextMaxLength);
        builder.Property(address => address.FirstName).IsText(OrderTaskAddress.TextMaxLength);
        builder.Property(address => address.Street).IsText(OrderTaskAddress.TextMaxLength);
        builder.Property(address => address.AddressLine2).IsText(OrderTaskAddress.TextMaxLength);
        builder.Property(address => address.Zip).IsText(OrderTaskAddress.TextMaxLength);
        builder.Property(address => address.City).IsText(OrderTaskAddress.TextMaxLength);
        builder.Property(address => address.CountryId);
        builder.Property(address => address.Phone1).IsText(OrderTaskAddress.PhoneMaxLength);
        builder.Property(address => address.Phone2).IsText(OrderTaskAddress.PhoneMaxLength);
        builder.Property(address => address.Mobile).IsText(OrderTaskAddress.PhoneMaxLength);
        builder.Property(address => address.Floor).IsText(OrderTaskAddress.TextMaxLength);
        builder.Property(address => address.Distance).IsText(OrderTaskAddress.TextMaxLength);
        builder.Property(address => address.Elevator).IsText(OrderTaskAddress.TextMaxLength);
        builder.Property(address => address.Remarks).IsText(OrderTaskAddress.RemarksMaxLength);
        builder.Property(address => address.PrintOnMaterialSlip).IsRequired();
        builder.Property(address => address.SourceAddressId).HasConversion(new GuidIdConverter<OrderTaskAddressId>());
        builder.Property(address => address.LegacyId);

        builder.HasOne<OrderTask>()
            .WithMany()
            .HasForeignKey(address => address.TaskId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrderTaskAddress>()
            .WithMany()
            .HasForeignKey(address => address.SourceAddressId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(address => new { address.TenantId, address.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);

        builder.HasIndex(address => new { address.TaskId, address.SortOrder });
    }
}

/// <summary>Bedarf einer Etappe, Tabelle <c>orders.order_task_requirements</c> (Entwurf Auftrag 3.5).</summary>
internal sealed class OrderTaskRequirementConfiguration : IEntityTypeConfiguration<OrderTaskRequirement>
{
    public const string TableName = "order_task_requirements";

    public void Configure(EntityTypeBuilder<OrderTaskRequirement> builder)
    {
        builder.ConfigureRow<OrderTaskRequirement, OrderTaskRequirementId>(TableName);

        builder.Property(requirement => requirement.TaskId).HasConversion(new GuidIdConverter<OrderTaskId>()).IsRequired();
        builder.Property(requirement => requirement.FunctionId);
        builder.Property(requirement => requirement.LicenseTypeNumber).IsRequired();
        builder.Property(requirement => requirement.Quantity).IsQuantity();
        builder.Property(requirement => requirement.SourceRequirementId).HasConversion(new GuidIdConverter<OrderTaskRequirementId>());
        builder.Property(requirement => requirement.LegacyId);

        builder.HasOne<OrderTask>()
            .WithMany()
            .HasForeignKey(requirement => requirement.TaskId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrderTaskRequirement>()
            .WithMany()
            .HasForeignKey(requirement => requirement.SourceRequirementId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(requirement => new { requirement.TenantId, requirement.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);

        builder.HasIndex(requirement => requirement.TaskId);
    }
}

/// <summary>Zuteilung einer Ressource, Tabelle <c>orders.order_task_assignments</c> (Entwurf Auftrag 3.5, 3.8).</summary>
internal sealed class OrderTaskAssignmentConfiguration : IEntityTypeConfiguration<OrderTaskAssignment>
{
    public const string TableName = "order_task_assignments";

    public void Configure(EntityTypeBuilder<OrderTaskAssignment> builder)
    {
        builder.ConfigureRow<OrderTaskAssignment, OrderTaskAssignmentId>(TableName);

        builder.Property(assignment => assignment.TaskId).HasConversion(new GuidIdConverter<OrderTaskId>()).IsRequired();
        builder.Property(assignment => assignment.ResourceKind).IsRequired();
        builder.Property(assignment => assignment.ResourceId).IsRequired();
        builder.Property(assignment => assignment.FunctionId);
        builder.Property(assignment => assignment.DateFrom).IsRequired();
        builder.Property(assignment => assignment.DateTo).IsRequired();
        builder.Property(assignment => assignment.DepotTimeFrom);
        builder.Property(assignment => assignment.DepotTimeTo);
        builder.Property(assignment => assignment.CustomerTimeFrom);
        builder.Property(assignment => assignment.CustomerTimeTo);
        builder.Property(assignment => assignment.IsWish).IsRequired();
        builder.Property(assignment => assignment.IsLeader).IsRequired();
        builder.Property(assignment => assignment.IsBroken).IsRequired();
        builder.Property(assignment => assignment.ScheduleState).IsRequired();
        builder.Property(assignment => assignment.SmsStatus).IsRequired();
        builder.Property(assignment => assignment.SmsRemarks).IsText(OrderTaskAssignment.SmsRemarksMaxLength);
        builder.Property(assignment => assignment.Mobile).IsText(OrderTaskAssignment.MobileMaxLength);
        builder.Property(assignment => assignment.LocationId);
        builder.Property(assignment => assignment.AlternateAssignmentId).HasConversion(new GuidIdConverter<OrderTaskAssignmentId>());
        builder.Property(assignment => assignment.AgencyOrderId);
        builder.Property(assignment => assignment.LegacyId);

        builder.Ignore(assignment => assignment.IsScheduled);
        builder.Ignore(assignment => assignment.IsProtected);

        builder.HasOne<OrderTask>()
            .WithMany()
            .HasForeignKey(assignment => assignment.TaskId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrderTaskAssignment>()
            .WithMany()
            .HasForeignKey(assignment => assignment.AlternateAssignmentId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(assignment => new { assignment.TenantId, assignment.LegacyId })
            .IsUnique()
            .HasFilter(OrderModelBuilding.LegacyIdFilter);

        builder.HasIndex(assignment => assignment.TaskId);

        // Entwurf 3.8: Verfügbarkeit einer Ressource.
        builder.HasIndex(assignment => new { assignment.ResourceKind, assignment.ResourceId, assignment.DateFrom });
        builder.HasIndex(assignment => assignment.AgencyOrderId);
    }
}
