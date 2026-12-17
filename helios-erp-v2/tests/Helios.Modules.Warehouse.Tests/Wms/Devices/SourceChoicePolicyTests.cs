using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Tests.Wms.Devices.Functions;
using Helios.Modules.Warehouse.Tests.Wms.Devices.Orders;
using NSubstitute;
using Xunit;
using FreeKit = Helios.Modules.Warehouse.Tests.Wms.Devices.Functions.ScannerFunctionTestKit;
using OrderKit = Helios.Modules.Warehouse.Tests.Wms.Devices.Orders.ScannerOrderTestKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices;

/// <summary>
/// Fachwahl am Gerät für Mengenartikel (W6b): «Auftrag Auslagern» (S3), «Entsorgen» und «Umlagern Ausgang» (S4) fragen
/// bei mehreren Fächern «Aus welchem Fach?», prüfen das gewählte Fach (Bestand des Artikels, Menge) und schreiben es in
/// die Zeile; mit genau einem Fach bleibt es ohne Rückfrage. Erfundene Werte.
/// </summary>
public sealed class SourceChoicePolicyTests
{
    private static readonly Guid SecondBinId = Guid.Parse("5fc00000-0000-4000-8000-0000000000b2");
    private static readonly Guid ForeignBinId = Guid.Parse("5fc00000-0000-4000-8000-0000000000b9");
    private const string SecondBin = "L1-1-B-02";

    private static WmsItemLocationDto At(Guid id, string code, decimal quantity) => new(id, code, quantity, DateTimeOffset.UnixEpoch);

    private static ScanRequest Chosen(Guid? source, decimal? quantity = null, ScanConfirmation confirm = ScanConfirmation.None) =>
        new(Guid.NewGuid(), "x", null, quantity, confirm, source);

    /// <summary>«Auftrag Auslagern» mit dem Mengenartikel in zwei Fächern (3 und 4 Stück).</summary>
    private static (OrderKit Kit, ScanDraft Draft) Issue(decimal ordered = 10m, params WmsItemLocationDto[] bins)
    {
        var kit = new OrderKit();
        OrderKit.Lock(kit.AddOrder((OrderKit.QuantityItemId, ordered, WmsLineTypes.Issue)), WmsDirection.Issue);
        IReadOnlyList<WmsItemLocationDto> locations = bins.Length > 0 ? bins : [At(OrderKit.BinId, OrderKit.BinCode, 3m), At(SecondBinId, SecondBin, 4m)];
        kit.Lookup.GetItemLocationsAsync(OrderKit.QuantityItemId, Arg.Any<CancellationToken>()).Returns(locations);
        return (kit, kit.Draft(WmsDirection.Issue));
    }

    // ---- Auftrag Auslagern (S3) -------------------------------------------------------------------

    [Fact]
    public async Task Issue_in_several_bins_asks_which_bin_and_lists_only_bins_with_stock()
    {
        var (kit, draft) = Issue(10m, At(OrderKit.BinId, OrderKit.BinCode, 3m), At(Guid.NewGuid(), "L1-1-C-03", -2m), At(SecondBinId, SecondBin, 4m));

        var asked = await kit.Issue.EvaluateAsync(draft, OrderKit.Known(OrderKit.QuantityCode("Q-1")), OrderKit.Request(), CancellationToken.None);

        asked.Verdict.Should().Be(ScanVerdict.ConfirmationRequired);
        asked.Confirmation.Should().Be(ScanConfirmation.None, "keine Ja/Nein-Frage, sondern die Wahl eines Fachs");
        asked.Rule.Should().Be(ScanSourceChoice.Rule);
        asked.Message.Should().Be("A-200 Sockel: Aus welchem Fach?");
        asked.Sources.Should().Equal(new ScanSourceDto(OrderKit.BinId, OrderKit.BinCode, 3m), new ScanSourceDto(SecondBinId, SecondBin, 4m));
        asked.SuggestedQuantity.Should().BeNull();
        asked.Line.Should().BeNull();
    }

