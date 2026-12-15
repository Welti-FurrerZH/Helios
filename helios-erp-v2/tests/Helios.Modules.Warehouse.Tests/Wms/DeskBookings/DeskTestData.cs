using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>Kundenartikel der Tests der Handbuchung.</summary>
internal static class DeskItems
{
    public static WmsItemSummary Summary(Guid itemId, Guid clientId, string number, string name, bool hasSerialNumbers, bool isActive = true, bool isDeleted = false) =>
        new(itemId, clientId, number, name, hasSerialNumbers, IsActive: isActive, IsDeleted: isDeleted);
}

/// <summary>Etappen und Zeilen der Tests der Handbuchung.</summary>
internal static class DeskTasks
{
    public static WmsTaskView View(
        Guid taskId,
        Guid orderId,
        Guid clientId,
        int orderNumber,
        int taskNumber,
        Guid? customerId = null,
        Guid? lockedBy = null,
        string? lockedByName = null,
        bool isDeleted = false,
        long? dossierNumber = null) =>
        new(
            taskId,
            orderId,
            orderNumber,
            taskNumber,
            "Etappe",
            new DateOnly(2026, 12, 15),
            true,
            1,
            "Ausstellung",
            string.Empty,
            string.Empty,
            customerId,
            null,
            dossierNumber,
            string.Empty,
            isDeleted,
            clientId,
            "Museum Muster",
            null,
            lockedBy,
            lockedByName,
            lockedBy is null ? null : WmsDirection.Issue);

    public static WmsTaskLineView Line(
        Guid taskId,
        Guid itemId,
        decimal quantity,
        WmsDirection direction,
        decimal delivered = 0m,
        WmsProcessingState state = WmsProcessingState.Open,
        string itemNumber = "A-100",
        bool hasSerialNumbers = true) =>
        new(
            Guid.NewGuid(),
            taskId,
            itemId,
            itemNumber,
            "Vitrine",
            hasSerialNumbers,
            false,
            direction == WmsDirection.Issue ? WmsLineTypes.Issue : WmsLineTypes.Receipt,
            quantity,
            delivered,
            0m,
            string.Empty,
            state,
            false,
            []);
}
