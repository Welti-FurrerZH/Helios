using Helios.Modules.Address.Domain.Countries;
using Helios.Modules.Address.Domain.Salutations;

namespace Helios.Modules.Address.Domain.Addresses;

/// <summary>
/// Die Angaben einer Adresse, wie sie beim Anlegen und Ändern als Ganzes übergeben werden.
/// Texte dürfen <c>null</c> sein; die Adresse entfernt Leerraum am Rand und prüft die Längen.
/// </summary>
public sealed record AddressData
{
    public SalutationId? SalutationId { get; init; }

    public string? Title { get; init; }

    /// <summary>Name oder Firma.</summary>
    public string? Name { get; init; }

    public string? FirstName { get; init; }

    /// <summary>Kurzname; hat in der Maske kein Feld, wird aber von Auswertungen gelesen.</summary>
    public string? ShortName { get; init; }

    /// <summary>«Zusatz» (Altsystem: <c>strAddress1</c>).</summary>
    public string? AddressLine1 { get; init; }

    /// <summary>«Zusatz 2» (Altsystem: <c>strAddress3</c>).</summary>
    public string? AddressLine2 { get; init; }

    public string? Street { get; init; }

    public string? HouseNumber { get; init; }

    /// <summary>«Postfach» (Altsystem: <c>strAddress4</c>).</summary>
    public string? PostBox { get; init; }

    /// <summary>Fünfte Adresszeile (Altsystem: <c>strAddress5</c>); in der Maske ausgeblendet.</summary>
    public string? AddressLine5 { get; init; }

    public string? Zip { get; init; }

    public string? City { get; init; }

    public CountryId? CountryId { get; init; }

    /// <summary>Sprache der Korrespondenz: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>; leer gilt als Deutsch.</summary>
    public string? Language { get; init; }

    /// <summary>«Telefon P».</summary>
    public string? Phone1 { get; init; }

    /// <summary>«Telefon G».</summary>
    public string? Phone2 { get; init; }

    public string? Fax { get; init; }

    /// <summary>«Mobil» (Altsystem: <c>strTelex</c>).</summary>
    public string? Mobile { get; init; }

    public string? Email { get; init; }

    public string? Web { get; init; }

    public string? Remarks { get; init; }

    public bool IsActive { get; init; }

    public bool IsBusiness { get; init; }

    public bool IsCreditor { get; init; }

    public bool IsAgent { get; init; }

    public bool IsCleaningCompany { get; init; }

    public bool IsShippingCompany { get; init; }

    public bool IsAirline { get; init; }

    /// <summary>«kein Transfer» (Altsystem: <c>IsTransfer</c>).</summary>
    public bool IsExcludedFromTransfer { get; init; }

    /// <summary>«Korrigiert»: Strasse und Hausnummer sind geprüft.</summary>
    public bool IsAddressCorrected { get; init; }

    /// <summary>Ids der Filterbegriffe der Gruppe «Kategorie».</summary>
    public IReadOnlyList<Guid> CategoryTermIds { get; init; } = [];

    /// <summary>Ids der Filterbegriffe der Gruppe «Branche».</summary>
    public IReadOnlyList<Guid> LineOfBusinessTermIds { get; init; } = [];

    /// <summary>«Verantwortlich»: Id des Benutzers (anderes Modul, deshalb nur die Id).</summary>
    public Guid? ResponsibleUserId { get; init; }

    /// <summary>«Bereich»: Id des Bereichs (anderes Modul, deshalb nur die Id).</summary>
    public Guid? DepartmentId { get; init; }
}

/// <summary>Die Angaben einer Kontaktperson, wie sie beim Anlegen und Ändern übergeben werden.</summary>
public sealed record AddressContactData
{
    public SalutationId? SalutationId { get; init; }

    public string? Title { get; init; }

    public string? Name { get; init; }

    public string? FirstName { get; init; }

    /// <summary>«Telefon» (Altsystem: <c>strPhone1</c>).</summary>
    public string? Phone { get; init; }

    /// <summary>«Mobil» (Altsystem: <c>strPhone2</c>).</summary>
    public string? Mobile { get; init; }

    public string? Fax { get; init; }

    public string? Email { get; init; }

    /// <summary>«Abteilung».</summary>
    public string? Department { get; init; }

    /// <summary>«Funktion» (Altsystem: <c>strRemarks</c>).</summary>
    public string? Function { get; init; }

    /// <summary>Ids der Filterbegriffe der Gruppe «Kategorie» (Altsystem: <c>strInitials</c>).</summary>
    public IReadOnlyList<Guid> CategoryTermIds { get; init; } = [];

    public bool IsActive { get; init; }

    /// <summary>«Hauptperson».</summary>
    public bool IsMainContact { get; init; }
}

/// <summary>
/// Eine Kontaktperson im Stand, den eine Adresse nach dem Speichern haben soll: mit Id eine
/// bestehende, ohne Id eine neue.
/// </summary>
public sealed record AddressContactChange(AddressContactId? Id, AddressContactData Data);
