using FluentAssertions;
using Helios.Modules.Quotation.Application.Contracts;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Quotation.Tests.Contracts;

public sealed class ContractHandlerTests
{
    private readonly InMemoryContractRepository _repository = new();
    private readonly FixedClock _clock = new();

    private async Task<Contract> SeedAsync(string name, int sortOrder = 1, Guid? departmentId = null, params string[] blockTitles)
    {
        var contract = Contract.Create(ContractId.New(), sortOrder, name, departmentId);
        var position = 1;
        foreach (var title in blockTitles)
        {
            contract.AddBlock(ContractBlockId.New(), position++, [new ContractBlockText(LanguageCode.De, title, "Text " + title)]);
        }

        await _repository.AddAsync(contract);
        return contract;
    }

    private static ContractBlockInput Block(Guid? id, int sortOrder, string title, string text = "", string? frenchTitle = null)
    {
        var texts = new List<ContractBlockTextInput> { new("de", title, text) };
        if (frenchTitle is not null)
        {
            texts.Add(new ContractBlockTextInput("fr", frenchTitle, string.Empty));
        }

        return new ContractBlockInput(id, sortOrder, texts);
    }

    private static ContractInput Input(
        string? name = "AGB Umzug",
        int sortOrder = 1,
        Guid? departmentId = null,
        params ContractBlockInput[] blocks) =>
        new(sortOrder, name, departmentId, blocks);

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateContractHandler(_repository, FakeCurrentUser.Reader(), _clock);

