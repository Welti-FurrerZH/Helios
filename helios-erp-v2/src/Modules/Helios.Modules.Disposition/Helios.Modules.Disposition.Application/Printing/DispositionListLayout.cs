using System.Globalization;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>Ein zusammengestelltes Listendokument mit vorgeschlagenem Dateinamen.</summary>
/// <param name="Document">Das Druckdokument.</param>
/// <param name="FileName">Dateiname, z. B. «Disposition-definitiv-2026-11-26.pdf».</param>
public sealed record DispositionListDocument(PrintDocument Document, string FileName);

/// <summary>Schreibweisen der Listen, unabhängig von der Einstellung des Servers.</summary>
public static class DispositionListFormat
{
    private const int OrderBlockSize = 100_000;

    private static readonly NumberFormatInfo _numbers = new()
    {
        NumberDecimalSeparator = ".",
        NumberGroupSeparator = "'",
        NumberGroupSizes = [3],
        NegativeSign = "-",
    };

    private static readonly string[] _weekdays = ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"];

    /// <summary>Datum <c>dd.MM.yyyy</c>.</summary>
    public static string Date(DateOnly value) => value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    /// <summary>Ein Tag oder «von – bis».</summary>
    public static string DateRange(DateOnly from, DateOnly? to) =>
        to is { } end && end != from ? $"{Date(from)} – {Date(end)}" : Date(from);

    /// <summary>Tag mit Wochentag: «Donnerstag, 26.11.2026».</summary>
    public static string DateWithWeekday(DateOnly value) => $"{_weekdays[(int)value.DayOfWeek]}, {Date(value)}";

    /// <summary>Zeit <c>HH:mm</c>; leer ohne Zeit.</summary>
    public static string Time(TimeOnly? value) =>
        value is { } time ? time.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>Zeitfenster «07:00–17:00»; leer, wenn beide fehlen.</summary>
    public static string TimeRange(TimeOnly? from, TimeOnly? to) =>
        from is null && to is null ? string.Empty : $"{Time(from)}–{Time(to)}";

    /// <summary>Druckzeit «26.11.2026 14:05».</summary>
    public static string Stamp(DateTime value) => value.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

    /// <summary>
    /// Auftragsnummer wie in der Oberfläche (<c>formatOrderNumber</c>): Bereichsnummer, Bindestrich,
    /// laufende Nummer fünfstellig; leer ohne Nummer.
    /// </summary>
    public static string OrderNumber(int number) =>
        number <= 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $"{number / OrderBlockSize}-{number % OrderBlockSize:00000}");

    /// <summary>Auftrag und Etappe wie auf den Auftragspapieren: «300-00001-M2».</summary>
    public static string TaskLabel(int orderNumber, int taskNumber) =>
        string.Create(CultureInfo.InvariantCulture, $"{OrderNumber(orderNumber)}-M{taskNumber}");

    /// <summary>Dossiernummer wie in der Oberfläche: bis fünf Stellen unverändert, sonst «ddd.jj.mm.nnn».</summary>
    public static string DossierNumber(long? number)
    {
        if (number is not { } value || value <= 0)
        {
            return string.Empty;
        }

        var text = value.ToString(CultureInfo.InvariantCulture);
        if (text.Length <= 5)
        {
            return text;
        }

        string Slice(int start, int end) => start >= text.Length ? string.Empty : text[start..Math.Min(end, text.Length)];
        return string.Join('.', new[] { Slice(0, 3), Slice(3, 5), Slice(5, 7), Slice(7, text.Length) }.Where(part => part.Length > 0));
    }

    /// <summary>Menge ohne überflüssige Nullen: «2», «1.5».</summary>
    public static string Quantity(decimal value) => value.ToString("#,##0.##", _numbers);

    /// <summary>Dauer in Stunden aus einem Zeitfenster: «8.5»; leer ohne beide Zeiten oder bei Ende vor Beginn.</summary>
    public static string Hours(TimeOnly? from, TimeOnly? to)
    {
        if (from is not { } start || to is not { } end || end <= start)
        {
            return string.Empty;
        }

        return Quantity(Math.Round((decimal)(end - start).TotalMinutes / 60m, 2, MidpointRounding.AwayFromZero));
    }

    /// <summary>Dateiname ohne Zeichen, die er nicht enthalten darf; Leerzeichen werden zu «-».</summary>
    public static string FileName(string name, DateOnly from, DateOnly? to)
    {
        var invalid = new HashSet<char>(Path.GetInvalidFileNameChars()) { '/', '\\', ':', '*', '?', '"', '<', '>', '|', '(', ')' };
        var cleaned = new string(name.Select(character => invalid.Contains(character) || char.IsControl(character) ? ' ' : character).ToArray());
        var words = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(word => word.Trim('-'))
            .Where(word => word.Length > 0);
        var stem = string.Join('-', words);
        var range = to is { } end && end != from
            ? string.Create(CultureInfo.InvariantCulture, $"{from:yyyy-MM-dd}_{end:yyyy-MM-dd}")
            : from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"{(stem.Length == 0 ? "Liste" : stem)}-{range}.pdf";
    }
}

