using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;

namespace Helios.Modules.Warehouse.Tests.Domain;

/// <summary>Buchen (Entwurf «Lager» R-L20 bis R-L22, R-L25, R-L29, R-L30, R-L32, R-L33).</summary>
public sealed class BookingRulesTests
{
    private static readonly Guid Item = Guid.Parse("7b2d4f10-0000-4000-8000-000000000001");

    private static BookingLineFacts Line(
        BookingMode mode,
        decimal quantity = 2m,
        StorageLocationKind? source = null,
        decimal sourceStock = 0m,
        StorageLocationKind? target = null,
        bool sourceUsable = true,
        bool targetUsable = true,
        bool same = false,
        Guid? item = null,
        string description = "Artikel umlagern: 02.12.2026 10:00:00, Anna") =>
        new(1, mode, item ?? Item, quantity, description, source, sourceUsable, sourceStock, target, targetUsable, same);

    [Fact]
    public void Gueltige_Zeilen_haben_keine_Fehler()
    {
        BookingLineRules.Validate(Line(BookingMode.Store, target: StorageLocationKind.Bin)).Should().BeEmpty();
        BookingLineRules.Validate(Line(BookingMode.Remove, source: StorageLocationKind.Container, sourceStock: 2m)).Should().BeEmpty();
        BookingLineRules.Validate(Line(BookingMode.Move, source: StorageLocationKind.Bin, sourceStock: 5m, target: StorageLocationKind.Liftvan)).Should().BeEmpty();
    }

    [Fact]
    public void Alle_Fehler_der_Zeile_statt_stillem_Abbruch_F_L03()
    {
        var issues = BookingLineRules.Validate(Line(BookingMode.Store, quantity: 0m, item: Guid.Empty, description: " "));

        issues.Select(issue => issue.Rule).Should().BeEquivalentTo(
            new[]
            {
                WarehouseRuleNames.BookingItemRequired,
                WarehouseRuleNames.BookingQuantityInvalid,
                WarehouseRuleNames.BookingDescriptionRequired,
                WarehouseRuleNames.BookingTargetRequired,
            },
            "im Original wurde ohne Ziel, mit Menge 0 oder ohne Bestandszeile ohne Meldung nichts gebucht");
        issues.Should().OnlyContain(issue => issue.LineNumber == 1);
    }

    [Fact]
    public void Umlagern_ohne_Bestand_an_der_Quelle_wird_abgelehnt_F_L01()
    {
        var issues = BookingLineRules.Validate(Line(BookingMode.Move, source: StorageLocationKind.Bin, sourceStock: 0m, target: StorageLocationKind.Bin));
        issues.Select(issue => issue.Rule).Should().Equal(WarehouseRuleNames.BookingSourceWithoutStock);
    }

    [Fact]
    public void Ueberbuchung_wird_mit_vorhandener_Menge_abgelehnt_F_L02()
    {
        var issue = BookingLineRules.Validate(Line(BookingMode.Remove, quantity: 7m, source: StorageLocationKind.Bin, sourceStock: 5m)).Single();
        issue.Rule.Should().Be(WarehouseRuleNames.BookingInsufficientStock);
        issue.Message.Should().Contain("nur 5");
    }

    [Fact]
    public void Quelle_und_Ziel_sind_Bestandsorte_im_Sichtbereich_und_verschieden_R_L21()
    {
        BookingLineRules.Validate(Line(BookingMode.Store, target: StorageLocationKind.Rack)).Single().Rule
            .Should().Be(WarehouseRuleNames.BookingTargetInvalid);
        BookingLineRules.Validate(Line(BookingMode.Remove, source: StorageLocationKind.Bin, sourceStock: 9m, sourceUsable: false)).Single().Rule
            .Should().Be(WarehouseRuleNames.BookingSourceInvalid);
        BookingLineRules.Validate(Line(BookingMode.Move, source: StorageLocationKind.Bin, sourceStock: 9m, target: StorageLocationKind.Bin, same: true)).Single().Rule
            .Should().Be(WarehouseRuleNames.BookingSameLocation);
        BookingLineRules.Validate(Line(BookingMode.Remove)).Single().Rule
            .Should().Be(WarehouseRuleNames.BookingSourceRequired);
    }

