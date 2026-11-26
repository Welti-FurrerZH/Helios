using System.Globalization;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Order.Application.Feedback.Positions;

/// <summary>Kopfangaben des Drucks: die gewählten Filter in Worten.</summary>
/// <param name="DateFrom">«Datum von».</param>
/// <param name="DateTo">«Datum bis».</param>
/// <param name="DepartmentName">Gewählter Bereich (Kürzel); leer = alle Bereiche.</param>
/// <param name="DossierNumber">Gewähltes Dossier in Schreibweise; leer = alle.</param>
/// <param name="OrderLabel">Gewählter Auftrag bzw. Etappe («300-00001» oder «300-00001-M2»); leer = alle.</param>
/// <param name="PrintedOn">Druckdatum.</param>
internal sealed record AmortizationReportHead(
    DateOnly DateFrom,
    DateOnly DateTo,
    string? DepartmentName,
    string? DossierNumber,
    string? OrderLabel,
    DateOnly PrintedOn);

/// <summary>Nummer und Kunde eines Dossiers für die Stufe «Dossier».</summary>
internal sealed record AmortizationDossierName(string Number, string CustomerName);

/// <summary>Namen aus den anderen Modulen: Dossiers (Nummer, Kunde) und Dispositionsbereiche (Kürzel).</summary>
internal sealed record AmortizationReportNames(
    IReadOnlyDictionary<Guid, AmortizationDossierName> Dossiers,
    IReadOnlyDictionary<Guid, string> Departments)
{
    public static AmortizationReportNames None { get; } =
        new(new Dictionary<Guid, AmortizationDossierName>(), new Dictionary<Guid, string>());
}

/// <summary>
/// Baut das Druckdokument «Amortisation Packmaterial» (Entwurf Rückmeldung 5.5, RF-11) aus den
/// Summen von <see cref="AmortizationSummary"/>. Rein: ohne Datenbank, Uhr und Benutzer.
/// </summary>
/// <remarks>
/// Die Vorlage des Originals (<c>AmortisationPackmaterial.lst</c>) liegt nicht vor. Die Anordnung
/// folgt dem Datensatz der Druckprozedur und seinen Beziehungen
/// (<c>usp_ORDE_LL_GetPostOrderDetail.sql:145-213</c>; <c>clsOrder.cs:2708-2718</c>): je Dossier
/// (Nummer, Kunde), je Auftrag, je Etappe («Auftrag-M-Etappe», Dispositionsbereich), je Art
/// («Verkauf», «Miete») die Zeilen (Artikel, Menge Amort., Preis, Betrag); zu jeder Stufe die Summe
/// und daneben der Betrag zum Prozentsatz (im Original <c>decAmount75</c>). Annahme An-7, an einem
/// alten Ausdruck abzunehmen.
/// </remarks>
internal static class AmortizationReportFactory
{
    /// <summary>Titel des Drucks (Original: Job «Amortisation Packmaterial», <c>clsOrder.cs:2722</c>).</summary>
    public const string Title = "Amortisation Packmaterial";

    /// <summary>Text der Stufe für Aufträge ohne Dossier.</summary>
    public const string NoDossier = "Ohne Dossier";

    /// <summary>Hinweis, wenn die Auswahl keine Zeile ergibt.</summary>
    public const string EmptyNote = "Keine Amortisationszeilen für diese Auswahl.";

    private static readonly CultureInfo _invariant = CultureInfo.InvariantCulture;

    /// <summary>Das Druckdokument ohne Briefkopf; Seite und Briefkopf setzt das Drucklayout des Bereichs.</summary>
    public static PrintDocument Build(AmortizationTotals totals, AmortizationReportHead head, AmortizationReportNames names)
    {
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(names);

        var percent = totals.Sum.Percent;
        var blocks = new List<PrintBlock>
        {
            new PrintHeading(Title),
            new PrintKeyValues(HeadLines(head, percent)),
            new PrintSpacer(4),
        };

        if (totals.LineCount == 0)
        {
            blocks.Add(new PrintHeading(EmptyNote, 3));
        }
        else
        {
            blocks.Add(new PrintTable(Columns(percent), Rows(totals, names)));
        }

        return new PrintDocument
        {
            Title = string.IsNullOrEmpty(head.OrderLabel) ? Title : $"{Title} {head.OrderLabel}",
            Language = "de",
            Blocks = blocks,
        };
    }

    /// <summary>Dateiname des PDF: mit Auftrag bzw. Etappe, sonst Dossier, sonst Zeitraum.</summary>
    public static string FileName(AmortizationReportHead head)
    {
        ArgumentNullException.ThrowIfNull(head);
        var reference = !string.IsNullOrEmpty(head.OrderLabel)
            ? head.OrderLabel
            : !string.IsNullOrEmpty(head.DossierNumber)
                ? "Dossier-" + head.DossierNumber
                : string.Create(_invariant, $"{head.DateFrom:yyyy-MM-dd}_{head.DateTo:yyyy-MM-dd}");
        return OrderPaperFormat.FileName($"Amortisation-Packmaterial-{reference}.pdf");
    }

    /// <summary>Anzahl Tabellenzeilen des Dokuments (der Druck erlaubt höchstens 5'000 je Dokument).</summary>
    public static int TableRowCount(PrintDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Blocks.OfType<PrintTable>().Sum(table => table.Rows.Count);
    }

