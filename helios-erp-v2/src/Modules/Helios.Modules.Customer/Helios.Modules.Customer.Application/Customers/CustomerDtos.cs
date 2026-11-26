using Helios.Modules.Customer.Domain.Customers;

namespace Helios.Modules.Customer.Application.Customers;

/// <summary>Kunde, wie die Maske «Kunde» ihn zeigt.</summary>
public sealed record CustomerDto
{
    public Guid Id { get; init; }

    /// <summary>«Kunden-Nr.»: vom Server vergeben, danach fest.</summary>
    public int Number { get; init; }

    /// <summary>Id der Kundenadresse (Modul Adressen); leer nur bei Altdaten ohne Adresse.</summary>
    public Guid? AddressId { get; init; }

    /// <summary>Kopie von Name und Vorname der Kundenadresse.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Kopie der Adressnummer; 0 = ohne Nummer.</summary>
    public int AddressNumber { get; init; }

    public Guid? InvoiceAddressId { get; init; }

    /// <summary>Abweichende Lieferadresse (Modul Adressen); leer = keine.</summary>
    public Guid? DeliveryAddressId { get; init; }

    /// <summary>Abweichende Abholadresse (Modul Adressen); leer = keine.</summary>
    public Guid? PickupAddressId { get; init; }

    public Guid? GroupId { get; init; }

    public int Priority { get; init; }

    /// <summary>Kundentyp: Nummer eines Werts der Typ-Gruppe 1003; 0 = keiner.</summary>
    public int TypeNumber { get; init; }

    public Guid? CurrencyId { get; init; }

    public Guid? SecondCurrencyId { get; init; }

    public Guid? BankId { get; init; }

    /// <summary>«Preisliste»: Id einer Preisliste der Maske «Artikelpreise»; leer = keine.</summary>
    public Guid? PriceListId { get; init; }

    /// <summary>
    /// Preisliste als Schlüssel des Altsystems. Solange <see cref="PriceListId"/> fehlt, zeigt die
    /// Maske damit, welche Preisliste das Altsystem führte; leer, sobald ein Benutzer die
    /// Preisliste geändert hat.
    /// </summary>
    public int? PriceListLegacyId { get; init; }

    /// <summary>Kontierungsvorschlag: Nummer eines Werts der Typ-Gruppe 1206.</summary>
    public int AccountProposalNumber { get; init; }

    public Guid? DepartmentId { get; init; }

    /// <summary>Zahlungskondition: Nummer eines Werts der Typ-Gruppe 1273; 0 = keine.</summary>
    public int PaymentTermNumber { get; init; }

    public decimal DiscountPercent { get; init; }

    public int WarehouseInvoicingPeriod { get; init; }

    public int RentalInvoicingPeriod { get; init; }

    public bool IsActive { get; init; }

    public DateOnly? InactiveFrom { get; init; }

    /// <summary>«Kunde gesperrt».</summary>
    public bool IsBlocked { get; init; }

    public string Remarks { get; init; } = string.Empty;

    /// <summary>Kostenstelle; hat in der Maske kein Feld und wird unverändert zurückgegeben.</summary>
    public string CostCenter { get; init; } = string.Empty;

    /// <summary>Bewilligungen: Nummern von Werten der Typ-Gruppe 1047.</summary>
    public IReadOnlyList<int> LicenseTypeNumbers { get; init; } = [];

