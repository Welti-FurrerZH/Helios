using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms;

// Identitäten des WMS-Kerns (Entwurf «WMS-Kern» 8.3; Muster O/Domain/Orders/OrderIds.cs). Neue Ids sind
// zeitlich sortierbar (UUID Version 7).

/// <summary>Identität eines Lagerkunden (Tabelle <c>wms_clients</c>; Altsystem <c>tblCompanyDepartment.intCompDepID</c> des WMS).</summary>
public readonly record struct WmsClientId(Guid Value) : IGuidStronglyTypedId<WmsClientId>
{
    public static WmsClientId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsClientId New() => new(Guid.CreateVersion7());

    public static WmsClientId From(Guid value) => new(value);

    public static WmsClientId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsClientId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsClientId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Sparte des Lagerkunden (<c>wms_client_branches</c>; Altsystem <c>intCompDepBraID</c>).</summary>
public readonly record struct WmsClientBranchId(Guid Value) : IGuidStronglyTypedId<WmsClientBranchId>
{
    public static WmsClientBranchId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsClientBranchId New() => new(Guid.CreateVersion7());

    public static WmsClientBranchId From(Guid value) => new(value);

    public static WmsClientBranchId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsClientBranchId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsClientBranchId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Kundenartikels (<c>wms_items</c>; Altsystem <c>tblItem.intItemID</c> des WMS).</summary>
public readonly record struct WmsItemId(Guid Value) : IGuidStronglyTypedId<WmsItemId>
{
    public static WmsItemId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsItemId New() => new(Guid.CreateVersion7());

    public static WmsItemId From(Guid value) => new(value);

    public static WmsItemId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsItemId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsItemId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Artikelgruppe je Lagerkunde (<c>wms_item_groups</c>).</summary>
public readonly record struct WmsItemGroupId(Guid Value) : IGuidStronglyTypedId<WmsItemGroupId>
{
    public static WmsItemGroupId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsItemGroupId New() => new(Guid.CreateVersion7());

    public static WmsItemGroupId From(Guid value) => new(value);

    public static WmsItemGroupId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsItemGroupId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsItemGroupId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Artikelkategorie je Lagerkunde (<c>wms_item_categories</c>).</summary>
public readonly record struct WmsItemCategoryId(Guid Value) : IGuidStronglyTypedId<WmsItemCategoryId>
{
    public static WmsItemCategoryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsItemCategoryId New() => new(Guid.CreateVersion7());

    public static WmsItemCategoryId From(Guid value) => new(value);

    public static WmsItemCategoryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsItemCategoryId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsItemCategoryId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Herstellers je Lagerkunde (<c>wms_manufacturers</c>).</summary>
public readonly record struct WmsManufacturerId(Guid Value) : IGuidStronglyTypedId<WmsManufacturerId>
{
    public static WmsManufacturerId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsManufacturerId New() => new(Guid.CreateVersion7());

    public static WmsManufacturerId From(Guid value) => new(value);

    public static WmsManufacturerId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsManufacturerId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsManufacturerId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Bilds eines Kundenartikels (<c>wms_item_pictures</c>).</summary>
public readonly record struct WmsItemPictureId(Guid Value) : IGuidStronglyTypedId<WmsItemPictureId>
{
    public static WmsItemPictureId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsItemPictureId New() => new(Guid.CreateVersion7());

    public static WmsItemPictureId From(Guid value) => new(value);

    public static WmsItemPictureId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsItemPictureId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsItemPictureId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines abgelegten Inhalts (<c>wms_files</c>: Bilder, Lieferscheine).</summary>
public readonly record struct WmsFileId(Guid Value) : IGuidStronglyTypedId<WmsFileId>
{
    public static WmsFileId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsFileId New() => new(Guid.CreateVersion7());

    public static WmsFileId From(Guid value) => new(value);

    public static WmsFileId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsFileId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsFileId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Seriennummer bzw. eines Artikelcodes (<c>serial_numbers</c>; ERP und WMS).</summary>
public readonly record struct SerialNumberId(Guid Value) : IGuidStronglyTypedId<SerialNumberId>
{
    public static SerialNumberId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static SerialNumberId New() => new(Guid.CreateVersion7());

    public static SerialNumberId From(Guid value) => new(value);

    public static SerialNumberId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out SerialNumberId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new SerialNumberId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität des WMS-Teils eines Helios-Auftrags (<c>wms_orders</c>).</summary>
public readonly record struct WmsOrderId(Guid Value) : IGuidStronglyTypedId<WmsOrderId>
{
    public static WmsOrderId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsOrderId New() => new(Guid.CreateVersion7());

    public static WmsOrderId From(Guid value) => new(value);

    public static WmsOrderId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsOrderId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsOrderId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Kundenartikel-Zeile (<c>wms_order_lines</c>; Altsystem <c>tblOrderDetail.intOrderDID</c> des WMS).</summary>
public readonly record struct WmsOrderLineId(Guid Value) : IGuidStronglyTypedId<WmsOrderLineId>
{
    public static WmsOrderLineId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsOrderLineId New() => new(Guid.CreateVersion7());

    public static WmsOrderLineId From(Guid value) => new(value);

    public static WmsOrderLineId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsOrderLineId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsOrderLineId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer offenen bzw. abgeschlossenen Umlagerung (<c>wms_relocations</c>).</summary>
public readonly record struct WmsRelocationId(Guid Value) : IGuidStronglyTypedId<WmsRelocationId>
{
    public static WmsRelocationId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsRelocationId New() => new(Guid.CreateVersion7());

    public static WmsRelocationId From(Guid value) => new(value);

    public static WmsRelocationId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsRelocationId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsRelocationId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Preismodells je Lagerkunde (<c>wms_price_models</c>).</summary>
public readonly record struct WmsPriceModelId(Guid Value) : IGuidStronglyTypedId<WmsPriceModelId>
{
    public static WmsPriceModelId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsPriceModelId New() => new(Guid.CreateVersion7());

    public static WmsPriceModelId From(Guid value) => new(value);

    public static WmsPriceModelId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsPriceModelId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsPriceModelId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Stufe des Preismodells (<c>wms_price_steps</c>).</summary>
public readonly record struct WmsPriceStepId(Guid Value) : IGuidStronglyTypedId<WmsPriceStepId>
{
    public static WmsPriceStepId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsPriceStepId New() => new(Guid.CreateVersion7());

    public static WmsPriceStepId From(Guid value) => new(value);

    public static WmsPriceStepId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsPriceStepId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsPriceStepId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität einer Distanz je Lagerkunde (<c>wms_price_distances</c>).</summary>
public readonly record struct WmsPriceDistanceId(Guid Value) : IGuidStronglyTypedId<WmsPriceDistanceId>
{
    public static WmsPriceDistanceId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsPriceDistanceId New() => new(Guid.CreateVersion7());

    public static WmsPriceDistanceId From(Guid value) => new(value);

    public static WmsPriceDistanceId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsPriceDistanceId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsPriceDistanceId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>Identität eines Laufs der Bestandshistorie (<c>wms_stock_history_runs</c>).</summary>
public readonly record struct WmsStockHistoryRunId(Guid Value) : IGuidStronglyTypedId<WmsStockHistoryRunId>
{
    public static WmsStockHistoryRunId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsStockHistoryRunId New() => new(Guid.CreateVersion7());

    public static WmsStockHistoryRunId From(Guid value) => new(value);

    public static WmsStockHistoryRunId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsStockHistoryRunId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsStockHistoryRunId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}
