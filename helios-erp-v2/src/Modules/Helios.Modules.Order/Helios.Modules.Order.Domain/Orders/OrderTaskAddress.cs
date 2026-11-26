using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>Art einer Etappenadresse (Typgruppe <see cref="OrderTypeGroups.AddressKind"/>).</summary>
public static class OrderTaskAddressKinds
{
    /// <summary>Keine Art gewählt.</summary>
    public const int Open = 0;

    /// <summary>Ladeadresse.</summary>
    public const int Loading = 1;

    /// <summary>Abladeadresse.</summary>
    public const int Unloading = 2;
}

/// <summary>
/// Die Angaben einer Lade- oder Abladeadresse einer Etappe (Entwurf Auftrag 3.5; Altsystem
/// <c>tblOrderAddress</c>). Die Adresse ist eine Abschrift ohne Verweis auf den Adressstamm
/// (<c>M:2454-2506</c>).
/// </summary>
public sealed record OrderTaskAddressData
{
    /// <summary>Art (<c>intType</c>): <see cref="OrderTaskAddressKinds"/>.</summary>
    public int Kind { get; init; }

    public string? Company { get; init; }
    public string? Name { get; init; }
    public string? FirstName { get; init; }
    public string? Street { get; init; }
    public string? AddressLine2 { get; init; }
    public string? Zip { get; init; }
    public string? City { get; init; }

    /// <summary>Land → Modul Adresse.</summary>
    public Guid? CountryId { get; init; }

    public string? Phone1 { get; init; }
    public string? Phone2 { get; init; }
    public string? Mobile { get; init; }

    /// <summary>Stockwerk.</summary>
    public string? Floor { get; init; }

    /// <summary>Distanz (Trageweg).</summary>
    public string? Distance { get; init; }

    /// <summary>Lift.</summary>
    public string? Elevator { get; init; }

    /// <summary>Bemerkung, reiner Text.</summary>
    public string? Remarks { get; init; }

    /// <summary>Auf Materialschein drucken (<c>IsOnDeliveryNote</c>).</summary>
    public bool PrintOnMaterialSlip { get; init; }
}

/// <summary>
/// Lade- oder Abladeadresse einer Etappe (Tabelle <c>orders.order_task_addresses</c>; Altsystem
/// <c>tblOrderAddress</c>; Entwurf Auftrag 3.5). Eigene Zeile mit eigener Versionsmarke; ob die
/// Etappe bearbeitbar ist, prüft der Befehl an der Etappe.
/// </summary>
public sealed class OrderTaskAddress : AuditableEntity<OrderTaskAddressId>
{
    public const int TextMaxLength = 200;
    public const int PhoneMaxLength = OrderValues.PhoneMaxLength;
    public const int RemarksMaxLength = OrderValues.LongTextMaxLength;

    private OrderTaskAddress(OrderTaskAddressId id)
        : base(id)
    {
    }

    private OrderTaskAddress()
    {
    }

    /// <summary>Die Etappe (<c>intOrderTaskID</c>).</summary>
    public OrderTaskId TaskId { get; private set; }

    /// <summary>Reihenfolge in der Etappe (<c>intSort</c>).</summary>
    public int SortOrder { get; private set; }

    public int Kind { get; private set; }
    public string Company { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string FirstName { get; private set; } = string.Empty;
    public string Street { get; private set; } = string.Empty;
    public string AddressLine2 { get; private set; } = string.Empty;
    public string Zip { get; private set; } = string.Empty;
    public string City { get; private set; } = string.Empty;
    public Guid? CountryId { get; private set; }
    public string Phone1 { get; private set; } = string.Empty;
    public string Phone2 { get; private set; } = string.Empty;
    public string Mobile { get; private set; } = string.Empty;
    public string Floor { get; private set; } = string.Empty;
    public string Distance { get; private set; } = string.Empty;
    public string Elevator { get; private set; } = string.Empty;
    public string Remarks { get; private set; } = string.Empty;
    public bool PrintOnMaterialSlip { get; private set; }

    /// <summary>Adresse des Referenzauftrags, aus der diese entstand (<c>intReferenceOrderAddressID</c>).</summary>
    public OrderTaskAddressId? SourceAddressId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblOrderAddress.intOrderAddressID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Legt eine Adresse an.</summary>
    /// <param name="id">Id der Adresse.</param>
    /// <param name="taskId">Die Etappe.</param>
    /// <param name="sortOrder">Reihenfolge in der Etappe (neue Adresse: <c>NextSortOrderAsync</c>).</param>
    /// <param name="data">Angaben der Adresse.</param>
    /// <param name="sourceAddressId">Adresse des Referenzauftrags.</param>
    /// <param name="legacyId">Schlüssel im Altsystem, nur bei der Datenübernahme.</param>
    public static OrderTaskAddress Create(
        OrderTaskAddressId id,
        OrderTaskId taskId,
        int sortOrder,
        OrderTaskAddressData data,
        OrderTaskAddressId? sourceAddressId = null,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Adresse darf nicht leer sein.", nameof(id));
        }

        if (taskId.IsEmpty)
        {
            throw new ArgumentException("Die Adresse braucht eine Etappe.", nameof(taskId));
        }

        ArgumentNullException.ThrowIfNull(data);

        if (sourceAddressId is { } source && (source.IsEmpty || source == id))
        {
            throw new BusinessRuleViolationException("order.address.source_invalid", "Die Adresse kann nicht auf sich selbst verweisen.");
        }

        var address = new OrderTaskAddress(id)
        {
            TaskId = taskId,
            SortOrder = OrderValues.NotNegative(sortOrder, "order.address.sort_order_invalid", "Die Reihenfolge"),
            SourceAddressId = sourceAddressId,
            LegacyId = legacyId,
        };
        address.Apply(data);
        return address;
    }

