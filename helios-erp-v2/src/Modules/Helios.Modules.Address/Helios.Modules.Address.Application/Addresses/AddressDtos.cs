using Helios.Modules.Address.Domain.Addresses;

namespace Helios.Modules.Address.Application.Addresses;

/// <summary>Kontaktperson, wie die Maske «Adresse» sie zeigt und bearbeitet.</summary>
public sealed record AddressContactDto
{
    public Guid Id { get; init; }

    /// <summary>«Kontaktnr.»: laufende Nummer innerhalb der Adresse.</summary>
    public int Number { get; init; }

    public Guid? SalutationId { get; init; }

    public string Title { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string FirstName { get; init; } = string.Empty;

    public string Phone { get; init; } = string.Empty;

    public string Mobile { get; init; } = string.Empty;

    public string Fax { get; init; } = string.Empty;

    public string Email { get; init; } = string.Empty;

    public string Department { get; init; } = string.Empty;

    public string Function { get; init; } = string.Empty;

    public IReadOnlyList<Guid> CategoryTermIds { get; init; } = [];

    public bool IsActive { get; init; }

    public bool IsMainContact { get; init; }
}

/// <summary>Adresse mit ihren nicht gelöschten Kontaktpersonen, wie die Maske sie zeigt und bearbeitet.</summary>
public sealed record AddressDto
{
    public Guid Id { get; init; }

    /// <summary>«Adress-Nr.»; 0 = ohne Nummer.</summary>
    public int Number { get; init; }

    public Guid? SalutationId { get; init; }