    [Fact]
    public async Task Question_shows_at_most_200_bins()
    {
        var bins = Enumerable.Range(1, 205).Select(index => At(Guid.NewGuid(), $"L1-1-A-{index:000}", 1m)).ToArray();
        var (kit, draft) = Issue(10m, bins);

        var asked = await kit.Issue.EvaluateAsync(draft, OrderKit.Known(OrderKit.QuantityCode("Q-1")), OrderKit.Request(), CancellationToken.None);

        asked.Sources.Should().HaveCount(ScanSourceChoice.MaxSources);
        asked.Sources![0].Code.Should().Be("L1-1-A-001", "die Reihenfolge der Fachhinweise bleibt (jüngster Bestand zuerst)");
    }

    [Fact]
    public async Task Issue_with_the_chosen_bin_asks_the_quantity_and_adds_the_line_from_that_bin()
    {
        var (kit, draft) = Issue();
        var code = OrderKit.QuantityCode("Q-1");

        var quantity = await kit.Issue.EvaluateAsync(draft, OrderKit.Known(code), Chosen(SecondBinId), CancellationToken.None);
        var added = await kit.Issue.EvaluateAsync(draft, OrderKit.Known(code), Chosen(SecondBinId, 4m), CancellationToken.None);

        quantity.Verdict.Should().Be(ScanVerdict.QuantityRequired);
        quantity.SuggestedQuantity.Should().Be(1m);
        added.Verdict.Should().Be(ScanVerdict.Added);
        added.Line.Should().BeEquivalentTo(new ScanLinePlan("Q-1", code.SerialId, OrderKit.QuantityItemId, false, 4m, false, false, SecondBinId, SecondBin));
    }

    [Fact]
    public async Task Issue_quantity_over_the_stock_of_the_chosen_bin_is_refused()
    {
        var (kit, draft) = Issue();

        var refused = await kit.Issue.EvaluateAsync(draft, OrderKit.Known(OrderKit.QuantityCode("Q-1")), Chosen(OrderKit.BinId, 4m), CancellationToken.None);

        refused.Verdict.Should().Be(ScanVerdict.Rejected);
        refused.Rule.Should().Be(WmsRuleNames.StockInsufficient);
        refused.Message.Should().Be("Im Fach L1-1-A-01 liegen nur 3 von A-200.");
    }

    [Fact]
    public async Task Lines_from_the_same_bin_count_against_its_stock_lines_from_another_bin_do_not()
    {
        var (kit, draft) = Issue();
        draft.AddLine(Guid.NewGuid(), "Q-2", Guid.NewGuid(), OrderKit.QuantityItemId, false, 3m, false, false, DateTimeOffset.UnixEpoch, 2000, SecondBinId, SecondBin);

        var sameBin = await kit.Issue.EvaluateAsync(draft, OrderKit.Known(OrderKit.QuantityCode("Q-1")), Chosen(SecondBinId, 2m), CancellationToken.None);
        var otherBin = await kit.Issue.EvaluateAsync(draft, OrderKit.Known(OrderKit.QuantityCode("Q-1")), Chosen(OrderKit.BinId, 3m), CancellationToken.None);

        sameBin.Rule.Should().Be(WmsRuleNames.StockInsufficient);
        sameBin.Message.Should().Be("Im Fach L1-1-B-02 liegen nur 4 von A-200; in der Liste stehen schon 3.");
        otherBin.Verdict.Should().Be(ScanVerdict.Added);
        otherBin.Line!.SourceLocationId.Should().Be(OrderKit.BinId);
    }

    [Fact]
    public async Task Chosen_foreign_bin_is_refused_without_reading_its_content()
    {
        // Nachprüfung FW: Für den Text las die Prüfung früher den ganzen Inhalt des fremden Fachs (Seriennummern, Karten).
        var (kit, draft) = Issue();

        var refused = await kit.Issue.EvaluateAsync(draft, OrderKit.Known(OrderKit.QuantityCode("Q-1")), Chosen(ForeignBinId, 1m), CancellationToken.None);

        refused.Verdict.Should().Be(ScanVerdict.Rejected);
        refused.Rule.Should().Be(ScanSourceChoice.SourceWithoutStock);
        refused.Message.Should().Be("Das gewählte Fach führt keinen Bestand von A-200 Sockel; bitte ein Fach aus der Liste wählen.");
        refused.Line.Should().BeNull();
        await kit.Lookup.DidNotReceiveWithAnyArgs().GetBinContentAsync(default, default!, default);
    }