    /// <summary>Ändert die Angaben der Adresse.</summary>
    public void Update(OrderTaskAddressData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Apply(data);
    }

    /// <summary>Ändert die Reihenfolge in der Etappe.</summary>
    public void ChangeSortOrder(int sortOrder) =>
        SortOrder = OrderValues.NotNegative(sortOrder, "order.address.sort_order_invalid", "Die Reihenfolge");

    /// <summary>Die Angaben der Adresse als Wert, z. B. um sie zu kopieren.</summary>
    public OrderTaskAddressData ToData() => new()
    {
        Kind = Kind,
        Company = Company,
        Name = Name,
        FirstName = FirstName,
        Street = Street,
        AddressLine2 = AddressLine2,
        Zip = Zip,
        City = City,
        CountryId = CountryId,
        Phone1 = Phone1,
        Phone2 = Phone2,
        Mobile = Mobile,
        Floor = Floor,
        Distance = Distance,
        Elevator = Elevator,
        Remarks = Remarks,
        PrintOnMaterialSlip = PrintOnMaterialSlip,
    };

    private void Apply(OrderTaskAddressData data)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Adresse unberührt.
        const string Rule = "order.address.text_too_long";
        var kind = OrderValues.NotNegative(data.Kind, "order.address.kind_invalid", "Die Art der Adresse");
        var company = OrderValues.Text(data.Company, TextMaxLength, Rule, "Die Firma");
        var name = OrderValues.Text(data.Name, TextMaxLength, Rule, "Der Name");
        var firstName = OrderValues.Text(data.FirstName, TextMaxLength, Rule, "Der Vorname");
        var street = OrderValues.Text(data.Street, TextMaxLength, Rule, "Die Strasse");
        var line2 = OrderValues.Text(data.AddressLine2, TextMaxLength, Rule, "Die Adresszeile 2");
        var zip = OrderValues.Text(data.Zip, TextMaxLength, Rule, "Die PLZ");
        var city = OrderValues.Text(data.City, TextMaxLength, Rule, "Der Ort");
        var phone1 = OrderValues.Text(data.Phone1, PhoneMaxLength, Rule, "Das Telefon 1");
        var phone2 = OrderValues.Text(data.Phone2, PhoneMaxLength, Rule, "Das Telefon 2");
        var mobile = OrderValues.Text(data.Mobile, PhoneMaxLength, Rule, "Das Mobile");
        var floor = OrderValues.Text(data.Floor, TextMaxLength, Rule, "Das Stockwerk");
        var distance = OrderValues.Text(data.Distance, TextMaxLength, Rule, "Die Distanz");
        var elevator = OrderValues.Text(data.Elevator, TextMaxLength, Rule, "Der Lift");
        var remarks = OrderValues.PlainText(data.Remarks, RemarksMaxLength, Rule, "Die Bemerkung");

        Kind = kind;
        Company = company;
        Name = name;
        FirstName = firstName;
        Street = street;
        AddressLine2 = line2;
        Zip = zip;
        City = city;
        CountryId = OrderValues.OptionalId(data.CountryId);
        Phone1 = phone1;
        Phone2 = phone2;
        Mobile = mobile;
        Floor = floor;
        Distance = distance;
        Elevator = elevator;
        Remarks = remarks;
        PrintOnMaterialSlip = data.PrintOnMaterialSlip;
    }
}