    /// <summary>Versionsmarke für die Erkennung gleichzeitiger Änderungen.</summary>
    public uint Version { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public string CreatedBy { get; init; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; init; }

    public string? ModifiedBy { get; init; }
}

/// <summary>Zeile der Kundenliste.</summary>
public sealed record CustomerListItemDto(
    Guid Id,
    int Number,
    string Name,
    int AddressNumber,
    Guid? GroupId,
    int TypeNumber,
    int Priority,
    Guid? CurrencyId,
    bool IsActive,
    bool IsBlocked);

/// <summary>
/// Kunde für die Auswahl und Anzeige in anderen Masken (Offerte, Auftrag, Rechnung, Lager,
/// Projekt). Trägt, was diese Masken beim Wählen eines Kunden als Vorschlag übernehmen.
/// </summary>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intCustomerID</c>); damit ordnen Übernahmen anderer Masken ihre Verweise zu.</param>
/// <param name="Number">Kundennummer (Debitorennummer).</param>
/// <param name="Name">Kopie von Name und Vorname der Kundenadresse.</param>
/// <param name="AddressId">Kundenadresse (Modul Adressen).</param>
/// <param name="InvoiceAddressId">Abweichende Rechnungsadresse; leer = Kundenadresse.</param>
/// <param name="DeliveryAddressId">Abweichende Lieferadresse (Altsystem: <c>intDeliveryAddrID</c>); leer = keine.</param>
/// <param name="PickupAddressId">Abweichende Abholadresse (Altsystem: <c>intPickupAddrID</c>); leer = keine.</param>
/// <param name="TypeNumber">Kundentyp (Typ-Gruppe 1003).</param>
/// <param name="AccountProposalNumber">Kontierungsvorschlag (Typ-Gruppe 1206).</param>
/// <param name="PaymentTermNumber">Zahlungskondition (Typ-Gruppe 1273).</param>
/// <param name="IsBlocked">«Kunde gesperrt».</param>
/// <param name="IsDeleted">Gelöscht: steht nicht mehr zur Auswahl, bestehende Verweise bleiben lesbar.</param>
public sealed record CustomerOptionDto(
    Guid Id,
    int? LegacyId,
    int Number,
    string Name,
    Guid? AddressId,
    int AddressNumber,
    Guid? InvoiceAddressId,
    Guid? DeliveryAddressId,
    Guid? PickupAddressId,
    Guid? GroupId,
    int Priority,
    int TypeNumber,
    Guid? CurrencyId,
    Guid? SecondCurrencyId,
    Guid? BankId,
    int? PriceListLegacyId,
    int AccountProposalNumber,
    Guid? DepartmentId,
    int PaymentTermNumber,
    decimal DiscountPercent,
    int WarehouseInvoicingPeriod,
    int RentalInvoicingPeriod,
    string CostCenter,
    bool IsActive,
    bool IsBlocked,
    bool IsDeleted)
{
    /// <summary>
    /// «Preisliste» des Kunden: Id einer Preisliste der Maske «Artikelpreise»; leer = keine.
    /// Offerte und Auftrag schlagen sie vor, wenn der Beleg keine eigene nennt.
    /// <c>PriceListLegacyId</c> nennt dieselbe Preisliste als Schlüssel des Altsystems und gilt,
    /// solange die Id fehlt.
    /// </summary>
    public Guid? PriceListId { get; init; }
}

internal static class CustomerMapping
{
    public static CustomerDto ToDto(this CustomerEntry customer) =>
        new()
        {
            Id = customer.Id.Value,
            Number = customer.Number,
            AddressId = customer.AddressId,
            Name = customer.Name,
            AddressNumber = customer.AddressNumber,
            InvoiceAddressId = customer.InvoiceAddressId,
            DeliveryAddressId = customer.DeliveryAddressId,
            PickupAddressId = customer.PickupAddressId,
            GroupId = customer.GroupId?.Value,
            Priority = customer.Priority,
            TypeNumber = customer.TypeNumber,
            CurrencyId = customer.CurrencyId,
            SecondCurrencyId = customer.SecondCurrencyId,
            BankId = customer.BankId,
            PriceListId = customer.PriceListId,
            PriceListLegacyId = customer.PriceListLegacyId,
            AccountProposalNumber = customer.AccountProposalNumber,
            DepartmentId = customer.DepartmentId,
            PaymentTermNumber = customer.PaymentTermNumber,
            DiscountPercent = customer.DiscountPercent,
            WarehouseInvoicingPeriod = customer.WarehouseInvoicingPeriod,
            RentalInvoicingPeriod = customer.RentalInvoicingPeriod,
            IsActive = customer.IsActive,
            InactiveFrom = customer.InactiveFrom,
            IsBlocked = customer.IsBlocked,
            Remarks = customer.Remarks,
            CostCenter = customer.CostCenter,
            LicenseTypeNumbers = customer.LicenseTypeNumbers.ToList(),
            Version = customer.Version,
            CreatedAt = customer.CreatedAt,
            CreatedBy = customer.CreatedBy,
            ModifiedAt = customer.ModifiedAt,
            ModifiedBy = customer.ModifiedBy,
        };

    public static CustomerListItemDto ToListItemDto(this CustomerEntry customer) =>
        new(
            customer.Id.Value,
            customer.Number,
            customer.Name,
            customer.AddressNumber,
            customer.GroupId?.Value,
            customer.TypeNumber,
            customer.Priority,
            customer.CurrencyId,
            customer.IsActive,
            customer.IsBlocked);

    public static CustomerOptionDto ToOptionDto(this CustomerEntry customer) =>
        new(
            customer.Id.Value,
            customer.LegacyId,
            customer.Number,
            customer.Name,
            customer.AddressId,
            customer.AddressNumber,
            customer.InvoiceAddressId,
            customer.DeliveryAddressId,
            customer.PickupAddressId,
            customer.GroupId?.Value,
            customer.Priority,
            customer.TypeNumber,
            customer.CurrencyId,
            customer.SecondCurrencyId,
            customer.BankId,
            customer.PriceListLegacyId,
            customer.AccountProposalNumber,
            customer.DepartmentId,
            customer.PaymentTermNumber,
            customer.DiscountPercent,
            customer.WarehouseInvoicingPeriod,
            customer.RentalInvoicingPeriod,
            customer.CostCenter,
            customer.IsActive,
            customer.IsBlocked,
            customer.IsDeleted)
        {
            PriceListId = customer.PriceListId,
        };
}
