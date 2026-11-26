using FluentAssertions;
using Helios.Modules.Quotation.Application.CalculationTemplates;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Quotation.Tests.CalculationTemplates;

public sealed class CalculationTemplateHandlerTests
{
    private readonly InMemoryCalculationTemplateRepository _repository = new();
    private readonly FixedClock _clock = new();

    private async Task<CalculationTemplate> SeedAsync(string name, int carrierTypeNumber = 0, params string[] lineDescriptions)
    {
        var template = CalculationTemplate.Create(CalculationTemplateId.New(), name, carrierTypeNumber);
        var position = 1;
        foreach (var description in lineDescriptions)
        {
            template.AddLine(CalculationTemplateLineId.New(), Lines.Data(position++, description, price: 10m));
        }

        await _repository.AddAsync(template);
        return template;
    }

    private static CalculationTemplateInput Input(
        string? name = "Übersee FCL",
        int carrierTypeNumber = 3,
        params CalculationTemplateLineInput[] lines) =>
        new(name, carrierTypeNumber, lines);

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateCalculationTemplateHandler(_repository, FakeCurrentUser.Reader(), _clock);

        var result = await handler.Handle(new CreateCalculationTemplate(Input()), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Schema_mit_Zeilen_an_und_gibt_die_Id_zurueck()
    {
        var handler = new CreateCalculationTemplateHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            new CreateCalculationTemplate(Input(
                " Übersee FCL ",
                3,
                Lines.Input(null, 2, "Hafengebühr", isIncluded: false, price: 80m, salesPrice: 95.5m),
                Lines.Input(null, 1, " Seefracht ", price: 1250.1234m, calcCode: "m3"))),
            default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Übersee FCL");
        created.CarrierTypeNumber.Should().Be(3);
        created.LegacyId.Should().BeNull();
        var lines = created.ActiveLines.ToList();
        lines.Select(line => line.Description).Should().Equal("Seefracht", "Hafengebühr");
        lines[0].Price.Should().Be(1250.1234m);
        lines[0].CalcCode.Should().Be("m3");
        lines[0].IsIncluded.Should().BeTrue();
        lines[1].IsIncluded.Should().BeFalse();
        lines[1].SalesPrice.Should().Be(95.5m);
    }

    [Fact]
    public async Task Create_lehnt_die_Id_einer_Zeile_ab_die_es_nicht_gibt()
    {
        var handler = new CreateCalculationTemplateHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            new CreateCalculationTemplate(Input(lines: Lines.Input(Guid.NewGuid(), 1, "Seefracht"))), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateCalculationTemplateHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            new CreateCalculationTemplate(Input(lines: Lines.Input(null, 998, "Seefracht"))), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>();
        _repository.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var template = await SeedAsync("Übersee FCL");
        var handler = new UpdateCalculationTemplateHandler(_repository, FakeCurrentUser.Reader(), _clock);

        var result = await handler.Handle(new UpdateCalculationTemplate(template.Id.Value, template.Version, Input("Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        template.Name.Should().Be("Übersee FCL");
    }

    [Fact]
    public async Task Update_meldet_ein_unbekanntes_Schema()
    {
        var handler = new UpdateCalculationTemplateHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(new UpdateCalculationTemplate(Guid.NewGuid(), 0, Input()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_meldet_einen_Konflikt_bei_veralteter_Versionsmarke()
    {
        var template = await SeedAsync("Übersee FCL");
        var handler = new UpdateCalculationTemplateHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            new UpdateCalculationTemplate(template.Id.Value, template.Version + 1, Input("Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        template.Name.Should().Be("Übersee FCL");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_Angaben_aendert_legt_an_und_loescht_Zeilen()
    {
        var template = await SeedAsync("Übersee FCL", 3, "Seefracht", "Hafengebühr");
        var keep = template.ActiveLines.First(line => line.Description == "Seefracht");
        var drop = template.ActiveLines.First(line => line.Description == "Hafengebühr");
        var before = template.Revision;
        var handler = new UpdateCalculationTemplateHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            new UpdateCalculationTemplate(
                template.Id.Value,
                template.Version,
                Input(
                    "Luftfracht",
                    6,
                    Lines.Input(keep.Id.Value, 20, "Fracht", price: 12m),
                    Lines.Input(null, 10, "Versicherung", isIncluded: false))),
            default);

        result.IsSuccess.Should().BeTrue();
        template.Name.Should().Be("Luftfracht");
        template.CarrierTypeNumber.Should().Be(6);
        template.ActiveLines.Select(line => line.Description).Should().Equal("Versicherung", "Fracht");
        keep.Price.Should().Be(12m);
        drop.IsDeleted.Should().BeTrue();
        drop.DeletedBy.Should().Be("anna");
        drop.DeletedAt.Should().Be(_clock.UtcNow);
        template.Revision.Should().BeGreaterThan(before, "die Zeile des Schemas muss sich ändern, damit seine Versionsmarke wechselt");
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_ohne_Liste_der_Zeilen_laesst_sie_unveraendert()
    {
        var template = await SeedAsync("Übersee FCL", 3, "Seefracht");
        var handler = new UpdateCalculationTemplateHandler(_repository, FakeCurrentUser.EditorWithoutDelete(), _clock);

        var result = await handler.Handle(
            new UpdateCalculationTemplate(template.Id.Value, template.Version, new CalculationTemplateInput("Luftfracht", 6, null)),
            default);

        result.IsSuccess.Should().BeTrue();
        template.Name.Should().Be("Luftfracht");
        template.ActiveLines.Should().ContainSingle();
    }

    [Fact]
    public async Task Update_verlangt_das_Loeschrecht_wenn_eine_Zeile_wegfaellt()
    {
        var template = await SeedAsync("Übersee FCL", 3, "Seefracht");
        var handler = new UpdateCalculationTemplateHandler(_repository, FakeCurrentUser.EditorWithoutDelete(), _clock);

        var result = await handler.Handle(new UpdateCalculationTemplate(template.Id.Value, template.Version, Input("Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        template.Name.Should().Be("Übersee FCL", "eine abgelehnte Eingabe lässt das Schema unberührt");
        template.ActiveLines.Should().ContainSingle();
    }

    [Fact]
    public async Task Update_lehnt_die_Zeile_eines_anderen_Schemas_ab()
    {
        var template = await SeedAsync("Übersee FCL", 3, "Seefracht");
        var other = await SeedAsync("Luftfracht", 6, "Fracht");
        var foreign = other.ActiveLines.Single();
        var own = template.ActiveLines.Single();
        var handler = new UpdateCalculationTemplateHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(
            new UpdateCalculationTemplate(
                template.Id.Value,
                template.Version,
                Input(lines: [Lines.Input(own.Id.Value, 1, "Seefracht"), Lines.Input(foreign.Id.Value, 2, "Fracht")])),
            default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        template.ActiveLines.Should().ContainSingle();
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_loescht_das_Schema_samt_Zeilen()
    {
        var template = await SeedAsync("Übersee FCL", 3, "Seefracht", "Hafengebühr");
        var handler = new DeleteCalculationTemplateHandler(_repository, FakeCurrentUser.Editor(), _clock);

        var result = await handler.Handle(new DeleteCalculationTemplate(template.Id.Value, template.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(template);
        template.Lines.Should().OnlyContain(line => line.IsDeleted);
    }

    [Fact]
    public async Task Delete_verlangt_das_Loeschrecht_und_die_aktuelle_Versionsmarke()
    {
        var template = await SeedAsync("Übersee FCL");

        var forbidden = await new DeleteCalculationTemplateHandler(_repository, FakeCurrentUser.EditorWithoutDelete(), _clock)
            .Handle(new DeleteCalculationTemplate(template.Id.Value, template.Version), default);
        var conflict = await new DeleteCalculationTemplateHandler(_repository, FakeCurrentUser.Editor(), _clock)
            .Handle(new DeleteCalculationTemplate(template.Id.Value, template.Version + 1), default);
        var missing = await new DeleteCalculationTemplateHandler(_repository, FakeCurrentUser.Editor(), _clock)
            .Handle(new DeleteCalculationTemplate(Guid.NewGuid(), 0), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.All.Should().ContainSingle();
    }

    // ---- Abfragen --------------------------------------------------------

    [Fact]
    public async Task List_verlangt_das_Leserecht()
    {
        await SeedAsync("Übersee FCL");
        var handler = new ListCalculationTemplatesHandler(_repository, FakeCurrentUser.SignedInOnly());

        var result = await handler.Handle(new ListCalculationTemplates(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_liefert_die_Schemas_nach_Bezeichnung_mit_ihren_Zeilen()
    {
        await SeedAsync("Übersee LCL", 2);
        await SeedAsync("luftfracht", 6);
        await SeedAsync("Europa", 1, "Transport", "Maut");
        var handler = new ListCalculationTemplatesHandler(_repository, FakeCurrentUser.Reader());

        var result = await handler.Handle(new ListCalculationTemplates(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(template => template.Name).Should().Equal("Europa", "luftfracht", "Übersee LCL");
        result.Value[0].Lines.Select(line => line.Description).Should().Equal("Transport", "Maut");
        result.Value[0].Lines[0].Price.Should().Be(10m);
    }

    [Fact]
    public async Task Get_liefert_das_Schema_oder_meldet_dass_es_es_nicht_gibt()
    {
        var template = await SeedAsync("Übersee FCL", 3, "Seefracht");
        var handler = new GetCalculationTemplateHandler(_repository, FakeCurrentUser.Reader());

        var found = await handler.Handle(new GetCalculationTemplate(template.Id.Value), default);
        var missing = await handler.Handle(new GetCalculationTemplate(Guid.NewGuid()), default);
        var forbidden = await new GetCalculationTemplateHandler(_repository, FakeCurrentUser.SignedInOnly())
            .Handle(new GetCalculationTemplate(template.Id.Value), default);

        found.IsSuccess.Should().BeTrue();
        found.Value.Id.Should().Be(template.Id.Value);
        found.Value.CarrierTypeNumber.Should().Be(3);
        found.Value.Version.Should().Be(template.Version);
        found.Value.Lines.Should().ContainSingle();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung()
    {
        await SeedAsync("Übersee FCL", 3, "Seefracht", "Hafengebühr");

        var signedIn = await new ListCalculationTemplateOptionsHandler(_repository, FakeCurrentUser.SignedInOnly())
            .Handle(new ListCalculationTemplateOptions(), default);
        var anonymous = await new ListCalculationTemplateOptionsHandler(_repository, FakeCurrentUser.Anonymous())
            .Handle(new ListCalculationTemplateOptions(), default);

        signedIn.IsSuccess.Should().BeTrue();
        var option = signedIn.Value.Should().ContainSingle().Subject;
        option.Name.Should().Be("Übersee FCL");
        option.CarrierTypeNumber.Should().Be(3);
        option.LineCount.Should().Be(2);
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_mit_Verkehrstraeger_liefern_dessen_Schemas_und_jene_fuer_alle()
    {
        await SeedAsync("FCL", 3);
        await SeedAsync("Luft", 6);
        await SeedAsync("Allgemein", 0);
        var handler = new ListCalculationTemplateOptionsHandler(_repository, FakeCurrentUser.SignedInOnly());

        var all = await handler.Handle(new ListCalculationTemplateOptions(), default);
        var forFcl = await handler.Handle(new ListCalculationTemplateOptions(3), default);

        all.Value.Select(option => option.Name).Should().Equal("Allgemein", "FCL", "Luft");
        forFcl.Value.Select(option => option.Name).Should().Equal("Allgemein", "FCL");
    }

    // ---- Eingabeprüfung --------------------------------------------------

    [Fact]
    public void Validator_verlangt_die_Bezeichnungen_von_Schema_und_Zeile()
    {
        var validator = new CreateCalculationTemplateValidator();
        var input = new CalculationTemplateInput(" ", 0, [Lines.Input(null, 1, " ")]);

        var result = validator.Validate(new CreateCalculationTemplate(input));

        result.Errors.Select(error => error.ErrorMessage).Should().Contain(new[]
        {
            CalculationTemplateRules.NameRequiredMessage,
            CalculationTemplateRules.LineDescriptionRequiredMessage,
        });
    }

    [Fact]
    public void Validator_lehnt_Verkehrstraeger_Sortierung_Preis_und_doppelte_Zeilen_ab()
    {
        var validator = new UpdateCalculationTemplateValidator();
        var id = Guid.NewGuid();
        var input = new CalculationTemplateInput(
            "Schema",
            -1,
            [
                Lines.Input(id, 998, "A", price: 1.00001m),
                Lines.Input(id, 1, "B"),
            ]);

        var result = validator.Validate(new UpdateCalculationTemplate(Guid.NewGuid(), 0, input));

        result.Errors.Select(error => error.ErrorMessage).Should().Contain(new[]
        {
            CalculationTemplateRules.CarrierTypeInvalidMessage,
            CalculationTemplateRules.LineDuplicateMessage,
            CalculationTemplateRules.LineSortOrderMessage,
            CalculationTemplateRules.LinePriceMessage,
        });
    }

    [Fact]
    public void Validator_laesst_eine_gueltige_Eingabe_durch()
    {
        var validator = new CreateCalculationTemplateValidator();
        var input = new CalculationTemplateInput(
            "Übersee FCL",
            3,
            [Lines.Input(null, 997, "Seefracht", price: -12.3456m, salesPrice: 0m, calcCode: "m3")]);

        validator.Validate(new CreateCalculationTemplate(input)).IsValid.Should().BeTrue();
    }
}
