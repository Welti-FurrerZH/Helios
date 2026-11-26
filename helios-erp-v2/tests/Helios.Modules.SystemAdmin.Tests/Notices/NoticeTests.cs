using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Notices;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.SystemAdmin.Tests.Notices;

public sealed class NoticeTests
{
    private static readonly DateOnly Date = new(2026, 11, 12);

    private static Notice Create(
        string? title = "Betriebsferien",
        string? text = "Das Büro bleibt geschlossen.",
        int sortOrder = 10,
        bool isActive = true,
        DateOnly? issueDate = null) =>
        Notice.Create(NoticeId.New(), issueDate ?? Date, title, text, sortOrder, isActive);

    [Fact]
    public void Create_uebernimmt_die_Angaben_und_entfernt_Leerraum_am_Rand()
    {
        var id = NoticeId.New();

        var notice = Notice.Create(id, Date, "  Betriebsferien ", "\n Das Büro bleibt geschlossen.  \n", 20, isActive: true, legacyId: 7);

        notice.Id.Should().Be(id);
        notice.IssueDate.Should().Be(Date);
        notice.Title.Should().Be("Betriebsferien");
        notice.Text.Should().Be("Das Büro bleibt geschlossen.");
        notice.SortOrder.Should().Be(20);
        notice.IsActive.Should().BeTrue();
        notice.LegacyId.Should().Be(7);
        notice.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_lehnt_leere_Id_ab()
    {
        var act = () => Notice.Create(NoticeId.Empty, Date, "Titel", null, 0, true);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n\t")]
    public void Titel_ist_erforderlich(string? title)
    {
        var act = () => Create(title: title);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.notice.title_invalid");
    }

    [Fact]
    public void Titel_ist_auf_die_Hoechstlaenge_begrenzt()
    {
        var longest = new string('a', Notice.TitleMaxLength);

        Create(title: longest).Title.Should().HaveLength(Notice.TitleMaxLength);
        var act = () => Create(title: longest + "a");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.notice.title_invalid");
    }

    [Fact]
    public void Titel_ist_einzeilig()
    {
        var notice = Create(title: "Betriebs-\r\nferien\t2026");

        notice.Title.Should().Be("Betriebs-  ferien 2026");
    }

    [Fact]
    public void Text_darf_leer_sein()
    {
        Create(text: null).Text.Should().BeEmpty();
        Create(text: "  \n ").Text.Should().BeEmpty();
    }

    [Fact]
    public void Text_behaelt_Zeilenumbrueche_und_vereinheitlicht_sie()
    {
        var notice = Create(text: "Zeile 1\r\nZeile 2\rZeile 3\n\n\tEingerückt");

        notice.Text.Should().Be("Zeile 1\nZeile 2\nZeile 3\n\n\tEingerückt");
    }

    [Fact]
    public void Text_behaelt_Markup_als_Zeichen_und_entfernt_Steuerzeichen()
    {
        // Der Text wird nirgends als HTML ausgegeben; die Zeichen bleiben, wie sie eingegeben wurden.
        var notice = Create(text: "<script>alert(1)</script>\0 & <b>fett</b>\u0007");

        notice.Text.Should().Be("<script>alert(1)</script> & <b>fett</b>");
    }

    [Fact]
    public void Text_ist_auf_die_Hoechstlaenge_begrenzt()
    {
        var longest = new string('x', Notice.TextMaxLength);

        Create(text: longest).Text.Should().HaveLength(Notice.TextMaxLength);
        var act = () => Create(text: longest + "x");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.notice.text_too_long");
    }

    [Fact]
    public void Datum_ist_erforderlich()
    {
        var act = () => Notice.Create(NoticeId.New(), default, "Titel", null, 0, true);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.notice.issue_date_required");
    }

    [Fact]
    public void Change_aendert_alle_Angaben()
    {
        var notice = Create();

        notice.Change(Date.AddDays(3), " Neuer Titel ", "Neuer Text", -5, isActive: false);

        notice.IssueDate.Should().Be(Date.AddDays(3));
        notice.Title.Should().Be("Neuer Titel");
        notice.Text.Should().Be("Neuer Text");
        notice.SortOrder.Should().Be(-5);
        notice.IsActive.Should().BeFalse();
    }

    [Fact]
    public void Change_laesst_die_Mitteilung_nach_einem_Fehler_unveraendert()
    {
        var notice = Create();

        var act = () => notice.Change(Date.AddDays(3), "Neuer Titel", new string('x', Notice.TextMaxLength + 1), 99, isActive: false);

        act.Should().Throw<BusinessRuleViolationException>();
        notice.IssueDate.Should().Be(Date);
        notice.Title.Should().Be("Betriebsferien");
        notice.Text.Should().Be("Das Büro bleibt geschlossen.");
        notice.SortOrder.Should().Be(10);
        notice.IsActive.Should().BeTrue();
    }

    [Theory]
    [InlineData(true, -1, true)]
    [InlineData(true, 0, true)]
    [InlineData(true, 1, true)]
    [InlineData(false, -1, false)]
    [InlineData(false, 0, false)]
    public void Sichtbar_ist_jede_aktive_Mitteilung_unabhaengig_vom_Datum_wie_im_Original(bool isActive, int issueDateOffsetDays, bool expected)
    {
        var notice = Create(isActive: isActive, issueDate: Date.AddDays(issueDateOffsetDays));

        notice.IsVisibleOn(Date).Should().Be(expected);
    }
}