    public string Title { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string FirstName { get; init; } = string.Empty;

    public string ShortName { get; init; } = string.Empty;

    public string AddressLine1 { get; init; } = string.Empty;

    public string AddressLine2 { get; init; } = string.Empty;

    public string Street { get; init; } = string.Empty;

    public string HouseNumber { get; init; } = string.Empty;

    /// <summary>Frühere Schreibweise der Strasse («Strasse1»), nur lesbar.</summary>
    public string LegacyStreetLine { get; init; } = string.Empty;

    /// <summary>Die frühere Schreibweise weicht ab und die Adresse ist nicht «Korrigiert».</summary>
    public bool HasStreetDifference { get; init; }

    public string PostBox { get; init; } = string.Empty;

    public string AddressLine5 { get; init; } = string.Empty;

    public string Zip { get; init; } = string.Empty;

    public string City { get; init; } = string.Empty;

    public Guid? CountryId { get; init; }

    /// <summary>Sprache der Korrespondenz: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</summary>
    public string Language { get; init; } = string.Empty;

    public string Phone1 { get; init; } = string.Empty;

    public string Phone2 { get; init; } = string.Empty;

    public string Fax { get; init; } = string.Empty;

    public string Mobile { get; init; } = string.Empty;

    public string Email { get; init; } = string.Empty;

    public string Web { get; init; } = string.Empty;

    public string Remarks { get; init; } = string.Empty;

    public bool IsActive { get; init; }

    public bool IsBusiness { get; init; }

    public bool IsCreditor { get; init; }

    public bool IsAgent { get; init; }

    public bool IsCleaningCompany { get; init; }

    public bool IsShippingCompany { get; init; }

    public bool IsAirline { get; init; }

    public bool IsExcludedFromTransfer { get; init; }

    public bool IsAddressCorrected { get; init; }

    public IReadOnlyList<Guid> CategoryTermIds { get; init; } = [];

    public IReadOnlyList<Guid> LineOfBusinessTermIds { get; init; } = [];

    public Guid? ResponsibleUserId { get; init; }

    public Guid? DepartmentId { get; init; }

    /// <summary>Die nicht gelöschten Kontaktpersonen, sortiert nach der Kontaktnummer.</summary>
    public IReadOnlyList<AddressContactDto> Contacts { get; init; } = [];

    /// <summary>Versionsmarke für die Erkennung gleichzeitiger Änderungen.</summary>
    public uint Version { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public string CreatedBy { get; init; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; init; }

    public string? ModifiedBy { get; init; }
}

/// <summary>Zeile der Adressliste.</summary>
public sealed record AddressListItemDto(
    Guid Id,
    int Number,
    Guid? SalutationId,
    string Name,
    string FirstName,
    string AddressLine1,
    string Street,
    string Zip,
    string City,
    Guid? CountryId,
    string Language,
    string Phone,
    string Email,
    bool IsActive);

/// <summary>Kontaktperson für die Auswahl in anderen Masken.</summary>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intAddrDID</c>); damit ordnen Datenübernahmen alte Verweise zu.</param>
/// <param name="IsDeleted">Die Kontaktperson ist gelöscht; bestehende Verweise bleiben lesbar.</param>
public sealed record AddressContactOptionDto(
    Guid Id,
    int? LegacyId,
    int Number,
    Guid? SalutationId,
    string Title,
    string Name,
    string FirstName,
    string DisplayName,
    string Phone,
    string Mobile,
    string Email,
    string Department,
    string Function,
    bool IsMainContact,
    bool IsActive,
    bool IsDeleted);

/// <summary>
/// Adresse für die Verwendung in anderen Masken und Modulen (Kunde, Mitarbeiter, Offerte,
/// Auftrag, Rechnung): Auswahl, Anzeige und Adressblock.
/// </summary>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intAddrID</c>); damit ordnen Datenübernahmen alte Verweise zu.</param>
/// <param name="DisplayName">Name und Vorname in einer Zeile.</param>
/// <param name="StreetAndNumber">Strasse und Hausnummer, wie Dokumente sie schreiben.</param>
/// <param name="Phone">Telefon P, ersatzweise Telefon G.</param>
/// <param name="IsDeleted">Die Adresse ist gelöscht und steht nicht mehr zur Auswahl; bestehende Verweise bleiben lesbar.</param>
/// <param name="Contacts">
/// Die Kontaktpersonen, sortiert nach der Kontaktnummer. Nur beim Einzelabruf gefüllt (dort
/// auch gelöschte); in der Suche und im Abruf nach Ids (<c>ListAddressOptionsByIds</c>) leer.
/// </param>
public sealed record AddressOptionDto(
    Guid Id,
    int? LegacyId,
    int Number,
    Guid? SalutationId,
    string Title,
    string Name,
    string FirstName,
    string DisplayName,
    string AddressLine1,
    string AddressLine2,
    string StreetAndNumber,
    string PostBox,
    string Zip,
    string City,
    Guid? CountryId,
    string Language,
    string Phone,
    string Mobile,
    string Email,
    bool IsBusiness,
    bool IsActive,
    bool IsDeleted,
    IReadOnlyList<AddressContactOptionDto> Contacts)
{
    /// <summary>
    /// Strasse ohne Hausnummer (strukturierte Adresse, z. B. für den QR-Zahlteil der Rechnung). Leer bei
    /// Altdaten, deren Strasse nur als eine Zeile vorliegt.
    /// </summary>
    public string Street { get; init; } = string.Empty;

    /// <summary>Hausnummer im eigenen Feld; leer, wenn die Adresse keine führt.</summary>
    public string HouseNumber { get; init; } = string.Empty;
}

internal static class AddressMapping
{
    public static AddressDto ToDto(this AddressEntry address) =>
        new()
        {
            Id = address.Id.Value,
            Number = address.Number,
            SalutationId = address.SalutationId?.Value,
            Title = address.Title,
            Name = address.Name,
            FirstName = address.FirstName,
            ShortName = address.ShortName,
            AddressLine1 = address.AddressLine1,
            AddressLine2 = address.AddressLine2,
            Street = address.Street,
            HouseNumber = address.HouseNumber,
            LegacyStreetLine = address.LegacyStreetLine,
            HasStreetDifference = address.HasStreetDifference,
            PostBox = address.PostBox,
            AddressLine5 = address.AddressLine5,
            Zip = address.Zip,
            City = address.City,
            CountryId = address.CountryId?.Value,
            Language = address.Language,
            Phone1 = address.Phone1,
            Phone2 = address.Phone2,
            Fax = address.Fax,
            Mobile = address.Mobile,
            Email = address.Email,
            Web = address.Web,
            Remarks = address.Remarks,
            IsActive = address.IsActive,
            IsBusiness = address.IsBusiness,
            IsCreditor = address.IsCreditor,
            IsAgent = address.IsAgent,
            IsCleaningCompany = address.IsCleaningCompany,
            IsShippingCompany = address.IsShippingCompany,
            IsAirline = address.IsAirline,
            IsExcludedFromTransfer = address.IsExcludedFromTransfer,
            IsAddressCorrected = address.IsAddressCorrected,
            CategoryTermIds = address.CategoryTermIds.ToList(),
            LineOfBusinessTermIds = address.LineOfBusinessTermIds.ToList(),
            ResponsibleUserId = address.ResponsibleUserId,
            DepartmentId = address.DepartmentId,
            Contacts = address.ActiveContacts
                .OrderBy(contact => contact.Number)
                .ThenBy(contact => contact.Id.Value)
                .Select(contact => ContactToDto(contact))
                .ToList(),
            Version = address.Version,
            CreatedAt = address.CreatedAt,
            CreatedBy = address.CreatedBy,
            ModifiedAt = address.ModifiedAt,
            ModifiedBy = address.ModifiedBy,
        };

    public static AddressListItemDto ToListItemDto(this AddressEntry address) =>
        new(
            address.Id.Value,
            address.Number,
            address.SalutationId?.Value,
            address.Name,
            address.FirstName,
            address.AddressLine1,
            address.StreetAndNumber.Length > 0 ? address.StreetAndNumber : address.LegacyStreetLine,
            address.Zip,
            address.City,
            address.CountryId?.Value,
            address.Language,
            FirstPhone(address),
            address.Email,
            address.IsActive);

    public static AddressOptionDto ToOptionDto(this AddressEntry address, bool withContacts) =>
        new(
            address.Id.Value,
            address.LegacyId,
            address.Number,
            address.SalutationId?.Value,
            address.Title,
            address.Name,
            address.FirstName,
            address.DisplayName,
            address.AddressLine1,
            address.AddressLine2,
            address.StreetAndNumber,
            address.PostBox,
            address.Zip,
            address.City,
            address.CountryId?.Value,
            address.Language,
            FirstPhone(address),
            address.Mobile,
            address.Email,
            address.IsBusiness,
            address.IsActive,
            address.IsDeleted,
            withContacts
                ? address.Contacts
                    .OrderBy(contact => contact.Number)
                    .ThenBy(contact => contact.Id.Value)
                    .Select(contact => ContactToOptionDto(contact))
                    .ToList()
                : [])
        {
            Street = address.Street,
            HouseNumber = address.HouseNumber,
        };

    private static string FirstPhone(AddressEntry address) =>
        address.Phone1.Length > 0 ? address.Phone1 : address.Phone2;

    private static AddressContactDto ContactToDto(AddressContact contact) =>
        new()
        {
            Id = contact.Id.Value,
            Number = contact.Number,
            SalutationId = contact.SalutationId?.Value,
            Title = contact.Title,
            Name = contact.Name,
            FirstName = contact.FirstName,
            Phone = contact.Phone,
            Mobile = contact.Mobile,
            Fax = contact.Fax,
            Email = contact.Email,
            Department = contact.Department,
            Function = contact.Function,
            CategoryTermIds = contact.CategoryTermIds.ToList(),
            IsActive = contact.IsActive,
            IsMainContact = contact.IsMainContact,
        };

    private static AddressContactOptionDto ContactToOptionDto(AddressContact contact) =>
        new(
            contact.Id.Value,
            contact.LegacyId,
            contact.Number,
            contact.SalutationId?.Value,
            contact.Title,
            contact.Name,
            contact.FirstName,
            contact.DisplayName,
            contact.Phone,
            contact.Mobile,
            contact.Email,
            contact.Department,
            contact.Function,
            contact.IsMainContact,
            contact.IsActive,
            contact.IsDeleted);
}