        var result = await handler.Handle(new CreateContract(Input()), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Vertrag_mit_Textbloecken_an_und_gibt_die_Id_zurueck()
    {
        var department = Guid.NewGuid();
        var handler = new CreateContractHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            new CreateContract(Input(
                " AGB Umzug ",
                2,
                department,
                Block(null, 1, "Haftung", "<p>Zeile 1</p><p>Zeile <b>2</b></p><script>x()</script>", "Responsabilité"),
                Block(null, 2, "Zahlung", "Zahlbar in 30 Tagen"))),
            default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("AGB Umzug");
        created.SortOrder.Should().Be(2);
        created.DepartmentId.Should().Be(department);
        created.LegacyId.Should().BeNull();
        var blocks = created.ActiveBlocks.ToList();
        blocks.Select(block => block.Title).Should().Equal("Haftung", "Zahlung");
        blocks[0].Text.Should().Be(
            "<p>Zeile 1</p><p>Zeile <strong>2</strong></p>",
            "die Formatierung bleibt, was nicht zum erlaubten Vorrat gehört, entfällt");
        blocks[0].TitleFr.Should().Be("Responsabilité");
        blocks[0].TextFr.Should().BeEmpty();
        blocks[1].Text.Should().Be("<p>Zahlbar in 30 Tagen</p>", "reiner Text als Eingabe wird zu einem Absatz");
    }

    [Fact]
    public async Task Create_lehnt_die_Id_eines_Textblocks_ab_den_es_nicht_gibt()
    {
        var handler = new CreateContractHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(new CreateContract(Input(blocks: Block(Guid.NewGuid(), 1, "Haftung"))), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateContractHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            new CreateContract(Input(new string('a', Contract.NameMaxLength + 1))), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>();
        _repository.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var contract = await SeedAsync("AGB Umzug");
        var handler = new UpdateContractHandler(_repository, FakeCurrentUser.Reader(), _clock);

        var result = await handler.Handle(new UpdateContract(contract.Id.Value, contract.Version, Input("Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        contract.Name.Should().Be("AGB Umzug");
    }

    [Fact]
    public async Task Update_meldet_einen_unbekannten_Vertrag()
    {
        var handler = new UpdateContractHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(new UpdateContract(Guid.NewGuid(), 0, Input()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_meldet_einen_Konflikt_bei_veralteter_Versionsmarke()
    {
        var contract = await SeedAsync("AGB Umzug");
        var handler = new UpdateContractHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(new UpdateContract(contract.Id.Value, contract.Version + 1, Input("Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        contract.Name.Should().Be("AGB Umzug");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_Angaben_aendert_legt_an_und_loescht_Textbloecke()
    {
        var contract = await SeedAsync("AGB Umzug", 1, null, "Haftung", "Zahlung");
        var keep = contract.ActiveBlocks.First(block => block.Title == "Haftung");
        var drop = contract.ActiveBlocks.First(block => block.Title == "Zahlung");
        var department = Guid.NewGuid();
        var before = contract.Revision;
        var handler = new UpdateContractHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            new UpdateContract(
                contract.Id.Value,
                contract.Version,
                Input("AGB Lager", 4, department, Block(keep.Id.Value, 2, "Haftung neu", "neuer Text"), Block(null, 1, "Versicherung"))),
            default);

        result.IsSuccess.Should().BeTrue();
        contract.Name.Should().Be("AGB Lager");
        contract.SortOrder.Should().Be(4);
        contract.DepartmentId.Should().Be(department);
        contract.ActiveBlocks.Select(block => block.Title).Should().Equal("Versicherung", "Haftung neu");
        keep.Text.Should().Be("<p>neuer Text</p>");
        drop.IsDeleted.Should().BeTrue();
        drop.DeletedBy.Should().Be("anna");
        drop.DeletedAt.Should().Be(_clock.UtcNow);
        contract.Revision.Should().BeGreaterThan(before, "die Zeile des Vertrags muss sich ändern, damit seine Versionsmarke wechselt");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_ohne_Liste_der_Textbloecke_laesst_sie_unveraendert()
    {
        var contract = await SeedAsync("AGB Umzug", 1, null, "Haftung");
        var handler = new UpdateContractHandler(_repository, FakeCurrentUser.EditorWithoutDelete(), _clock);

        var result = await handler.Handle(
            new UpdateContract(contract.Id.Value, contract.Version, new ContractInput(1, "AGB Lager", null, null)), default);

        result.IsSuccess.Should().BeTrue();
        contract.Name.Should().Be("AGB Lager");
        contract.ActiveBlocks.Should().ContainSingle();
    }

    [Fact]
    public async Task Update_verlangt_das_Loeschrecht_wenn_ein_Textblock_wegfaellt()
    {
        var contract = await SeedAsync("AGB Umzug", 1, null, "Haftung");
        var handler = new UpdateContractHandler(_repository, FakeCurrentUser.EditorWithoutDelete(), _clock);

        var result = await handler.Handle(new UpdateContract(contract.Id.Value, contract.Version, Input("Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        contract.Name.Should().Be("AGB Umzug", "eine abgelehnte Eingabe lässt den Vertrag unberührt");
        contract.ActiveBlocks.Should().ContainSingle();
    }

    [Fact]
    public async Task Update_lehnt_den_Textblock_eines_anderen_Vertrags_ab()
    {
        var contract = await SeedAsync("AGB Umzug", 1, null, "Haftung");
        var other = await SeedAsync("AGB Lager", 2, null, "Zahlung");
        var foreign = other.ActiveBlocks.Single();
        var own = contract.ActiveBlocks.Single();
        var handler = new UpdateContractHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            new UpdateContract(
                contract.Id.Value,
                contract.Version,
                Input(blocks: [Block(own.Id.Value, 1, "Haftung"), Block(foreign.Id.Value, 2, "Zahlung")])),
            default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        contract.ActiveBlocks.Should().ContainSingle();
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_loescht_den_Vertrag_samt_Textbloecken()
    {
        var contract = await SeedAsync("AGB Umzug", 1, null, "Haftung", "Zahlung");
        var handler = new DeleteContractHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(new DeleteContract(contract.Id.Value, contract.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(contract);
        contract.Blocks.Should().OnlyContain(block => block.IsDeleted);
    }

    [Fact]
    public async Task Delete_verlangt_das_Loeschrecht_und_die_aktuelle_Versionsmarke()
    {
        var contract = await SeedAsync("AGB Umzug");

        var forbidden = await new DeleteContractHandler(_repository, FakeCurrentUser.EditorWithoutDelete(), _clock)
            .Handle(new DeleteContract(contract.Id.Value, contract.Version), default);
        var conflict = await new DeleteContractHandler(_repository, FakeCurrentUser.Editor(), _clock)
            .Handle(new DeleteContract(contract.Id.Value, contract.Version + 1), default);
        var missing = await new DeleteContractHandler(_repository, FakeCurrentUser.Editor(), _clock)
            .Handle(new DeleteContract(Guid.NewGuid(), 0), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.All.Should().ContainSingle();
    }

    // ---- Abfragen --------------------------------------------------------

    [Fact]
    public async Task List_verlangt_das_Leserecht()
    {
        await SeedAsync("AGB Umzug");
        var handler = new ListContractsHandler(_repository, FakeCurrentUser.SignedInOnly());

        var result = await handler.Handle(new ListContracts(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_liefert_Vertraege_nach_Sortierung_und_Name_mit_allen_Sprachen()
    {
        await SeedAsync("Zusatz", 2);
        await SeedAsync("b AGB", 1);
        await SeedAsync("A AGB", 1, null, "Haftung");
        var handler = new ListContractsHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(new ListContracts(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(contract => contract.Name).Should().Equal("A AGB", "b AGB", "Zusatz");
        var block = result.Value[0].Blocks.Should().ContainSingle().Subject;
        block.Texts.Select(text => text.Language).Should().Equal("de", "fr", "it", "en");
        block.Texts[0].Title.Should().Be("Haftung");
        block.Texts[0].Text.Should().Be("<p>Text Haftung</p>", "die Maske erhält den formatierten Text");
    }

    [Fact]
    public async Task Get_liefert_den_Vertrag_oder_meldet_dass_es_ihn_nicht_gibt()
    {
        var contract = await SeedAsync("AGB Umzug", 3, null, "Haftung");
        var handler = new GetContractHandler(_repository, FakeCurrentUser.Reader());

        var found = await handler.Handle(new GetContract(contract.Id.Value), default);
        var missing = await handler.Handle(new GetContract(Guid.NewGuid()), default);
        var forbidden = await new GetContractHandler(_repository, FakeCurrentUser.SignedInOnly())
            .Handle(new GetContract(contract.Id.Value), default);

        found.IsSuccess.Should().BeTrue();
        found.Value.Id.Should().Be(contract.Id.Value);
        found.Value.SortOrder.Should().Be(3);
        found.Value.Version.Should().Be(contract.Version);
        found.Value.Blocks.Should().ContainSingle();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung()
    {
        await SeedAsync("AGB Umzug", 1, null, "Haftung");

        var signedIn = await new ListContractOptionsHandler(_repository, FakeCurrentUser.SignedInOnly())
            .Handle(new ListContractOptions(), default);
        var anonymous = await new ListContractOptionsHandler(_repository, FakeCurrentUser.Anonymous())
            .Handle(new ListContractOptions(), default);

        signedIn.IsSuccess.Should().BeTrue();
        var option = signedIn.Value.Should().ContainSingle().Subject;
        option.Name.Should().Be("AGB Umzug");
        option.Blocks.Should().ContainSingle().Which.Title.Should().Be("Haftung");
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_liefern_den_Vertragstext_als_reinen_Text()
    {
        var contract = Contract.Create(ContractId.New(), 1, "AGB Umzug", null);
        contract.AddBlock(
            ContractBlockId.New(),
            1,
            [
                new ContractBlockText(LanguageCode.De, "Haftung", "<p>Wir haften <strong>nicht</strong> für A &amp; B.</p>"),
                new ContractBlockText(LanguageCode.Fr, "Responsabilité", "<p>Texte français</p>"),
            ]);
        contract.AddBlock(ContractBlockId.New(), 2, [new ContractBlockText(LanguageCode.De, "Ohne Text", string.Empty)]);
        await _repository.AddAsync(contract);

        var result = await new ListContractOptionsHandler(_repository, FakeCurrentUser.SignedInOnly())
            .Handle(new ListContractOptions(), default);

        var blocks = result.Value.Should().ContainSingle().Subject.Blocks;
        blocks.Select(block => block.Title).Should().Equal("Haftung", "Ohne Text");
    }

    [Fact]
    public async Task Options_mit_Bereich_liefern_dessen_Vertraege_und_jene_ohne_Bereich()
    {
        var zurich = Guid.NewGuid();
        var bern = Guid.NewGuid();
        await SeedAsync("Zürich", 1, zurich);
        await SeedAsync("Bern", 2, bern);
        await SeedAsync("Alle", 3);
        var handler = new ListContractOptionsHandler(_repository, FakeCurrentUser.SignedInOnly());

        var all = await handler.Handle(new ListContractOptions(), default);
        var forZurich = await handler.Handle(new ListContractOptions(zurich), default);

        all.Value.Select(option => option.Name).Should().Equal("Zürich", "Bern", "Alle");
        forZurich.Value.Select(option => option.Name).Should().Equal("Zürich", "Alle");
    }

    [Fact]
    public async Task Options_lassen_geloeschte_Textbloecke_weg()
    {
        var contract = await SeedAsync("AGB Umzug", 1, null, "Haftung", "Zahlung");
        contract.RemoveBlock(contract.ActiveBlocks.First(block => block.Title == "Zahlung").Id, _clock.UtcNow, "anna");
        var handler = new ListContractOptionsHandler(_repository, FakeCurrentUser.SignedInOnly());

        var result = await handler.Handle(new ListContractOptions(), default);

        result.Value.Single().Blocks.Select(block => block.Title).Should().Equal("Haftung");
    }

    // ---- Eingabeprüfung --------------------------------------------------

    [Fact]
    public void Validator_verlangt_Name_und_deutschen_Titel()
    {
        var validator = new CreateContractValidator();
        var input = new ContractInput(
            1,
            " ",
            null,
            [new ContractBlockInput(null, 1, [new ContractBlockTextInput("fr", "Responsabilité", "")])]);

        var result = validator.Validate(new CreateContract(input));

        result.Errors.Select(error => error.ErrorMessage)
            .Should().Contain(new[] { ContractRules.NameRequiredMessage, ContractRules.TitleRequiredMessage });
    }

    [Fact]
    public void Validator_lehnt_unbekannte_und_doppelte_Sprachen_und_doppelte_Textbloecke_ab()
    {
        var validator = new UpdateContractValidator();
        var id = Guid.NewGuid();
        var input = new ContractInput(
            1,
            "AGB",
            Guid.Empty,
            [
                new ContractBlockInput(id, 1, [new ContractBlockTextInput("de", "A", ""), new ContractBlockTextInput("DE", "B", "")]),
                new ContractBlockInput(id, -1, [new ContractBlockTextInput("de", "A", ""), new ContractBlockTextInput("xx", "B", "")]),
            ]);

        var result = validator.Validate(new UpdateContract(Guid.NewGuid(), 0, input));

        result.Errors.Select(error => error.ErrorMessage).Should().Contain(new[]
        {
            ContractRules.DepartmentInvalidMessage,
            ContractRules.BlockDuplicateMessage,
            ContractRules.LanguageDuplicateMessage,
            ContractRules.LanguageInvalidMessage,
            ContractRules.SortOrderMessage,
        });
    }

    [Fact]
    public void Validator_laesst_eine_gueltige_Eingabe_durch()
    {
        var validator = new CreateContractValidator();

        var result = validator.Validate(new CreateContract(Input(blocks: Block(null, 1, "Haftung", "Text", "Responsabilité"))));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validator_begrenzt_die_Laenge_des_geprueften_Vertragstexts()
    {
        // «<p>» und «</p>» zählen mit: sieben Zeichen.
        const int Markup = 7;
        var validator = new CreateContractValidator();

        var fits = validator.Validate(new CreateContract(
            Input(blocks: Block(null, 1, "Haftung", new string('a', ContractBlock.TextMaxLength - Markup)))));
        var tooLong = validator.Validate(new CreateContract(
            Input(blocks: Block(null, 1, "Haftung", new string('a', ContractBlock.TextMaxLength - Markup + 1)))));
        var removedByCheck = validator.Validate(new CreateContract(
            Input(blocks: Block(null, 1, "Haftung", "<p>kurz</p><script>" + new string('x', ContractBlock.TextMaxLength) + "</script>"))));

        fits.IsValid.Should().BeTrue();
        tooLong.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(ContractRules.TextTooLongMessage);
        removedByCheck.IsValid.Should().BeTrue("was die Prüfung entfernt, zählt nicht zur Länge");
    }

    [Fact]
    public async Task Update_speichert_den_geprueften_formatierten_Text_und_laesst_gleichen_Text_gleich()
    {
        var contract = await SeedAsync("AGB Umzug", 1, null, "Haftung");
        var block = contract.ActiveBlocks.Single();
        var handler = new UpdateContractHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            new UpdateContract(
                contract.Id.Value,
                contract.Version,
                Input(blocks: Block(block.Id.Value, 1, "Haftung", "<p style=\"margin:0\"><i>Kursiv</i> und <u>unterstrichen</u></p><ul><li>Punkt</li></ul>"))),
            default);

        result.IsSuccess.Should().BeTrue();
        block.Text.Should().Be("<p><em>Kursiv</em> und <u>unterstrichen</u></p><ul><li>Punkt</li></ul>");

        // Die Maske sendet den Text so zurück, wie sie ihn erhalten hat: Er bleibt, wie er ist.
        var stored = block.Text;
        var again = await handler.Handle(
            new UpdateContract(contract.Id.Value, contract.Version, Input(blocks: Block(block.Id.Value, 1, "Haftung", stored))),
            default);

        again.IsSuccess.Should().BeTrue();
        block.Text.Should().Be(stored);
    }
}
