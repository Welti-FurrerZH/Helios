using Helios.Modules.Address.Domain.Countries;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Address.Domain.Addresses;

/// <summary>
/// Adresse der Stammdaten (Person oder Firma) mit ihren Kontaktpersonen. Kunde, Mitarbeiter,
/// Offerte, Auftrag und Rechnung verweisen darauf.
/// </summary>
/// <remarks>
/// <para>
/// Entspricht im Altsystem einer Zeile in <c>tblAddress</c> mit den Zeilen aus
/// <c>tblAddressContact</c>, die auf sie zeigen. Die Klasse heisst <c>AddressEntry</c>, weil
/// <c>Address</c> der Name des Moduls (und seines Namensraums) ist.
/// </para>
/// <para>
/// Strasse und Hausnummer sind getrennte Felder; Dokumente setzen sie zusammen
/// (<c>usp_COMM_GetAddressFormated</c>). Die frühere, zusammengeschriebene Strasse
/// (<c>strAddress2</c>, in der Maske «Strasse1», nur lesbar) bleibt als
/// <see cref="LegacyStreetLine"/> zum Vergleich erhalten und wird nur von der Datenübernahme
/// gesetzt.
/// </para>
/// <para>
/// Name, Ort, Land und E-Mail sind hier nicht Pflicht, damit Altdaten unverändert übernommen
/// werden können; die Anwendungsfälle verlangen den Namen.
/// </para>
/// <para>
/// Kontaktpersonen liegen in einer eigenen Tabelle. Jede Änderung an der Adresse oder an einer
/// Kontaktperson erhöht <see cref="Revision"/>; damit ändert sich die Versionsmarke der Adresse
/// auch dann, wenn nur eine Kontaktperson geändert wurde.
/// </para>
/// </remarks>
public sealed class AddressEntry : AuditableEntity<AddressEntryId>
{
    public const int NameMaxLength = 400;
    public const int FirstNameMaxLength = 200;
    public const int TitleMaxLength = 100;
    public const int ShortNameMaxLength = 100;
    public const int LineMaxLength = 200;
    public const int HouseNumberMaxLength = 30;
    public const int ZipMaxLength = 15;
    public const int CityMaxLength = 200;
    public const int PhoneMaxLength = 50;
    public const int EmailMaxLength = 255;
    public const int WebMaxLength = 255;
    public const int RemarksMaxLength = 20000;

    public const string NumberInvalidRule = "address.address.number_invalid";
    public const string LanguageInvalidRule = "address.address.language_invalid";
    public const string ContactNotFoundRule = "address.address.contact_not_found";
    public const string ContactDuplicateRule = "address.address.contact_duplicate";
    public const string MainContactDuplicateRule = "address.address.main_contact_duplicate";

    private readonly List<AddressContact> _contacts = [];

    private AddressEntry(AddressEntryId id)
        : base(id)
    {
    }

    private AddressEntry()
    {
    }

    /// <summary>
    /// «Adress-Nr.»: vom System vergeben, geht an die Buchhaltung und ändert sich nie. 0 heisst
    /// «ohne Nummer» (nur bei übernommenen Zeilen).
    /// </summary>
    public int Number { get; private set; }

    public SalutationId? SalutationId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>«Name/Firma».</summary>
    public string Name { get; private set; } = string.Empty;

    public string FirstName { get; private set; } = string.Empty;

    public string ShortName { get; private set; } = string.Empty;

    /// <summary>«Zusatz».</summary>
    public string AddressLine1 { get; private set; } = string.Empty;

    /// <summary>«Zusatz 2».</summary>
    public string AddressLine2 { get; private set; } = string.Empty;

    public string Street { get; private set; } = string.Empty;

    public string HouseNumber { get; private set; } = string.Empty;

    /// <summary>
    /// Die Strasse in der früheren Schreibweise in einem Feld («Strasse1»). Nur lesbar; wird von
    /// der Datenübernahme gesetzt.
    /// </summary>
    public string LegacyStreetLine { get; private set; } = string.Empty;

    /// <summary>«Postfach».</summary>
    public string PostBox { get; private set; } = string.Empty;

    public string AddressLine5 { get; private set; } = string.Empty;

