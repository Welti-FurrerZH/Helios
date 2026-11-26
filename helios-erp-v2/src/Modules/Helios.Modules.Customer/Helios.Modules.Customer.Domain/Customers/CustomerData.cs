using Helios.Modules.Customer.Domain.Groups;

namespace Helios.Modules.Customer.Domain.Customers;

/// <summary>
/// Die änderbaren Angaben eines Kunden. Kundennummer und Kundenadresse gehören nicht dazu: Die
/// Nummer vergibt der Server, die Adresse steht nach dem Zuordnen fest
/// (<see cref="CustomerEntry.AssignAddress"/>).
/// </summary>
public sealed record CustomerData
{
    /// <summary>«Rechnungsadr.»: Id einer Adresse des Moduls Adressen; leer = Kundenadresse.</summary>
    public Guid? InvoiceAddressId { get; init; }

    /// <summary>«Lieferadr.»: Id einer Adresse des Moduls Adressen; leer = keine abweichende.</summary>
    public Guid? DeliveryAddressId { get; init; }

    /// <summary>«Abholadr.»: Id einer Adresse des Moduls Adressen; leer = keine abweichende.</summary>
    public Guid? PickupAddressId { get; init; }

    /// <summary>«Kundengruppe» (selbes Modul).</summary>
    public CustomerGroupId? GroupId { get; init; }

    /// <summary>«Priorität»; die Disposition ordnet danach.</summary>
    public int Priority { get; init; }

    /// <summary>«Kundentyp»: Nummer eines Werts der Typ-Gruppe 1003; 0 = keiner.</summary>
    public int TypeNumber { get; init; }

    /// <summary>«Währung»: Id einer Währung des Moduls Finanzen.</summary>
    public Guid? CurrencyId { get; init; }

    /// <summary>«Währung2».</summary>
    public Guid? SecondCurrencyId { get; init; }

    /// <summary>«Bank»: Id einer Bank des Moduls Finanzen; Vorschlag für Rechnungen.</summary>
    public Guid? BankId { get; init; }

    /// <summary>«Preisliste»: Id einer Preisliste des Moduls Artikel (Maske «Artikelpreise»); leer = keine.</summary>
    public Guid? PriceListId { get; init; }

    /// <summary>
    /// «Preisliste» als Schlüssel des Altsystems (<c>tblItemPrice.intPriceID</c>). Die Maske gibt
    /// den gelesenen Wert unverändert zurück; siehe <see cref="CustomerEntry.PriceListLegacyId"/>.
    /// </summary>
    public int? PriceListLegacyId { get; init; }

    /// <summary>«Kontierungsvorschlag»: Nummer eines Werts der Typ-Gruppe 1206.</summary>
    public int AccountProposalNumber { get; init; } = CustomerEntry.DefaultAccountProposal;

    /// <summary>«Bereich»: Id eines Bereichs der Systemverwaltung.</summary>
    public Guid? DepartmentId { get; init; }

    /// <summary>«Zahlungskondition»: Nummer eines Werts der Typ-Gruppe 1273; 0 = keine.</summary>
    public int PaymentTermNumber { get; init; }

    /// <summary>«Rabatt (%)».</summary>
    public decimal DiscountPercent { get; init; }

    /// <summary>«Abr.-Periode (Lager)» in Tagen.</summary>
    public int WarehouseInvoicingPeriod { get; init; } = CustomerEntry.DefaultInvoicingPeriod;

    /// <summary>«Abr.-Periode (Miete)» in Tagen.</summary>
    public int RentalInvoicingPeriod { get; init; } = CustomerEntry.DefaultInvoicingPeriod;

    /// <summary>«Aktiv».</summary>
    public bool IsActive { get; init; } = true;

    /// <summary>«Inaktiv ab».</summary>
    public DateOnly? InactiveFrom { get; init; }

    /// <summary>«Kunde gesperrt».</summary>
    public bool IsBlocked { get; init; }

    /// <summary>«Bemerkungen» als reiner Text.</summary>
    public string? Remarks { get; init; }

    /// <summary>Kostenstelle; ohne Feld in der Maske, erscheint auf Rechnungen.</summary>
    public string? CostCenter { get; init; }

    /// <summary>«Bewilligung»: Nummern von Werten der Typ-Gruppe 1047.</summary>
    public IReadOnlyList<int> LicenseTypeNumbers { get; init; } = [];
}
