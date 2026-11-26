using FluentAssertions;
using Helios.Modules.Address.Domain.Addresses;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Address.Tests.Addresses;

public sealed class AddressEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private static AddressEntry NewAddress(Action<AddressDataBuilder>? configure = null, int number = 1, string? legacyStreetLine = null)
    {
        var builder = new AddressDataBuilder();
        configure?.Invoke(builder);
        return AddressEntry.Create(AddressEntryId.New(), number, builder.Build(), legacyStreetLine: legacyStreetLine);
    }

    private static AddressContactData Contact(string name, bool isMain = false) =>
        new() { Name = name, IsActive = true, IsMainContact = isMain };

    // ---- Anlegen und Ändern ----------------------------------------------

    [Fact]
    public void Create_entfernt_Leerraum_und_setzt_Deutsch_als_Sprache()
    {
        var address = NewAddress(data =>
        {
            data.Name = "  Muster AG ";
            data.City = " Zürich ";
            data.Language = null;
        });

        address.Name.Should().Be("Muster AG");
        address.City.Should().Be("Zürich");
        address.Language.Should().Be("de");
        address.Number.Should().Be(1);
        address.Revision.Should().Be(0);
    }

    [Fact]
    public void Create_mit_leerer_Id_wird_abgelehnt()
    {
        var act = () => AddressEntry.Create(AddressEntryId.Empty, 1, new AddressDataBuilder().Build());

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_mit_negativer_Nummer_verletzt_die_Regel()
    {
        var act = () => NewAddress(number: -1);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AddressEntry.NumberInvalidRule);
    }

    [Fact]
    public void Create_laesst_einen_leeren_Namen_zu_damit_Altdaten_uebernommen_werden_koennen()
    {
        var address = NewAddress(data => data.Name = null);

        address.Name.Should().BeEmpty();
    }

    [Fact]
    public void Ein_zu_langer_Name_verletzt_die_Regel_und_laesst_die_Adresse_unberuehrt()
    {
        var address = NewAddress();
        var tooLong = new AddressDataBuilder { Name = new string('x', AddressEntry.NameMaxLength + 1), City = "Bern" }.Build();

        var act = () => address.Change(tooLong);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("address.address.name_too_long");
        address.Name.Should().Be("Muster AG");
        address.City.Should().BeEmpty();
        address.Revision.Should().Be(0);
    }

    [Fact]
    public void Eine_unbekannte_Sprache_verletzt_die_Regel()
    {
        var act = () => NewAddress(data => data.Language = "es");

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AddressEntry.LanguageInvalidRule);
    }

    [Fact]
    public void Die_Sprache_wird_klein_geschrieben()
    {
        NewAddress(data => data.Language = " FR ").Language.Should().Be("fr");
    }

    [Fact]
    public void Change_erhoeht_die_Revision_und_laesst_Nummer_und_fruehere_Strasse_stehen()
    {
        var address = NewAddress(number: 42, legacyStreetLine: "Bahnhofstr. 1");

        address.Change(new AddressDataBuilder { Name = "Neu AG", Street = "Bahnhofstrasse", HouseNumber = "1" }.Build());

        address.Name.Should().Be("Neu AG");
        address.Number.Should().Be(42);
        address.LegacyStreetLine.Should().Be("Bahnhofstr. 1");
        address.StreetAndNumber.Should().Be("Bahnhofstrasse 1");
        address.Revision.Should().Be(1);
    }

    [Fact]
    public void Begriffe_werden_ohne_Doppel_und_ohne_leere_Id_gefuehrt()
    {
        var term = Guid.NewGuid();

        var address = NewAddress(data => data.CategoryTermIds = [term, Guid.Empty, term]);

        address.CategoryTermIds.Should().Equal(term);
    }

    [Fact]
    public void DisplayName_setzt_Name_und_Vorname_zusammen()
    {
        NewAddress(data => { data.Name = "Muster"; data.FirstName = "Anna"; }).DisplayName.Should().Be("Muster Anna");
        NewAddress(data => { data.Name = "Muster AG"; data.FirstName = null; }).DisplayName.Should().Be("Muster AG");
    }

    // ---- Strasse: frühere und neue Schreibweise --------------------------

    [Fact]
    public void Abweichende_fruehere_Strasse_wird_gemeldet_bis_die_Adresse_korrigiert_ist()
    {
        var address = NewAddress(data => { data.Street = "Bahnhofstrasse"; data.HouseNumber = "1"; }, legacyStreetLine: "Bahnhofstr. 1");
        address.HasStreetDifference.Should().BeTrue();

        address.Change(new AddressDataBuilder { Street = "Bahnhofstrasse", HouseNumber = "1", IsAddressCorrected = true }.Build());

        address.HasStreetDifference.Should().BeFalse();
    }

    [Fact]
    public void Gleiche_Strasse_und_fehlende_fruehere_Strasse_gelten_nicht_als_Abweichung()
    {
        NewAddress(data => { data.Street = "Hauptstrasse"; data.HouseNumber = "5"; }, legacyStreetLine: "hauptstrasse 5")
            .HasStreetDifference.Should().BeFalse();
        NewAddress(data => data.Street = "Hauptstrasse").HasStreetDifference.Should().BeFalse();
    }

    // ---- Kontaktpersonen --------------------------------------------------

    [Fact]
    public void AddContact_vergibt_fortlaufende_Nummern_auch_nach_einem_Loeschen()
    {
        var address = NewAddress();
        var first = address.AddContact(AddressContactId.New(), Contact("Eins"));
        var second = address.AddContact(AddressContactId.New(), Contact("Zwei"));
        address.RemoveContact(second.Id, Now, "anna");

        var third = address.AddContact(AddressContactId.New(), Contact("Drei"));

        first.Number.Should().Be(1);
        second.Number.Should().Be(2);
        // Das Altsystem hätte hier wieder 2 vergeben.
        third.Number.Should().Be(3);
        address.ActiveContacts.Select(contact => contact.Name).Should().Equal("Eins", "Drei");
        address.Contacts.Should().HaveCount(3);
    }

    [Fact]
    public void AddContact_mit_bekannter_Id_verletzt_die_Regel()
    {
        var address = NewAddress();
        var contact = address.AddContact(AddressContactId.New(), Contact("Eins"));

        var act = () => address.AddContact(contact.Id, Contact("Zwei"));

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AddressEntry.ContactDuplicateRule);
    }

    [Fact]
    public void ChangeContact_einer_geloeschten_Kontaktperson_verletzt_die_Regel()
    {
        var address = NewAddress();
        var contact = address.AddContact(AddressContactId.New(), Contact("Eins"));
        address.RemoveContact(contact.Id, Now, "anna");

        var act = () => address.ChangeContact(contact.Id, Contact("Neu"));

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AddressEntry.ContactNotFoundRule);
    }

    [Fact]
    public void SyncContacts_aendert_legt_an_und_loescht()
    {
        var address = NewAddress();
        var kept = address.AddContact(AddressContactId.New(), Contact("Bleibt"));
        var removed = address.AddContact(AddressContactId.New(), Contact("Geht"));
        var revision = address.Revision;

        address.SyncContacts(
            [
                new AddressContactChange(kept.Id, new AddressContactData { Name = "Bleibt geändert", IsActive = true, IsMainContact = true }),
                new AddressContactChange(null, Contact("Neu")),
            ],
            Now,
            "anna");

        address.ActiveContacts.Select(contact => (contact.Number, contact.Name)).Should().Equal((1, "Bleibt geändert"), (3, "Neu"));
        kept.IsMainContact.Should().BeTrue();
        var deleted = address.Contacts.Single(contact => contact.Id == removed.Id);
        deleted.IsDeleted.Should().BeTrue();
        deleted.DeletedAt.Should().Be(Now);
        deleted.DeletedBy.Should().Be("anna");
        address.Revision.Should().Be(revision + 1);
    }

    [Fact]
    public void SyncContacts_mit_zwei_Hauptpersonen_verletzt_die_Regel_und_aendert_nichts()
    {
        var address = NewAddress();
        var existing = address.AddContact(AddressContactId.New(), Contact("Eins"));

        var act = () => address.SyncContacts(
            [new AddressContactChange(existing.Id, Contact("Eins", isMain: true)), new AddressContactChange(null, Contact("Zwei", isMain: true))],
            Now,
            "anna");

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AddressEntry.MainContactDuplicateRule);
        address.ActiveContacts.Should().ContainSingle().Which.IsMainContact.Should().BeFalse();
    }

    [Fact]
    public void SyncContacts_mit_unbekannter_Kontaktperson_verletzt_die_Regel()
    {
        var address = NewAddress();

        var act = () => address.SyncContacts([new AddressContactChange(AddressContactId.New(), Contact("Fremd"))], Now, "anna");

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AddressEntry.ContactNotFoundRule);
    }

    [Fact]
    public void SyncContacts_mit_zu_langem_Namen_laesst_alle_Kontaktpersonen_unberuehrt()
    {
        var address = NewAddress();
        var existing = address.AddContact(AddressContactId.New(), Contact("Eins"));

        var act = () => address.SyncContacts(
            [
                new AddressContactChange(existing.Id, Contact("Geändert")),
                new AddressContactChange(null, Contact(new string('x', AddressContact.NameMaxLength + 1))),
            ],
            Now,
            "anna");

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("address.address.contact_name_too_long");
        address.ActiveContacts.Should().ContainSingle().Which.Name.Should().Be("Eins");
    }

    [Fact]
    public void AddRemovedContact_uebernimmt_eine_geloeschte_Kontaktperson_mit_ihrer_Nummer()
    {
        var address = NewAddress();

        var contact = address.AddRemovedContact(AddressContactId.New(), Contact("Alt"), legacyId: 77, number: 4, Now, "altsystem:3");

        contact.IsDeleted.Should().BeTrue();
        contact.Number.Should().Be(4);
        contact.LegacyId.Should().Be(77);
        address.ActiveContacts.Should().BeEmpty();
    }
}
