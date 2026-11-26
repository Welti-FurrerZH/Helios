using System.Globalization;

namespace Helios.Modules.Invoice.Domain.Calculation;

/// <summary>
/// Kostenstelle und Projekt einer Position für die Übergabe an die Buchhaltung (Entwurf 4.13, 4.18;
/// Original <c>usp_INVO_SaveInvoice.sql:1427-1455</c>, <c>:1507-1516</c>). Reine Funktionen. Die
/// Kontogrenze 3000 des Originals ist eine Einstellung (<c>InvoiceSettings.ProfitAccountFrom</c>, F-14).
/// </summary>
public static class LedgerCostCenter
{
    /// <summary>Grösste Dossier-Nummer, bei der die Kostenstelle nur aus dem Bereich besteht.</summary>
    public const long PlainDossierNumberMax = 999;

    private const int BranchFactor = 1000;

    /// <summary>
    /// Kostenstelle: die Nummer des Bereichs, gefolgt von der dreistelligen Nummer der Sparte, wenn die
    /// Dossier-Nummer über 999 liegt; sonst nur die Nummer des Bereichs.
    /// Formel: <c>dossier &gt; 999 ? department × 1000 + branch : department</c>.
    /// </summary>
    /// <param name="departmentNumber">Nummer des Bereichs.</param>
    /// <param name="branchNumber">Nummer der Sparte (0 bis 999); leer zählt als 0.</param>
    /// <param name="dossierNumber">Nummer des Dossiers.</param>
    /// <exception cref="ArgumentOutOfRangeException">Die Sparte hat mehr als drei Stellen oder die Kostenstelle passt nicht in eine ganze Zahl.</exception>
    public static int Compose(int departmentNumber, int? branchNumber, long dossierNumber)
    {
        if (dossierNumber <= PlainDossierNumberMax)
        {
            return departmentNumber;
        }

        var branch = branchNumber ?? 0;
        if (branch is < 0 or >= BranchFactor)
        {
            throw new ArgumentOutOfRangeException(nameof(branchNumber), branch, "Die Nummer der Sparte muss zwischen 0 und 999 liegen.");
        }

        var costCenter = ((long)departmentNumber * BranchFactor) + branch;
        return costCenter is >= int.MinValue and <= int.MaxValue
            ? (int)costCenter
            : throw new ArgumentOutOfRangeException(nameof(departmentNumber), departmentNumber, "Die Kostenstelle ist zu gross.");
    }

    /// <summary>
    /// Projekt und Kostenstelle einer Position: Projekt = Dossier-Nummer, ist sie 0, die Kostenstelle.
    /// Bei einem Bilanzkonto (Kontonummer unter <paramref name="profitAccountFrom"/>) sind beide 0.
    /// Eine Kontonummer, die keine Zahl ist, gilt nicht als Bilanzkonto.
    /// </summary>
    /// <param name="dossierNumber">Nummer des Dossiers; 0 = ohne.</param>
    /// <param name="costCenter">Kostenstelle aus <see cref="Compose"/>.</param>
    /// <param name="accountNumber">Kontonummer der Position.</param>
    /// <param name="profitAccountFrom">Erste Kontonummer der Erfolgsrechnung (Vorgabe 3000).</param>
    public static (long Project, int CostCenter) Project(long dossierNumber, int costCenter, string? accountNumber, int profitAccountFrom)
    {
        if (long.TryParse((accountNumber ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var account)
            && account < profitAccountFrom)
        {
            return (0L, 0);
        }

        return (dossierNumber == 0 ? costCenter : dossierNumber, costCenter);
    }
}
