#if HELIOS_LEGACY_IMPORT
using System.Text.Json;
using FluentAssertions;
using FluentResults;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Serials;

namespace Helios.Modules.Warehouse.Tests.Wms.Import;

/// <summary>
/// Befehl <c>wms-align</c> ohne Datenbank (WR-97, C-097): Vorschau mit Auswahl-Datei, Ausführung nur mit Auswahl oder
/// <c>--accept-proposal</c>, Bericht wie die anderen Befehle. Alle Nummern sind erfunden.
/// </summary>
public sealed class WmsAlignTests : IDisposable
{
    private static readonly Guid BookingId = Guid.Parse("0d000000-0000-4000-8000-0000000000b1");
    private static readonly Guid Chair = Guid.Parse("0d000000-0000-4000-8000-0000000000a1");
    private static readonly Guid Table = Guid.Parse("0d000000-0000-4000-8000-0000000000a2");
    private static readonly Guid Bin = Guid.Parse("0d000000-0000-4000-8000-0000000000f1");
    private static readonly Guid SerialA = Guid.Parse("0d000000-0000-4000-8000-000000000051");
    private static readonly Guid SerialB = Guid.Parse("0d000000-0000-4000-8000-000000000052");

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "helios-wms-align-" + Guid.NewGuid().ToString("N"));
    private readonly List<AlignSerialStock> _commands = [];
    private int _saves;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Probelauf_schreibt_nur_Bericht_und_Auswahl_Datei()
    {
        var path = Path.Combine(_directory, "auswahl.json");
        var (flow, report) = Flow(new WmsAlignOptions(true, path, false, null));

        await flow.RunAsync(CancellationToken.None);

        _commands.Should().BeEmpty();
        _saves.Should().Be(0);
        report.Counts["Zellen: Seriennummern anlegen"].Should().Be(1);
        report.Counts["Seriennummern anzulegen"].Should().Be(2);
        report.Counts["Seriennummern auszubuchen"].Should().Be(1);
        report.Counts["Hinweis " + WmsAlignRuleNames.Fraction].Should().Be(1);
        report.NotImported.Should().Be(1);
        report.Issues.Should().Contain(line => line.StartsWith("K001 Stuhl in H1-00-R01-01-00: Bestand 3, Seriennummern 1", StringComparison.Ordinal));
        report.Issues.Should().Contain(line => line.Contains("Vorschlag: SN-A", StringComparison.Ordinal));
        var file = JsonSerializer.Deserialize<WmsAlignSelectionFile>(await File.ReadAllTextAsync(path), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        file.BookingId.Should().Be(BookingId);
        file.Cells.Should().HaveCount(2, "nur Zellen mit Handlung");
        file.Cells.Single(cell => cell.ItemId == Table).SerialNumberIds.Should().Equal(SerialA);
        file.Cells.Single(cell => cell.ItemId == Table).Candidates.Should().HaveCount(2);
    }

    [Fact]
    public async Task Ohne_Probelauf_nur_mit_Auswahl_oder_Vorschlag()
    {
        var (flow, _) = Flow(new WmsAlignOptions(false, null, false, null));

        var act = () => flow.RunAsync(CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>().WithMessage("*--selection*--accept-proposal*");
        _commands.Should().BeEmpty();
        _saves.Should().Be(0);
    }

    [Fact]
    public async Task Auswahl_Datei_wird_genau_so_ausgefuehrt_und_gespeichert()
    {
        var path = Path.Combine(_directory, "auswahl.json");
        await Flow(new WmsAlignOptions(true, path, false, null)).Flow.RunAsync(CancellationToken.None);

        // Der Administrator wählt eine andere Seriennummer als vorgeschlagen.
        var json = (await File.ReadAllTextAsync(path)).Replace(SerialA.ToString(), SerialB.ToString(), StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, json.Replace("\"candidates\"", "\"candidatesX\"", StringComparison.Ordinal));
        var (flow, report) = Flow(new WmsAlignOptions(false, path, false, null));

        await flow.RunAsync(CancellationToken.None);

        var command = _commands.Should().ContainSingle().Subject;
        command.BookingId.Should().Be(BookingId, "dieselbe Datei noch einmal liefert das gespeicherte Ergebnis (WR-40)");
        command.Cells.Should().HaveCount(2);
        command.Cells.Single(cell => cell.ItemId == Table).SerialNumberIds.Should().Equal(SerialB);
        command.Cells.Single(cell => cell.ItemId == Chair).Should().Match<SerialAlignCellInput>(cell => cell.ExpectedStock == 3m && cell.ExpectedSerialCount == 1 && cell.SerialNumberIds.Count == 0);
        _saves.Should().Be(1);
        report.Failed.Should().Be(0);
        report.Counts["Seriennummern neu (Etiketten drucken)"].Should().Be(2);
        report.Issues.Should().Contain("neu: 00000007-00000001 (K001 Stuhl in H1-00-R01-01-00)");
    }

    [Fact]
    public async Task Vorschlag_annehmen_fuehrt_die_frische_Vorschau_aus()
    {
        var (flow, report) = Flow(new WmsAlignOptions(false, null, true, null));

        await flow.RunAsync(CancellationToken.None);

        var command = _commands.Should().ContainSingle().Subject;
        command.Cells.Should().BeEquivalentTo(Preview().ToSelection());
        command.Cells.Single(cell => cell.ItemId == Table).SerialNumberIds.Should().Equal(SerialA);
        _saves.Should().Be(1);
        report.Imported.Should().Be(3);
    }

    [Fact]
    public async Task Abgelehnte_Ausfuehrung_speichert_nichts_und_meldet()
    {
        var (flow, report) = Flow(
            new WmsAlignOptions(false, null, true, null),
            Result.Fail<SerialAlignResult>(WarehouseErrors.Rule(WmsAlignRuleNames.Changed, "K001 Stuhl in H1-00-R01-01-00: Bestand 4 statt 3")));

        await flow.RunAsync(CancellationToken.None);

        _saves.Should().Be(0);
        report.Failed.Should().Be(1);
        report.Issues.Should().Contain(line => line.Contains("Bestand 4 statt 3", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Auswahl_Datei_eines_anderen_Lagerkunden_bricht_ab()
    {
        var path = Path.Combine(_directory, "auswahl.json");
        await Flow(new WmsAlignOptions(true, path, false, null)).Flow.RunAsync(CancellationToken.None);
        var (flow, _) = Flow(new WmsAlignOptions(false, path, false, Guid.Parse("0d000000-0000-4000-8000-0000000000c9")));

        var act = () => flow.RunAsync(CancellationToken.None);

        await act.Should().ThrowAsync<InvalidDataException>();
        _commands.Should().BeEmpty();
    }

    [Fact]
    public void Optionen_werden_geprueft()
    {
        var client = Guid.Parse("0d000000-0000-4000-8000-0000000000c1");

        WmsAlignOptions.Parse(["wms-align", "--dir", "x", "--client", client.ToString(), "--accept-proposal"], dryRun: false)
            .Should().Be(new WmsAlignOptions(false, null, true, client));
        WmsAlignOptions.Parse(["wms-align", "--selection", "a.json", "--dry-run"], dryRun: true).SelectionPath.Should().Be(Path.GetFullPath("a.json"));
        FluentActions.Invoking(() => WmsAlignOptions.Parse(["wms-align", "--client", "kein"], dryRun: false)).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => WmsAlignOptions.Parse(["wms-align", "--selection", "--dry-run"], dryRun: true)).Should().Throw<InvalidDataException>();
    }

    private (WmsAlignFlow Flow, OrderImportReport Report) Flow(WmsAlignOptions options, Result<SerialAlignResult>? outcome = null)
    {
        var report = new OrderImportReport { Command = WmsAlign.Command, DryRun = options.DryRun };
        var flow = new WmsAlignFlow
        {
            Options = options,
            Report = report,
            PreviewAsync = _ => Task.FromResult(Result.Ok(Preview())),
            AlignAsync = (command, _) =>
            {
                _commands.Add(command);
                return Task.FromResult(outcome ?? Result.Ok(new SerialAlignResult(
                    command.BookingId,
                    true,
                    false,
                    [new SerialAlignSerialDto(Guid.NewGuid(), "00000007-00000001", Chair, Bin), new SerialAlignSerialDto(Guid.NewGuid(), "00000007-00000002", Chair, Bin)],
                    [new SerialAlignSerialDto(SerialA, "SN-A", Table, Bin)],
                    [])));
            },
            SaveAsync = _ =>
            {
                _saves++;
                return Task.FromResult(1);
            },
            NewBookingId = () => BookingId,
        };
        return (flow, report);
    }

    private static SerialAlignPreviewDto Preview() =>
        new(
            [
                new SerialAlignCellDto(Guid.Empty, Chair, "K001", "Stuhl", Bin, "H1-00-R01-01-00", 3m, 1, SerialAlignAction.Create, 2, [], null, null),
                new SerialAlignCellDto(
                    Guid.Empty,
                    Table,
                    "K002",
                    "Tisch",
                    Bin,
                    "H1-00-R01-01-00",
                    1m,
                    2,
                    SerialAlignAction.Remove,
                    1,
                    [new SerialAlignCandidateDto(SerialA, "SN-A", null, true), new SerialAlignCandidateDto(SerialB, "SN-B", DateTimeOffset.UnixEpoch, false)],
                    null,
                    null),
                new SerialAlignCellDto(Guid.Empty, Guid.NewGuid(), "K003", "Lampe", Bin, "H1-00-R01-01-00", 1.5m, 0, SerialAlignAction.None, 0, [], WmsAlignRuleNames.Fraction, "keine ganze Zahl"),
            ],
            0,
            Array.Empty<WmsBookingIssue>());
}
#endif
