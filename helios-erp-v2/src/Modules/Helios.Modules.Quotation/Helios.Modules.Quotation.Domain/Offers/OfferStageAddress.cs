using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.Offers;

/// <summary>
/// Lade- oder Abladeadresse einer Etappe (Altsystem <c>tblQuotationAddress</c>; Entwurf Offerte 3.3).
/// Teil des Aggregats <see cref="Offer"/>.
/// </summary>
/// <remarks>
/// Die Adresse ist eine Abschrift: «Übernehmen» kopiert Name, Vorname, Strasse, PLZ, Ort, Land und
/// Telefone aus dem Adressstamm (die Oberfläche liest ihn), danach gilt nur, was hier steht. Jede
/// Zeile trägt eine eigene Versionsmarke und wird für sich gespeichert.
/// </remarks>
public sealed class OfferStageAddress : Entity<OfferStageAddressId>, IAuditable, IAuditStamp, ISoftDeletable, ITenantScoped, ITenantStamp
{
    public const int TextMaxLength = 200;

    public const int PhoneMaxLength = 50;

    public const int RemarksMaxLength = 4000;

    /// <summary>Gruppenschlüssel der Typen «Adresstyp» (Typgruppe 1106).</summary>
    public const int TypeGroupKey = 1106;

    /// <summary>Typ «Ladeadresse».</summary>
    public const int LoadingType = 1;

    /// <summary>Typ «Abladeadresse».</summary>
    public const int UnloadingType = 2;

    internal OfferStageAddress(OfferStageAddressId id, OfferStageId stageId, int sortOrder, OfferStageAddressData data, int? legacyId)
        : base(id)
    {
        StageId = stageId;
        SortOrder = sortOrder;
        LegacyId = legacyId;
        Change(data);
    }

    private OfferStageAddress()
    {
    }

    /// <summary>Die Etappe, zu der die Adresse gehört.</summary>
    public OfferStageId StageId { get; private set; }

    /// <summary>«Nr.»: Reihenfolge innerhalb der Etappe (Altsystem <c>intSort</c>).</summary>
    public int SortOrder { get; private set; }

    /// <summary>Typ (Typgruppe 1106): 1 Ladeadresse, 2 Abladeadresse; 0 = leer.</summary>
    public int TypeNumber { get; private set; }

    public string CompanyName { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string FirstName { get; private set; } = string.Empty;

    public string Street1 { get; private set; } = string.Empty;

    public string Street2 { get; private set; } = string.Empty;

    public string Zip { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    public Guid? CountryId { get; private set; }

    public string Phone1 { get; private set; } = string.Empty;

    public string Phone2 { get; private set; } = string.Empty;

    public string Mobile { get; private set; } = string.Empty;

    public string Floor { get; private set; } = string.Empty;

    public string Distance { get; private set; } = string.Empty;

    public string Elevator { get; private set; } = string.Empty;

    /// <summary>Bemerkung, reiner Text.</summary>
    public string Remarks { get; private set; } = string.Empty;

    /// <summary>Schlüssel im Altsystem (<c>intQuotAddressID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Versionsmarke der Zeile (PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    public Guid TenantId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor).</summary>
    public void SetTenant(Guid tenantId) => TenantId = tenantId;

    /// <summary>Die Angaben der Adresse als Wert, z. B. zum Kopieren.</summary>
    public OfferStageAddressData ToData() =>
        new()
        {
            TypeNumber = TypeNumber,
            CompanyName = CompanyName,
            Name = Name,
            FirstName = FirstName,
            Street1 = Street1,
            Street2 = Street2,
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
        };

    internal void Change(OfferStageAddressData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Zeile unberührt.
        if (data.TypeNumber < 0)
        {
            throw new BusinessRuleViolationException("quotation.offer.address_type_invalid", "Der Typ der Adresse ist ungültig.");
        }

        var companyName = Text(data.CompanyName, "company", "Die Firma");
        var name = Text(data.Name, "name", "Der Name");
        var firstName = Text(data.FirstName, "first_name", "Der Vorname");
        var street1 = Text(data.Street1, "street", "Die Strasse");
        var street2 = Text(data.Street2, "street2", "Die Strasse 2");
        var zip = Text(data.Zip, "zip", "Die PLZ");
        var city = Text(data.City, "city", "Der Ort");
        var phone1 = Phone(data.Phone1, "phone1", "Das Telefon");
        var phone2 = Phone(data.Phone2, "phone2", "Das Telefon G");
        var mobile = Phone(data.Mobile, "mobile", "Das Mobil");
        var floor = Text(data.Floor, "floor", "Das Stockwerk");
        var distance = Text(data.Distance, "distance", "Die Entfernung");
        var elevator = Text(data.Elevator, "elevator", "Der Aufzug");
        var remarks = OfferText.Plain(data.Remarks, RemarksMaxLength, "quotation.offer.address_remarks_too_long", "Die Bemerkung");

        TypeNumber = data.TypeNumber;
        CompanyName = companyName;
        Name = name;
        FirstName = firstName;
        Street1 = street1;
        Street2 = street2;
        Zip = zip;
        City = city;
        CountryId = data.CountryId is { } country && country != Guid.Empty ? country : null;
        Phone1 = phone1;
        Phone2 = phone2;
        Mobile = mobile;
        Floor = floor;
        Distance = distance;
        Elevator = elevator;
        Remarks = remarks;
    }

    internal void SetSortOrder(int sortOrder) => SortOrder = sortOrder;

    internal void MarkRemoved(DateTimeOffset removedAt, string removedBy)
    {
        IsDeleted = true;
        DeletedAt = removedAt;
        DeletedBy = removedBy;
    }

    private static string Text(string? value, string field, string fieldName) =>
        OfferText.Line(value, TextMaxLength, $"quotation.offer.address_{field}_too_long", fieldName);

    private static string Phone(string? value, string field, string fieldName) =>
        OfferText.Line(value, PhoneMaxLength, $"quotation.offer.address_{field}_too_long", fieldName);
}