/// <summary>
/// Gemeinsames Druckbild der Listen: schlichte interne Liste ohne Briefkopf (das Original druckt
/// sie über List &amp; Label auf weisses Papier, nicht als Firmenpapier), A4 hoch oder quer, Titel mit
/// Bereich, Datum und Druckzeit, Fusszeile mit Seitenzahl auf jeder Seite.
/// </summary>
public static class DispositionListLayout
{
    /// <summary>A4 hoch, schmale Ränder, Schrift 9 Punkt.</summary>
    public static PrintPageSetup Portrait { get; } = new(210, 297, 14, 12, 14, 15, "Arial", 9);

    /// <summary>A4 quer, schmale Ränder, Schrift 9 Punkt.</summary>
    public static PrintPageSetup Landscape { get; } = new(297, 210, 12, 12, 12, 12, "Arial", 9);

    /// <summary>Text einer Etappe ohne Zuteilung (Wortlaut des Originals, berichtigt).</summary>
    public const string NoResources = "keine Ressourcen";

    /// <summary>Text einer Liste ohne Einträge.</summary>
    public const string NoEntries = "Keine Einträge.";

    /// <summary>Setzt Titel, Kopfzeile, Hinweise, Inhalt und Fusszeile zum Dokument zusammen.</summary>
    /// <param name="data">Lesedaten (Bereich, Datum, Druckzeit, Hinweise).</param>
    /// <param name="title">Titel mit Datum, z. B. «Disposition definitiv vom 26.11.2026».</param>
    /// <param name="page">Seite.</param>
    /// <param name="body">Inhalt.</param>
    /// <param name="subtitle">Zusatz zur Kopfzeile, z. B. die Auswahl; leer ohne.</param>
    public static DispositionListDocument Compose(
        DispositionListData data,
        string title,
        PrintPageSetup page,
        IReadOnlyList<PrintBlock> body,
        string subtitle = "")
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(body);
        var printed = DispositionListFormat.Stamp(data.PrintedAt);
        var department = string.IsNullOrWhiteSpace(data.DepartmentName) ? "–" : data.DepartmentName.Trim();