    [Fact]
    public async Task Chosen_bin_without_stock_and_unknown_bin_are_refused()
    {
        var (kit, draft) = Issue(10m, At(OrderKit.BinId, OrderKit.BinCode, -1m), At(SecondBinId, SecondBin, 4m));

        var empty = await kit.Issue.EvaluateAsync(draft, OrderKit.Known(OrderKit.QuantityCode("Q-1")), Chosen(OrderKit.BinId, 1m), CancellationToken.None);
        var unknown = await kit.Issue.EvaluateAsync(draft, OrderKit.Known(OrderKit.QuantityCode("Q-1")), Chosen(Guid.NewGuid(), 1m), CancellationToken.None);

        empty.Rule.Should().Be(ScanSourceChoice.SourceWithoutStock);
        empty.Message.Should().Be("Im Fach L1-1-A-01 liegt kein Bestand von A-200 Sockel; bitte ein Fach aus der Liste wählen.");
        unknown.Rule.Should().Be(ScanSourceChoice.SourceWithoutStock);
        unknown.Message.Should().Be("Das gewählte Fach führt keinen Bestand von A-200 Sockel; bitte ein Fach aus der Liste wählen.");
        await kit.Lookup.DidNotReceiveWithAnyArgs().GetBinContentAsync(default, default!, default);
    }

    [Fact]
    public async Task Item_without_a_bin_with_stock_is_refused_with_a_text_that_also_fits_stock_outside_bins()
    {
        // Das Nachschlagen liefert nur Fächer: Bestand an einem Regal oder Container ausserhalb fehlt dort. Der Text sagt
        // nicht mehr «nicht an Lager», denn der Artikel kann an Lager sein (Nachprüfung FW).
        var (kit, draft) = Issue(10m, At(OrderKit.BinId, OrderKit.BinCode, 0m));
        var free = new FreeKit();
        free.Lookup.GetItemLocationsAsync(FreeKit.QuantityItemId, Arg.Any<CancellationToken>()).Returns([]);

        var issue = await kit.Issue.EvaluateAsync(draft, OrderKit.Known(OrderKit.QuantityCode("Q-1")), OrderKit.Request(2m), CancellationToken.None);
        var transfer = await free.TransferOut.EvaluateAsync(
            FreeKit.Draft(ScanFunction.TransferOut), FreeKit.Known(FreeKit.QuantityCode("Q-1")), FreeKit.Request(2m), CancellationToken.None);

        issue.Verdict.Should().Be(ScanVerdict.Rejected);
        issue.Rule.Should().Be(WmsRuleNames.SourceRequired);
        issue.Message.Should().Be("A-200 Sockel: liegt in keinem Fach mit Bestand; Bestand ausserhalb der Fächer nur über die Handbuchung.");
        transfer.Rule.Should().Be(WmsRuleNames.SourceRequired);
        transfer.Message.Should().Be("A-200 Schrauben: " + ScanSourceChoice.NoBin);
    }

    [Fact]
    public async Task Exactly_one_bin_needs_no_question_and_the_line_carries_it()
    {
        var (kit, draft) = Issue(10m, At(OrderKit.BinId, OrderKit.BinCode, 5m));

        var added = await kit.Issue.EvaluateAsync(draft, OrderKit.Known(OrderKit.QuantityCode("Q-1")), OrderKit.Request(2m), CancellationToken.None);

        added.Verdict.Should().Be(ScanVerdict.Added, "unverändert: kein «Aus welchem Fach?»");
        added.Line!.SourceLocationId.Should().Be(OrderKit.BinId);
        added.Line.SourceCode.Should().Be(OrderKit.BinCode);
    }

    [Fact]
    public async Task Receipt_ignores_a_sent_source()
    {
        var kit = new OrderKit();
        OrderKit.Lock(kit.AddOrder((OrderKit.QuantityItemId, 5m, WmsLineTypes.Receipt)), WmsDirection.Receipt);

        var added = await kit.Receipt.EvaluateAsync(kit.Draft(WmsDirection.Receipt), OrderKit.Known(OrderKit.QuantityCode("Q-1")), Chosen(SecondBinId, 2m), CancellationToken.None);

        added.Verdict.Should().Be(ScanVerdict.Added);
        added.Line!.SourceLocationId.Should().BeNull("beim Einlagern bestimmt der gescannte Platz das Ziel; eine Quelle gibt es nicht");
        await kit.Lookup.DidNotReceiveWithAnyArgs().GetItemLocationsAsync(default, default);
    }

