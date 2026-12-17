using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Portal.Notifications;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Tests.Wms.Portal.Orders;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Notifications;

/// <summary>Zusammenstellen der Portal-Mails (WR-P49 bis WR-P57; WF-P04, WF-P06, WF-P08, WF-P18, WF-P21).</summary>
public sealed class PortalMailComposerTests
{
    private const string Disposition = "dispo@example.ch";

    private static readonly byte[] Pdf = [0x25, 0x50, 0x44, 0x46, 0x2D];

    private readonly IPortalClientSettingsRepository _clientSettings = Substitute.For<IPortalClientSettingsRepository>();
    private readonly IPortalAccountRepository _accounts = Substitute.For<IPortalAccountRepository>();
    private readonly IPortalStaffDirectory _staff = Substitute.For<IPortalStaffDirectory>();
    private readonly IPortalCredentialLinks _links = Substitute.For<IPortalCredentialLinks>();
    private readonly IWmsOrderConfirmationDocument _confirmations = Substitute.For<IWmsOrderConfirmationDocument>();
    private readonly PortalSettings _settings = new() { DispositionMail = Disposition, InvitationHours = 72, PasswordResetMinutes = 60 };

    public PortalMailComposerTests()
    {
        _staff.IsAvailable.Returns(true);
        _staff.GetContactsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new PortalStaffContact(PortalOrderTestKit.ResponsibleId, "Sachbearbeiter", "sb@example.ch")]);
        _confirmations.RenderAsync(PortalOrderTestKit.OrderId, PortalOrderTestKit.TaskId, Arg.Any<WmsConfirmationKind>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new WmsPdf("Muster AG Auftragsbestaetigung_15.12.2026_150-00123-A1.pdf", Pdf)));
    }

    [Fact]
    public async Task Confirmation_goes_to_the_client_recipients_with_a_copy_to_the_contact_and_the_pdf()
    {
        ClientSettings(["bestaetigung@example.ch"], "<p>Danke!</p>");

        var mail = await Composer().ComposeAsync(Order(PortalNotificationKind.Confirmation, PortalNotificationVariant.New), CancellationToken.None);

        mail.IsSuccess.Should().BeTrue();
        mail.Value.To.Should().Equal("bestaetigung@example.ch");
        mail.Value.Cc.Should().Equal("anna@example.ch");
        mail.Value.Subject.Should().Be("Bestätigung Auftrag 150-00123 / Umzug Büro 3. Stock");
        mail.Value.HtmlBody.Should().Be("<p>Danke!</p>");
        mail.Value.Attachment!.ContentType.Should().Be("application/pdf");
        mail.Value.Attachment.Content.Should().Equal(Pdf);
        mail.Value.Attachment.FileName.Should().Be("Muster AG Auftragsbestaetigung_15.12.2026_150-00123-A1.pdf");
    }

    [Fact]
    public async Task Confirmation_without_client_settings_goes_to_the_disposition_with_a_fixed_text_wf_p08()
    {
        var mail = await Composer().ComposeAsync(Order(PortalNotificationKind.Confirmation, PortalNotificationVariant.New), CancellationToken.None);

        mail.Value.To.Should().Equal(Disposition);
        mail.Value.HtmlBody.Should().Contain("150-00123").And.Contain("Umzug Büro 3. Stock");
        await _clientSettings.Received(1).GetByClientAsync(PortalOrderTestKit.ClientId, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(PortalNotificationVariant.New, WmsConfirmationKind.Order)]
    [InlineData(PortalNotificationVariant.Reservation, WmsConfirmationKind.Reservation)]
    [InlineData(PortalNotificationVariant.Change, WmsConfirmationKind.Change)]
    [InlineData(PortalNotificationVariant.ReservationChange, WmsConfirmationKind.Change)]
    public async Task Confirmation_renders_the_pdf_variant_of_the_notification_b_10(PortalNotificationVariant variant, WmsConfirmationKind kind)
    {
        await Composer().ComposeAsync(Order(PortalNotificationKind.Confirmation, variant), CancellationToken.None);

        await _confirmations.Received(1).RenderAsync(PortalOrderTestKit.OrderId, PortalOrderTestKit.TaskId, kind, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Confirmation_whose_pdf_fails_is_not_sent_without_pdf_but_retried_wf_p18()
    {
        _confirmations.RenderAsync(default, default, default, default!, default)
            .ReturnsForAnyArgs(Result.Fail<WmsPdf>(new BusinessRuleError("pdf", "Vorlage fehlt.")));

        var mail = await Composer().ComposeAsync(Order(PortalNotificationKind.Confirmation, PortalNotificationVariant.New), CancellationToken.None);

        mail.IsFailed.Should().BeTrue();
        PortalMailCodes.Of(mail, "x").Should().Be(PortalMailCodes.PdfFailed);
    }

    [Fact]
    public async Task Confirmation_without_a_file_name_from_the_document_uses_the_portal_rule_wr_p52()
    {
        _confirmations.RenderAsync(default, default, default, default!, default)
            .ReturnsForAnyArgs(Result.Ok(new WmsPdf(" ", Pdf)));

        var mail = await Composer().ComposeAsync(Order(PortalNotificationKind.Confirmation, PortalNotificationVariant.Reservation), CancellationToken.None);

        mail.Value.Attachment!.FileName.Should().Be("Reservationsbestaetigung_15.12.2026_150-00123-A1.pdf");
    }

    [Fact]
    public async Task Changed_reservation_is_an_adjustment_in_subject_and_file_and_a_reservation_for_the_disposition_wr_p52()
    {
        _confirmations.RenderAsync(default, default, default, default!, default)
            .ReturnsForAnyArgs(Result.Ok(new WmsPdf(" ", Pdf)));

        var confirmation = await Composer().ComposeAsync(Order(PortalNotificationKind.Confirmation, PortalNotificationVariant.ReservationChange), CancellationToken.None);
        var notice = await Composer().ComposeAsync(Order(PortalNotificationKind.DispositionNotice, PortalNotificationVariant.ReservationChange), CancellationToken.None);

        // Original BL:1108-1119 und :1172-1180: blnUpd übersteuert Status 14 bei Datei und Titel, der Betreff trägt beides.
        confirmation.Value.Subject.Should().Be("Anpassung Reservation Bestätigung Auftrag 150-00123 / Umzug Büro 3. Stock");
        confirmation.Value.Attachment!.FileName.Should().Be("Aenderungsbestaetigung_15.12.2026_150-00123-A1.pdf");
        await _confirmations.Received(1).RenderAsync(PortalOrderTestKit.OrderId, PortalOrderTestKit.TaskId, WmsConfirmationKind.Change, Arg.Any<string>(), Arg.Any<CancellationToken>());
        notice.Value.Subject.Should().Be("Reservation 150-00123 im Portal!");
        notice.Value.HtmlBody.Should().Contain("Die Reservation mit der Nummer 150-00123").And.Contain("mutiert");
    }

    [Fact]
    public async Task Urgent_mails_carry_sofort_exactly_once_wf_p06()
    {
        var mail = await Composer().ComposeAsync(Order(PortalNotificationKind.Confirmation, PortalNotificationVariant.New, urgent: true), CancellationToken.None);

        mail.Value.Subject.Should().StartWith("Sofort! ");
        CountOf(mail.Value.Subject, "Sofort!").Should().Be(1);
        CountOf(mail.Value.HtmlBody, "Sofort!").Should().Be(1);
    }

    [Fact]
    public async Task Disposition_notice_goes_to_the_disposition_with_a_copy_to_the_responsible_user_wf_p21()
    {
        var mail = await Composer().ComposeAsync(Order(PortalNotificationKind.DispositionNotice, PortalNotificationVariant.Change), CancellationToken.None);

        mail.Value.To.Should().Equal(Disposition);
        mail.Value.Cc.Should().Equal("sb@example.ch");
        mail.Value.Attachment.Should().BeNull();
        mail.Value.HtmlBody.Should().Contain("mutiert").And.Contain("im Dossier 226.11.04.003 ").And.NotContain("2261104003");
    }

    [Fact]
    public async Task Deletion_of_a_reservation_says_reservation_and_goes_to_recipients_and_disposition_wf_p04()
    {
        ClientSettings(["bestaetigung@example.ch"], null);

        var mail = await Composer().ComposeAsync(Order(PortalNotificationKind.DeletionNotice, PortalNotificationVariant.Reservation), CancellationToken.None);

        mail.Value.Subject.Should().StartWith("Reservation 150-00123");
        mail.Value.To.Should().Equal("bestaetigung@example.ch", Disposition);
        mail.Value.Cc.Should().Equal("sb@example.ch", "anna@example.ch");
        mail.Value.HtmlBody.Should().Contain("Die Reservation").And.Contain("im Dossier 226.11.04.003 ");
    }

    [Theory]
    [InlineData(PortalNotificationKind.Confirmation)]
    [InlineData(PortalNotificationKind.DispositionNotice)]
    [InlineData(PortalNotificationKind.DeletionNotice)]
    public async Task The_subject_has_no_line_breaks_or_control_characters(PortalNotificationKind kind)
    {
        var mail = await Composer().ComposeAsync(Order(kind, PortalNotificationVariant.Change, title: "Umzug\r\nBüro\t3.\x2028Stock"), CancellationToken.None);

        PortalMailSubjects.HasLineBreakOrControl(mail.Value.Subject).Should().BeFalse();
        mail.Value.Subject.Should().NotContain("  ");
    }

    [Fact]
    public async Task The_confirmation_subject_keeps_the_title_on_one_line()
    {
        var mail = await Composer().ComposeAsync(
            Order(PortalNotificationKind.Confirmation, PortalNotificationVariant.New, title: "Umzug\r\nBüro"), CancellationToken.None);

        mail.Value.Subject.Should().Be("Bestätigung Auftrag 150-00123 / Umzug Büro");
    }

    [Fact]
    public async Task A_long_title_is_cut_so_that_the_mail_service_takes_the_subject()
    {
        var mail = await Composer().ComposeAsync(
            Order(PortalNotificationKind.Confirmation, PortalNotificationVariant.ReservationChange, urgent: true, title: new string('x', 255)), CancellationToken.None);

        mail.Value.Subject.Length.Should().Be(PortalMailSubjects.MaxLength);
        mail.Value.Subject.Should().StartWith("Sofort! Anpassung Reservation Bestätigung Auftrag 150-00123 / x");
    }

    [Fact]
    public void Cleaning_the_subject_keeps_surrogate_pairs_whole()
    {
        var subject = new string('a', PortalMailSubjects.MaxLength - 1) + "\xD83D\xDE9A";

        var cleaned = PortalMailSubjects.Clean(subject);

        cleaned.Should().Be(new string('a', PortalMailSubjects.MaxLength - 1));
    }

    [Fact]
    public async Task Order_mails_without_any_recipient_fail_with_no_recipient()
    {
        _settings.DispositionMail = string.Empty;

        var mail = await Composer().ComposeAsync(Order(PortalNotificationKind.DispositionNotice, PortalNotificationVariant.New), CancellationToken.None);

        PortalMailCodes.Of(mail, "x").Should().Be(PortalMailCodes.NoRecipient);
    }

    [Fact]
    public async Task Invitation_creates_the_link_only_when_sending_wr_p57()
    {
        var account = Account();
        ClientSettings([], null);
        _links.CreateLinkAsync(account.Id, PortalTokenPurpose.Invitation, Arg.Any<CancellationToken>()).Returns(Result.Ok("https://portal.example.ch/einladung#abc"));

        var mail = await Composer().ComposeAsync(AccountMail(PortalNotificationKind.Invitation, account), CancellationToken.None);

        mail.Value.To.Should().Equal("kunde@example.ch");
        mail.Value.Subject.Should().Be(PortalMailBodies.InvitationSubject);
        mail.Value.HtmlBody.Should().Contain("https://portal.example.ch/einladung#abc").And.Contain("72 Stunden");
    }

    [Theory]
    [InlineData(PortalNotificationKind.Invitation)]
    [InlineData(PortalNotificationKind.PasswordChanged)]
    public async Task Account_mails_of_a_locked_client_are_obsolete(PortalNotificationKind kind)
    {
        var account = Account();
        var locked = PortalClientSettings.Create(PortalOrderTestKit.ClientId);
        _clientSettings.GetByClientAsync(PortalOrderTestKit.ClientId, Arg.Any<CancellationToken>()).Returns(locked);

        var mail = await Composer().ComposeAsync(AccountMail(kind, account), CancellationToken.None);

        PortalMailCodes.Of(mail, "x").Should().Be(PortalMailCodes.Obsolete);
        await _links.DidNotReceiveWithAnyArgs().CreateLinkAsync(default, default, default);
    }

    [Fact]
    public async Task Account_mails_of_a_client_without_portal_settings_are_obsolete()
    {
        var account = Account();

        var mail = await Composer().ComposeAsync(AccountMail(PortalNotificationKind.Invitation, account), CancellationToken.None);

        PortalMailCodes.Of(mail, "x").Should().Be(PortalMailCodes.Obsolete);
        await _links.DidNotReceiveWithAnyArgs().CreateLinkAsync(default, default, default);
    }

    [Fact]
    public async Task Password_reset_for_an_account_that_is_not_active_is_obsolete()
    {
        var account = Account();

        var mail = await Composer().ComposeAsync(AccountMail(PortalNotificationKind.PasswordReset, account), CancellationToken.None);

        PortalMailCodes.Of(mail, "x").Should().Be(PortalMailCodes.Obsolete);
        await _links.DidNotReceiveWithAnyArgs().CreateLinkAsync(default, default, default);
    }

    [Fact]
    public async Task Mails_to_a_deactivated_account_are_obsolete()
    {
        var account = Account();
        _ = account.Deactivate();

        var mail = await Composer().ComposeAsync(AccountMail(PortalNotificationKind.PasswordChanged, account), CancellationToken.None);

        PortalMailCodes.Of(mail, "x").Should().Be(PortalMailCodes.Obsolete);
    }

    [Fact]
    public void Addresses_are_split_checked_and_unique()
    {
        PortalMailAddresses.Valid(["a@example.ch; B@example.ch", "keine-adresse", "b@example.ch", null])
            .Should().Equal("a@example.ch", "B@example.ch");
    }

    [Fact]
    public void Mail_text_never_appears_in_the_description_of_a_mail()
    {
        var mail = new PortalMail(["a@example.ch"], [], "Geheimer Betreff", "<p>Inhalt</p>", null);

        mail.ToString().Should().NotContain("a@example.ch").And.NotContain("Geheimer").And.NotContain("Inhalt");
    }

    private static int CountOf(string text, string part) => (text.Length - text.Replace(part, string.Empty, StringComparison.Ordinal).Length) / part.Length;

    private static PortalNotification Order(PortalNotificationKind kind, PortalNotificationVariant variant, bool urgent = false, string? title = null) =>
        PortalNotification.ForOrder(
            PortalOrderTestKit.TenantId,
            PortalOrderTestKit.ClientId,
            kind,
            variant,
            urgent,
            PortalOrderTestKit.OrderId,
            PortalOrderTestKit.TaskId,
            PortalOrderTestKit.AccountId,
            new PortalNotificationSnapshot("150-00123", 1, title ?? "Umzug Büro 3. Stock", 2261104003L, "anna@example.ch", PortalOrderTestKit.Today, PortalOrderTestKit.ResponsibleId),
            PortalOrderTestKit.Now);

    private PortalNotification AccountMail(PortalNotificationKind kind, PortalAccount account)
    {
        _accounts.GetAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);
        return PortalNotification.ForAccount(PortalOrderTestKit.TenantId, PortalOrderTestKit.ClientId, kind, account.Id, PortalOrderTestKit.Now);
    }

    private static PortalAccount Account() => PortalAccount.Invite(
        PortalOrderTestKit.ClientId,
        new PortalRoleId(Guid.Parse("0190a000-0000-7000-8000-0000000000aa")),
        "kunde@example.ch",
        PortalContactData.Empty with { FirstName = "Hans", LastName = "Kunde" },
        false,
        PortalOrderTestKit.Now,
        "muster");

    private void ClientSettings(IReadOnlyList<string> recipients, string? text)
    {
        var settings = PortalClientSettings.Create(PortalOrderTestKit.ClientId);
        settings.Update(true, recipients, text, false);
        _clientSettings.GetByClientAsync(PortalOrderTestKit.ClientId, Arg.Any<CancellationToken>()).Returns(settings);
    }

    private PortalMailComposer Composer() =>
        new(_clientSettings, _accounts, _staff, _links, _confirmations, _settings, new PortalTestClock(PortalOrderTestKit.Now));
}
