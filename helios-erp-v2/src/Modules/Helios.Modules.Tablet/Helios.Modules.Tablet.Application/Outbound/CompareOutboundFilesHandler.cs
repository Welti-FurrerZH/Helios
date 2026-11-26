using System.Text;
using System.Xml.Linq;
using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Tablet.Application.Outbound;

/// <summary>
/// Vergleichslauf V1 bis V3 (7.3). V1: je Auftragsdatei die Kennungen lesen, die Etappen in der
/// übernommenen Datenbank suchen, die Datei mit dem Schreiber von Helios erzeugen und kanonisch sowie
/// Byte für Byte vergleichen. V2: die Listen als Menge über den Schlüssel. V3: Kennung am
/// Dateianfang, Deklaration, Zeilenende und Reihenfolge der Attribute. Schlüssel werden nur gelesen
/// (alter Schlüssel), nie angelegt; geschrieben wird nur der Lauf. Der Bericht enthält Namen und
/// Zahlen; Werte nur auf Wunsch und nur für <c>tablet.transfer.admin</c>. Die Zugangsdaten der Wurzel
/// (<c>loginname</c>, <c>password</c>, XF-01) werden nie verglichen und nie ausgegeben.
/// </summary>
public sealed class CompareOutboundFilesHandler(
    TabletOptions options,
    TabletOutboundEngine engine,
    ITabletOrderSource orderSource,
    ITabletResourceSource resourceSource,
    ITabletItemSource itemSource,
    ITabletFolder folder,
    ICurrentUser currentUser)
    : ICommandHandler<CompareOutboundFiles, CompareReportDto>
{
    /// <summary>Höchstzahl verglichener Dateien je Lauf (die Erhebung nennt die neusten 400).</summary>
    public const int MaxFiles = 500;

    /// <summary>Höchstzahl Beispiele mit Werten.</summary>
    public const int MaxSamples = 200;

    /// <summary>Namen, die nie verglichen und nie ausgegeben werden (XF-01: Zugangsdaten im Klartext).</summary>
    public static IReadOnlySet<string> IgnoredNames { get; } = new HashSet<string>(StringComparer.Ordinal) { "loginname", "password" };

    public async Task<Result<CompareReportDto>> Handle(CompareOutboundFiles command, CancellationToken cancellationToken)
    {
        var ready = TransferTaskNowHandler.Merge(
            TabletOutboundEngine.EnsureAccess(currentUser, TabletPermissions.Admin),
            TabletOutboundEngine.EnsureAccess(currentUser, TabletPermissions.Send),
            SourceAvailable(command.FileKind));
        if (ready.IsFailed)
        {
            return Result.Fail<CompareReportDto>(ready.Errors);
        }

        if (string.IsNullOrWhiteSpace(options.CompareFolder))
        {
            return Result.Fail<CompareReportDto>(TabletErrors.Rule(TabletOutboundRules.CompareFolderMissing, "Der Ordner der Vergleichsläufe ist nicht eingestellt (CompareFolder)."));
        }

        IReadOnlyList<TabletFolderEntry> entries;
        try
        {
            entries = await folder.ListAsync(TabletFolderKind.CompareOutbound, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return Result.Fail<CompareReportDto>(TabletErrors.Rule(TabletOutboundRules.CompareFolderMissing, "Der Ordner der Vergleichsläufe ist nicht erreichbar."));
        }

        var prefix = TabletFileNames.Prefix(command.FileKind) + "_";
        var names = entries
            .Select(entry => entry.Name)
            .Where(name => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && name.EndsWith(TabletFileNames.Extension, StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Take(MaxFiles)
            .ToList();

        var run = await engine.StartRunAsync(TabletRunKinds.Compare, TabletRunTriggers.User, null, currentUser.Id?.Value, cancellationToken);
        var accumulator = new CompareAccumulator(command.IncludeValues, IgnoredNames);
        var compareOptions = new XmlCompareOptions
        {
            IgnoredNames = IgnoredNames,
            KeyNames = KeyNames(command.FileKind),
            CompareBytes = true,
        };

        byte[]? list = null;
        if (TabletFileKinds.IsMasterData(command.FileKind) && names.Count > 0)
        {
            var built = await BuildListAsync(command.FileKind, cancellationToken);
            if (built.IsFailed)
            {
                engine.FailRun(run, $"Vergleich {OutboundText.ListName(command.FileKind)}: Die Daten konnten nicht gelesen werden.");
                await engine.SaveAsync(cancellationToken);
                return Result.Fail<CompareReportDto>(built.Errors);
            }

            list = built.Value;
        }

        foreach (var name in names)
        {
            var original = await folder.TryReadStableAsync(TabletFolderKind.CompareOutbound, name, cancellationToken);
            var expected = original is null ? null : OutboundXml.TryLoad(original);
            if (original is null || expected?.Root is null)
            {
                accumulator.Unreadable(name);
                continue;
            }

            byte[]? actual = list;
            string? problem = null;
            if (command.FileKind == TabletFileKinds.Order)
            {
                var built = await BuildOrdersAsync(expected, cancellationToken);
                if (built.IsFailed)
                {
                    engine.FailRun(run, "Vergleich Auftrag: Die Etappen konnten nicht gelesen werden.");
                    await engine.SaveAsync(cancellationToken);
                    return Result.Fail<CompareReportDto>(built.Errors);
                }

                (actual, problem) = built.Value;
            }

            if (actual is null)
            {
                accumulator.WithoutTask(name, MainElements(expected, command.FileKind), problem ?? "Keine Etappe gefunden.");
                continue;
            }

            var differences = CanonicalXml.Compare(original, actual, compareOptions);
            accumulator.Add(name, expected, MainElements(expected, command.FileKind), differences, problem);
            accumulator.AddForm(FileForm.Analyze(original, expected), FileForm.Analyze(actual, OutboundXml.TryLoad(actual)));
        }

        var report = accumulator.ToReport(run.Id, command.FileKind, names.Count);
        engine.FinishRun(
            run,
            $"Vergleich {Label(command.FileKind)}: {OutboundText.Count(report.FilesRead)} Dateien, {OutboundText.Count(report.FilesEqual)} gleich, "
                + $"{OutboundText.Count(report.FilesWithoutTask)} ohne Etappe, {OutboundText.Count(report.FilesUnreadable)} nicht lesbar.",
            withErrors: false);
        return Result.Ok(report);
    }

    private Result SourceAvailable(int fileKind) => fileKind switch
    {
        TabletFileKinds.Order => orderSource.IsAvailable ? Result.Ok() : Result.Fail(IntegrationErrors.Unavailable(UnavailableTabletOrderSource.PortName)),
        _ => engine.EnsureListPort(fileKind),
    };

    private static string Label(int fileKind) => fileKind == TabletFileKinds.Order ? "Auftrag (V1)" : $"{OutboundText.ListName(fileKind)} (V2)";

    private static IReadOnlyDictionary<string, string> KeyNames(int fileKind) => fileKind switch
    {
        TabletFileKinds.Users => new Dictionary<string, string>(StringComparer.Ordinal) { ["USER"] = "USER_ID" },
        TabletFileKinds.Vehicles => new Dictionary<string, string>(StringComparer.Ordinal) { ["VEHICLE"] = "VEHICLE_ID" },
        TabletFileKinds.Items => new Dictionary<string, string>(StringComparer.Ordinal) { ["Artikelstamm"] = "ExtKeyArtikel" },
        _ => new Dictionary<string, string>(StringComparer.Ordinal),
    };

    private static int MainElements(XDocument document, int fileKind)
    {
        var name = fileKind switch
        {
            TabletFileKinds.Users => "USER",
            TabletFileKinds.Vehicles => "VEHICLE",
            TabletFileKinds.Items => "Artikelstamm",
            _ => "ORDER",
        };
        return document.Root?.Elements().Count(element => element.Name.LocalName == name) ?? 0;
    }

    /// <summary>V1: die Datei, die Helios für die Etappen der Originaldatei schriebe (in deren Reihenfolge).</summary>
    private async Task<Result<(byte[]? Bytes, string? Problem)>> BuildOrdersAsync(XDocument expected, CancellationToken cancellationToken)
    {
        var orderIds = OutboundXml.OrderIds(expected);
        var taskIds = new List<Guid>();
        foreach (var orderId in orderIds)
        {
            if (!ExternalOrderId.TryParse(orderId, out var orderNumber, out var taskNumber))
            {
                continue;
            }

            var found = await orderSource.FindTaskAsync(orderNumber, taskNumber, cancellationToken);
            if (found.IsFailed)
            {
                return Result.Fail<(byte[]?, string?)>(found.Errors);
            }

            if (found.Value is { } state)
            {
                taskIds.Add(state.TaskId);
            }
        }

        var sources = new Dictionary<Guid, TabletTaskSource>();
        foreach (var chunk in taskIds.Distinct().Chunk(TabletOutboundEngine.ChunkSize))
        {
            var loaded = await orderSource.GetTasksAsync(chunk, cancellationToken);
            if (loaded.IsFailed)
            {
                return Result.Fail<(byte[]?, string?)>(loaded.Errors);
            }

            foreach (var task in loaded.Value)
            {
                sources[task.TaskId] = task;
            }
        }

        var resolver = new LegacyOutboundKeyResolver();
        var orders = new List<TabletOrderFile>();
        var withoutLeader = 0;
        foreach (var taskId in taskIds.Distinct())
        {
            if (!sources.TryGetValue(taskId, out var task) || !OutboundSelection.CanFormatOrderId(task.OrderNumber, task.TaskNumber))
            {
                continue;
            }

            if (OutboundSelection.FindLeader(task) is null)
            {
                withoutLeader++;
                continue;
            }

            var keys = await OutboundKeys.ResolveAsync(resolver, OutboundFileBuilder.KeyRequests(task), cancellationToken);
            orders.Add(OutboundFileBuilder.BuildOrderFile(task, keys));
        }

        var missing = orderIds.Count - orders.Count;
        string? problem = missing > 0
            ? $"{OutboundText.Count(missing)} von {OutboundText.Count(orderIds.Count)} Etappen nicht gefunden"
                + (withoutLeader > 0 ? $" ({OutboundText.Count(withoutLeader)} ohne Teamleiter)" : string.Empty) + "."
            : null;
        return Result.Ok<(byte[]?, string?)>(orders.Count == 0 ? (null, problem) : (ImportXmlWriter.WriteOrders(options.FileHeader, orders), problem));
    }

    /// <summary>V2: die Liste, die Helios heute schriebe (Schlüssel nur gelesen).</summary>
    private async Task<Result<byte[]>> BuildListAsync(int fileKind, CancellationToken cancellationToken)
    {
        var resolver = new LegacyOutboundKeyResolver();
        switch (fileKind)
        {
            case TabletFileKinds.Users:
                {
                    var employees = await resourceSource.ListEmployeesAsync(cancellationToken);
                    return employees.IsFailed
                        ? Result.Fail<byte[]>(employees.Errors)
                        : Result.Ok(ImportXmlWriter.WriteUsers(options.FileHeader, OutboundFileBuilder.BuildUsers(employees.Value).Users));
                }

            case TabletFileKinds.Vehicles:
                {
                    var vehicles = await resourceSource.ListVehiclesAsync(cancellationToken);
                    if (vehicles.IsFailed)
                    {
                        return Result.Fail<byte[]>(vehicles.Errors);
                    }

                    var requests = OutboundFileBuilder.VehicleKeyRequests(vehicles.Value);
                    var vehicleKeys = await resolver.ResolveAsync(ExternalKeyKinds.Vehicle, requests.Vehicles, cancellationToken);
                    var agencyKeys = await resolver.ResolveAsync(ExternalKeyKinds.AgencyVehicle, requests.AgencyVehicles, cancellationToken);
                    return Result.Ok(ImportXmlWriter.WriteVehicles(options.FileHeader, OutboundFileBuilder.BuildVehicles(vehicles.Value, vehicleKeys, agencyKeys).Vehicles));
                }

            default:
                {
                    var items = await itemSource.ListItemsAsync(cancellationToken);
                    if (items.IsFailed)
                    {
                        return Result.Fail<byte[]>(items.Errors);
                    }

                    var itemKeys = await resolver.ResolveAsync(ExternalKeyKinds.Item, OutboundFileBuilder.ItemKeyRequests(items.Value), cancellationToken);
                    return Result.Ok(ImportXmlWriter.WriteItems(OutboundFileBuilder.BuildItems(items.Value, itemKeys).Items));
                }
        }
    }
}

/// <summary>Form einer Datei für V3: Kennung am Dateianfang, Deklaration, Zeilenende, Reihenfolge der Attribute.</summary>
/// <param name="Bom">Die Datei beginnt mit der UTF-8-Kennung EF BB BF.</param>
/// <param name="Declaration">Die Datei beginnt mit <c>&lt;?xml</c>.</param>
/// <param name="LineEndings">«CRLF», «LF», «gemischt» oder «keine».</param>
/// <param name="Orders">Je Elementname die Namen der Attribute (bzw. der Kindelemente der Artikelliste) des ersten Vorkommens.</param>
public sealed record FileForm(bool Bom, bool Declaration, string LineEndings, IReadOnlyDictionary<string, IReadOnlyList<string>> Orders)
{
    /// <summary>Bestimmt die Form; ohne lesbares Dokument ohne Reihenfolgen.</summary>
    public static FileForm Analyze(ReadOnlySpan<byte> bytes, XDocument? document)
    {
        var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = Encoding.UTF8.GetString(bom ? bytes[3..] : bytes);
        var crlf = 0;
        var lf = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n')
            {
                continue;
            }

            if (i > 0 && text[i - 1] == '\r')
            {
                crlf++;
            }
            else
            {
                lf++;
            }
        }

        var endings = (crlf, lf) switch
        {
            (0, 0) => "keine",
            (> 0, 0) => "CRLF",
            (0, > 0) => "LF",
            _ => "gemischt",
        };

        var orders = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        if (document?.Root is { } root)
        {
            foreach (var element in root.DescendantsAndSelf())
            {
                var name = element.Name.LocalName;
                if (orders.ContainsKey(name) || (!element.HasAttributes && !element.HasElements))
                {
                    continue;
                }

                var attributes = element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).Select(attribute => attribute.Name.LocalName).ToList();
                if (attributes.Count == 0)
                {
                    attributes = element.Elements().Where(child => !child.HasAttributes && !child.HasElements).Select(child => child.Name.LocalName).ToList();
                }

                if (attributes.Count > 0)
                {
                    orders[name] = attributes;
                }
            }
        }

        return new FileForm(bom, text.StartsWith("<?xml", StringComparison.Ordinal), endings, orders);
    }
}

/// <summary>Sammelt die Ergebnisse eines Vergleichslaufs ohne Werte (ausser den Beispielen).</summary>
internal sealed class CompareAccumulator(bool includeValues, IReadOnlySet<string> ignoredNames)
{
    private const int Occurrence = 0;
    private const int Missing = 1;
    private const int Extra = 2;
    private const int Different = 3;

    private readonly Dictionary<(string Element, string Name), int[]> _counts = new();
    private readonly Dictionary<(string Check, string Original, string Helios), int> _form = new();
    private readonly List<CompareFileDto> _files = [];
    private readonly List<CompareValueSampleDto> _samples = [];
    private int _compared;
    private int _equal;
    private int _unreadable;
    private int _withoutTask;

    public void Unreadable(string fileName)
    {
        _unreadable++;
        _files.Add(new CompareFileDto(fileName, 0, 0, false, "Die Datei ist nicht lesbar."));
    }

    public void WithoutTask(string fileName, int elements, string problem)
    {
        _withoutTask++;
        _files.Add(new CompareFileDto(fileName, elements, 0, false, problem));
    }

    public void Add(string fileName, XDocument expected, int elements, IReadOnlyList<XmlDifference> differences, string? problem)
    {
        _compared++;
        if (problem is not null)
        {
            _withoutTask++;
        }

        AddOccurrences(expected);
        var bytesEqual = true;
        var count = 0;
        foreach (var difference in differences)
        {
            if (difference.Kind == XmlDifferenceKind.BytesDiffer)
            {
                bytesEqual = false;
                continue;
            }

            count++;
            var element = ElementOf(difference.Path);
            switch (difference.Kind)
            {
                case XmlDifferenceKind.MissingAttribute:
                    Bump(element, difference.Name, Missing);
                    break;
                case XmlDifferenceKind.ExtraAttribute:
                    Bump(element, difference.Name, Extra);
                    break;
                case XmlDifferenceKind.DifferentValue:
                    Bump(element, difference.Name, Different);
                    break;
                case XmlDifferenceKind.MissingElement:
                    Bump(element, string.Empty, Missing);
                    break;
                case XmlDifferenceKind.ExtraElement:
                    Bump(element, string.Empty, Extra);
                    break;
                default:
                    Bump(element, string.Empty, Different);
                    break;
            }

            if (includeValues
                && _samples.Count < CompareOutboundFilesHandler.MaxSamples
                && difference.Kind is XmlDifferenceKind.MissingAttribute or XmlDifferenceKind.ExtraAttribute or XmlDifferenceKind.DifferentValue
                && !ignoredNames.Contains(difference.Name))
            {
                _samples.Add(new CompareValueSampleDto(fileName, difference.Path, difference.Name, difference.Kind.ToString(), difference.ExpectedValue, difference.ActualValue));
            }
        }

        if (count == 0)
        {
            _equal++;
        }

        _files.Add(new CompareFileDto(fileName, elements, count, bytesEqual, problem));
    }

    public void AddForm(FileForm original, FileForm helios)
    {
        Form("Kennung am Dateianfang", original.Bom ? "mit" : "ohne", helios.Bom ? "mit" : "ohne");
        Form("Deklaration", original.Declaration ? "mit" : "ohne", helios.Declaration ? "mit" : "ohne");
        Form("Zeilenende", original.LineEndings, helios.LineEndings);
        foreach (var (element, names) in original.Orders)
        {
            if (!helios.Orders.TryGetValue(element, out var ours))
            {
                continue;
            }

            var common = names.Intersect(ours, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
            var left = string.Join(' ', names.Where(common.Contains));
            var right = string.Join(' ', ours.Where(common.Contains));
            Form($"Reihenfolge {element}", left, right);
        }
    }

    public CompareReportDto ToReport(Guid runId, int fileKind, int filesRead)
    {
        var attributes = _counts
            .OrderBy(entry => entry.Key.Element, StringComparer.Ordinal)
            .ThenBy(entry => entry.Key.Name, StringComparer.Ordinal)
            .Select(entry =>
            {
                var (element, name) = entry.Key;
                var counts = entry.Value;
                var equal = Math.Max(0, counts[Occurrence] - counts[Missing] - counts[Different]);
                return new CompareAttributeCountDto(element, name, equal, counts[Missing], counts[Extra], counts[Different], IsKnown(element, name));
            })
            .ToList();
        var form = _form
            .OrderBy(entry => entry.Key.Check, StringComparer.Ordinal)
            .Select(entry => new CompareFormFindingDto(entry.Key.Check, entry.Key.Original, entry.Key.Helios, entry.Value))
            .ToList();
        return new CompareReportDto(runId, fileKind, filesRead, _compared, _equal, _unreadable, _withoutTask, attributes, form, _files, _samples);
    }

    /// <summary>Bekannte, gewollte Abweichungen (7.3): Zugangsdaten der Wurzel (XF-01), Passwort der Mitarbeiter (XF-02), Zusätze (XR-09).</summary>
    private static bool IsKnown(string element, string name) =>
        element == "ORDER_SUPPLEMENT"
        || (element == "USER" && name == "PW")
        || (element == "IMPORT" && name is "loginname" or "password");

    private static string ElementOf(string path)
    {
        var segment = path[(path.LastIndexOf('/') + 1)..];
        var bracket = segment.IndexOf('[', StringComparison.Ordinal);
        return bracket >= 0 ? segment[..bracket] : segment;
    }

    private static bool IsLeaf(XElement element) => !element.HasElements && !element.HasAttributes;

    private void AddOccurrences(XDocument expected)
    {
        if (expected.Root is null)
        {
            return;
        }

        foreach (var element in expected.Root.DescendantsAndSelf())
        {
            if (IsLeaf(element) && element != expected.Root)
            {
                continue;
            }

            var name = element.Name.LocalName;
            Bump(name, string.Empty, Occurrence);
            foreach (var attribute in element.Attributes())
            {
                if (!attribute.IsNamespaceDeclaration && !ignoredNames.Contains(attribute.Name.LocalName))
                {
                    Bump(name, attribute.Name.LocalName, Occurrence);
                }
            }

            foreach (var child in element.Elements().Where(IsLeaf))
            {
                if (!ignoredNames.Contains(child.Name.LocalName))
                {
                    Bump(name, child.Name.LocalName, Occurrence);
                }
            }
        }
    }

    private void Bump(string element, string name, int slot)
    {
        if (!_counts.TryGetValue((element, name), out var counts))
        {
            counts = new int[4];
            _counts[(element, name)] = counts;
        }

        counts[slot]++;
    }

    private void Form(string check, string original, string helios)
    {
        if (string.Equals(original, helios, StringComparison.Ordinal))
        {
            return;
        }

        _form[(check, original, helios)] = _form.GetValueOrDefault((check, original, helios)) + 1;
    }
}