        var head = new List<string> { $"Bereich: {department}" };
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            head.Add(subtitle.Trim());
        }

        head.Add($"Gedruckt: {printed}");

        var blocks = new List<PrintBlock>
        {
            new PrintHeading(title, 1),
            new PrintRichText(RichText.FromPlainText(string.Join("   ·   ", head))),
        };
        foreach (var note in data.Notes.Where(note => !string.IsNullOrWhiteSpace(note)))
        {
            blocks.Add(new PrintRichText(RichText.FromPlainText($"Hinweis: {note.Trim()}")));
        }

        blocks.AddRange(body);

        var document = new PrintDocument
        {
            Title = title,
            Language = "de",
            Page = page,
            Letterhead = new PrintLetterhead
            {
                FooterRichText = RichText.FromPlainText($"{title}   ·   {department}   ·   gedruckt {printed}"),
                ShowPageNumbers = true,
            },
            Blocks = blocks,
        };
        return new DispositionListDocument(
            document,
            DispositionListFormat.FileName(DispositionLists.PaperTitle(data.Kind), data.DateFrom, data.DateTo));
    }

    /// <summary>Reihenfolge der Tafel (R-04): Kundenpriorität (0 zuletzt), Auftragsnummer, Etappennummer.</summary>
    public static IEnumerable<ListTask> InBoardOrder(IEnumerable<ListTask> tasks) =>
        tasks.OrderBy(task => task.CustomerPriority <= 0 ? int.MaxValue : task.CustomerPriority)
            .ThenBy(task => task.OrderNumber)
            .ThenBy(task => task.TaskNumber);

    // ---------------------------------------------------------------------------------------
    // Zellen einer Etappe (Original: strRowHeader, strTooltip, strTooltipTask der Prozeduren)
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Zeilenkopf wie <c>strRowHeader</c> (<c>usp_ORDE_LL_SchedulingDone.sql:163-188</c>): Auftrag und
    /// Etappe, Kunde mit Priorität, Empfänger; Dossier-Nr., Referenz-Nr., «Kopie von»; dazu die
    /// Bezeichnung der Etappe und der Standort.
    /// </summary>
    public static string OrderCell(ListTask task, bool withState = false)
    {
        ArgumentNullException.ThrowIfNull(task);
        var first = DispositionListFormat.TaskLabel(task.OrderNumber, task.TaskNumber);
        var customer = Clean(task.CustomerName);
        if (customer.Length > 0)
        {
            first += ", " + customer + (task.CustomerPriority > 0 ? string.Create(CultureInfo.InvariantCulture, $" ({task.CustomerPriority})") : string.Empty);
        }

        if (Clean(task.RecipientName).Length > 0)
        {
            first += ", " + Clean(task.RecipientName);
        }

        var lines = new List<string> { first };
        Add(lines, string.Empty, task.TaskName);
        Add(lines, "Dossier-Nr.: ", DispositionListFormat.DossierNumber(task.DossierNumber));
        Add(lines, "Referenz-Nr.: ", task.CustomerReference);
        Add(lines, "Kopie von: ", task.CopiedFrom);
        Add(lines, "Standort: ", task.LocationName);
        if (withState)
        {
            lines.Add("Status: " + StateText(task));
        }

        return string.Join('\n', lines);
    }

    /// <summary>
    /// Datum, Depot- und Kundenzeit, Adressen wie <c>strTooltip</c>
    /// (<c>usp_ORDE_LL_SchedulingDone.sql:565-573</c>); ohne Zeit steht «Datum/Zeit (Text)».
    /// </summary>
    public static string TimeCell(ListTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        var lines = new List<string> { DispositionListFormat.DateRange(task.DateFrom, task.DateTo) };
        Add(lines, "Depot: ", DispositionListFormat.TimeRange(task.DepotTimeFrom, task.DepotTimeTo));
        Add(lines, "Kunde: ", DispositionListFormat.TimeRange(task.CustomerTimeFrom, task.CustomerTimeTo));
        if (!task.IsTimed)
        {
            Add(lines, string.Empty, task.DateTimeText);
        }

        foreach (var address in task.Addresses)
        {
            lines.Add((address.IsLoading ? "Ladeadresse: " : "Abladeadresse: ") + AddressLine(address));
        }

        return string.Join('\n', lines);
    }

    /// <summary>Strasse, PLZ und Ort einer Adresse in einer Zeile.</summary>
    public static string AddressLine(ListAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var place = string.Join(' ', new[] { Clean(address.Zip), Clean(address.City) }.Where(part => part.Length > 0));
        return string.Join(", ", new[] { Clean(address.Street), place }.Where(part => part.Length > 0));
    }

    /// <summary>
    /// Bedarf und Angaben der Etappe wie <c>strTooltipTask</c>
    /// (<c>usp_ORDE_LL_SchedulingDone.sql:574-611</c>): Bedarf, Dispo Bemerkungen, Volumen,
    /// Schwercolis, Hilfsmaterial, De/Montagen, Verpackung, Instruktionen – nur was gefüllt ist.
    /// </summary>
    public static string DetailsCell(ListTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        var lines = new List<string>();
        Add(lines, "Bedarf: ", DemandText(task.Demand));
        Add(lines, "Dispo Bemerkungen: ", task.DispoRemarks);
        Add(lines, "Volumen: ", task.Volume);
        Add(lines, "Schwercolis: ", task.HeavyItems);
        Add(lines, "Hilfsmaterial: ", task.AuxiliaryMaterial);
        Add(lines, "De/Montagen: ", task.Assembly);
        Add(lines, "Verpackung: ", task.Packing);
        Add(lines, "Instruktionen: ", task.Instructions);
        return string.Join('\n', lines);
    }

    /// <summary>Bedarf in einer Zeile: «2 Zügelmann, 1 Chauffeur (Kat. C)».</summary>
    public static string DemandText(IReadOnlyList<ListDemand> demand)
    {
        ArgumentNullException.ThrowIfNull(demand);
        return string.Join(", ", demand.Select(row =>
        {
            var name = Clean(row.FunctionName).Length > 0 ? Clean(row.FunctionName) : "ohne Funktion";
            var license = Clean(row.LicenseName).Length > 0 ? $" ({Clean(row.LicenseName)})" : string.Empty;
            return $"{DispositionListFormat.Quantity(row.Quantity)} {name}{license}";
        }));
    }

    /// <summary>
    /// Zuteilungen, eine je Zeile: «Funktion: Name, 07:00–12:00», Fahrzeuge zuerst, dann nach
    /// Reihenfolge der Funktion (Original <c>ORDER BY EVF.intType DESC, EVF.intSort</c>). Teamleiter
    /// und Wünsche sind bezeichnet; ohne Zuteilung «keine Ressourcen».
    /// </summary>
    /// <param name="assignments">Die Zuteilungen, schon gefiltert.</param>
    /// <param name="task">Die Etappe: Zeiten, die der Depot-Zeit der Etappe gleichen, werden nicht wiederholt.</param>
    public static string ResourcesCell(IEnumerable<ListAssignment> assignments, ListTask task)
    {
        ArgumentNullException.ThrowIfNull(assignments);
        ArgumentNullException.ThrowIfNull(task);
        var lines = InPrintOrder(assignments).Select(assignment =>
        {
            var text = ResourceLabel(assignment);
            var sameAsTask = assignment.TimeFrom == task.DepotTimeFrom && assignment.TimeTo == task.DepotTimeTo;
            var time = sameAsTask ? string.Empty : DispositionListFormat.TimeRange(assignment.TimeFrom, assignment.TimeTo);
            if (time.Length > 0)
            {
                text += ", " + time;
            }

            if (assignment.IsLeader)
            {
                text += " (Teamleiter)";
            }

            if (assignment.IsWish && !assignment.IsScheduled)
            {
                text += " (Wunsch)";
            }

            return text;
        }).ToList();
        return lines.Count == 0 ? NoResources : string.Join('\n', lines);
    }

    /// <summary>«Funktion: Name» einer Zuteilung; ohne Funktion nur der Name.</summary>
    public static string ResourceLabel(ListAssignment assignment)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        var name = Clean(assignment.ResourceName).Length > 0 ? Clean(assignment.ResourceName) : "(unbekannt)";
        return Clean(assignment.FunctionName).Length > 0 ? $"{Clean(assignment.FunctionName)}: {name}" : name;
    }

    /// <summary>Fahrzeuge zuerst, dann nach Reihenfolge der Funktion und Name.</summary>
    public static IEnumerable<ListAssignment> InPrintOrder(IEnumerable<ListAssignment> assignments) =>
        assignments.OrderBy(assignment => assignment.IsVehicle ? 0 : 1)
            .ThenBy(assignment => assignment.FunctionSort)
            .ThenBy(assignment => assignment.FunctionName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(assignment => assignment.ResourceName, StringComparer.OrdinalIgnoreCase);

    /// <summary>Zustand der Etappe in der Tafel (Entwurf 3.4).</summary>
    public static string StateText(ListTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (task.IsLocked || task.IsScheduled)
        {
            return "disponiert";
        }

        return task.IsTemporarilyScheduled ? "temp. disponiert" : "offen";
    }

    /// <summary>Text ohne Rand; <c>null</c> wird leer.</summary>
    internal static string Clean(string? value) => value?.Trim() ?? string.Empty;

    private static void Add(List<string> lines, string label, string? value)
    {
        var text = Clean(value);
        if (text.Length > 0)
        {
            lines.Add(label + text);
        }
    }
}
