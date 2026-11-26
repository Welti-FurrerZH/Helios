using FluentAssertions;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Tests.Agencies;

public sealed class AgencyTests
{
    private static Agency Sample() => Agency.Create(AgencyId.New(), AgencySamples.Details());

    [Fact]
    public void Create_normalisiert_Eingaben()
    {
        var agency = Agency.Create(
            AgencyId.New(),
            new AgencyDetails(
                "  Temporär \r\n  AG ",
                "  Frau   Muster ",
                " Bahnhofstrasse 1 ",
                " 8000 ",
                " Zürich ",
                AgencySamples.Switzerland,
                " 044 111 11 11 ",
                " 044 111 11 12 ",
                " dispo@temporaer.example ",
                "Guten Tag  \r\n\r\nAnbei die Bestellung.\r\n\r\n",
                new TimeOnly(15, 30, 45),
                true,
                AgencySamples.Zurich),
            legacyId: 7);

        agency.Name.Should().Be("Temporär AG", "Zeilenumbrüche und mehrfacher Leerraum werden zu einem Leerzeichen");
        agency.NameKey.Should().Be("TEMPORÄR AG");
        agency.ContactName.Should().Be("Frau Muster");
        agency.Street.Should().Be("Bahnhofstrasse 1");
        agency.PostalCode.Should().Be("8000");
        agency.City.Should().Be("Zürich");
        agency.CountryId.Should().Be(AgencySamples.Switzerland);
        agency.Phone.Should().Be("044 111 11 11");
        agency.Fax.Should().Be("044 111 11 12");
        agency.Email.Should().Be("dispo@temporaer.example");
        agency.MailText.Should().Be("Guten Tag\n\nAnbei die Bestellung.");
        agency.SendTime.Should().Be(new TimeOnly(15, 30), "Sekunden haben keine Bedeutung");
        agency.IsActive.Should().BeTrue();
        agency.DepartmentId.Should().Be(AgencySamples.Zurich);
        agency.LegacyId.Should().Be(7);
        agency.IsDeleted.Should().BeFalse();
        agency.CanReceiveOrders.Should().BeTrue();
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var act = () => Agency.Create(AgencyId.Empty, AgencySamples.Details());

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_erlaubt_leere_Angaben_fuer_migrierte_Altdaten()
    {
        var agency = Agency.Create(
            AgencyId.New(),
            new AgencyDetails(null, null, null, null, null, null, null, null, null, null, null, false, null),
            legacyId: 9);

        agency.Name.Should().BeEmpty();
        agency.NameKey.Should().BeEmpty();
        agency.Email.Should().BeEmpty();
        agency.MailText.Should().BeEmpty();
        agency.SendTime.Should().BeNull();
        agency.CountryId.Should().BeNull();
        agency.DepartmentId.Should().BeNull();
        agency.IsActive.Should().BeFalse();
        agency.CanReceiveOrders.Should().BeFalse();
    }

    [Fact]
    public void Leere_Ids_von_Land_und_Bereich_heissen_kein_Verweis()
    {
        var agency = Agency.Create(
            AgencyId.New(),
            AgencySamples.Details() with { CountryId = Guid.Empty, DepartmentId = Guid.Empty });

        agency.CountryId.Should().BeNull();
        agency.DepartmentId.Should().BeNull();
    }

    [Fact]
    public void Mehrere_Empfaenger_werden_einheitlich_getrennt_und_Doppelte_entfernt()
    {
        var agency = Agency.Create(
            AgencyId.New(),
            AgencySamples.Details(email: " a@x.example ;b@x.example,, A@X.example ; "));

        agency.Email.Should().Be("a@x.example; b@x.example");
    }

    [Theory]
    [InlineData("ohne-at.example")]
    [InlineData("a@")]
    [InlineData("@x.example")]
    [InlineData("a@b@x.example")]
    [InlineData("a b@x.example")]
    [InlineData("a@localhost")]
    [InlineData("a@.example")]
    [InlineData("Frau Muster <a@x.example>")]
    [InlineData("a@x.example; falsch")]
    public void Ungueltige_Empfaenger_werden_abgelehnt(string email)
    {
        var act = () => Agency.Create(AgencyId.New(), AgencySamples.Details(email: email));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("employee.agency.email_invalid");
    }

    [Fact]
    public void TryNormalizeEmail_nimmt_leeren_Text_als_keinen_Empfaenger()
    {
        Agency.TryNormalizeEmail("  ", out var normalized).Should().BeTrue();
        normalized.Should().BeEmpty();

        Agency.TryNormalizeEmail(null, out normalized).Should().BeTrue();
        normalized.Should().BeEmpty();
    }

    [Fact]
    public void Zu_lange_Angaben_werden_mit_Regelname_abgelehnt()
    {
        var tooLong = new string('x', Agency.NameMaxLength + 1);

        var name = () => Agency.Create(AgencyId.New(), AgencySamples.Details(name: tooLong));
        var city = () => Agency.Create(AgencyId.New(), AgencySamples.Details() with { City = tooLong });
        var mailText = () => Agency.Create(
            AgencyId.New(), AgencySamples.Details() with { MailText = new string('x', Agency.MailTextMaxLength + 1) });

        name.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.agency.name_too_long");
        city.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.agency.city_too_long");
        mailText.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.agency.mail_text_too_long");
    }

    [Fact]
    public void Change_laesst_die_Agentur_bei_einem_Fehler_unveraendert()
    {
        var agency = Sample();

        var act = () => agency.Change(AgencySamples.Details(name: "Andere AG", email: "falsch"));

        act.Should().Throw<BusinessRuleViolationException>();
        agency.Name.Should().Be("Temporär AG");
        agency.Email.Should().Be("dispo@temporaer.example");
    }

    [Fact]
    public void Change_uebernimmt_alle_Angaben_und_behaelt_den_alten_Schluessel()
    {
        var agency = Agency.Create(AgencyId.New(), AgencySamples.Details(), legacyId: 12);

        agency.Change(new AgencyDetails(
            "Personal GmbH", "Herr Beispiel", "Hauptstrasse 5", "4000", "Basel", null, "061 1", "061 2",
            null, null, null, false, AgencySamples.Basel));

        agency.Name.Should().Be("Personal GmbH");
        agency.NameKey.Should().Be("PERSONAL GMBH");
        agency.ContactName.Should().Be("Herr Beispiel");
        agency.Street.Should().Be("Hauptstrasse 5");
        agency.PostalCode.Should().Be("4000");
        agency.City.Should().Be("Basel");
        agency.CountryId.Should().BeNull();
        agency.Phone.Should().Be("061 1");
        agency.Fax.Should().Be("061 2");
        agency.Email.Should().BeEmpty();
        agency.MailText.Should().BeEmpty();
        agency.SendTime.Should().BeNull();
        agency.IsActive.Should().BeFalse();
        agency.DepartmentId.Should().Be(AgencySamples.Basel);
        agency.LegacyId.Should().Be(12);
    }

    [Fact]
    public void ToDetails_gibt_die_gespeicherten_Angaben_zurueck()
    {
        var agency = Sample();

        var copy = Agency.Create(AgencyId.New(), agency.ToDetails());

        copy.ToDetails().Should().Be(agency.ToDetails());
    }

    [Fact]
    public void NormalizeText_behaelt_Absaetze_und_entfernt_Leerraum_am_Rand()
    {
        Agency.NormalizeText("\r\n  \r\nErste Zeile \r\n\r\n  eingerückt\t\r\n\r\n").Should().Be("Erste Zeile\n\n  eingerückt");
        Agency.NormalizeText("   ").Should().BeEmpty();
        Agency.NormalizeText(null).Should().BeEmpty();
    }
}