    // ---- Entsorgen, Umlagern Ausgang (S4) ---------------------------------------------------------

    [Theory]
    [InlineData(ScanFunction.Dispose)]
    [InlineData(ScanFunction.TransferOut)]
    public async Task Free_outgoing_functions_ask_check_and_carry_the_chosen_bin(ScanFunction function)
    {
        var kit = new FreeKit();
        kit.Lookup.GetItemLocationsAsync(FreeKit.QuantityItemId, Arg.Any<CancellationToken>())
            .Returns([At(FreeKit.BinId, "L1-1-A-01", 5m), At(FreeKit.OtherBinId, "L1-1-A-02", 3m)]);
        var policy = kit.Policies.Single(candidate => candidate.Function == function);
        var draft = FreeKit.Draft(function);
        var code = FreeKit.QuantityCode("Q-1");

        var asked = await policy.EvaluateAsync(draft, FreeKit.Known(code), FreeKit.Request(), CancellationToken.None);
        var quantity = await policy.EvaluateAsync(draft, FreeKit.Known(code), Chosen(FreeKit.OtherBinId), CancellationToken.None);
        var tooMany = await policy.EvaluateAsync(draft, FreeKit.Known(code), Chosen(FreeKit.OtherBinId, 4m), CancellationToken.None);
        var added = await policy.EvaluateAsync(draft, FreeKit.Known(code), Chosen(FreeKit.OtherBinId, 3m), CancellationToken.None);

        asked.Verdict.Should().Be(ScanVerdict.ConfirmationRequired);
        asked.Rule.Should().Be(ScanSourceChoice.Rule);
        asked.Message.Should().Be("A-200 Schrauben: Aus welchem Fach?");
        asked.Sources!.Select(source => source.LocationId).Should().Equal(FreeKit.BinId, FreeKit.OtherBinId);
        quantity.Verdict.Should().Be(ScanVerdict.QuantityRequired);
        tooMany.Rule.Should().Be(WmsRuleNames.StockInsufficient);
        tooMany.Message.Should().Be("Im Fach L1-1-A-02 liegen nur 3 von A-200.");
        added.Line.Should().BeEquivalentTo(new ScanLinePlan("Q-1", code.SerialId, FreeKit.QuantityItemId, false, 3m, false, false, FreeKit.OtherBinId, "L1-1-A-02"));
    }

    [Theory]
    [InlineData(ScanFunction.StoreIn)]
    [InlineData(ScanFunction.TransferIn)]
    public async Task Incoming_functions_ignore_a_sent_source(ScanFunction function)
    {
        var kit = new FreeKit();
        var policy = kit.Policies.Single(candidate => candidate.Function == function);
        var code = function == ScanFunction.TransferIn ? FreeKit.QuantityCode("Q-1") with { State = SerialState.InTransit } : FreeKit.QuantityCode("Q-1");

        var added = await policy.EvaluateAsync(FreeKit.Draft(function), FreeKit.Known(code), Chosen(FreeKit.OtherBinId, 2m), CancellationToken.None);

        added.Verdict.Should().Be(ScanVerdict.Added);
        added.Line!.SourceLocationId.Should().BeNull();
        await kit.Lookup.DidNotReceiveWithAnyArgs().GetItemLocationsAsync(default, default);
    }

    [Fact]
    public async Task Serial_numbers_keep_their_own_bin_even_with_a_sent_source()
    {
        var kit = new FreeKit();

        var added = await kit.Dispose.EvaluateAsync(FreeKit.Draft(ScanFunction.Dispose), FreeKit.Known(FreeKit.Serial("S-1")), Chosen(FreeKit.OtherBinId), CancellationToken.None);

        added.Verdict.Should().Be(ScanVerdict.Added);
        added.Line!.SourceLocationId.Should().BeNull("die Seriennummer trägt ihr Fach (Kern WR-43)");
        await kit.Lookup.DidNotReceiveWithAnyArgs().GetItemLocationsAsync(default, default);
    }
}
