using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Domain.Exceptions;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices;

/// <summary>Quellfach der Zeilen einer Scanliste (Fachwahl am Gerät, W6b): Liste, Suche, Schreiben durch S1. Erfundene Werte.</summary>
public sealed class SourceChoiceDraftTests
{
    private static readonly Guid UserId = Guid.Parse("5fc20000-0000-4000-8000-000000000001");
    private static readonly Guid Item = Guid.Parse("5fc20000-0000-4000-8000-0000000000a1");
    private static readonly Guid BinA = Guid.Parse("5fc20000-0000-4000-8000-0000000000b1");
    private static readonly Guid BinB = Guid.Parse("5fc20000-0000-4000-8000-0000000000b2");
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static ScanDraft Draft() => ScanDraft.OpenFree(ScanDraftId.New(), UserId, ScanFunction.Dispose);

    private static ScanDraftLine Line(ScanDraft draft, string code, decimal quantity, Guid? source = null, string? sourceCode = null) =>
        draft.AddLine(Guid.NewGuid(), code, Guid.NewGuid(), Item, false, quantity, false, false, Now, 2000, source, sourceCode);

    private static string Rule(Action action) =>
        action.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    [Fact]
    public void Quantity_line_keeps_its_source_and_serial_numbers_carry_none()
    {
        var draft = Draft();

        var line = Line(draft, "Q-1", 2m, BinA, "  L1-1-A-01 ");

        line.SourceLocationId.Should().Be(BinA);
        line.SourceCode.Should().Be("L1-1-A-01");
        Rule(() => draft.AddLine(Guid.NewGuid(), "S-1", Guid.NewGuid(), Item, true, 1m, false, false, Now, 2000, BinA, "L1-1-A-01"))
            .Should().Be(ScanRuleNames.CodeInvalid);
        Rule(() => Line(draft, "Q-2", 1m, Guid.Empty, "x")).Should().Be(ScanRuleNames.CodeInvalid);
        Line(draft, "Q-4", 1m).SourceCode.Should().BeEmpty();
    }

    [Fact]
    public void Long_path_of_a_bin_without_code_is_shortened_for_display_never_refused()
    {
        // Fach ohne vollständigen Platzcode: Teil 1 liefert den Pfad (Namen bis 200 Zeichen, mit «/» verbunden).
        var draft = Draft();
        var path = string.Join(" / ", new string('L', 80), new string('G', 60), new string('R', 40), "Fach 12");
        var exact = new string('X', 100);

        var line = Line(draft, "Q-1", 2m, BinA, path);
        var fits = Line(draft, "Q-2", 1m, BinB, exact);
        var legacy = Line(draft, "Q-3", 1m);
        draft.AssignSource(legacy.Id, BinA, path + "  ");

        line.SourceLocationId.Should().Be(BinA);
        line.SourceCode.Should().HaveLength(100).And.StartWith("\x2026").And.EndWith(" / Fach 12");
        path.Should().EndWith(line.SourceCode[1..]);
        fits.SourceCode.Should().Be(exact, "100 Zeichen passen ganz");
        legacy.SourceCode.Should().Be(line.SourceCode);
    }

    [Fact]
    public void Quantity_code_is_found_per_source_and_a_line_without_source_fits_every_bin()
    {
        var draft = Draft();
        var fromA = Line(draft, "Q-1", 2m, BinA, "A");
        var legacy = Line(draft, "Q-2", 1m);

        draft.FindQuantityCode("q-1", BinA).Should().BeSameAs(fromA);
        draft.FindQuantityCode("Q-1", BinB).Should().BeNull();
        draft.FindQuantityCode("Q-1", null).Should().BeSameAs(fromA);
        draft.FindQuantityCode("Q-2", BinB).Should().BeSameAs(legacy);
        draft.FindQuantityCode(string.Empty, BinA).Should().BeNull();
    }

    [Fact]
    public void Source_is_assigned_once_to_a_line_without_source()
    {
        var draft = Draft();
        var legacy = Line(draft, "Q-1", 2m);
        var revision = draft.Revision;

        draft.AssignSource(legacy.Id, BinA, "L1-1-A-01");
        var afterFirst = draft.Revision;
        draft.AssignSource(legacy.Id, BinA, "L1-1-A-01");

        legacy.SourceLocationId.Should().Be(BinA);
        afterFirst.Should().Be(revision + 1);
        draft.Revision.Should().Be(afterFirst, "dieselbe Quelle ändert nichts");
        Rule(() => draft.AssignSource(legacy.Id, BinB, "L1-1-B-02")).Should().Be(ScanRuleNames.CodeInvalid);
    }

    [Fact]
    public void Submit_writes_a_new_line_per_bin_and_replaces_the_quantity_of_the_same_bin()
    {
        var draft = Draft();
        var settings = new WmsScannerSettings();
        ScanDecision Added(decimal quantity, Guid? source, string? code) =>
            ScanDecision.Added(string.Empty, new ScanLinePlan("Q-1", Guid.NewGuid(), Item, false, quantity, SourceLocationId: source, SourceCode: code));
        ScanRequest Request() => new(Guid.NewGuid(), "Q-1", null, null, ScanConfirmation.None);

        SubmitScanHandler.Apply(draft, Added(2m, BinA, "A"), Request(), Now, settings);
        SubmitScanHandler.Apply(draft, Added(3m, BinB, "B"), Request(), Now, settings);
        SubmitScanHandler.Apply(draft, Added(5m, BinA, "A"), Request(), Now, settings);

        draft.Lines.Select(line => (line.SourceLocationId, line.SourceCode, line.Quantity))
            .Should().Equal((BinA, "A", 5m), (BinB, "B", 3m));
    }

    [Fact]
    public void Submit_gives_a_line_without_source_the_chosen_bin()
    {
        var draft = Draft();
        var legacy = Line(draft, "Q-1", 2m);

        SubmitScanHandler.Apply(
            draft,
            ScanDecision.Added(string.Empty, new ScanLinePlan("Q-1", Guid.NewGuid(), Item, false, 4m, SourceLocationId: BinA, SourceCode: "A")),
            new ScanRequest(Guid.NewGuid(), "Q-1", null, 4m, ScanConfirmation.None, BinA),
            Now,
            new WmsScannerSettings());

        draft.Lines.Should().ContainSingle();
        legacy.Quantity.Should().Be(4m);
        legacy.SourceLocationId.Should().Be(BinA);
        legacy.SourceCode.Should().Be("A");
    }

    [Fact]
    public void Command_refuses_an_empty_source_id()
    {
        var validator = new SubmitScanValidator();

        validator.Validate(new SubmitScan(Guid.NewGuid(), Guid.NewGuid(), "Q-1", null, null, ScanConfirmation.None, Guid.Empty)).IsValid.Should().BeFalse();
        validator.Validate(new SubmitScan(Guid.NewGuid(), Guid.NewGuid(), "Q-1", null, null, ScanConfirmation.None, BinA)).IsValid.Should().BeTrue();
        validator.Validate(new SubmitScan(Guid.NewGuid(), Guid.NewGuid(), "Q-1", null, null, ScanConfirmation.None)).IsValid.Should().BeTrue();
    }
}
