namespace Helios.Modules.Order.Domain.Feedback;

/// <summary>Eine Zeile des Drucks «Amortisation Packmaterial» (RF-11, RF-12).</summary>
/// <param name="DossierId">Dossier des Auftrags; leer = Auftrag ohne Dossier.</param>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="TaskNumber">Nummer der Etappe im Auftrag.</param>
/// <param name="SchedulingDepartmentId">Dispositionsbereich der Etappe.</param>
/// <param name="GroupTypeNumber">Art der Artikelgruppe: 1 Verkauf, 3 Miete.</param>
/// <param name="ItemNumber">Artikelnummer.</param>
/// <param name="ItemName">Bezeichnung des Artikels.</param>
/// <param name="AmortizedQuantity">«Menge Amort.».</param>
/// <param name="UnitPrice">Interner Preis.</param>
public sealed record AmortizationLine(
    Guid? DossierId,
    Guid OrderId,
    int OrderNumber,
    Guid TaskId,
    int TaskNumber,
    Guid? SchedulingDepartmentId,
    int GroupTypeNumber,
    string ItemNumber,
    string ItemName,
    decimal AmortizedQuantity,
    decimal UnitPrice);

/// <summary>Summe einer Stufe mit dem Betrag zum Prozentsatz (RF-11).</summary>
/// <param name="Total">Summe der Zeilenbeträge der Stufe.</param>
/// <param name="Percent">Der wirksame Prozentsatz (0 oder leer gilt als 100).</param>
/// <param name="PercentAmount"><c>R2(Total × Percent / 100)</c>.</param>
public sealed record AmortizationSum(decimal Total, decimal Percent, decimal PercentAmount);

/// <summary>Eine Zeile mit ihrem Betrag (<see cref="AmortizationRules.Amount"/>).</summary>
public sealed record AmortizationLineTotal(AmortizationLine Line, decimal Amount);

/// <summary>Stufe «Art» einer Etappe: «Verkauf» für Art 1, sonst «Miete» (<c>LPD:110-137</c>).</summary>
/// <param name="IsSale">Art 1 (Verkauf); sonst Miete.</param>
/// <param name="Label">«Verkauf» oder «Miete».</param>
/// <param name="Sum">Summe der Art in dieser Etappe.</param>
/// <param name="Lines">Die Zeilen nach Artikeltext, dann Artikelnummer.</param>
public sealed record AmortizationTypeTotals(bool IsSale, string Label, AmortizationSum Sum, IReadOnlyList<AmortizationLineTotal> Lines);

/// <summary>Stufe «Etappe» («Auftrag-M-Etappe», mit Dispositionsbereich).</summary>
public sealed record AmortizationTaskTotals(
    Guid TaskId,
    int TaskNumber,
    Guid? SchedulingDepartmentId,
    AmortizationSum Sum,
    IReadOnlyList<AmortizationTypeTotals> Types);

/// <summary>Stufe «Auftrag».</summary>
public sealed record AmortizationOrderTotals(Guid OrderId, int OrderNumber, AmortizationSum Sum, IReadOnlyList<AmortizationTaskTotals> Tasks);

/// <summary>Stufe «Dossier»; <c>DossierId</c> leer fasst die Aufträge ohne Dossier zusammen.</summary>
public sealed record AmortizationDossierTotals(Guid? DossierId, AmortizationSum Sum, IReadOnlyList<AmortizationOrderTotals> Orders);

/// <summary>
/// Ergebnis für den Druck «Amortisation Packmaterial»: Baum Dossier → Auftrag → Etappe → Art →
/// Zeilen, je Stufe eine <see cref="AmortizationSum"/>; dazu die Summe über alles.
/// </summary>
/// <param name="Sum">Summe über alle Zeilen.</param>
/// <param name="Dossiers">Die Dossiers in der Reihenfolge ihres ersten Vorkommens in den Zeilen.</param>
/// <param name="LineCount">Anzahl der Zeilen.</param>
public sealed record AmortizationTotals(AmortizationSum Sum, IReadOnlyList<AmortizationDossierTotals> Dossiers, int LineCount);

