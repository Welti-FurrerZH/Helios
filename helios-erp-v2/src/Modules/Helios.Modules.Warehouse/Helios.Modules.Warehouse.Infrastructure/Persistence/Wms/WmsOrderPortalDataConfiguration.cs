using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Domain.Wms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;

// Tabelle warehouse.wms_order_portal_data (Teil 4 B-4, B-5; Paket WAP): Portaldaten eines Lagerauftrags, eine Zeile je
// Helios-Auftrag. Suche und Kostenstellen des Portals laufen je Lagerkunde über die Indizes unten.
internal sealed class WmsOrderPortalDataConfiguration : IEntityTypeConfiguration<WmsOrderPortalData>
{
    public const string TableName = "wms_order_portal_data";

    public void Configure(EntityTypeBuilder<WmsOrderPortalData> builder)
    {
        builder.ConfigureWmsGuidRow(TableName);

        builder.Property(data => data.OrderId).IsRequired();
        builder.Property(data => data.TaskId).IsRequired();
        builder.Property(data => data.ClientId).IsWmsReference();
        builder.Property(data => data.OrderNumber).IsRequired();
        builder.Property(data => data.TaskNumber).IsRequired();
        builder.Property(data => data.Title).IsWmsText(WmsValues.NameMaxLength);
        builder.Property(data => data.CustomerReference).IsWmsText(WmsPortalOrderLimits.ShortTextMaxLength);
        builder.Property(data => data.CostCenter).IsWmsText(WmsPortalOrderLimits.ShortTextMaxLength);
        builder.Property(data => data.ContactPerson).IsWmsText(WmsPortalOrderLimits.ShortTextMaxLength);
        builder.Property(data => data.ContactPhone).IsWmsText(WmsPortalOrderLimits.PhoneMaxLength);
        builder.Property(data => data.ContactMobile).IsWmsText(WmsPortalOrderLimits.PhoneMaxLength);
        builder.Property(data => data.ContactEmail).IsWmsText(WmsValues.EmailMaxLength);
        builder.Property(data => data.Description).IsLongText();
        builder.Property(data => data.Remarks).IsLongText();
        builder.Property(data => data.RequestedStatus).IsRequired();
        builder.Property(data => data.Names1).IsWmsText(WmsPortalOrderLimits.NamesMaxLength);
        builder.Property(data => data.Names2).IsWmsText(WmsPortalOrderLimits.NamesMaxLength);
        builder.Property(data => data.AddressesJson).HasColumnName("addresses").IsJson();

        // Eine Zeile je Helios-Auftrag (auch über gelöschte; gleichzeitige Anlage scheitert hier wie an wms_orders.request_id).
        builder.HasIndex(data => new { data.TenantId, data.OrderId }).IsUnique();

        // Liste des Portals je Lagerkunde nach den drei Sortierungen (WR-P39) und Kostenstellen (WR-P43).
        builder.HasIndex(data => new { data.TenantId, data.ClientId, data.Title });
        builder.HasIndex(data => new { data.TenantId, data.ClientId, data.ExecutionDate });
        builder.HasIndex(data => new { data.TenantId, data.ClientId, data.OrderNumber });
        builder.HasIndex(data => new { data.TenantId, data.ClientId, data.CostCenter });
    }
}