    public string Zip { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    public CountryId? CountryId { get; private set; }

    /// <summary>Sprache der Korrespondenz: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</summary>
    public string Language { get; private set; } = LanguageCode.Default.Value;

    /// <summary>«Telefon P».</summary>
    public string Phone1 { get; private set; } = string.Empty;

    /// <summary>«Telefon G».</summary>
    public string Phone2 { get; private set; } = string.Empty;

    public string Fax { get; private set; } = string.Empty;

    public string Mobile { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string Web { get; private set; } = string.Empty;

    public string Remarks { get; private set; } = string.Empty;

    public bool IsActive { get; private set; }

    /// <summary>«Geschäft»: Firma statt Privatperson.</summary>
    public bool IsBusiness { get; private set; }

    public bool IsCreditor { get; private set; }

    public bool IsAgent { get; private set; }

    /// <summary>«Reinigungsfirma».</summary>
    public bool IsCleaningCompany { get; private set; }

    /// <summary>«Reederei».</summary>
    public bool IsShippingCompany { get; private set; }

    /// <summary>«Fluglinie».</summary>
    public bool IsAirline { get; private set; }

    /// <summary>«kein Transfer».</summary>
    public bool IsExcludedFromTransfer { get; private set; }

    /// <summary>«Korrigiert»: Strasse und Hausnummer sind geprüft.</summary>
    public bool IsAddressCorrected { get; private set; }

    /// <summary>Ids der Filterbegriffe der Gruppe «Kategorie».</summary>
    public Guid[] CategoryTermIds { get; private set; } = [];

    /// <summary>Ids der Filterbegriffe der Gruppe «Branche».</summary>
    public Guid[] LineOfBusinessTermIds { get; private set; } = [];

    /// <summary>«Verantwortlich»: Id des Benutzers (Modul Systemverwaltung).</summary>
    public Guid? ResponsibleUserId { get; private set; }

    /// <summary>«Bereich»: Id des Bereichs (Modul Systemverwaltung).</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Zähler der Änderungen an der Adresse und ihren Kontaktpersonen.</summary>
    public int Revision { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblAddress.intAddrID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Alle Kontaktpersonen einschliesslich der gelöschten (Dokumente verweisen weiter darauf).</summary>
    public IReadOnlyCollection<AddressContact> Contacts => _contacts.AsReadOnly();

    /// <summary>Die nicht gelöschten Kontaktpersonen.</summary>
    public IEnumerable<AddressContact> ActiveContacts => _contacts.Where(contact => !contact.IsDeleted);

    /// <summary>Name und Vorname in einer Zeile, z. B. «Muster Anna».</summary>
    public string DisplayName => FirstName.Length == 0 ? Name : Name.Length == 0 ? FirstName : $"{Name} {FirstName}";

    /// <summary>Strasse und Hausnummer, wie Dokumente sie schreiben.</summary>
    public string StreetAndNumber => $"{Street} {HouseNumber}".Trim();

    /// <summary>
    /// Die frühere Schreibweise der Strasse weicht von Strasse und Hausnummer ab und die Adresse
    /// ist nicht als «Korrigiert» bezeichnet.
    /// </summary>
    public bool HasStreetDifference =>
        !IsAddressCorrected
        && LegacyStreetLine.Length > 0
        && !string.Equals(LegacyStreetLine, StreetAndNumber, StringComparison.OrdinalIgnoreCase);

    /// <param name="number">Adressnummer; 0 = ohne Nummer (nur Datenübernahme).</param>
    /// <param name="legacyStreetLine">Frühere Schreibweise der Strasse; nur die Datenübernahme gibt sie mit.</param>
    public static AddressEntry Create(
        AddressEntryId id,
        int number,
        AddressData data,
        int? legacyId = null,
        string? legacyStreetLine = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Adresse darf nicht leer sein.", nameof(id));
        }

        if (number < 0)
        {
            throw new BusinessRuleViolationException(NumberInvalidRule, "Die Adressnummer darf nicht negativ sein.");
        }

        var address = new AddressEntry(id)
        {
            Number = number,
            LegacyId = legacyId,
            LegacyStreetLine = Limit(legacyStreetLine, LineMaxLength, "legacy_street_line", "Die Strasse (frühere Schreibweise)"),
        };
        address.Apply(data);
        return address;
    }

    /// <summary>Ändert die Angaben der Adresse. Nummer und frühere Schreibweise der Strasse bleiben.</summary>
    public void Change(AddressData data)
    {
        Apply(data);
        Revision++;
    }

    /// <summary>Fügt eine Kontaktperson hinzu. Ohne Nummer erhält sie die nächste freie.</summary>
    public AddressContact AddContact(AddressContactId id, AddressContactData data, int? legacyId = null, int? number = null)
    {
        EnsureNewContactId(id);

        var contact = new AddressContact(id, number ?? NextContactNumber(), data, legacyId);
        Attach(contact);
        Revision++;
        return contact;
    }

    /// <summary>Nur für die Datenübernahme: fügt eine Kontaktperson hinzu, die im Altsystem bereits gelöscht ist.</summary>
    public AddressContact AddRemovedContact(
        AddressContactId id,
        AddressContactData data,
        int? legacyId,
        int? number,
        DateTimeOffset removedAt,
        string removedBy)
    {
        EnsureNewContactId(id);

        var contact = new AddressContact(id, number ?? NextContactNumber(), data, legacyId);
        contact.MarkDeleted(removedAt, removedBy);
        Attach(contact);
        return contact;
    }

    /// <summary>Ändert eine nicht gelöschte Kontaktperson.</summary>
    public void ChangeContact(AddressContactId contactId, AddressContactData data)
    {
        FindActiveContact(contactId).Change(data);
        Revision++;
    }

    /// <summary>Löscht eine Kontaktperson. Sie bleibt als Historie erhalten.</summary>
    public void RemoveContact(AddressContactId contactId, DateTimeOffset removedAt, string removedBy)
    {
        FindActiveContact(contactId).MarkDeleted(removedAt, removedBy);
        Revision++;
    }

    /// <summary>
    /// Bringt die Kontaktpersonen auf den gewünschten Stand: Einträge mit Id werden geändert,
    /// Einträge ohne Id angelegt, nicht genannte Kontaktpersonen gelöscht. Höchstens eine
    /// Kontaktperson ist «Hauptperson».
    /// </summary>
    public void SyncContacts(IReadOnlyList<AddressContactChange> wanted, DateTimeOffset now, string actor)
    {
        ArgumentNullException.ThrowIfNull(wanted);

        // Zuerst prüfen, dann ändern: Eine abgelehnte Änderung lässt die Adresse unberührt.
        var keptIds = new HashSet<AddressContactId>();
        foreach (var change in wanted)
        {
            if (change.Id is not { } id)
            {
                continue;
            }

            if (!keptIds.Add(id))
            {
                throw new BusinessRuleViolationException(ContactDuplicateRule, "Dieselbe Kontaktperson ist mehrfach angegeben.");
            }

            FindActiveContact(id);
        }

        if (wanted.Count(change => change.Data.IsMainContact) > 1)
        {
            throw new BusinessRuleViolationException(
                MainContactDuplicateRule,
                "Nur eine Kontaktperson kann «Hauptperson» sein.");
        }

        // Die Längen aller Angaben prüfen, bevor die erste Kontaktperson geändert wird.
        foreach (var change in wanted)
        {
            _ = new AddressContact(AddressContactId.New(), 0, change.Data, legacyId: null);
        }

        var dropped = _contacts.Where(existing => !existing.IsDeleted && !keptIds.Contains(existing.Id)).ToList();
        foreach (var contact in dropped)
        {
            contact.MarkDeleted(now, actor);
        }

        foreach (var change in wanted)
        {
            if (change.Id is { } id)
            {
                var contact = FindActiveContact(id);
                if (!contact.Matches(change.Data))
                {
                    contact.Change(change.Data);
                }
            }
            else
            {
                Attach(new AddressContact(AddressContactId.New(), NextContactNumber(), change.Data, legacyId: null));
            }
        }

        Revision++;
    }

    private void Apply(AddressData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Adresse unberührt.
        var title = Limit(data.Title, TitleMaxLength, "title", "Der Titel");
        var name = Limit(data.Name, NameMaxLength, "name", "Der Name");
        var firstName = Limit(data.FirstName, FirstNameMaxLength, "first_name", "Der Vorname");
        var shortName = Limit(data.ShortName, ShortNameMaxLength, "short_name", "Der Kurzname");
        var addressLine1 = Limit(data.AddressLine1, LineMaxLength, "address_line1", "Der Zusatz");
        var addressLine2 = Limit(data.AddressLine2, LineMaxLength, "address_line2", "Der Zusatz 2");
        var street = Limit(data.Street, LineMaxLength, "street", "Die Strasse");
        var houseNumber = Limit(data.HouseNumber, HouseNumberMaxLength, "house_number", "Die Hausnummer");
        var postBox = Limit(data.PostBox, LineMaxLength, "post_box", "Das Postfach");
        var addressLine5 = Limit(data.AddressLine5, LineMaxLength, "address_line5", "Die fünfte Adresszeile");
        var zip = Limit(data.Zip, ZipMaxLength, "zip", "Die Postleitzahl");
        var city = Limit(data.City, CityMaxLength, "city", "Der Ort");
        var phone1 = Limit(data.Phone1, PhoneMaxLength, "phone1", "Die Telefonnummer P");
        var phone2 = Limit(data.Phone2, PhoneMaxLength, "phone2", "Die Telefonnummer G");
        var fax = Limit(data.Fax, PhoneMaxLength, "fax", "Die Faxnummer");
        var mobile = Limit(data.Mobile, PhoneMaxLength, "mobile", "Die Mobilnummer");
        var email = Limit(data.Email, EmailMaxLength, "email", "Die E-Mail-Adresse");
        var web = Limit(data.Web, WebMaxLength, "web", "Die Webadresse");
        var remarks = Limit(data.Remarks, RemarksMaxLength, "remarks", "Die Bemerkung");

        var languageText = AddressText.Trim(data.Language);
        if (languageText.Length > 0 && !LanguageCode.IsSupported(languageText))
        {
            throw new BusinessRuleViolationException(LanguageInvalidRule, "Die Sprache muss de, fr, it oder en sein.");
        }

        var language = languageText.Length == 0 ? LanguageCode.Default.Value : LanguageCode.Parse(languageText).Value;

        SalutationId = data.SalutationId;
        Title = title;
        Name = name;
        FirstName = firstName;
        ShortName = shortName;
        AddressLine1 = addressLine1;
        AddressLine2 = addressLine2;
        Street = street;
        HouseNumber = houseNumber;
        PostBox = postBox;
        AddressLine5 = addressLine5;
        Zip = zip;
        City = city;
        CountryId = data.CountryId;
        Language = language;
        Phone1 = phone1;
        Phone2 = phone2;
        Fax = fax;
        Mobile = mobile;
        Email = email;
        Web = web;
        Remarks = remarks;
        IsActive = data.IsActive;
        IsBusiness = data.IsBusiness;
        IsCreditor = data.IsCreditor;
        IsAgent = data.IsAgent;
        IsCleaningCompany = data.IsCleaningCompany;
        IsShippingCompany = data.IsShippingCompany;
        IsAirline = data.IsAirline;
        IsExcludedFromTransfer = data.IsExcludedFromTransfer;
        IsAddressCorrected = data.IsAddressCorrected;
        CategoryTermIds = AddressText.TermIds(data.CategoryTermIds);
        LineOfBusinessTermIds = AddressText.TermIds(data.LineOfBusinessTermIds);
        ResponsibleUserId = data.ResponsibleUserId == Guid.Empty ? null : data.ResponsibleUserId;
        DepartmentId = data.DepartmentId == Guid.Empty ? null : data.DepartmentId;
    }

    private void Attach(AddressContact contact)
    {
        // Die Kontaktperson gehört zum Mandanten ihrer Adresse. Bei einer neuen Adresse setzt
        // der Speicher-Interceptor den Mandanten an beiden.
        if (TenantId != Guid.Empty)
        {
            contact.SetTenant(TenantId);
        }

        _contacts.Add(contact);
    }

    /// <summary>
    /// Die nächste Kontaktnummer: eins mehr als die höchste, auch unter den gelöschten. Das
    /// Altsystem zählte die sichtbaren Kontakte und vergab so nach einem Löschen Nummern doppelt.
    /// </summary>
    private int NextContactNumber() => _contacts.Count == 0 ? 1 : _contacts.Max(contact => contact.Number) + 1;

    private void EnsureNewContactId(AddressContactId id)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Kontaktperson darf nicht leer sein.", nameof(id));
        }

        if (_contacts.Any(existing => existing.Id == id))
        {
            throw new BusinessRuleViolationException(ContactDuplicateRule, "Diese Kontaktperson ist bereits vorhanden.");
        }
    }

    private AddressContact FindActiveContact(AddressContactId contactId) =>
        _contacts.FirstOrDefault(contact => contact.Id == contactId && !contact.IsDeleted)
        ?? throw new BusinessRuleViolationException(
            ContactNotFoundRule,
            "Die Kontaktperson wurde nicht gefunden oder ist bereits gelöscht.");

    private static string Limit(string? value, int maxLength, string field, string what) =>
        AddressText.Limit(value, maxLength, $"address.address.{field}_too_long", what);
}
