using FluentAssertions;
using Helios.Modules.Disposition.Domain.AgencyOrders;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Disposition.Tests.AgencyOrders;

/// <summary>Aggregat <see cref="AgencyOrder"/> (Entwurf Disposition 3.2): Anlegen, Bemerkungen, Arbeitspapiere, Statusmodell, Übernahme.</summary>
public sealed class AgencyOrderTests
{
    private static readonly Guid Agency = Guid.Parse("d5000000-0000-4000-8000-000000000001");
    private static readonly Guid Department = Guid.Parse("d5000000-0000-4000-8000-000000000002");
    private static readonly Guid User = Guid.Parse("d5000000-0000-4000-8000-000000000003");
    private static readonly Guid OrderA = Guid.Parse("d5000000-0000-4000-8000-000000000004");
    private static readonly Guid TaskA = Guid.Parse("d5000000-0000-4000-8000-000000000005");
    private static readonly Guid TaskB = Guid.Parse("d5000000-0000-4000-8000-000000000006");
    private static readonly DateOnly Day = new(2026, 11, 30);

    private static AgencyOrder NewOrder() => AgencyOrder.Create(AgencyOrderId.New(), Agency, Day, Department);

    [Fact]
    public void Eine_neue_Bestellung_ist_bereit_und_traegt_weder_Vermerk_noch_Papiere()
    {
        var order = NewOrder();

        order.Status.Should().Be(AgencyOrderRules.Ready);
        order.IsSent.Should().BeFalse();
        order.SendNote.Should().BeEmpty();
        order.Remarks.Should().BeEmpty();
        order.SentAt.Should().BeNull();
        order.Papers.Should().BeEmpty();
        order.LegacyId.Should().BeNull();
    }

    [Fact]
    public void Ohne_Agentur_Bereich_oder_Tag_entsteht_keine_Bestellung()
    {
        var withoutAgency = () => AgencyOrder.Create(AgencyOrderId.New(), Guid.Empty, Day, Department);
        var withoutDepartment = () => AgencyOrder.Create(AgencyOrderId.New(), Agency, Day, Guid.Empty);
        var withoutDay = () => AgencyOrder.Create(AgencyOrderId.New(), Agency, default, Department);
        var withoutId = () => AgencyOrder.Create(AgencyOrderId.Empty, Agency, Day, Department);

        withoutAgency.Should().Throw<ArgumentException>();
        withoutDepartment.Should().Throw<ArgumentException>();
        withoutDay.Should().Throw<ArgumentException>();
        withoutId.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Bemerkungen_werden_bereinigt_und_zaehlen_nur_bei_Aenderung()
    {
        var order = NewOrder();

        order.ChangeRemarks("<p onclick=\"x()\">Bitte <strong>pünktlich</strong></p><script>alert(1)</script>");
        var revision = order.Revision;
        order.ChangeRemarks(order.Remarks);

        order.Remarks.Should().Contain("<strong>pünktlich</strong>").And.NotContain("onclick").And.NotContain("<script");
        order.Revision.Should().Be(revision, "derselbe Text ändert nichts");
    }

    [Fact]
    public void Leere_Bemerkungen_sind_ein_leerer_Text()
    {
        var order = NewOrder();
        order.ChangeRemarks("<p>Text</p>");

        order.ChangeRemarks("<p>  </p>");

        order.Remarks.Should().BeEmpty();
    }

    [Fact]
    public void Arbeitspapiere_entstehen_je_Etappe_und_behalten_ihre_Identitaet()
    {
        var order = NewOrder();
        order.SetPapers([new AgencyOrderPaperData(OrderA, TaskA, " 300-00012-A1 ", false), new AgencyOrderPaperData(OrderA, TaskB, "300-00012-A2", true)]);
        var first = order.Papers.Single(paper => paper.TaskId == TaskA);
        var revision = order.Revision;

        order.SetPapers([new AgencyOrderPaperData(OrderA, TaskA, "300-00012-A1", true)]);

        order.Papers.Should().ContainSingle();
        order.Papers[0].Id.Should().Be(first.Id, "das Papier der Etappe bleibt dasselbe");
        order.Papers[0].IsIncluded.Should().BeTrue();
        order.Papers[0].Label.Should().Be("300-00012-A1");
        order.Revision.Should().BeGreaterThan(revision, "eine Änderung nur an den Papieren wechselt die Versionsmarke");
    }

    [Fact]
    public void Unveraenderte_Arbeitspapiere_zaehlen_nicht_als_Aenderung()
    {
        var order = NewOrder();
        order.SetPapers([new AgencyOrderPaperData(OrderA, TaskA, "300-00012-A1", true)]);
        var revision = order.Revision;

        order.SetPapers([new AgencyOrderPaperData(OrderA, TaskA, "300-00012-A1", true)]);

        order.Revision.Should().Be(revision);
    }

    [Fact]
    public void Zwei_Papiere_derselben_Etappe_sind_nicht_zulaessig()
    {
        var order = NewOrder();

        var act = () => order.SetPapers([new AgencyOrderPaperData(OrderA, TaskA, "a", true), new AgencyOrderPaperData(OrderA, TaskA, "b", false)]);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AgencyOrder.PapersRule);
    }

