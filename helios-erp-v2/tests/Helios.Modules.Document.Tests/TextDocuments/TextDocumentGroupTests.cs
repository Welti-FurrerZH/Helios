using FluentAssertions;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Document.Tests.TextDocuments;

public sealed class TextDocumentGroupTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private static TextDocumentGroup NewGroup(Guid? departmentId = null) =>
        TextDocumentGroup.Create(TextDocumentGroupId.New(), departmentId, 10, "Offerten");

    private static TextDocumentData Data(
        string? description = "Offerte Umzug",
        string? fileName = "Offerte.dot",
        string? pathPart = "",
        string? language = "de",
        int sortOrder = 1) =>
        new(sortOrder, language, description, pathPart, fileName);

    private static string RuleOf(Action act) =>
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    // ---- Gruppe ----------------------------------------------------------

    [Fact]
    public void Create_uebernimmt_die_Angaben_und_entfernt_Leerraum_am_Rand()
    {
        var departmentId = Guid.NewGuid();

        var group = TextDocumentGroup.Create(TextDocumentGroupId.New(), departmentId, 20, "  Offerten ", legacyId: 7);

        group.DepartmentId.Should().Be(departmentId);
        group.SortOrder.Should().Be(20);
        group.Name.Should().Be("Offerten");
        group.LegacyId.Should().Be(7);
        group.Documents.Should().BeEmpty();
    }

    [Fact]
    public void Create_ohne_Id_wird_abgelehnt()
    {
        var act = () => TextDocumentGroup.Create(TextDocumentGroupId.Empty, null, 0, "Offerten");

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_ohne_Namen_wird_abgelehnt(string? name)
    {
        var act = () => { TextDocumentGroup.Create(TextDocumentGroupId.New(), null, 0, name); };

        RuleOf(act).Should().Be(TextDocumentGroup.GroupNameRequiredRule);
    }

    [Fact]
    public void Create_mit_zu_langem_Namen_wird_abgelehnt()
    {
        var name = new string('x', TextDocumentGroup.NameMaxLength + 1);

        var act = () => { TextDocumentGroup.Create(TextDocumentGroupId.New(), null, 0, name); };

        RuleOf(act).Should().Be(TextDocumentGroup.GroupNameTooLongRule);
    }

    [Fact]
    public void Create_mit_leerer_Bereichs_Id_wird_abgelehnt()
    {
        var act = () => { TextDocumentGroup.Create(TextDocumentGroupId.New(), Guid.Empty, 0, "Offerten"); };

        RuleOf(act).Should().Be(TextDocumentGroup.DepartmentInvalidRule);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(TextDocumentGroup.SortOrderMax + 1)]
    public void Create_mit_Sortierung_ausserhalb_des_Bereichs_wird_abgelehnt(int sortOrder)
    {
        var act = () => { TextDocumentGroup.Create(TextDocumentGroupId.New(), null, sortOrder, "Offerten"); };

        RuleOf(act).Should().Be(TextDocumentGroup.SortOrderInvalidRule);
    }

    [Fact]
    public void Change_aendert_Bereich_Sortierung_und_Namen()
    {
        var group = NewGroup();
        var departmentId = Guid.NewGuid();

        group.Change(departmentId, 30, "Aufträge");

        group.DepartmentId.Should().Be(departmentId);
        group.SortOrder.Should().Be(30);
        group.Name.Should().Be("Aufträge");
    }

    [Fact]
    public void Abgelehnte_Aenderung_laesst_die_Gruppe_unberuehrt()
    {
        var group = NewGroup();

        var act = () => group.Change(Guid.NewGuid(), 99, " ");

        RuleOf(act).Should().Be(TextDocumentGroup.GroupNameRequiredRule);
        group.DepartmentId.Should().BeNull();
        group.SortOrder.Should().Be(10);
        group.Name.Should().Be("Offerten");
    }

    // ---- Dokument --------------------------------------------------------

    [Fact]
    public void AddDocument_uebernimmt_und_bereinigt_die_Angaben()
    {
        var group = NewGroup();

        var document = group.AddDocument(
            TextDocumentId.New(),
            new TextDocumentData(
                5,
                " FR ",
                "  Offre déménagement ",
                " /Zürich//Offerten\\ ",
                " Offre.dot ",
                " X:\\Vorlagen\\Zürich ",
                " Schacht 1 ",
                " Schacht 2 "),
            legacyId: 42);

        document.SortOrder.Should().Be(5);
        document.Language.Should().Be("fr");
        document.Description.Should().Be("Offre déménagement");
        document.PathPart.Should().Be("Zürich\\Offerten");
        document.FileName.Should().Be("Offre.dot");
        document.SourceDirectory.Should().Be("X:\\Vorlagen\\Zürich");
        document.FirstPageTray.Should().Be("Schacht 1");
        document.OtherPagesTray.Should().Be("Schacht 2");
        document.RelativePath.Should().Be("Zürich\\Offerten\\Offre.dot");
        document.LegacyId.Should().Be(42);
        document.IsDeleted.Should().BeFalse();
        group.ActiveDocuments.Should().ContainSingle().Which.Should().BeSameAs(document);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Dokument_ohne_Sprache_gilt_fuer_alle_Sprachen(string? language)
    {
        var document = NewGroup().AddDocument(TextDocumentId.New(), Data(language: language));

        document.Language.Should().BeNull();
    }

    [Fact]
    public void Dokument_ohne_Teilpfad_liegt_im_Vorlagenpfad()
    {
        var document = NewGroup().AddDocument(TextDocumentId.New(), Data(pathPart: null));

        document.PathPart.Should().BeEmpty();
        document.RelativePath.Should().Be("Offerte.dot");
    }

    [Fact]
    public void Dokument_mit_unbekannter_Sprache_wird_abgelehnt()
    {
        var group = NewGroup();

        var act = () => { group.AddDocument(TextDocumentId.New(), Data(language: "es")); };

        RuleOf(act).Should().Be(TextDocumentGroup.LanguageInvalidRule);
        group.Documents.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Dokument_ohne_Beschreibung_wird_abgelehnt(string? description)
    {
        var act = () => { NewGroup().AddDocument(TextDocumentId.New(), Data(description: description)); };

        RuleOf(act).Should().Be(TextDocumentGroup.DescriptionRequiredRule);
    }

    [Fact]
    public void Dokument_mit_zu_langer_Beschreibung_wird_abgelehnt()
    {
        var description = new string('x', TextDocument.DescriptionMaxLength + 1);

        var act = () => { NewGroup().AddDocument(TextDocumentId.New(), Data(description: description)); };

        RuleOf(act).Should().Be(TextDocumentGroup.DescriptionTooLongRule);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Dokument_ohne_Dateinamen_wird_abgelehnt(string? fileName)
    {
        var act = () => { NewGroup().AddDocument(TextDocumentId.New(), Data(fileName: fileName)); };

        RuleOf(act).Should().Be(TextDocumentGroup.FileNameRequiredRule);
    }

    [Theory]
    [InlineData("Ordner\\Offerte.dot")]
    [InlineData("Ordner/Offerte.dot")]
    [InlineData("C:Offerte.dot")]
    [InlineData("Offerte?.dot")]
    [InlineData("..")]
    [InlineData(".")]
    public void Dateiname_mit_Verzeichnis_oder_unzulaessigen_Zeichen_wird_abgelehnt(string fileName)
    {
        var act = () => { NewGroup().AddDocument(TextDocumentId.New(), Data(fileName: fileName)); };

        RuleOf(act).Should().Be(TextDocumentGroup.FileNameInvalidRule);
    }

    [Fact]
    public void Zu_langer_Dateiname_wird_abgelehnt()
    {
        var fileName = new string('x', TextDocument.FileNameMaxLength - 3) + ".dot";

        var act = () => { NewGroup().AddDocument(TextDocumentId.New(), Data(fileName: fileName)); };

        RuleOf(act).Should().Be(TextDocumentGroup.FileNameTooLongRule);
    }

    [Theory]
    [InlineData("..\\Geheim")]
    [InlineData("Zürich/../..")]
    [InlineData("C:\\Vorlagen")]
    [InlineData("Zürich\\Off*erten")]
    [InlineData(".")]
    public void Teilpfad_der_aus_dem_Vorlagenpfad_fuehrt_wird_abgelehnt(string pathPart)
    {
        var act = () => { NewGroup().AddDocument(TextDocumentId.New(), Data(pathPart: pathPart)); };

        RuleOf(act).Should().Be(TextDocumentGroup.PathPartInvalidRule);
    }

    [Fact]
    public void Zu_langer_Teilpfad_wird_abgelehnt()
    {
        var pathPart = new string('x', TextDocument.PathPartMaxLength + 1);

        var act = () => { NewGroup().AddDocument(TextDocumentId.New(), Data(pathPart: pathPart)); };

        RuleOf(act).Should().Be(TextDocumentGroup.PathPartTooLongRule);
    }

    [Fact]
    public void Zu_langer_Schacht_wird_abgelehnt()
    {
        var data = Data() with { FirstPageTray = new string('x', TextDocument.TrayMaxLength + 1) };

        var act = () => { NewGroup().AddDocument(TextDocumentId.New(), data); };

        RuleOf(act).Should().Be(TextDocumentGroup.TrayTooLongRule);
    }

    [Fact]
    public void Zu_langes_Verzeichnis_wird_abgelehnt()
    {
        var data = Data() with { SourceDirectory = new string('x', TextDocument.SourceDirectoryMaxLength + 1) };

        var act = () => { NewGroup().AddDocument(TextDocumentId.New(), data); };

        RuleOf(act).Should().Be(TextDocumentGroup.SourceDirectoryTooLongRule);
    }

    [Fact]
    public void Zeilenumbruch_in_einer_Angabe_wird_abgelehnt()
    {
        var act = () => { NewGroup().AddDocument(TextDocumentId.New(), Data(description: "Offerte\nUmzug")); };

        RuleOf(act).Should().Be(TextDocumentGroup.ControlCharacterRule);
    }

    [Fact]
    public void AddDocument_ohne_Id_wird_abgelehnt()
    {
        var act = () => NewGroup().AddDocument(TextDocumentId.Empty, Data());

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AddDocument_mit_bereits_vorhandener_Id_wird_abgelehnt()
    {
        var group = NewGroup();
        var id = TextDocumentId.New();
        group.AddDocument(id, Data());

        var act = () => { group.AddDocument(id, Data("Anderes")); };

        RuleOf(act).Should().Be(TextDocumentGroup.DocumentDuplicateRule);
    }

    [Fact]
    public void ChangeDocument_aendert_die_Angaben()
    {
        var group = NewGroup();
        var document = group.AddDocument(TextDocumentId.New(), Data());

        group.ChangeDocument(document.Id, new TextDocumentData(9, "it", "Offerta", "Ticino", "Offerta.dot", null, "A", "B"));

        document.SortOrder.Should().Be(9);
        document.Language.Should().Be("it");
        document.Description.Should().Be("Offerta");
        document.PathPart.Should().Be("Ticino");
        document.FileName.Should().Be("Offerta.dot");
        document.SourceDirectory.Should().BeEmpty();
        document.FirstPageTray.Should().Be("A");
        document.OtherPagesTray.Should().Be("B");
    }

    [Fact]
    public void Abgelehnte_Aenderung_laesst_das_Dokument_unberuehrt()
    {
        var group = NewGroup();
        var document = group.AddDocument(TextDocumentId.New(), Data());

        var act = () => group.ChangeDocument(document.Id, Data(description: "Neu", fileName: "a/b.dot", sortOrder: 7));

        RuleOf(act).Should().Be(TextDocumentGroup.FileNameInvalidRule);
        document.Description.Should().Be("Offerte Umzug");
        document.FileName.Should().Be("Offerte.dot");
        document.SortOrder.Should().Be(1);
    }

    [Fact]
    public void RemoveDocument_markiert_das_Dokument_als_geloescht_und_behaelt_es()
    {
        var group = NewGroup();
        var document = group.AddDocument(TextDocumentId.New(), Data());

        group.RemoveDocument(document.Id, Now, "anna");

        document.IsDeleted.Should().BeTrue();
        document.DeletedAt.Should().Be(Now);
        document.DeletedBy.Should().Be("anna");
        group.Documents.Should().ContainSingle();
        group.ActiveDocuments.Should().BeEmpty();
    }

    [Fact]
    public void Geloeschtes_oder_unbekanntes_Dokument_laesst_sich_nicht_aendern_oder_loeschen()
    {
        var group = NewGroup();
        var document = group.AddDocument(TextDocumentId.New(), Data());
        group.RemoveDocument(document.Id, Now, "anna");

        var change = () => group.ChangeDocument(document.Id, Data());
        var removeAgain = () => group.RemoveDocument(document.Id, Now, "anna");
        var unknown = () => group.RemoveDocument(TextDocumentId.New(), Now, "anna");

        RuleOf(change).Should().Be(TextDocumentGroup.DocumentNotFoundRule);
        RuleOf(removeAgain).Should().Be(TextDocumentGroup.DocumentNotFoundRule);
        RuleOf(unknown).Should().Be(TextDocumentGroup.DocumentNotFoundRule);
    }

    [Fact]
    public void AddRemovedDocument_fuegt_ein_bereits_geloeschtes_Dokument_hinzu()
    {
        var group = NewGroup();

        var document = group.AddRemovedDocument(TextDocumentId.New(), Data(), 5, Now, "altsystem:3");

        document.IsDeleted.Should().BeTrue();
        document.DeletedBy.Should().Be("altsystem:3");
        document.LegacyId.Should().Be(5);
        group.ActiveDocuments.Should().BeEmpty();
    }

    [Fact]
    public void Dokument_erhaelt_den_Mandanten_seiner_Gruppe()
    {
        var group = NewGroup();
        var tenantId = Guid.NewGuid();
        group.SetTenant(tenantId);

        var document = group.AddDocument(TextDocumentId.New(), Data());

        document.TenantId.Should().Be(tenantId);
    }
}
