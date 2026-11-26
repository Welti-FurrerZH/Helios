using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.SystemAdmin.Tests.Departments;

public sealed class DepartmentTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private static DepartmentSettings Settings(int number = 3, string? abbreviation = "ZH", string? name = "Umzug Zürich") =>
        new(number, abbreviation, name);

    private static DepartmentTexts Texts(string prefix) =>
        new($"{prefix} Kopf", $"{prefix} AGB", $"{prefix} Fuss", $"{prefix} Name", $"{prefix} Ort", $"{prefix} Bemerkung");

    private static Department NewDepartment() => Department.Create(DepartmentId.New(), Settings());

    // ---- Anlegen und Ändern ------------------------------------------------

    [Fact]
    public void Create_uebernimmt_alle_Angaben_und_kuerzt_Leerraum_am_Rand()
    {
        var department = Department.Create(
            DepartmentId.New(),
            new DepartmentSettings(
                7,
                " LU ",
                "  Lager Luzern ",
                IsSchedulingDepartment: true,
                Email: " lager@example.ch ",
                PriceListLegacyId: 12,
                DocumentPath: @" \\server\dok ",
                TemplatePath: @"\\server\vorlagen",
                SavePath: @"\\server\ablage",
                FirstPageTray: "Fach 1",
                OtherPagesTray: "Fach 2",
                HighValueQuotationText: " Bitte Anzahlung beachten. "),
            legacyId: 41);

        department.Number.Should().Be(7);
        department.Abbreviation.Should().Be("LU");
        department.Name.Should().Be("Lager Luzern");
        department.IsSchedulingDepartment.Should().BeTrue();
        department.Email.Should().Be("lager@example.ch");
        department.PriceListLegacyId.Should().Be(12);
        department.DocumentPath.Should().Be(@"\\server\dok");
        department.TemplatePath.Should().Be(@"\\server\vorlagen");
        department.SavePath.Should().Be(@"\\server\ablage");
        department.FirstPageTray.Should().Be("Fach 1");
        department.OtherPagesTray.Should().Be("Fach 2");
        department.HighValueQuotationText.Should().Be("Bitte Anzahlung beachten.");
        department.LegacyId.Should().Be(41);
        department.Revision.Should().Be(0);
        department.Branches.Should().BeEmpty();
        department.Locations.Should().BeEmpty();
    }

    [Fact]
    public void Create_laesst_einen_leeren_Namen_zu_damit_Altdaten_uebernommen_werden_koennen()
    {
        var department = Department.Create(DepartmentId.New(), new DepartmentSettings(0, null, null));

        department.Name.Should().BeEmpty();
        department.Abbreviation.Should().BeEmpty();
    }

    [Fact]
    public void Create_lehnt_eine_leere_Id_ab()
    {
        var act = () => Department.Create(DepartmentId.Empty, Settings());

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Eine_negative_Nummer_wird_abgelehnt()
    {
        var act = () => Department.Create(DepartmentId.New(), Settings(number: -1));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.department.number_negative");
    }

    [Fact]
    public void Zu_lange_Angaben_werden_abgelehnt()
    {
        var tooLongName = () => Department.Create(DepartmentId.New(), Settings(name: new string('x', Department.NameMaxLength + 1)));
        var tooLongAbbreviation = () => Department.Create(DepartmentId.New(), Settings(abbreviation: new string('x', Department.AbbreviationMaxLength + 1)));
        var tooLongPath = () => Department.Create(
            DepartmentId.New(),
            new DepartmentSettings(1, "A", "B", SavePath: new string('x', Department.PathMaxLength + 1)));

        tooLongName.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.department.name_too_long");
        tooLongAbbreviation.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.department.abbreviation_too_long");
        tooLongPath.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.department.path_too_long");
    }

    [Fact]
    public void Eine_Preisliste_mit_Schluessel_0_oder_kleiner_wird_abgelehnt()
    {
        var act = () => Department.Create(DepartmentId.New(), new DepartmentSettings(1, "A", "B", PriceListLegacyId: 0));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.department.price_list_invalid");
    }

    [Fact]
    public void Change_ersetzt_die_Angaben_und_erhoeht_die_Revision()
    {
        var department = NewDepartment();

        department.Change(new DepartmentSettings(4, "BE", "Umzug Bern", IsSchedulingDepartment: true), null);

        department.Number.Should().Be(4);
        department.Abbreviation.Should().Be("BE");
        department.Name.Should().Be("Umzug Bern");
        department.IsSchedulingDepartment.Should().BeTrue();
        department.Revision.Should().Be(1);
    }

    [Fact]
    public void Eine_abgelehnte_Aenderung_laesst_den_Bereich_unberuehrt()
    {
        var department = NewDepartment();

        var act = () => department.Change(new DepartmentSettings(9, "XX", new string('x', Department.NameMaxLength + 1)), null);

        act.Should().Throw<BusinessRuleViolationException>();
        department.Number.Should().Be(3);
        department.Abbreviation.Should().Be("ZH");
        department.Name.Should().Be("Umzug Zürich");
        department.Revision.Should().Be(0);
    }

    // ---- Texte je Sprache --------------------------------------------------

    [Fact]
    public void Texte_stehen_je_Sprache_und_fallen_feldweise_auf_Deutsch_zurueck()
    {
        var texts = new Dictionary<LanguageCode, DepartmentTexts>
        {
            [LanguageCode.De] = Texts("de"),
            [LanguageCode.Fr] = new DepartmentTexts("fr Kopf", string.Empty, string.Empty, "fr Name", string.Empty, string.Empty),
        };
        var department = Department.Create(DepartmentId.New(), Settings(), texts);

        department.DocumentHeader.Should().Be("de Kopf");
        department.Terms.Should().Be("de AGB");
        department.OwnTextsIn(LanguageCode.De).Should().Be(Texts("de"));

        var ownFrench = department.OwnTextsIn(LanguageCode.Fr);
        ownFrench.DocumentHeader.Should().Be("fr Kopf");
        ownFrench.Terms.Should().BeEmpty();
        ownFrench.PrintName.Should().Be("fr Name");

        var french = department.TextsIn(LanguageCode.Fr);
        french.DocumentHeader.Should().Be("fr Kopf");
        french.Terms.Should().Be("de AGB", "ohne französischen Text gilt der deutsche");
        french.PrintName.Should().Be("fr Name");
        french.City.Should().Be("de Ort");

        department.OwnTextsIn(LanguageCode.It).IsEmpty.Should().BeTrue();
        department.TextsIn(LanguageCode.It).Should().Be(Texts("de"));
    }

    [Fact]
    public void Change_ersetzt_die_Texte_als_Ganzes()
    {
        var department = Department.Create(
            DepartmentId.New(),
            Settings(),
            new Dictionary<LanguageCode, DepartmentTexts> { [LanguageCode.De] = Texts("de"), [LanguageCode.En] = Texts("en") });

        department.Change(Settings(), new Dictionary<LanguageCode, DepartmentTexts> { [LanguageCode.De] = Texts("neu") });

        department.OwnTextsIn(LanguageCode.De).Should().Be(Texts("neu"));
        department.OwnTextsIn(LanguageCode.En).IsEmpty.Should().BeTrue("eine nicht mitgegebene Sprache verliert ihre Texte");
        department.TextTranslations.Should().BeEmpty();
    }

    [Fact]
    public void Ein_zu_langer_Text_wird_mit_der_Sprache_gemeldet()
    {
        var texts = new Dictionary<LanguageCode, DepartmentTexts>
        {
            [LanguageCode.It] = DepartmentTexts.Empty with { City = new string('x', Department.CityMaxLength + 1) },
        };

        var act = () => Department.Create(DepartmentId.New(), Settings(), texts);

        var exception = act.Should().Throw<BusinessRuleViolationException>().Which;
        exception.Rule.Should().Be("systemadmin.department.text_too_long");
        exception.Message.Should().Contain("(it)");
    }

    [Fact]
    public void Die_Rechnung_druckt_die_Bemerkungen_und_ersatzweise_den_Text_fuer_grosse_Offerten()
    {
        var withRemarks = Department.Create(
            DepartmentId.New(),
            new DepartmentSettings(1, "A", "B", HighValueQuotationText: "Ersatz"),
            new Dictionary<LanguageCode, DepartmentTexts> { [LanguageCode.De] = DepartmentTexts.Empty with { Remarks = "Bemerkung" } });
        var withoutRemarks = Department.Create(DepartmentId.New(), new DepartmentSettings(1, "A", "B", HighValueQuotationText: "Ersatz"));

        withRemarks.InvoiceRemarksIn(LanguageCode.De).Should().Be("Bemerkung");
        withRemarks.InvoiceRemarksIn(LanguageCode.En).Should().Be("Bemerkung", "ohne englischen Text gilt der deutsche");
        withoutRemarks.InvoiceRemarksIn(LanguageCode.De).Should().Be("Ersatz");
    }

    // ---- Sparten -----------------------------------------------------------

    [Fact]
    public void Sparten_lassen_sich_hinzufuegen_aendern_und_loeschen()
    {
        var department = NewDepartment();

        var branch = department.AddBranch(DepartmentBranchId.New(), 12, " Inland ", " Notiz ", legacyId: 77);
        department.ChangeBranch(branch.Id, 13, "Ausland", null);

        branch.Number.Should().Be(13);
        branch.Name.Should().Be("Ausland");
        branch.Notes.Should().BeEmpty();
        branch.LegacyId.Should().Be(77);
        department.Revision.Should().Be(2);

        department.RemoveBranch(branch.Id, Now, "tester");

        branch.IsDeleted.Should().BeTrue();
        branch.DeletedAt.Should().Be(Now);
        branch.DeletedBy.Should().Be("tester");
        department.Branches.Should().ContainSingle("gelöschte Sparten bleiben als Historie erhalten");
        department.ActiveBranches.Should().BeEmpty();
        department.Revision.Should().Be(3);
    }

    [Fact]
    public void Eine_geloeschte_oder_unbekannte_Sparte_laesst_sich_nicht_aendern()
    {
        var department = NewDepartment();
        var branch = department.AddBranch(DepartmentBranchId.New(), 1, "Inland", null);
        department.RemoveBranch(branch.Id, Now, "tester");

        var changeDeleted = () => department.ChangeBranch(branch.Id, 2, "Ausland", null);
        var removeUnknown = () => department.RemoveBranch(DepartmentBranchId.New(), Now, "tester");

        changeDeleted.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.department.branch_not_found");
        removeUnknown.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.department.branch_not_found");
    }

    [Fact]
    public void Eine_Sparte_mit_negativer_Nummer_oder_derselben_Id_wird_abgelehnt()
    {
        var department = NewDepartment();
        var branch = department.AddBranch(DepartmentBranchId.New(), 1, "Inland", null);

        var negative = () => department.AddBranch(DepartmentBranchId.New(), -1, "Ausland", null);
        var duplicate = () => department.AddBranch(branch.Id, 2, "Ausland", null);

        negative.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.department.branch_number_negative");
        duplicate.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.department.branch_duplicate");
        department.Branches.Should().ContainSingle();
    }

    [Fact]
    public void Zwei_Sparten_duerfen_dieselbe_Nummer_tragen_wie_im_Altsystem()
    {
        var department = NewDepartment();

        department.AddBranch(DepartmentBranchId.New(), 1, "Inland", null);
        department.AddBranch(DepartmentBranchId.New(), 1, "Ausland", null);

        department.ActiveBranches.Should().HaveCount(2);
    }

    // ---- Standorte ---------------------------------------------------------

    [Fact]
    public void Standorte_lassen_sich_hinzufuegen_aendern_und_loeschen()
    {
        var department = NewDepartment();

        var location = department.AddLocation(DepartmentLocationId.New(), 1, " D1 ", " Depot Nord ", null, legacyId: 5);
        department.ChangeLocation(location.Id, 2, "D2", "Depot Süd", "Rampe 3");

        location.Number.Should().Be(2);
        location.Abbreviation.Should().Be("D2");
        location.Name.Should().Be("Depot Süd");
        location.Notes.Should().Be("Rampe 3");
        location.LegacyId.Should().Be(5);

        department.RemoveLocation(location.Id, Now, "tester");

        location.IsDeleted.Should().BeTrue();
        department.Locations.Should().ContainSingle();
        department.ActiveLocations.Should().BeEmpty();
    }

    [Fact]
    public void Ein_unbekannter_Standort_laesst_sich_nicht_aendern()
    {
        var department = NewDepartment();

        var act = () => department.ChangeLocation(DepartmentLocationId.New(), 1, null, "Depot", null);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.department.location_not_found");
    }

    [Fact]
    public void RemoveAllChildren_loescht_alle_aktiven_Sparten_und_Standorte()
    {
        var department = NewDepartment();
        var kept = department.AddBranch(DepartmentBranchId.New(), 1, "Inland", null);
        var earlier = department.AddBranch(DepartmentBranchId.New(), 2, "Ausland", null);
        department.RemoveBranch(earlier.Id, Now.AddDays(-1), "früher");
        var location = department.AddLocation(DepartmentLocationId.New(), 1, null, "Depot", null);

        department.RemoveAllChildren(Now, "tester");

        kept.IsDeleted.Should().BeTrue();
        kept.DeletedBy.Should().Be("tester");
        location.IsDeleted.Should().BeTrue();
        earlier.DeletedBy.Should().Be("früher", "bereits gelöschte Zeilen behalten ihre Angaben");
    }

    // ---- Nummernkreise des Altsystems --------------------------------------

    [Fact]
    public void Der_Offert_Zaehler_heisst_Abkuerzung_und_Jahr()
    {
        DepartmentNumberRanges.QuotationCounterName("ZH", 2026).Should().Be("ZH2026");
        DepartmentNumberRanges.QuotationCounterName(null, 2026).Should().Be("2026");
        DepartmentNumberRanges.QuotationCounterName(new string('A', 50), 2026).Should().Be(new string('A', 46) + "2026");
        DepartmentNumberRanges.FirstQuotationNumber.Should().Be(1001);
    }

    [Fact]
    public void Der_Auftrags_Zaehler_haengt_an_der_Nummer_des_Bereichs()
    {
        DepartmentNumberRanges.OrderCounterName(3).Should().Be("ORDER_NO_3");
        DepartmentNumberRanges.OrderCounterName(1000).Should().Be("ORDER_NO_*", "das Altsystem wandelt in höchstens drei Zeichen");
        DepartmentNumberRanges.OrderNumber(3, 4711).Should().Be(304_711);
        DepartmentNumberRanges.OrderNumber(0, 4711).Should().Be(4711);
        DepartmentNumberRanges.OrderNumber(3, 300_005).Should().Be(300_005, "ein Zählerstand ab dem Block gilt unverändert");
    }

    [Fact]
    public void Die_Rechnungsnummer_beginnt_mit_Jahr_Monat_Bereich_und_Sparte()
    {
        DepartmentNumberRanges.InvoiceNumberPrefix(3, 12, 2026, 11).Should().Be("2611312");
        DepartmentNumberRanges.InvoiceNumberPrefix(3, null, 2026, 1).Should().Be("26013");
        DepartmentNumberRanges.InvoiceCounterName(3, 12, 2026, 11).Should().Be("INVOICE_NO2611312");
        DepartmentNumberRanges.SupportsInvoiceNumbers(9).Should().BeTrue();
        DepartmentNumberRanges.SupportsInvoiceNumbers(10).Should().BeFalse("das Altsystem nimmt genau eine Ziffer");
    }
}
