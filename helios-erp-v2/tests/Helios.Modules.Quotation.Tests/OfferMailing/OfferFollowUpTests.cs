using FluentAssertions;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.Offers;

namespace Helios.Modules.Quotation.Tests.OfferMailing;

/// <summary>Ausgang und Protokoll des Nachfassens: Versuche, Aufgeben, Schutz gegen doppeltes Senden.</summary>
public sealed class OfferFollowUpTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    private static OfferFollowUp Entry(string subject = "Ihre Offerte, Offerte ZH2026-1001-1") =>
        OfferFollowUp.Create(
            OfferId.New(),
            "ZH2026-1001",
            OfferId.New(),
            "ZH2026-1001-1",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            5m,
            new DateOnly(2026, 11, 25),
            "fr",
            new OfferFollowUpMail("", " beat@firma.ch ", " anna@example.ch ", subject, "<p>Text</p>", null),
            "  Ohne Wert: [[TelDirekt]]  ");

    [Fact]
    public void Ein_neuer_Eintrag_ist_offen_ohne_Versuch()
    {
        var entry = Entry();

        entry.Status.Should().Be(OfferFollowUpStatus.Pending);
        entry.Attempts.Should().Be(0);
        entry.CanSend.Should().BeTrue();
        entry.Recipient.Should().Be("anna@example.ch");
        entry.ReplyTo.Should().Be("beat@firma.ch");
        entry.Language.Should().Be("fr");
        entry.Warnings.Should().Be("Ohne Wert: [[TelDirekt]]");
        entry.IsRetryDue(3).Should().BeTrue();
    }

    [Fact]
    public void Nach_dem_Versand_ist_er_gesendet_und_laesst_sich_nicht_erneut_senden()
    {
        var entry = Entry();

        entry.RecordSent(Now);

        entry.Status.Should().Be(OfferFollowUpStatus.Sent);
        entry.SentAt.Should().Be(Now);
        entry.Attempts.Should().Be(1);
        entry.CanSend.Should().BeFalse();
        entry.IsRetryDue(3).Should().BeFalse();
        var again = () => entry.RecordSent(Now);
        again.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Gescheiterte_Versuche_bleiben_offen_bis_zur_Hoechstzahl_dann_aufgegeben()
    {
        var entry = Entry();

        entry.RecordFailure(Now, "Der Mailserver ist nicht erreichbar.", maxAttempts: 2);
        entry.Status.Should().Be(OfferFollowUpStatus.Pending);
        entry.LastError.Should().Be("Der Mailserver ist nicht erreichbar.");
        entry.IsRetryDue(2).Should().BeTrue();

        entry.RecordFailure(Now.AddHours(1), "Zeitlimit.", maxAttempts: 2);
        entry.Status.Should().Be(OfferFollowUpStatus.Failed);
        entry.Attempts.Should().Be(2);
        entry.LastAttemptAt.Should().Be(Now.AddHours(1));
        entry.IsRetryDue(2).Should().BeFalse();
        entry.CanSend.Should().BeTrue("ein aufgegebener Eintrag lässt sich von Hand erneut senden");
    }

    [Fact]
    public void Aufgeben_ist_auch_vor_der_Hoechstzahl_moeglich()
    {
        var entry = Entry();

        entry.RecordFailure(Now, "Die Nachfass-Kopie ist gelöscht.", maxAttempts: 5, giveUp: true);

        entry.Status.Should().Be(OfferFollowUpStatus.Failed);
    }

    [Fact]
    public void Nach_einem_Fehlschlag_und_erfolgreichem_Versuch_ist_die_Meldung_leer()
    {
        var entry = Entry();
        entry.RecordFailure(Now, "Zeitlimit.", maxAttempts: 3);

        entry.RecordSent(Now.AddMinutes(60));

        entry.LastError.Should().BeEmpty();
        entry.Attempts.Should().Be(2);
    }

    [Fact]
    public void Ohne_Empfaenger_oder_mit_gleicher_Kopie_ist_der_Eintrag_ungueltig()
    {
        var id = OfferId.New();
        var mail = new OfferFollowUpMail("", null, "anna@example.ch", "Betreff", "", null);

        var same = () => OfferFollowUp.Create(id, "A", id, "A-1", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 5m, new DateOnly(2026, 11, 25), "de", mail, null);
        var noRecipient = () => OfferFollowUp.Create(OfferId.New(), "A", OfferId.New(), "A-1", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 5m, new DateOnly(2026, 11, 25), "de", mail with { Recipient = " " }, null);
        var tooLong = () => Entry(new string('x', OfferFollowUp.SubjectMaxLength + 1));

        same.Should().Throw<ArgumentException>();
        noRecipient.Should().Throw<ArgumentException>();
        tooLong.Should().Throw<ArgumentException>();
    }
}
