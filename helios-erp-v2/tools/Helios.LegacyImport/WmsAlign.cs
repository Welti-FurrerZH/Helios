using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Angleichung der Seriennummern an den Bestand am Stichtag (Befehl <c>wms-align</c>; Entwurf «WMS-Kern» WR-97, Entscheid
/// C-097): nach <c>wms-check</c> und der Klärung der Abweichungsliste durch den Fachbereich. Zwei Schritte:
/// <list type="bullet">
/// <item><c>--dry-run</c>: nur die Vorschau (Bericht; mit <c>--selection &lt;datei&gt;</c> zusätzlich der Vorschlag als
/// Auswahl-Datei zum Prüfen und Ändern).</item>
/// <item>ohne <c>--dry-run</c>: nur mit <c>--selection &lt;datei&gt;</c> (genau diese Auswahl) oder
/// <c>--accept-proposal</c> (der Vorschlag einer frischen Vorschau).</item>
/// </list>
/// Liest keine Exporte; <c>--dir</c> bestimmt nur den Ort des Berichts. Bucht keinen Bestand.
/// </summary>
public static class WmsAlign
{
    public const string Command = "wms-align";

    /// <summary>Auswahl-Datei: mit <c>--dry-run</c> geschrieben, sonst gelesen.</summary>
    public const string SelectionOption = "--selection";

    /// <summary>Den Vorschlag einer frischen Vorschau ohne Auswahl-Datei ausführen.</summary>
    public const string AcceptProposalOption = "--accept-proposal";

    /// <summary>Nur dieser Lagerkunde (Id im neuen System).</summary>
    public const string ClientOption = "--client";

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        string[] args,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(args);
        return OrderImportRunner.RunAsync(reportPath, () => AlignAsync(services, tenantId, dryRun, args, cancellationToken), cancellationToken);
    }

    private static async Task<OrderImportReport> AlignAsync(IServiceProvider services, Guid tenantId, bool dryRun, string[] args, CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var options = WmsAlignOptions.Parse(args, dryRun);
        var report = new OrderImportReport { Command = Command, Tables = "Bestand und Seriennummern im neuen System (keine Exporte)", DryRun = dryRun };
        var preview = ActivatorUtilities.CreateInstance<PreviewSerialStockAlignmentHandler>(services);
        var align = ActivatorUtilities.CreateInstance<AlignSerialStockHandler>(services);
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var flow = new WmsAlignFlow
        {
            Options = options,
            Report = report,
            PreviewAsync = ct => preview.Handle(new PreviewSerialStockAlignment(options.ClientId), ct),
            AlignAsync = (command, ct) => align.Handle(command, ct),
            SaveAsync = ct => warehouse.SaveChangesAsync(ct),
        };
        await flow.RunAsync(cancellationToken);
        return report;
    }
}

/// <summary>Angaben des Aufrufs von <c>wms-align</c>.</summary>
/// <param name="DryRun">Nur Vorschau.</param>
/// <param name="SelectionPath">Auswahl-Datei (mit Vorschau geschrieben, sonst gelesen).</param>
/// <param name="AcceptProposal">Den Vorschlag ausführen.</param>
/// <param name="ClientId">Nur dieser Lagerkunde.</param>
internal sealed record WmsAlignOptions(bool DryRun, string? SelectionPath, bool AcceptProposal, Guid? ClientId)
{
    public static WmsAlignOptions Parse(string[] args, bool dryRun)
    {
        ArgumentNullException.ThrowIfNull(args);
        var client = Option(args, WmsAlign.ClientOption);
        Guid? clientId = null;
        if (client is not null)
        {
            clientId = Guid.TryParse(client, out var parsed) && parsed != Guid.Empty
                ? parsed
                : throw new InvalidDataException($"{WmsAlign.ClientOption} erwartet die Id eines Lagerkunden, nicht '{client}'.");
        }

        var selection = Option(args, WmsAlign.SelectionOption);
        return new WmsAlignOptions(dryRun, selection is null ? null : Path.GetFullPath(selection), args.Contains(WmsAlign.AcceptProposalOption), clientId);
    }

    private static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        if (index < 0)
        {
            return null;
        }

        return index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal)
            ? args[index + 1]
            : throw new InvalidDataException($"{name} braucht einen Wert.");
    }
}

/// <summary>Auswahl-Datei: Vorschlag der Vorschau, vom Administrator geprüft und gegebenenfalls geändert.</summary>
/// <param name="BookingId">Vorgangsschlüssel (dieselbe Datei noch einmal liefert das gespeicherte Ergebnis, WR-40).</param>
/// <param name="ClientId">Lagerkunde; leer = alle.</param>
/// <param name="Cells">Die Zellen mit Handlung.</param>
internal sealed record WmsAlignSelectionFile(Guid BookingId, Guid? ClientId, IReadOnlyList<WmsAlignSelectionCell> Cells);

