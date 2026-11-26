using System.Globalization;
using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Tablet.Application.Inbound;

/// <summary>
/// Vergleich V4 (Entwurf 7.3): Der Koordinator kopiert abgelegte Rückdateien nach
/// <c>CompareFolder\XOR2Dispo</c>. Je Datei: lesen, Etappe suchen, Schlüssel auflösen, Buchung rechnen
/// wie beim Verbuchen und mit den übernommenen Ist-Zeilen und Liefermengen vergleichen, die XS:Dispo aus
/// derselben Datei erzeugt hat. Verbucht, verschoben oder gespeichert wird nichts ausser dem Lauf (Art 6).
/// Recht <c>tablet.transfer.admin</c>; der Bericht zählt je Feld und Befund ohne Werte, die Einzelbefunde
/// mit Werten gehen nur an den Aufrufer.
/// </summary>
public sealed class CompareInboundFilesHandler(
    TabletOptions options,
    ITabletFolder folder,
    ITabletOrderSource orders,
    TabletReturnLookupResolver resolver,
    ITabletReportRowSource rowSource,
    TabletInboundRunLog runs,
    ICurrentUser currentUser)
    : ICommandHandler<CompareInboundFiles, InboundCompareReportDto>
{
    public async Task<Result<InboundCompareReportDto>> Handle(CompareInboundFiles command, CancellationToken cancellationToken)
    {
        var access = TabletInboundAccess.Ensure(currentUser, TabletPermissions.Admin);
        if (access.IsFailed)
        {
            return access;
        }

        if (!options.Enabled)
        {
            return Result.Fail<InboundCompareReportDto>(TabletErrors.Rule(TabletRules.TransferDisabled, "Die Schnittstelle ist ausgeschaltet (Enabled)."));
        }

        var missing = !orders.IsAvailable ? UnavailableTabletOrderSource.PortName : resolver.MissingPort;
        if (missing is not null)
        {
            return Result.Fail<InboundCompareReportDto>(IntegrationErrors.Unavailable(missing));
        }

        var run = await runs.StartAsync(TabletRunKinds.Compare, currentUser.Id?.Value, cancellationToken);
        var sink = new InboundComparisonSink(TabletInboundRules.MaxCompareDetails);
        var entries = (await folder.ListAsync(TabletFolderKind.CompareInbound, cancellationToken))
            .Where(entry => TabletInboundFiles.IsReturnFileName(entry.Name))
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .Take(TabletInboundRules.MaxCompareFiles)
            .ToList();

        int files = 0, compared = 0, unreadable = 0, foreign = 0, unknown = 0, failed = 0;
        foreach (var entry in entries)
        {
            byte[]? bytes;
            try
            {
                bytes = entry.SizeBytes > ExportXmlReader.MaxFileBytes
                    ? null
                    : await folder.TryReadStableAsync(TabletFolderKind.CompareInbound, entry.Name, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                bytes = null;
            }

            files++;
            if (bytes is null)
            {
                unreadable++;
                continue;
            }

            var read = ExportXmlReader.Read(bytes);
            if (read.IsFailed || !TabletInboundMapping.QuantitiesFit(read.Value))
            {
                unreadable++;
                continue;
            }

            var content = read.Value;
            if (content.CompanyId != options.PortalCompanyId)
            {
                foreign++;
                continue;
            }

            // Der Leser hat die Kennung geprüft.
            _ = ExternalOrderId.TryParse(content.OrderId, out var orderNumber, out var taskNumber);
            var found = await orders.FindTaskAsync(orderNumber, taskNumber, cancellationToken);
            if (found.IsFailed)
            {
                failed++;
                continue;
            }

            if (found.Value is not { } task)
            {
                unknown++;
                continue;
            }

            var lookups = await resolver.ResolveAsync(ReturnPlanner.CollectKeys(content), cancellationToken);
            if (lookups.IsFailed)
            {
                failed++;
                continue;
            }

            IReadOnlyList<TabletReportRowValues>? values = null;
            if (rowSource.IsAvailable)
            {
                var rows = await rowSource.ListAsync(orderNumber, taskNumber, cancellationToken);
                if (rows.IsFailed)
                {
                    failed++;
                    continue;
                }

                values = rows.Value;
            }

            // Ohne Anhänge: verglichen werden nur Stunden, Kilometer, Pausen und Liefermengen.
            var plan = ReturnPlanner.Plan(content with { Signature = null, Signature2 = null, Infos = [] }, TabletInboundMapping.ForBooking(task), lookups.Value);
            InboundComparison.Compare(entry.Name, content.OrderId, plan, task, values, sink);
            compared++;
        }

        var counts = sink.Counts();
        runs.Finish(
            run,
            string.Create(
                CultureInfo.InvariantCulture,
                $"Vergleich V4: {files} Dateien, {compared} verglichen, {unreadable} unlesbar, {foreign} fremde Firma, {unknown} ohne Etappe, {failed} gescheitert; {sink.DifferenceCount} Abweichungen."),
            withErrors: failed > 0);

        return Result.Ok(new InboundCompareReportDto(
            run.Id,
            run.RunNumber,
            files,
            compared,
            unreadable,
            foreign,
            unknown,
            failed,
            counts,
            sink.Details,
            sink.Truncated,
            rowSource.IsAvailable));
    }
}

/// <summary>Felder und Befunde des Vergleichs V4.</summary>
public static class InboundCompareTerms
{
    public const string Row = "Zeile";
    public const string Hours = "Stunden";
    public const string Kilometres = "Kilometer";
    public const string Break = "Pause";
    public const string Delivered = "Liefermenge";
    public const string Position = "Position";

    public const string Equal = "gleich";
    public const string Missing = "fehlt";
    public const string Extra = "zusätzlich";
    public const string Different = "anderer Wert";

    /// <summary>Befund einer übersprungenen Position mit ihrem Regelnamen.</summary>
    public static string Skipped(string? rule) => string.IsNullOrEmpty(rule) ? "übersprungen" : $"übersprungen ({rule})";
}

/// <summary>Sammelt Befunde: Zahlen je Feld und Befund, Einzelbefunde ohne «gleich» bis zur Grenze.</summary>
internal sealed class InboundComparisonSink(int maxDetails)
{
    private readonly Dictionary<(string Field, string Finding), int> _counts = [];
    private readonly List<InboundCompareDifferenceDto> _details = [];

    public IReadOnlyList<InboundCompareDifferenceDto> Details => _details;

    public bool Truncated { get; private set; }

    public int DifferenceCount { get; private set; }

    public void Add(string fileName, string orderId, string field, string finding, string? expected = null, string? actual = null)
    {
        _counts[(field, finding)] = _counts.GetValueOrDefault((field, finding)) + 1;
        if (finding == InboundCompareTerms.Equal)
        {
            return;
        }

        DifferenceCount++;
        if (_details.Count < maxDetails)
        {
            _details.Add(new InboundCompareDifferenceDto(fileName, orderId, field, finding, expected, actual));
        }
        else
        {
            Truncated = true;
        }
    }

    public IReadOnlyList<InboundCompareCountDto> Counts() =>
        _counts
            .Select(pair => new InboundCompareCountDto(pair.Key.Field, pair.Key.Finding, pair.Value))
            .OrderBy(count => count.Field, StringComparer.Ordinal)
            .ThenBy(count => count.Finding, StringComparer.Ordinal)
            .ToList();
}

/// <summary>
/// Vergleich einer gerechneten Buchung mit dem Bestand der Etappe (V4). «Erwartet» ist, was Helios
/// verbuchen würde; «Bestand» ist, was übernommen ist. «fehlt» heisst: Helios würde eine Zeile oder
/// Position buchen, die im Bestand fehlt; «zusätzlich»: der Bestand hat eine Zeile, die Helios nicht
/// buchen würde (von Hand erfasste Zeilen zählen nicht).
/// </summary>
internal static class InboundComparison
{
    public static void Compare(
        string fileName,
        string orderId,
        TabletReturnPlan plan,
        TabletTaskState task,
        IReadOnlyList<TabletReportRowValues>? values,
        InboundComparisonSink sink)
    {
        var existing = values is not null
            ? values.Select(row => new ExistingRow(row.RowId, row.AssignmentId, row.ResourceKind, row.ResourceId, row.Origin, row)).ToList()
            : task.ReportRows.Select(row => new ExistingRow(row.RowId, row.AssignmentId, row.ResourceKind, row.ResourceId, row.Origin, null)).ToList();
        var matched = new HashSet<Guid>();

        foreach (var planned in plan.Resources)
        {
            var candidates = existing
                .Where(row => !matched.Contains(row.RowId) && row.ResourceKind == planned.ResourceKind && row.ResourceId == planned.ResourceId)
                .ToList();
            var hit = candidates.Find(row => planned.AssignmentId is { } id && row.AssignmentId == id && (row.Values is null || row.Values.DateFrom == planned.DateFrom))
                ?? candidates.Find(row => row.Values is not null && row.Values.DateFrom == planned.DateFrom)
                ?? candidates.Find(row => planned.AssignmentId is { } id && row.AssignmentId == id)
                ?? (values is null ? candidates.FirstOrDefault() : null);
            if (hit is null)
            {
                sink.Add(fileName, orderId, InboundCompareTerms.Row, InboundCompareTerms.Missing, Describe(planned), null);
                continue;
            }

            matched.Add(hit.RowId);
            sink.Add(fileName, orderId, InboundCompareTerms.Row, InboundCompareTerms.Equal);
            if (hit.Values is not { } current)
            {
                continue;
            }

            if (TabletResourceKinds.IsPerson(planned.ResourceKind))
            {
                Amount(sink, fileName, orderId, InboundCompareTerms.Hours, planned.Hours ?? 0m, current.Hours);
                if (planned.BreakHours is { } pause)
                {
                    Amount(sink, fileName, orderId, InboundCompareTerms.Break, pause, current.BreakHours);
                }
            }
            else
            {
                Amount(sink, fileName, orderId, InboundCompareTerms.Kilometres, planned.Kilometres ?? 0m, current.Kilometres);
            }
        }

        foreach (var row in existing.Where(row => !matched.Contains(row.RowId) && row.Origin != TabletReportOrigins.Screen))
        {
            sink.Add(fileName, orderId, InboundCompareTerms.Row, InboundCompareTerms.Extra, null, Describe(row));
        }

        foreach (var outcome in plan.Positions.Where(outcome => outcome.State == TabletInboundPositionStates.Skipped))
        {
            sink.Add(fileName, orderId, InboundCompareTerms.Position, InboundCompareTerms.Skipped(outcome.Rule), string.Create(CultureInfo.InvariantCulture, $"Position {outcome.Sequence}"), null);
        }

        foreach (var material in plan.Materials)
        {
            var positions = task.Positions.Where(position => position.ItemId == material.ItemId).ToList();
            if (positions.Count == 0)
            {
                sink.Add(fileName, orderId, InboundCompareTerms.Delivered, InboundCompareTerms.Missing, Item(material.ItemId, material.Quantity), null);
                continue;
            }

            Amount(sink, fileName, orderId, InboundCompareTerms.Delivered, material.Quantity, positions.Sum(position => position.DeliveredQuantity));
        }
    }

    private static void Amount(InboundComparisonSink sink, string fileName, string orderId, string field, decimal expected, decimal actual)
    {
        var same = Math.Round(expected, 2, MidpointRounding.AwayFromZero) == Math.Round(actual, 2, MidpointRounding.AwayFromZero);
        sink.Add(
            fileName,
            orderId,
            field,
            same ? InboundCompareTerms.Equal : InboundCompareTerms.Different,
            same ? null : TabletInboundText.Number(expected),
            same ? null : TabletInboundText.Number(actual));
    }

    private static string Describe(TabletPlannedResource row) =>
        string.Create(CultureInfo.InvariantCulture, $"Art {row.ResourceKind}, Ressource {row.ResourceId}, {row.DateFrom:dd.MM.yyyy}");

    private static string Describe(ExistingRow row) =>
        row.Values is { } values
            ? string.Create(CultureInfo.InvariantCulture, $"Art {row.ResourceKind}, Ressource {row.ResourceId}, {values.DateFrom:dd.MM.yyyy}")
            : string.Create(CultureInfo.InvariantCulture, $"Art {row.ResourceKind}, Ressource {row.ResourceId}");

    private static string Item(Guid itemId, decimal quantity) =>
        string.Create(CultureInfo.InvariantCulture, $"Artikel {itemId}, Menge {TabletInboundText.Number(quantity)}");

    private sealed record ExistingRow(Guid RowId, Guid? AssignmentId, int ResourceKind, Guid ResourceId, int Origin, TabletReportRowValues? Values);
}
