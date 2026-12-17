using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Domain;

/// <summary>Adressbuch, Einstellungen und Ausgangsliste je Lagerkunde; alle Werte erfunden.</summary>
public sealed class PortalClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 11, 0, 0, TimeSpan.Zero);
    private static readonly Guid TenantId = Guid.Parse("0193e2a0-0000-7000-8000-0000000000f1");
    private static readonly Guid ClientId = Guid.Parse("0193e2a0-0000-7000-8000-000000000001");
    private static readonly PortalAccountId AccountId = PortalAccountId.From(Guid.Parse("0193e2a0-0000-7000-8000-0000000000b1"));

    private static PortalAddressData Address(string name = "Muster AG", string email = "") =>
        new(null, "Muster", name, "", "Bahnhofstrasse 1", "", "", "", "8001", "Zürich", null, "", "", email, "");

    private static PortalNotificationSnapshot Snapshot() =>
        new(" 250123 ", 1, " Umzug ", 4711, " kontakt@example.com ", new DateOnly(2026, 12, 18), null);

    [Fact]
    public void Neue_Adresse_ist_aktiv_WF_P15()
    {
        var address = PortalAddress.Create(ClientId, 1, Address());

        address.IsActive.Should().BeTrue("im Original blieb eine neue Adresse unsichtbar");
        address.Number.Should().Be(1);
        address.Data.Name.Should().Be("Muster AG");
        address.Deactivate();
        address.IsActive.Should().BeFalse();
        address.Reactivate();
        address.IsActive.Should().BeTrue();
    }

    [Fact]
    public void Adresse_verlangt_Name_gueltige_E_Mail_und_gueltiges_Land()
    {
        var address = PortalAddress.Create(ClientId, 2, Address());

        ((Action)(() => address.Update(Address(name: " ")))).Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(PortalRuleNames.ValueRequired);
        ((Action)(() => address.Update(Address(email: "keine-mail")))).Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(PortalRuleNames.EmailInvalid);
        ((Action)(() => address.Update(Address() with { CountryId = Guid.Empty }))).Should().Throw<BusinessRuleViolationException>();
        ((Action)(() => address.Update(Address() with { BuildingNumber = -1 }))).Should().Throw<BusinessRuleViolationException>();
        ((Action)(() => PortalAddress.Create(ClientId, 0, Address()))).Should().Throw<BusinessRuleViolationException>();
        address.Name.Should().Be("Muster AG", "eine abgelehnte Änderung ändert nichts");
    }

    [Fact]
    public void Einstellungen_beginnen_gesperrt_und_pruefen_die_Empfaenger()
    {
        var settings = PortalClientSettings.Create(ClientId, legacyId: 5);

        settings.IsEnabled.Should().BeFalse();
        settings.ConfirmationRecipients.Should().BeEmpty();

        settings.Update(true, ["a@example.com", " ", "B@example.com"], "<p>Danke</p>", showItemPrices: true);
        settings.ConfirmationRecipients.Should().Equal("a@example.com", "B@example.com");
        settings.ConfirmationText.Should().NotBeNullOrEmpty();
        settings.ShowItemPrices.Should().BeTrue();

        settings.Update(true, [], "<p> </p>", showItemPrices: false);
        settings.ConfirmationText.Should().BeNull();

        settings.Update(true, ["a@example.com", "A@EXAMPLE.com"], null, false);
        settings.ConfirmationRecipients.Should().Equal(["a@example.com"], "Doppel fallen ohne Rücksicht auf Gross- und Kleinschreibung weg");

        var invalid = () => settings.Update(true, ["kein-empfaenger"], null, false);
        var tooMany = () => settings.Update(true, Enumerable.Range(1, 6).Select(index => $"r{index}@example.com").ToList(), null, false);
        invalid.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(PortalRuleNames.RecipientsInvalid);
        tooMany.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(PortalRuleNames.RecipientsInvalid);
        settings.ConfirmationRecipients.Should().Equal(["a@example.com"], "eine abgelehnte Änderung ändert nichts");
    }

    [Fact]
    public void Empfaenger_der_Uebernahme_mit_Strichpunkt_oder_Komma()
    {
        PortalClientSettings.SplitRecipients(" a@example.com; b@example.com ,c@example.com;; ").Should()
            .Equal("a@example.com", "b@example.com", "c@example.com");
        PortalClientSettings.SplitRecipients(null).Should().BeEmpty();
    }

    [Fact]
    public void Auftragsmail_wird_sofort_faellig_und_traegt_eine_bereinigte_Momentaufnahme()
    {
        var notification = PortalNotification.ForOrder(
            TenantId, ClientId, PortalNotificationKind.Confirmation, PortalNotificationVariant.Reservation, isUrgent: true,
            Guid.NewGuid(), Guid.NewGuid(), AccountId, Snapshot(), Now);

        notification.Status.Should().Be(PortalNotificationStatus.Pending);
        notification.NextAttemptAt.Should().Be(Now);
        notification.Snapshot!.OrderNumber.Should().Be("250123");
        notification.Snapshot.ContactEmail.Should().Be("kontakt@example.com");
        notification.Variant.Should().Be(PortalNotificationVariant.Reservation);

        var wrongKind = () => PortalNotification.ForOrder(
            TenantId, ClientId, PortalNotificationKind.Invitation, PortalNotificationVariant.New, false, Guid.NewGuid(), Guid.NewGuid(), AccountId, Snapshot(), Now);
        var accountMail = () => PortalNotification.ForAccount(TenantId, ClientId, PortalNotificationKind.Confirmation, AccountId, Now);
        wrongKind.Should().Throw<ArgumentOutOfRangeException>();
        accountMail.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Versand_wiederholt_fuenfmal_dann_fehlgeschlagen_und_erneut_sendbar_WR_P55()
    {
        var notification = PortalNotification.ForAccount(TenantId, ClientId, PortalNotificationKind.Invitation, AccountId, Now);
        notification.Snapshot.Should().BeNull();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            notification.MarkAttemptFailed(Now, "smtp_unavailable").Should().BeFalse();
        }

        notification.NextAttemptAt.Should().Be(Now.AddMinutes(240));
        notification.MarkAttemptFailed(Now, " ").Should().BeTrue();
        notification.Status.Should().Be(PortalNotificationStatus.Failed);
        notification.LastError.Should().Be("unknown");
        notification.Attempts.Should().Be(6);
        notification.MarkAttemptFailed(Now, "x").Should().BeFalse();

        notification.Resend(Now.AddHours(1)).IsSuccess.Should().BeTrue();
        notification.Status.Should().Be(PortalNotificationStatus.Pending);
        notification.Attempts.Should().Be(0);
        notification.NextAttemptAt.Should().Be(Now.AddHours(1));

        notification.MarkSent(Now.AddHours(1));
        notification.Status.Should().Be(PortalNotificationStatus.Sent);
        notification.Cancel(Now).Code.Should().Be(PortalResultCodes.StatusInvalid);
        notification.Resend(Now).Code.Should().Be(PortalResultCodes.StatusInvalid);
    }

    [Fact]
    public void Offene_Mail_laesst_sich_abbrechen()
    {
        var notification = PortalNotification.ForAccount(TenantId, ClientId, PortalNotificationKind.PasswordReset, AccountId, Now);

        notification.Cancel(Now).IsSuccess.Should().BeTrue();
        notification.Cancel(Now).IsSuccess.Should().BeTrue();
        notification.Status.Should().Be(PortalNotificationStatus.Cancelled);
        notification.NextAttemptAt.Should().BeNull();
    }
}
