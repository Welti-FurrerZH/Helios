using System.Globalization;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Portal;

/// <summary>Felder einer Adresse des Adressbuchs (WR-P25; <c>API/Models/AddressModels.cs</c>).</summary>
/// <param name="BuildingNumber">Gebäude-Nr., ganzzahlig ab 0; leer erlaubt (WR-P24).</param>
/// <param name="ShortName">Kurzname.</param>
/// <param name="Name">Name (Pflicht).</param>
/// <param name="FirstName">Vorname.</param>
/// <param name="AddressLine1">Strasse.</param>
/// <param name="AddressLine2">Adresszeile 2.</param>
/// <param name="AddressLine3">Adresszeile 3; in Aufträgen «Stockwerk» (WR-P28).</param>
/// <param name="BuildingCode">Gebäudecode (<c>strAddress4</c>).</param>
/// <param name="Zip">PLZ.</param>
/// <param name="City">Ort.</param>
/// <param name="CountryId">Land aus der Länderliste; ohne Angabe Schweiz (setzt der Befehl).</param>
/// <param name="Phone">Telefon.</param>
/// <param name="Mobile">Mobile.</param>
/// <param name="Email">E-Mail.</param>
/// <param name="Web">Web.</param>
public sealed record PortalAddressData(
    int? BuildingNumber,
    string ShortName,
    string Name,
    string FirstName,
    string AddressLine1,
    string AddressLine2,
    string AddressLine3,
    string BuildingCode,
    string Zip,
    string City,
    Guid? CountryId,
    string Phone,
    string Mobile,
    string Email,
    string Web);

/// <summary>
/// Adresse im Adressbuch eines Lagerkunden (Tabelle <c>wms_portal_addresses</c>; Original <c>tblAddress</c> der
/// WMS-Datenbank mit <c>intCompDepID &gt; 0</c>, E-P3, A-P09). Neue Adressen sind aktiv; «Löschen» heisst deaktivieren
/// (WR-P26; WF-P15: im Original inaktiv angelegt).
/// </summary>
public sealed class PortalAddress : AuditableEntity<PortalAddressId>
{
    private PortalAddress(PortalAddressId id)
        : base(id)
    {
    }

    private PortalAddress()
    {
    }

    public Guid WmsClientId { get; private set; }

    /// <summary>Fortlaufend je Lagerkunde; die Übernahme behält die alte Nummer (<c>intAddrNo</c>).</summary>
    public int Number { get; private set; }

    public int? BuildingNumber { get; private set; }

    public string ShortName { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string FirstName { get; private set; } = string.Empty;

    public string AddressLine1 { get; private set; } = string.Empty;

    public string AddressLine2 { get; private set; } = string.Empty;

    public string AddressLine3 { get; private set; } = string.Empty;

    public string BuildingCode { get; private set; } = string.Empty;

    public string Zip { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    public Guid? CountryId { get; private set; }

    public string Phone { get; private set; } = string.Empty;

    public string Mobile { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string Web { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    /// <summary>Altsystem <c>intAddrID</c>.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die Felder zusammen.</summary>
    public PortalAddressData Data => new(
        BuildingNumber, ShortName, Name, FirstName, AddressLine1, AddressLine2, AddressLine3, BuildingCode, Zip, City, CountryId,
        Phone, Mobile, Email, Web);

    /// <summary>Legt eine aktive Adresse an; die Nummer vergibt der Befehl (<c>NextNumberAsync</c>).</summary>
    public static PortalAddress Create(Guid wmsClientId, int number, PortalAddressData data, int? legacyId = null)
    {
        if (wmsClientId == Guid.Empty)
        {
            throw new ArgumentException("Der Lagerkunde muss angegeben sein.", nameof(wmsClientId));
        }

        if (number < 1)
        {
            throw new BusinessRuleViolationException(
                PortalRuleNames.ValueInvalid,
                string.Create(CultureInfo.InvariantCulture, $"Die Nummer der Adresse muss ab 1 sein (erhalten: {number})."));
        }

        var address = new PortalAddress(PortalAddressId.New())
        {
            WmsClientId = wmsClientId,
            Number = number,
            IsActive = true,
            LegacyId = legacyId,
        };
        address.Update(data);
        return address;
    }

    /// <summary>Ändert die Felder (alle zusammen).</summary>
    public void Update(PortalAddressData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.BuildingNumber is < 0)
        {
            throw new BusinessRuleViolationException(PortalRuleNames.ValueInvalid, "Die Gebäude-Nr. muss ab 0 sein.");
        }

        if (data.CountryId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(PortalRuleNames.ValueInvalid, "Das Land ist nicht gültig.");
        }

        var shortName = PortalText.Limit(data.ShortName, PortalLimits.AddressShortNameMaxLength, "Kurzname");
        var name = PortalText.Required(data.Name, PortalLimits.AddressNameMaxLength, "Name");
        var firstName = PortalText.Limit(data.FirstName, PortalLimits.AddressFirstNameMaxLength, "Vorname");
        var line1 = PortalText.Limit(data.AddressLine1, PortalLimits.AddressLineMaxLength, "Adresszeile 1");
        var line2 = PortalText.Limit(data.AddressLine2, PortalLimits.AddressLineMaxLength, "Adresszeile 2");
        var line3 = PortalText.Limit(data.AddressLine3, PortalLimits.AddressLineMaxLength, "Adresszeile 3");
        var buildingCode = PortalText.Limit(data.BuildingCode, PortalLimits.BuildingCodeMaxLength, "Gebäudecode");
        var zip = PortalText.Limit(data.Zip, PortalLimits.ZipMaxLength, "PLZ");
        var city = PortalText.Limit(data.City, PortalLimits.CityMaxLength, "Ort");
        var phone = PortalText.Limit(data.Phone, PortalLimits.PhoneMaxLength, "Telefon");
        var mobile = PortalText.Limit(data.Mobile, PortalLimits.PhoneMaxLength, "Mobile");
        var email = PortalText.OptionalEmail(data.Email, "E-Mail");
        var web = PortalText.Limit(data.Web, PortalLimits.WebMaxLength, "Web");

        BuildingNumber = data.BuildingNumber;
        ShortName = shortName;
        Name = name;
        FirstName = firstName;
        AddressLine1 = line1;
        AddressLine2 = line2;
        AddressLine3 = line3;
        BuildingCode = buildingCode;
        Zip = zip;
        City = city;
        CountryId = data.CountryId;
        Phone = phone;
        Mobile = mobile;
        Email = email;
        Web = web;
    }

    /// <summary>«Löschen» im Portal (WR-P26).</summary>
    public void Deactivate() => IsActive = false;

    public void Reactivate() => IsActive = true;
}