    [Fact]
    public void Mehrere_Zeilen_derselben_Position_werden_summiert_F_L11_F_L13()
    {
        var position = Guid.NewGuid();
        var otherPosition = Guid.NewGuid();
        var substitute = Guid.NewGuid();

        var issues = IssueConsolidation.Consolidate(
        [
            new IssueLine(1, position, Item, Item, 2m),
            new IssueLine(2, otherPosition, Item, Item, 1m),
            new IssueLine(3, position, Item, Item, 3m),
            new IssueLine(4, position, Item, substitute, 1m),
            new IssueLine(5, Guid.Empty, Item, Item, 4m),
        ]);

        issues.Should().Equal(
            new[]
            {
                new PositionIssue(position, null, 5m, [1, 3]),
                new PositionIssue(otherPosition, null, 1m, [2]),
                new PositionIssue(position, substitute, 1m, [4]),
            },
            (left, right) => left.PositionId == right.PositionId
            && left.SubstituteItemId == right.SubstituteItemId
            && left.Quantity == right.Quantity
            && left.LineNumbers.SequenceEqual(right.LineNumbers));
    }

    [Fact]
    public void Ruecknahme_Verkauf_nach_Etappe_nicht_unter_null_ohne_verrechnete_F_L08()
    {
        var invoiced = Guid.NewGuid();
        var second = Guid.NewGuid();
        var first = Guid.NewGuid();
        var allocation = SalesReturnAllocation.Allocate(
            6m,
            [
                new ReturnCandidate(second, 2, 4m, 21),
                new ReturnCandidate(invoiced, 1, 10m, 35),
                new ReturnCandidate(first, 1, 3m, 22),
            ]);

        allocation.Deltas.Should().Equal((first, -3m), (second, -3m));
        allocation.Unallocated.Should().Be(0m);

        var rest = SalesReturnAllocation.Allocate(5m, [new ReturnCandidate(first, 1, 2m, 21)]);
        rest.Deltas.Should().Equal((first, -2m));
        rest.Unallocated.Should().Be(3m, "der Rest ergibt einen Hinweis");
    }

    [Fact]
    public void Vorschlag_groesste_Menge_bei_Gleichstand_Pfad_F_L29()
    {
        var a = new SourceCandidate(StorageLocationId.New(), "Lager Nord/EG/R1/F2", 5m);
        var b = new SourceCandidate(StorageLocationId.New(), "lager Nord/EG/R1/F1", 5m);
        var c = new SourceCandidate(StorageLocationId.New(), "Lager Nord/EG/R1/F3", 3m);

        SourceSuggestion.Pick([c, a, b]).Should().Be(b, "im Original zufällig per TOP 1 ohne Sortierung");
        SourceSuggestion.Pick([new SourceCandidate(StorageLocationId.New(), "X", 0m)]).Should().BeNull();
        SourceSuggestion.Pick([]).Should().BeNull();
    }

    [Fact]
    public void Beschreibung_vorbelegt_R_L25()
    {
        var at = new DateTimeOffset(2026, 12, 2, 7, 5, 9, TimeSpan.FromHours(1));
        BookingDescription.Format(BookingMode.Store, at, "Anna Muster").Should().Be("Artikel einlagern: 02.12.2026 07:05:09, Anna Muster");
        BookingDescription.Format(BookingMode.Remove, at, "").Should().Be("Artikel auslagern: 02.12.2026 07:05:09");
        BookingDescription.Format(BookingMode.Move, at, "Ben").Should().StartWith("Artikel umlagern: ");
    }
}