/// <summary>Summen des Drucks «Amortisation Packmaterial» (RF-11). Rein: ohne Datenbank, Uhr und Benutzer.</summary>
/// <remarks>Fundstelle: <c>usp_ORDE_LL_GetPostOrderDetail.sql:60-61</c>, <c>:91</c>, <c>:110-137</c>, <c>:145-213</c>.</remarks>
public static class AmortizationSummary
{
    /// <summary>Vorgabe des Prozentsatzes im Druckdialog (RF-12); als Einstellung überschreibbar (Reg. C-063).</summary>
    public const decimal DefaultPercent = 75m;

    public const string SaleLabel = "Verkauf";
    public const string RentLabel = "Miete";

    /// <summary>RF-11: Prozent 0 (oder kleiner) gilt als 100.</summary>
    public static decimal EffectivePercent(decimal percent) => percent <= 0m ? 100m : percent;

    /// <summary>RF-11: Betrag zum Prozentsatz = <c>R2(Summe × Prozent / 100)</c>; Prozent 0 gilt als 100.</summary>
    public static decimal PercentAmount(decimal total, decimal percent) =>
        Math.Round(total * EffectivePercent(percent) / 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// RF-11: Zeilenbetrag = Menge Amort. × Preis (kaufmännisch auf zwei Stellen); Summen je Dossier,
    /// je Auftrag, je Etappe und je Etappe und Art; neben jeder Summe der Betrag zum Prozentsatz, je
    /// Stufe für sich gerundet (Annahme An-7).
    /// </summary>
    /// <param name="lines">Die Zeilen in beliebiger Reihenfolge.</param>
    /// <param name="percent">Prozentsatz; 0 gilt als 100.</param>
    /// <returns>
    /// Dossiers in der Reihenfolge ihres ersten Vorkommens, darin Aufträge nach Nummer, Etappen nach
    /// Nummer, Arten Verkauf vor Miete, Zeilen nach Artikeltext.
    /// </returns>
    public static AmortizationTotals Build(IEnumerable<AmortizationLine> lines, decimal percent)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var all = lines
            .Select(line => new AmortizationLineTotal(line, AmortizationRules.Amount(line.AmortizedQuantity, line.UnitPrice)))
            .ToList();

        var dossiers = all
            .GroupBy(entry => entry.Line.DossierId)
            .Select(dossier => new AmortizationDossierTotals(
                dossier.Key,
                Sum(dossier, percent),
                dossier
                    .GroupBy(entry => (entry.Line.OrderId, entry.Line.OrderNumber))
                    .OrderBy(order => order.Key.OrderNumber)
                    .ThenBy(order => order.Key.OrderId)
                    .Select(order => new AmortizationOrderTotals(
                        order.Key.OrderId,
                        order.Key.OrderNumber,
                        Sum(order, percent),
                        order
                            .GroupBy(entry => entry.Line.TaskId)
                            .Select(task => BuildTask(task.ToList(), percent))
                            .OrderBy(task => task.TaskNumber)
                            .ThenBy(task => task.TaskId)
                            .ToList()))
                    .ToList()))
            .ToList();

        return new AmortizationTotals(Sum(all, percent), dossiers, all.Count);
    }

    private static AmortizationTaskTotals BuildTask(List<AmortizationLineTotal> entries, decimal percent)
    {
        var first = entries[0].Line;
        var types = entries
            .GroupBy(entry => entry.Line.GroupTypeNumber == AmortizationRules.SaleGroupType)
            .OrderByDescending(type => type.Key)
            .Select(type => new AmortizationTypeTotals(
                type.Key,
                type.Key ? SaleLabel : RentLabel,
                Sum(type, percent),
                type
                    .OrderBy(entry => entry.Line.ItemName, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(entry => entry.Line.ItemNumber, StringComparer.OrdinalIgnoreCase)
                    .ToList()))
            .ToList();

        return new AmortizationTaskTotals(first.TaskId, first.TaskNumber, first.SchedulingDepartmentId, Sum(entries, percent), types);
    }

    private static AmortizationSum Sum(IEnumerable<AmortizationLineTotal> entries, decimal percent)
    {
        var total = entries.Sum(entry => entry.Amount);
        return new AmortizationSum(total, EffectivePercent(percent), PercentAmount(total, percent));
    }
}
