using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Domain;

/// <summary>Reine Regeln des Portals (Entwurf «Kundenportal» 4.12); alle Werte erfunden.</summary>
public sealed class PortalRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 9, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("kurz-11-zch")]
    public void Passwort_unter_12_Zeichen_wird_abgelehnt_WR_P05(string? password)
    {
        PortalPasswordRules.Check(password, "anna.muster@example.com", 12).Should().Contain("mindestens 12");
    }

    [Fact]
    public void Passwort_Mindestlaenge_der_Einstellung_faellt_nie_unter_12()
    {
        PortalPasswordRules.Check("abcdefghij", "anna.muster@example.com", 6).Should().Contain("mindestens 12");
        PortalPasswordRules.Check("Lagerhalle-Nord-17", "anna.muster@example.com", 20).Should().Contain("mindestens 20");
    }

    [Fact]
    public void Passwort_ueber_128_Zeichen_und_mit_der_E_Mail_wird_abgelehnt()
    {
        PortalPasswordRules.Check(new string('x', 129), "anna.muster@example.com", 12).Should().Contain("höchstens 128");
        PortalPasswordRules.Check("Vor-ANNA.Muster@Example.com-nach", "anna.muster@example.com", 12).Should().Contain("E-Mail");
    }

    [Fact]
    public void Zulaessiges_Passwort_ergibt_keine_Beanstandung_auch_ohne_Zeichenklassen()
    {
        PortalPasswordRules.Check("sonnenblumenfeld", "anna.muster@example.com", 12).Should().BeNull();
    }

    [Fact]
    public void Fuenfter_Fehlversuch_sperrt_15_Minuten_und_setzt_den_Zaehler_zurueck_WR_P06()
    {
        var lockout = TimeSpan.FromMinutes(15);

        PortalSignInRules.AfterFailure(0, Now, 5, lockout).Should().Be((1, (DateTimeOffset?)null));
        PortalSignInRules.AfterFailure(3, Now, 5, lockout).Should().Be((4, (DateTimeOffset?)null));
        PortalSignInRules.AfterFailure(4, Now, 5, lockout).Should().Be((0, (DateTimeOffset?)Now.AddMinutes(15)));
        PortalSignInRules.IsLockedOut(Now.AddMinutes(15), Now).Should().BeTrue();
        PortalSignInRules.IsLockedOut(Now.AddMinutes(15), Now.AddMinutes(15)).Should().BeFalse();
        PortalSignInRules.IsLockedOut(null, Now).Should().BeFalse();
    }

    [Fact]
    public void Sperre_verlangt_gueltige_Grenzen()
    {
        var noAttempts = () => PortalSignInRules.AfterFailure(0, Now, 0, TimeSpan.FromMinutes(1));
        var noDuration = () => PortalSignInRules.AfterFailure(0, Now, 5, TimeSpan.Zero);

        noAttempts.Should().Throw<ArgumentOutOfRangeException>();
        noDuration.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Sitzung_endet_nach_60_Minuten_ohne_Aktivitaet_und_spaetestens_nach_12_Stunden_WR_P07()
    {
        var idle = TimeSpan.FromMinutes(60);
        var absolute = TimeSpan.FromHours(12);

        PortalSessionRules.IsExpired(Now, Now.AddMinutes(30), Now.AddMinutes(89), idle, absolute).Should().BeFalse();
        PortalSessionRules.IsExpired(Now, Now.AddMinutes(30), Now.AddMinutes(90), idle, absolute).Should().BeTrue();
        PortalSessionRules.IsExpired(Now, Now.AddHours(11).AddMinutes(59), Now.AddHours(12), idle, absolute).Should().BeTrue();
    }

    [Fact]
    public void Einladung_gilt_72_Stunden_Ruecksetzen_60_Minuten_WR_P04()
    {
        var lifetimes = PortalTokenLifetimes.Default;

        PortalTokenRules.ExpiresAt(PortalTokenPurpose.Invitation, Now, lifetimes).Should().Be(Now.AddHours(72));
        PortalTokenRules.ExpiresAt(PortalTokenPurpose.PasswordReset, Now, lifetimes).Should().Be(Now.AddMinutes(60));
        var unknown = () => PortalTokenRules.ExpiresAt((PortalTokenPurpose)9, Now, lifetimes);
        unknown.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Fehlende_Zeile_heisst_nicht_berechtigt_und_unbekannte_Funktion_ist_nie_erlaubt_WR_P14()
    {
        var enabled = new HashSet<string> { PortalFunctions.OrdersRead, "unbekannt.read" };

        PortalPermissionRules.IsAllowed(enabled, PortalFunctions.OrdersRead).Should().BeTrue();
        PortalPermissionRules.IsAllowed(enabled, PortalFunctions.OrdersEdit).Should().BeFalse();
        PortalPermissionRules.IsAllowed(enabled, "unbekannt.read").Should().BeFalse();
    }

    [Fact]
    public void Rolle_nur_vergebbar_wenn_ihre_Funktionen_eine_Teilmenge_der_eigenen_sind_WR_P03_S11()
    {
        var actor = new HashSet<string> { PortalFunctions.UsersCreate, PortalFunctions.OrdersRead, PortalFunctions.OrdersEdit };

        PortalPermissionRules.CanAssignRole(actor, new HashSet<string> { PortalFunctions.OrdersRead }).Should().BeTrue();
        PortalPermissionRules.CanAssignRole(actor, new HashSet<string>()).Should().BeTrue();
        PortalPermissionRules.CanAssignRole(actor, new HashSet<string> { PortalFunctions.OrdersRead, PortalFunctions.OrdersDelete })
            .Should().BeFalse("die Admin-Rolle des Originals war von jedem Konto vergebbar");
    }

    [Theory]
    [InlineData(15, false, null, 15)]
    [InlineData(14, false, null, 14)]
    [InlineData(15, true, null, 21)]
    [InlineData(21, true, null, 21)]
    [InlineData(22, true, null, 22)]
    [InlineData(17, false, "2026-12-16", 17)]
    [InlineData(15, true, "2026-12-15", 99)]
    [InlineData(30, false, "2026-11-30", 99)]
    public void Portalstatus_aus_Etappe_und_Dossier_WR_P39(int taskStatus, bool shown, string? closing, int expected)
    {
        DateOnly? closingDate = closing is null ? null : DateOnly.Parse(closing, System.Globalization.CultureInfo.InvariantCulture);

        PortalOrderStatus.From(taskStatus, shown, closingDate, new DateOnly(2026, 12, 16)).Should().Be(expected);
    }

    [Theory]
    [InlineData(14, true, 0, true)]
    [InlineData(15, true, 0, true)]
    [InlineData(99, true, 0, false)]
    [InlineData(21, true, 0, false)]
    [InlineData(99, false, 17, true)]
    [InlineData(15, false, 14, true)]
    [InlineData(15, false, 15, true)]
    [InlineData(14, false, 14, true)]
    [InlineData(14, false, 15, false)]
    [InlineData(15, false, 17, false)]
    [InlineData(21, false, 21, false)]
    [InlineData(0, false, 15, false)]
    public void Status_beim_Speichern_nur_14_15_und_99_WR_P40(int requested, bool isNew, int current, bool allowed)
    {
        var result = PortalOrderStatus.Validate(requested, isNew, current);

        result.IsSuccess.Should().Be(allowed, "das Original speicherte jeden Wert ungeprüft (A-P12)");
        if (!allowed)
        {
            result.Code.Should().Be(PortalResultCodes.StatusInvalid);
            result.Rule.Should().Be("WR-P40");
        }
    }

    [Fact]
    public void Betreff_der_Bestaetigung_mit_Sofort_genau_einmal_WR_P49_WF_P06()
    {
        PortalMailTexts.ConfirmationSubject(PortalNotificationVariant.New, "250123", "Umzug Büro 3", urgent: false)
            .Should().Be("Bestätigung Auftrag 250123 / Umzug Büro 3");
        PortalMailTexts.ConfirmationSubject(PortalNotificationVariant.Change, "250123", "Umzug Büro 3", urgent: true)
            .Should().Be("Sofort! Anpassung Bestätigung Auftrag 250123 / Umzug Büro 3", "im Original stand «Sofort!» zweimal");
        PortalMailTexts.ConfirmationSubject(PortalNotificationVariant.Reservation, "250124", "Lager", urgent: true)
            .Should().Be("Sofort! Reservation Bestätigung Auftrag 250124 / Lager");
    }

    [Fact]
    public void Hinweis_an_die_Disposition_erkennt_die_Reservation_auch_beim_Erfassen_WF_P05()
    {
        PortalMailTexts.DispositionSubject(PortalNotificationVariant.New, "250123", urgent: false)
            .Should().Be("Neuer Auftrag 250123 wurde via Portal erfasst!");
        PortalMailTexts.DispositionSubject(PortalNotificationVariant.Change, "250123", urgent: true)
            .Should().Be("Sofort! Der Auftrag 250123 wurde via Portal mutiert!");
        PortalMailTexts.DispositionSubject(PortalNotificationVariant.Reservation, "250125", urgent: false)
            .Should().Be("Reservation 250125 im Portal!");
    }

    [Fact]
    public void Loeschmeldung_auch_als_Reservation_WF_P04()
    {
        PortalMailTexts.DeletionSubject("250123", "Umzug", urgent: false).Should().Be("Auftrag 250123 wurde via Portal gelöscht! Umzug");
        PortalMailTexts.DeletionSubject("250123", "", urgent: true).Should().Be("Sofort! Auftrag 250123 wurde via Portal gelöscht!");
        PortalMailTexts.DeletionSubject(PortalNotificationVariant.Reservation, "250125", "Lager", urgent: false)
            .Should().Be("Reservation 250125 wurde via Portal gelöscht! Lager");
    }

    [Fact]
    public void Dateiname_der_Bestaetigung_mit_Firmenname_aus_den_Stammdaten_WR_P52()
    {
        var date = new DateOnly(2026, 12, 18);

        PortalMailTexts.ConfirmationFileName(PortalNotificationVariant.New, "Muster Logistik AG", date, "250123", 1)
            .Should().Be("Muster Logistik AG Auftragsbestaetigung_18.12.2026_250123-A1.pdf");
        PortalMailTexts.ConfirmationFileName(PortalNotificationVariant.Change, "Muster", date, "250123", 2)
            .Should().Be("Muster Aenderungsbestaetigung_18.12.2026_250123-A2.pdf");
        PortalMailTexts.ConfirmationFileName(PortalNotificationVariant.Reservation, "A/B: C", date, "250125", 1)
            .Should().Be("A_B_ C Reservationsbestaetigung_18.12.2026_250125-A1.pdf");
        PortalMailTexts.ConfirmationFileName(PortalNotificationVariant.New, "", date, "250123", 1)
            .Should().Be("Auftragsbestaetigung_18.12.2026_250123-A1.pdf");
    }

    [Theory]
    [InlineData(14, true, PortalNotificationVariant.Reservation)]
    [InlineData(14, false, PortalNotificationVariant.ReservationChange)]
    [InlineData(15, true, PortalNotificationVariant.New)]
    [InlineData(15, false, PortalNotificationVariant.Change)]
    [InlineData(21, false, PortalNotificationVariant.Change)]
    public void Variante_nach_Status_und_neu_WR_P52(int taskStatus, bool isNew, PortalNotificationVariant expected)
    {
        PortalNotificationVariants.For(taskStatus, isNew).Should().Be(expected);
    }

    [Fact]
    public void Geaenderte_Reservation_heisst_Anpassung_Reservation_und_Aenderungsbestaetigung_WR_P52()
    {
        // Original BL:1172-1180: «Reservation » bei Status 14, dann «Anpassung » bei blnUpd davor; BL:1103-1111: blnUpd geht vor.
        var variant = PortalNotificationVariant.ReservationChange;

        PortalMailTexts.ConfirmationSubject(variant, "250126", "Lager", urgent: false)
            .Should().Be("Anpassung Reservation Bestätigung Auftrag 250126 / Lager");
        PortalMailTexts.ConfirmationSubject(variant, "250126", "Lager", urgent: true)
            .Should().Be("Sofort! Anpassung Reservation Bestätigung Auftrag 250126 / Lager", "«Sofort!» genau einmal (WF-P06)");
        PortalMailTexts.ConfirmationFileName(variant, "Muster", new DateOnly(2026, 12, 18), "250126", 1)
            .Should().Be("Muster Aenderungsbestaetigung_18.12.2026_250126-A1.pdf");
        PortalMailTexts.DispositionSubject(variant, "250126", urgent: false)
            .Should().Be("Reservation 250126 im Portal!", "beim Ändern wie im Original (BL:983)");
        PortalMailTexts.DeletionSubject(variant, "250126", "Lager", urgent: false)
            .Should().Be("Reservation 250126 wurde via Portal gelöscht! Lager");

        variant.IsReservation().Should().BeTrue();
        variant.IsChange().Should().BeTrue();
        PortalNotificationVariant.Reservation.IsChange().Should().BeFalse();
        PortalNotificationVariant.Change.IsReservation().Should().BeFalse();
    }

    [Fact]
    public void Versand_sofort_dann_nach_1_5_15_60_240_Minuten_danach_fehlgeschlagen_WR_P55()
    {
        PortalNotificationRules.NextAttempt(0, Now).Should().Be(Now);
        PortalNotificationRules.NextAttempt(1, Now).Should().Be(Now.AddMinutes(1));
        PortalNotificationRules.NextAttempt(2, Now).Should().Be(Now.AddMinutes(5));
        PortalNotificationRules.NextAttempt(3, Now).Should().Be(Now.AddMinutes(15));
        PortalNotificationRules.NextAttempt(4, Now).Should().Be(Now.AddMinutes(60));
        PortalNotificationRules.NextAttempt(5, Now).Should().Be(Now.AddMinutes(240));
        PortalNotificationRules.NextAttempt(6, Now).Should().BeNull();
    }

    [Fact]
    public void Typen_nur_aus_freigegebenen_Gruppen_Status_nur_14_15_21_99_WR_P29()
    {
        var allowed = PortalTypeGroups.Default;

        PortalTypeGroups.IsAllowed(allowed, 1092, 14).Should().BeTrue();
        PortalTypeGroups.IsAllowed(allowed, 1092, 99).Should().BeTrue();
        PortalTypeGroups.IsAllowed(allowed, 1092, 17).Should().BeFalse();
        PortalTypeGroups.IsAllowed(allowed, 1072, 4711).Should().BeTrue();
        PortalTypeGroups.IsAllowed(allowed, 1106, 3).Should().BeTrue();
        PortalTypeGroups.IsAllowed(allowed, 1000, 1).Should().BeFalse("ohne Gruppe lieferte das Original alle 411 Typen");
        PortalTypeGroups.IsGroupAllowed(allowed, 1000).Should().BeFalse();
    }

    [Fact]
    public void Funktionskatalog_hat_21_Eintraege_und_kennt_die_alten_Methoden_3_5()
    {
        PortalFunctions.All.Should().HaveCount(21);
        PortalFunctions.All.Select(info => info.Key).Should().OnlyHaveUniqueItems();
        PortalFunctions.All.Select(info => info.SortOrder).Should().BeInAscendingOrder();
        PortalFunctions.All.Should().OnlyContain(info => info.Key.Length <= PortalLimits.FunctionMaxLength);

        PortalFunctions.FromLegacyMethod("EditOrder").Should().Be(PortalFunctions.OrdersEdit);
        PortalFunctions.FromLegacyMethod(" geTCOSTcenter ").Should().Be(PortalFunctions.CostCentersRead);
        PortalFunctions.FromLegacyMethod("Register").Should().Be(PortalFunctions.UsersCreate);
        PortalFunctions.FromLegacyMethod("GetItemSubCategory").Should().BeNull();
        PortalFunctions.FromLegacyMethod(null).Should().BeNull();
        PortalFunctions.Find(PortalFunctions.ManufacturersRead)!.LegacyMethod.Should().BeNull("WR-P17: neue Funktion");
        PortalFunctions.IsKnown("ORDERS.READ").Should().BeFalse();
    }
}
