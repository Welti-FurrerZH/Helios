using FluentAssertions;
using FluentValidation.TestHelper;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>
/// Grenzen der Routen der Handbuchung (Nachbesserung 08.12.2026): ein Verstoss gegen die Prüfer antwortet mit 400
/// (<c>ValidationBehavior</c>); geprüft ohne Steuerung, weil das Testprojekt die Api nicht kennt.
/// </summary>
public sealed class WmsDeskLimitsTests
{
    private static readonly Guid Client = DeskFixture.ClientId;
    private static readonly Guid Item = DeskFixture.SerialItem;

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void Seitengroesse_der_Artikel_und_Etappen_1_bis_200(int pageSize, bool valid)
    {
        new ListWmsDeskItemsValidator().TestValidate(new ListWmsDeskItems(Client, null, null, 1, pageSize)).IsValid.Should().Be(valid);
        new ListWmsDeskTasksValidator().TestValidate(new ListWmsDeskTasks(Client, WmsDirection.Issue, null, 1, pageSize)).IsValid.Should().Be(valid);
    }

    [Fact]
    public void Seite_0_ist_ungueltig()
    {
        new ListWmsDeskItemsValidator().TestValidate(new ListWmsDeskItems(Client, null, null, 0)).ShouldHaveValidationErrorFor(query => query.Page);
        new ListWmsDeskTasksValidator().TestValidate(new ListWmsDeskTasks(Client, WmsDirection.Issue, null, 0)).ShouldHaveValidationErrorFor(query => query.Page);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void Take_der_Quellen_und_Ziele_1_bis_200(int take, bool valid)
    {
        new ListWmsDeskSourcesValidator().TestValidate(new ListWmsDeskSources(Item, null, take)).IsValid.Should().Be(valid);
        new ListWmsDeskTargetsValidator().TestValidate(new ListWmsDeskTargets(null, take)).IsValid.Should().Be(valid);
    }

    [Fact]
    public void Suchtext_hoechstens_100_Zeichen()
    {
        new ListWmsDeskTargetsValidator().TestValidate(new ListWmsDeskTargets(new string('a', 100))).IsValid.Should().BeTrue();
        new ListWmsDeskTargetsValidator().TestValidate(new ListWmsDeskTargets(new string('a', 101))).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2_000, true)]
    [InlineData(2_001, false)]
    public void Vorpruefung_nimmt_1_bis_2000_Nummern(int count, bool valid)
    {
        var numbers = Enumerable.Range(1, count).Select(number => $"SN-{number}").ToList();

        var result = new CheckWmsDeskSerialsValidator().TestValidate(Check(numbers));

        result.IsValid.Should().Be(valid);
        if (!valid)
        {
            result.ShouldHaveValidationErrorFor(query => query.Numbers).WithErrorCode(WmsDeskRuleNames.TooManySerials);
        }
    }

    [Fact]
    public void Vorpruefung_mit_einer_Nummer_von_201_Zeichen_ist_ungueltig()
    {
        var result = new CheckWmsDeskSerialsValidator().TestValidate(Check(["SN-1", new string('x', 201)]));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle().Which.ErrorCode.Should().Be(WmsRuleNames.SerialNumberTooLong);
        new CheckWmsDeskSerialsValidator().TestValidate(Check([new string('x', 200)])).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Buchung_braucht_den_Lagerkunden_und_1_bis_200_Zeilen()
    {
        var validator = new BookWmsDeskValidator();
        var lines = Enumerable.Range(1, 201).Select(number => Line(number, "SN-" + number)).ToList();

        validator.TestValidate(Book(Guid.Empty, [Line(1, "SN-1")])).ShouldHaveValidationErrorFor(command => command.ClientId)
            .WithErrorCode(WmsDeskRuleNames.ClientRequired).WithErrorMessage("Wählen Sie den Lagerkunden.");
        validator.TestValidate(Book(Client, [])).ShouldHaveValidationErrorFor(command => command.Lines);
        validator.TestValidate(Book(Client, lines)).ShouldHaveValidationErrorFor(command => command.Lines);
        validator.TestValidate(Book(Client, lines.Take(200).ToList())).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Buchung_hat_hoechstens_2000_Seriennummern_und_eindeutige_Zeilennummern()
    {
        var validator = new BookWmsDeskValidator();
        var many = Enumerable.Range(0, 10)
            .Select(line => new WmsDeskLineInput(line + 1, Item, 201m, Enumerable.Range(0, 201).Select(number => $"SN-{line}-{number}").ToList(), null, DeskFixture.BinA, "x"))
            .ToList();

        validator.TestValidate(Book(Client, many)).ShouldHaveValidationErrorFor(command => command.Lines)
            .WithErrorCode(WmsDeskRuleNames.TooManySerials);
        validator.TestValidate(Book(Client, [Line(1, "A"), Line(1, "B")])).ShouldHaveValidationErrorFor(command => command.Lines)
            .WithErrorMessage("Die Zeilennummern sind eindeutig.");
    }

    [Fact]
    public void Buchung_prueft_die_Form_der_Zeilen()
    {
        var validator = new BookWmsDeskValidator();

        validator.TestValidate(Book(Client, [Line(0, "A")])).IsValid.Should().BeFalse();
        validator.TestValidate(Book(Client, [Line(1, new string('x', 201))])).IsValid.Should().BeFalse();
        validator.TestValidate(Book(Client, [Line(1, "A") with { Description = new string('d', 1_001) }])).IsValid.Should().BeFalse();
        validator.TestValidate(Book(Client, [Line(1, "A") with { ItemId = Guid.Empty }])).IsValid.Should().BeFalse();
        validator.TestValidate(Book(Client, [Line(1, "A")]) with { TaskId = Guid.Empty }).IsValid.Should().BeFalse();
        validator.TestValidate(Book(Client, [Line(1, "A")]) with { Mode = (BookingMode)7 }).IsValid.Should().BeFalse();
    }

    /// <summary>Nachprüfung W5: Dieselbe Fehlerart wie die Vorprüfung (<c>wms.serial.too_long</c>), sonst 400 ohne Regel.</summary>
    [Fact]
    public void Buchung_mit_einer_Seriennummer_von_201_Zeichen_meldet_die_Regel_der_Seriennummer()
    {
        var validator = new BookWmsDeskValidator();

        var result = validator.TestValidate(Book(Client, [Line(1, new string('x', 201))]));

        result.Errors.Should().ContainSingle().Which.Should().Match<FluentValidation.Results.ValidationFailure>(failure =>
            failure.ErrorCode == WmsRuleNames.SerialNumberTooLong
            && failure.ErrorMessage == $"Eine Seriennummer hat höchstens {WmsDeskLimits.MaxSerialLength} Zeichen.");
        validator.TestValidate(Book(Client, [Line(1, new string('x', 200))])).IsValid.Should().BeTrue();
    }

    private static CheckWmsDeskSerials Check(IReadOnlyList<string> numbers) =>
        new(Client, Item, BookingMode.Store, null, false, true, numbers);

    private static WmsDeskLineInput Line(int number, string serial) =>
        new(number, Item, 1m, [serial], null, DeskFixture.BinA, "Eingang");

    private static BookWmsDesk Book(Guid clientId, IReadOnlyList<WmsDeskLineInput> lines) =>
        new(Guid.NewGuid(), clientId, BookingMode.Store, null, false, lines);
}
