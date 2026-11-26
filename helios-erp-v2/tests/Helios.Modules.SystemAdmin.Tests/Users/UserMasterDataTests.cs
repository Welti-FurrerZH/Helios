using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Users;

/// <summary>Regeln der Angaben, die die Maske «Benutzer» zum Benutzer hinzufügt.</summary>
public sealed class UserMasterDataTests
{
    private static User NewUser() =>
        User.Create(UserId.New(), "m.muster", "Max", "Muster", "max.muster@example.ch");

    [Fact]
    public void Neuer_Benutzer_hat_leere_Angaben_und_keine_Kennzeichen()
    {
        var user = NewUser();

        user.Initials.Should().BeEmpty();
        user.AbacusNumber.Should().BeNull();
        user.Phone.Should().BeEmpty();
        user.Fax.Should().BeEmpty();
        user.Website.Should().BeEmpty();
        user.Street.Should().BeEmpty();
        user.PostalCode.Should().BeEmpty();
        user.City.Should().BeEmpty();
        user.JobFunction.Should().BeEmpty();
        user.ManagementLevel.Should().BeEmpty();
        user.Flags.Should().Be(default(UserFlags));
    }

    // ---- Mitarbeiter-Nummer, Kürzel, Funktion, Kaderstufe ----------------

    [Fact]
    public void ChangeEmployment_uebernimmt_die_Angaben_ohne_Leerraum_am_Rand()
    {
        var user = NewUser();

        user.ChangeEmployment(4711, " MM ", " Disponent ", " Mitglied des Kaders ");

        user.AbacusNumber.Should().Be(4711);
        user.Initials.Should().Be("MM");
        user.JobFunction.Should().Be("Disponent");
        user.ManagementLevel.Should().Be("Mitglied des Kaders");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void ChangeEmployment_behandelt_null_und_0_als_keine_Mitarbeiter_Nummer(int? abacusNumber)
    {
        var user = NewUser();
        user.ChangeEmployment(4711, null, null, null);

        user.ChangeEmployment(abacusNumber, null, null, null);

        user.AbacusNumber.Should().BeNull("das Altsystem speichert «keine Nummer» als 0");
    }

    [Fact]
    public void ChangeEmployment_lehnt_negative_Mitarbeiter_Nummer_ab_und_laesst_alles_unveraendert()
    {
        var user = NewUser();
        user.ChangeEmployment(4711, "MM", "Disponent", "Kader");

        var act = () => user.ChangeEmployment(-1, "XX", "Fahrer", "keine");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.user.abacus_number_invalid");
        user.AbacusNumber.Should().Be(4711);
        user.Initials.Should().Be("MM");
        user.JobFunction.Should().Be("Disponent");
        user.ManagementLevel.Should().Be("Kader");
    }

    [Fact]
    public void ChangeEmployment_lehnt_zu_lange_Texte_ab_und_laesst_alles_unveraendert()
    {
        var user = NewUser();
        user.ChangeEmployment(4711, "MM", "Disponent", "Kader");

        var initials = () => user.ChangeEmployment(1, new string('x', User.InitialsMaxLength + 1), "neu", "neu");
        var jobFunction = () => user.ChangeEmployment(1, "neu", new string('x', User.JobFunctionMaxLength + 1), "neu");
        var managementLevel = () => user.ChangeEmployment(1, "neu", "neu", new string('x', User.ManagementLevelMaxLength + 1));

        initials.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.user.initials_too_long");
        jobFunction.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.user.job_function_too_long");
        managementLevel.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.user.management_level_too_long");
        user.AbacusNumber.Should().Be(4711, "eine abgelehnte Änderung ändert nichts");
        user.Initials.Should().Be("MM");
        user.JobFunction.Should().Be("Disponent");
        user.ManagementLevel.Should().Be("Kader");
    }

    [Fact]
    public void ChangeEmployment_erlaubt_Texte_mit_der_Hoechstlaenge()
    {
        var user = NewUser();
        var initials = new string('i', User.InitialsMaxLength);
        var jobFunction = new string('f', User.JobFunctionMaxLength);
        var managementLevel = new string('k', User.ManagementLevelMaxLength);

        user.ChangeEmployment(null, initials, jobFunction, managementLevel);

        user.Initials.Should().Be(initials);
        user.JobFunction.Should().Be(jobFunction);
        user.ManagementLevel.Should().Be(managementLevel);
    }

    // ---- Erreichbarkeit und Adresse --------------------------------------

    [Fact]
    public void ChangeContact_uebernimmt_die_Angaben_ohne_Leerraum_am_Rand()
    {
        var user = NewUser();

        user.ChangeContact(" +41 31 000 00 00 ", " +41 31 000 00 01 ", " https://example.ch ", " Musterweg 1 ", " 3000 ", " Bern ");

        user.Phone.Should().Be("+41 31 000 00 00");
        user.Fax.Should().Be("+41 31 000 00 01");
        user.Website.Should().Be("https://example.ch");
        user.Street.Should().Be("Musterweg 1");
        user.PostalCode.Should().Be("3000");
        user.City.Should().Be("Bern");
    }

    [Fact]
    public void ChangeContact_macht_aus_null_leere_Angaben()
    {
        var user = NewUser();
        user.ChangeContact("1", "2", "3", "4", "5", "6");

        user.ChangeContact(null, null, null, null, null, null);

        user.Phone.Should().BeEmpty();
        user.Fax.Should().BeEmpty();
        user.Website.Should().BeEmpty();
        user.Street.Should().BeEmpty();
        user.PostalCode.Should().BeEmpty();
        user.City.Should().BeEmpty();
    }

    [Fact]
    public void ChangeContact_lehnt_zu_lange_Texte_ab_und_laesst_alles_unveraendert()
    {
        var user = NewUser();
        user.ChangeContact("Telefon", "Fax", "URL", "Strasse", "PLZ", "Ort");

        var phone = () => user.ChangeContact(new string('x', User.PhoneMaxLength + 1), "n", "n", "n", "n", "n");
        var fax = () => user.ChangeContact("n", new string('x', User.PhoneMaxLength + 1), "n", "n", "n", "n");
        var website = () => user.ChangeContact("n", "n", new string('x', User.WebsiteMaxLength + 1), "n", "n", "n");
        var street = () => user.ChangeContact("n", "n", "n", new string('x', User.StreetMaxLength + 1), "n", "n");
        var postalCode = () => user.ChangeContact("n", "n", "n", "n", new string('x', User.PostalCodeMaxLength + 1), "n");
        var city = () => user.ChangeContact("n", "n", "n", "n", "n", new string('x', User.CityMaxLength + 1));

        phone.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.user.phone_too_long");
        fax.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.user.fax_too_long");
        website.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.user.website_too_long");
        street.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.user.street_too_long");
        postalCode.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.user.postal_code_too_long");
        city.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.user.city_too_long");
        user.Phone.Should().Be("Telefon", "eine abgelehnte Änderung ändert nichts");
        user.Fax.Should().Be("Fax");
        user.Website.Should().Be("URL");
        user.Street.Should().Be("Strasse");
        user.PostalCode.Should().Be("PLZ");
        user.City.Should().Be("Ort");
    }

    // ---- Kennzeichen -----------------------------------------------------

    [Fact]
    public void ChangeFlags_setzt_jedes_Kennzeichen_fuer_sich()
    {
        var user = NewUser();

        user.ChangeFlags(new UserFlags(
            IsFieldStaff: true,
            CanTransferOrders: false,
            IsMiddleman: true,
            CanLockCustomers: false,
            CanEditInvoiceValueDate: true));

        user.IsFieldStaff.Should().BeTrue();
        user.CanTransferOrders.Should().BeFalse();
        user.IsMiddleman.Should().BeTrue();
        user.CanLockCustomers.Should().BeFalse();
        user.CanEditInvoiceValueDate.Should().BeTrue();

        user.ChangeFlags(new UserFlags(
            IsFieldStaff: false,
            CanTransferOrders: true,
            IsMiddleman: false,
            CanLockCustomers: true,
            CanEditInvoiceValueDate: false));

        user.Flags.Should().Be(new UserFlags(false, true, false, true, false));
    }

    [Fact]
    public void ChangeFlags_beruehrt_die_Sperre_nicht()
    {
        var user = NewUser();
        user.Lock();

        user.ChangeFlags(new UserFlags(true, true, true, true, true));

        user.IsLocked.Should().BeTrue("«Gesperrt» wird nur über Lock und Unlock geändert");

        user.ChangeFlags(default);

        user.IsLocked.Should().BeTrue();
    }

    [Fact]
    public void Die_neuen_Angaben_lassen_Profil_und_Anmeldename_unberuehrt()
    {
        var user = NewUser();

        user.ChangeEmployment(4711, "MM", "Disponent", "Kader");
        user.ChangeContact("Telefon", "Fax", "URL", "Strasse", "PLZ", "Ort");
        user.ChangeFlags(new UserFlags(true, true, true, true, true));

        user.UserName.Should().Be("m.muster");
        user.FirstName.Should().Be("Max");
        user.LastName.Should().Be("Muster");
        user.Email.Should().Be("max.muster@example.ch");
        user.HasPassword.Should().BeFalse();
    }
}