    /// <summary>Prozentsatz ohne überflüssige Nullen: «75 %», «62.5 %».</summary>
    public static string PercentText(decimal percent) => OrderPaperFormat.Number(percent) + " %";

    private static List<PrintInfoLine> HeadLines(AmortizationReportHead head, decimal percent)
    {
        var lines = new List<PrintInfoLine>
        {
            new("Datum von – bis", $"{OrderPaperFormat.Date(head.DateFrom)} – {OrderPaperFormat.Date(head.DateTo)}"),
            new("Bereich", string.IsNullOrWhiteSpace(head.DepartmentName) ? "alle" : head.DepartmentName.Trim()),
        };
        if (!string.IsNullOrWhiteSpace(head.DossierNumber))
        {
            lines.Add(new PrintInfoLine("Dossier", head.DossierNumber.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(head.OrderLabel))
        {
            lines.Add(new PrintInfoLine("Auftrag", head.OrderLabel.Trim()));
        }

        lines.Add(new PrintInfoLine("Prozentsatz", PercentText(percent)));
        lines.Add(new PrintInfoLine("Gedruckt am", OrderPaperFormat.Date(head.PrintedOn)));
        return lines;
    }

    private static List<PrintTableColumn> Columns(decimal percent) =>
    [
        new("Artikel", 0),
        new("Menge Amort.", 27, PrintAlignment.Right),
        new("Preis", 20, PrintAlignment.Right),
        new("Betrag", 25, PrintAlignment.Right),
        new("Betrag " + PercentText(percent), 28, PrintAlignment.Right),
    ];

    private static List<PrintTableRow> Rows(AmortizationTotals totals, AmortizationReportNames names)
    {
        var rows = new List<PrintTableRow>();
        foreach (var dossier in totals.Dossiers)
        {
            var dossierLabel = DossierLabel(dossier.DossierId, names);
            rows.Add(Group(dossierLabel));
            foreach (var order in dossier.Orders)
            {
                var orderLabel = "Auftrag " + OrderNumbering.Format(order.OrderNumber);
                rows.Add(Group(orderLabel));
                foreach (var task in order.Tasks)
                {
                    var taskLabel = PositionReportSupport.TaskLabel(order.OrderNumber, task.TaskNumber);
                    var department = task.SchedulingDepartmentId is { } departmentId && names.Departments.TryGetValue(departmentId, out var name)
                        ? name
                        : string.Empty;
                    rows.Add(Group(string.IsNullOrWhiteSpace(department) ? taskLabel : $"{taskLabel} · {department.Trim()}"));
                    foreach (var type in task.Types)
                    {
                        foreach (var entry in type.Lines)
                        {
                            rows.Add(new PrintTableRow(
                            [
                                entry.Line.ItemName,
                                OrderPaperFormat.Number(entry.Line.AmortizedQuantity),
                                OrderPaperFormat.Amount(entry.Line.UnitPrice),
                                OrderPaperFormat.Amount(entry.Amount),
                                string.Empty,
                            ]));
                        }

                        rows.Add(Sum("Summe " + type.Label, type.Sum, PrintRowStyle.Subtotal));
                    }

                    rows.Add(Sum("Summe " + taskLabel, task.Sum, PrintRowStyle.Subtotal));
                }

                rows.Add(Sum("Summe " + orderLabel, order.Sum, PrintRowStyle.Subtotal));
            }

            rows.Add(Sum("Summe " + DossierShortLabel(dossier.DossierId, names), dossier.Sum, PrintRowStyle.Subtotal));
        }

        // Die Summe über alles kennt der Datensatz des Originals nicht; sie steht nur, wenn mehr als
        // ein Dossier gedruckt wird (sonst wiederholte sie die Summe des Dossiers).
        if (totals.Dossiers.Count > 1)
        {
            rows.Add(Sum("Gesamt", totals.Sum, PrintRowStyle.Total));
        }

        return rows;
    }

    /// <summary>Titel der Stufe «Dossier»: Nummer und Kunde (<c>usp_ORDE_LL_GetPostOrderDetail.sql:148-149</c>).</summary>
    private static string DossierLabel(Guid? dossierId, AmortizationReportNames names)
    {
        var label = DossierShortLabel(dossierId, names);
        return dossierId is { } id && names.Dossiers.TryGetValue(id, out var dossier) && !string.IsNullOrWhiteSpace(dossier.CustomerName)
            ? $"{label} · {dossier.CustomerName.Trim()}"
            : label;
    }

    /// <summary>«Dossier 123.45.67.890», ohne Nummer «Dossier», ohne Dossier «Ohne Dossier».</summary>
    private static string DossierShortLabel(Guid? dossierId, AmortizationReportNames names)
    {
        if (dossierId is not { } id)
        {
            return NoDossier;
        }

        return names.Dossiers.TryGetValue(id, out var dossier) && !string.IsNullOrWhiteSpace(dossier.Number)
            ? "Dossier " + dossier.Number.Trim()
            : "Dossier";
    }

    private static PrintTableRow Group(string label) => new([label], PrintRowStyle.GroupHeader);

    private static PrintTableRow Sum(string label, AmortizationSum sum, PrintRowStyle style) =>
        new([label, string.Empty, string.Empty, OrderPaperFormat.Amount(sum.Total), OrderPaperFormat.Amount(sum.PercentAmount)], style);
}