    [Fact]
    public void Ein_Papier_ohne_Etappe_ist_nicht_zulaessig()
    {
        var order = NewOrder();

        var act = () => order.SetPapers([new AgencyOrderPaperData(OrderA, Guid.Empty, "a", true)]);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AgencyOrder.PapersRule);
    }

    [Fact]
    public void Gelungener_Versand_setzt_54_und_den_Vermerk_in_Ortszeit_R43()
    {
        var order = NewOrder();
        var at = new DateTimeOffset(2026, 11, 26, 14, 5, 0, TimeSpan.FromHours(1));

        order.MarkSent(at, User);

        order.Status.Should().Be(AgencyOrderRules.Sent);
        order.IsSent.Should().BeTrue();
        order.SendNote.Should().Be("Versendet am 26.11.2026 14:05");
        order.SentAt.Should().Be(new DateTimeOffset(2026, 11, 26, 13, 5, 0, TimeSpan.Zero));
        order.SentAt!.Value.Offset.Should().Be(TimeSpan.Zero, "gespeichert wird in UTC");
        order.SentByUserId.Should().Be(User);
    }

    [Fact]
    public void Gescheiterter_Versand_setzt_9_und_einen_einzeiligen_Fehlervermerk_R43()
    {
        var order = NewOrder();

        order.MarkFailed("SMTP Error:\r\nMailbox 'x' unavailable\r\nStatusCode: 550");

        order.Status.Should().Be(AgencyOrderRules.Failed);
        order.SendNote.Should().Be("Fehler: SMTP Error: Mailbox 'x' unavailable StatusCode: 550", "ein Hochkomma schadet nicht mehr (F-08)");
        order.SentAt.Should().BeNull();
    }

    [Fact]
    public void Ein_sehr_langer_Fehlertext_wird_auf_die_Hoechstlaenge_gekuerzt()
    {
        var order = NewOrder();

        order.MarkFailed(new string('x', 5000));

        order.SendNote.Length.Should().Be(AgencyOrder.SendNoteMaxLength);
    }

    [Fact]
    public void Nach_einem_Fehler_hebt_der_naechste_gelungene_Versand_auf_54_und_ein_Fehler_nach_Versand_zeigt_9()
    {
        var order = NewOrder();
        var first = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.FromHours(1));

        order.MarkFailed("kein Server");
        order.MarkSent(first, User);
        order.Status.Should().Be(AgencyOrderRules.Sent);

        order.MarkFailed("Postfach voll");

        order.Status.Should().Be(AgencyOrderRules.Failed);
        order.SendNote.Should().Be("Fehler: Postfach voll");
        order.SentAt.Should().Be(first.ToUniversalTime(), "der Zeitpunkt des letzten gelungenen Versands bleibt stehen");
        order.SentByUserId.Should().Be(User);
    }

    [Fact]
    public void Die_Uebernahme_stellt_Status_Vermerk_und_Papiere_des_Altsystems_her()
    {
        var sentAt = new DateTimeOffset(2021, 3, 4, 15, 30, 0, TimeSpan.FromHours(1));

        var order = AgencyOrder.Restore(
            AgencyOrderId.New(), Agency, Day, Department, AgencyOrderRules.Sent, "Versendet am\r\n04.03.2021  15:30", sentAt, User, "<p>Bitte anrufen</p>",
            [new AgencyOrderPaperData(OrderA, TaskA, "300-00012-A1", true, 77)], legacyId: 4711);

        order.LegacyId.Should().Be(4711);
        order.Status.Should().Be(AgencyOrderRules.Sent);
        order.SendNote.Should().Be("Versendet am\n04.03.2021  15:30", "der Wortlaut bleibt, nur die Zeilenenden sind vereinheitlicht");
        order.SentAt.Should().Be(sentAt.ToUniversalTime());
        order.SentByUserId.Should().Be(User);
        order.Remarks.Should().Contain("Bitte anrufen");
        order.Papers.Should().ContainSingle().Which.LegacyId.Should().Be(77);
        order.Revision.Should().Be(0);
    }

    [Fact]
    public void Die_Uebernahme_lehnt_einen_unbekannten_Status_ab()
    {
        var act = () => AgencyOrder.Restore(AgencyOrderId.New(), Agency, Day, Department, 2, null, null, null, null, [], 1);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AgencyOrder.UnknownStatusRule);
    }

    [Fact]
    public void Nachfuehren_aus_dem_Altsystem_zaehlt_nur_bei_Aenderung()
    {
        var order = AgencyOrder.Restore(
            AgencyOrderId.New(), Agency, Day, Department, AgencyOrderRules.Ready, "noch nicht gesendet", null, null, null,
            [new AgencyOrderPaperData(OrderA, TaskA, "300-00012-A1", false, 77)], 4711);

        order.ApplyLegacy(AgencyOrderRules.Ready, "noch nicht gesendet ", null, null, string.Empty, [new AgencyOrderPaperData(OrderA, TaskA, "300-00012-A1", false, 77)]);
        order.Revision.Should().Be(0, "nichts hat sich geändert");

        order.ApplyLegacy(AgencyOrderRules.Failed, "Fehler:\r\nkein Server", null, null, string.Empty, [new AgencyOrderPaperData(OrderA, TaskA, "300-00012-A1", true, 77)]);

        order.Revision.Should().Be(1);
        order.Status.Should().Be(AgencyOrderRules.Failed);
        order.Papers.Should().ContainSingle().Which.IsIncluded.Should().BeTrue();
    }
}