/// <summary>
/// Eine Zelle der Auswahl-Datei. Gelesen werden nur <c>ItemId</c>, <c>LocationId</c>, <c>ExpectedStock</c>,
/// <c>ExpectedSerialCount</c> und <c>SerialNumberIds</c>; die übrigen Felder sind zum Lesen für Menschen.
/// </summary>
internal sealed record WmsAlignSelectionCell(
    string ItemNumber,
    string ItemName,
    string LocationCode,
    string Action,
    int Count,
    Guid ItemId,
    Guid LocationId,
    decimal ExpectedStock,
    int ExpectedSerialCount,
    IReadOnlyList<Guid> SerialNumberIds,
    IReadOnlyList<SerialAlignCandidateDto> Candidates,
    string? Note);

/// <summary>Ablauf von <c>wms-align</c> ohne Datenbank (Vorschau, Ausführung und Speichern kommen von aussen).</summary>
internal sealed class WmsAlignFlow
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,

        // Umlaute lesbar statt als Escape-Folge; die Datei wird von Menschen geprüft.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    // Artikel und Fach je Zelle für die Zeilen des Berichts.
    private readonly Dictionary<(Guid ItemId, Guid LocationId), string> _labels = [];

    public required WmsAlignOptions Options { get; init; }

    public required OrderImportReport Report { get; init; }

    public required Func<CancellationToken, Task<Result<SerialAlignPreviewDto>>> PreviewAsync { get; init; }

    public required Func<AlignSerialStock, CancellationToken, Task<Result<SerialAlignResult>>> AlignAsync { get; init; }

    public required Func<CancellationToken, Task<int>> SaveAsync { get; init; }

    /// <summary>Neuer Vorgangsschlüssel (in Tests fest).</summary>
    public Func<Guid> NewBookingId { get; init; } = Guid.CreateVersion7;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (Options.DryRun)
        {
            await PreviewOnlyAsync(cancellationToken);
            return;
        }

        if (Options.SelectionPath is null && !Options.AcceptProposal)
        {
            throw new InvalidDataException(
                $"Ohne --dry-run gleicht {WmsAlign.Command} nur mit {WmsAlign.SelectionOption} <datei> (geprüfte Auswahl) oder {WmsAlign.AcceptProposalOption} an.");
        }

        var command = Options.SelectionPath is { } path
            ? await ReadSelectionAsync(path, cancellationToken)
            : await ProposalAsync(cancellationToken);
        if (command is null)
        {
            return;
        }

        var validation = new AlignSerialStockValidator().Validate(command);
        if (!validation.IsValid)
        {
            Fail(validation.Errors.Select(error => error.ErrorMessage));
            return;
        }

        var result = await AlignAsync(command, cancellationToken);
        if (result.IsFailed)
        {
            // Nichts gespeichert: die Auswahl passt nicht mehr zum Stand (Vorschau neu laden).
            Fail(result.Errors.Select(error => error.Message));
            return;
        }

        // Die Ausführung speichert schon in ihrer Klammer (Transaktion mit Sperre, IWmsSerialAlignGuard); wie das Speichern
        // des Befehls in der Route findet dieser Schritt danach nichts mehr vor.
        await SaveAsync(cancellationToken);
        var value = result.Value;
        Report.Count(value.WasRepeated ? "Vorgang schon ausgeführt (gespeichertes Ergebnis)" : "Vorgang ausgeführt");
        Report.Imported = value.Created.Count + value.Removed.Count;
        Report.Count("Seriennummern neu (Etiketten drucken)", value.Created.Count);
        Report.Count("Seriennummern ausgebucht", value.Removed.Count);
        foreach (var issue in value.Issues)
        {
            Report.Count("Hinweis " + issue.Rule);
            Report.Issues.Add(issue.Message);
        }

        Report.Issues.AddRange(value.Created.Select(serial => $"neu: {serial.Number} ({Label(serial)})"));
        Report.Issues.AddRange(value.Removed.Select(serial => $"ausgebucht: {serial.Number} ({Label(serial)})"));
    }

    private async Task PreviewOnlyAsync(CancellationToken cancellationToken)
    {
        var preview = await LoadPreviewAsync(cancellationToken);
        if (preview is null)
        {
            return;
        }

        Describe(preview);
        if (Options.SelectionPath is { } path)
        {
            var file = new WmsAlignSelectionFile(
                NewBookingId(),
                Options.ClientId,
                preview.Cells.Where(cell => cell.Action != SerialAlignAction.None).Select(Cell).ToList());
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(file, JsonOptions), cancellationToken);
            Report.Count("Auswahl-Datei geschrieben (Zellen)", file.Cells.Count);
        }
    }

    private async Task<AlignSerialStock?> ProposalAsync(CancellationToken cancellationToken)
    {
        var preview = await LoadPreviewAsync(cancellationToken);
        if (preview is null)
        {
            return null;
        }

        Describe(preview);
        var selection = preview.ToSelection();
        if (selection.Count == 0)
        {
            Report.Count("nichts anzugleichen");
            return null;
        }

        return new AlignSerialStock(Options.ClientId, NewBookingId(), selection);
    }

    private async Task<AlignSerialStock> ReadSelectionAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            throw new InvalidDataException($"Die Auswahl-Datei '{path}' fehlt; zuerst mit --dry-run {WmsAlign.SelectionOption} <datei> schreiben.");
        }

        var file = JsonSerializer.Deserialize<WmsAlignSelectionFile>(await File.ReadAllTextAsync(path, cancellationToken), JsonOptions)
            ?? throw new InvalidDataException($"Die Auswahl-Datei '{path}' ist leer.");
        if (file.ClientId != Options.ClientId)
        {
            throw new InvalidDataException(
                $"Die Auswahl-Datei gilt für den Lagerkunden '{file.ClientId?.ToString() ?? "alle"}', der Aufruf für '{Options.ClientId?.ToString() ?? "alle"}'.");
        }

        Report.SourceRows = file.Cells?.Count ?? 0;
        foreach (var cell in file.Cells ?? [])
        {
            _labels[(cell.ItemId, cell.LocationId)] = $"{cell.ItemNumber} {cell.ItemName}".Trim() + " in " + cell.LocationCode;
        }

        return new AlignSerialStock(
            file.ClientId,
            file.BookingId,
            (file.Cells ?? [])
                .Select(cell => new SerialAlignCellInput(cell.ItemId, cell.LocationId, cell.ExpectedStock, cell.ExpectedSerialCount, cell.SerialNumberIds ?? []))
                .ToList());
    }

    private async Task<SerialAlignPreviewDto?> LoadPreviewAsync(CancellationToken cancellationToken)
    {
        var preview = await PreviewAsync(cancellationToken);
        if (preview.IsFailed)
        {
            Fail(preview.Errors.Select(error => error.Message));
            return null;
        }

        return preview.Value;
    }

    private void Describe(SerialAlignPreviewDto preview)
    {
        Report.SourceRows = preview.Cells.Count;
        foreach (var cell in preview.Cells)
        {
            var what = $"{cell.ItemNumber} {cell.ItemName}".Trim() + " in " + cell.LocationCode;
            _labels[(cell.ItemId, cell.LocationId)] = what;
            var counts = string.Create(CultureInfo.InvariantCulture, $"Bestand {cell.StockQuantity:0.######}, Seriennummern {cell.SerialCount}");
            switch (cell.Action)
            {
                case SerialAlignAction.Create:
                    Report.Count("Zellen: Seriennummern anlegen");
                    Report.Count("Seriennummern anzulegen", cell.Count);
                    Report.Issues.Add($"{what}: {counts} → {cell.Count} neu anlegen");
                    break;
                case SerialAlignAction.Remove:
                    Report.Count("Zellen: Seriennummern ausbuchen");
                    Report.Count("Seriennummern auszubuchen", cell.Count);
                    var proposed = string.Join(", ", cell.Serials.Where(serial => serial.Proposed).Select(serial => serial.Number));
                    Report.Issues.Add($"{what}: {counts} → {cell.Count} ausbuchen (Vorschlag: {proposed})");
                    break;
                default:
                    Report.NotImported++;
                    break;
            }

            if (cell.Rule is not null)
            {
                Report.Count("Hinweis " + cell.Rule);
                Report.Issues.Add($"{what}: {counts}. {cell.Note}");
            }
        }

        foreach (var issue in preview.Issues)
        {
            Report.Count("Hinweis " + issue.Rule);
            Report.Issues.Add(issue.Message);
        }
    }

    private static WmsAlignSelectionCell Cell(SerialAlignCellDto cell) =>
        new(
            cell.ItemNumber,
            cell.ItemName,
            cell.LocationCode,
            cell.Action == SerialAlignAction.Create ? "anlegen" : "ausbuchen",
            cell.Count,
            cell.ItemId,
            cell.LocationId,
            cell.StockQuantity,
            cell.SerialCount,
            cell.Serials.Where(serial => serial.Proposed).Select(serial => serial.SerialNumberId).ToList(),
            cell.Serials,
            cell.Note);

    private string Label(SerialAlignSerialDto serial) =>
        _labels.TryGetValue((serial.ItemId, serial.LocationId), out var label) ? label : $"Artikel {serial.ItemId} in {serial.LocationId}";

    private void Fail(IEnumerable<string> messages)
    {
        foreach (var message in messages)
        {
            Report.Failed++;
            Report.Issues.Add(message);
        }
    }
}
