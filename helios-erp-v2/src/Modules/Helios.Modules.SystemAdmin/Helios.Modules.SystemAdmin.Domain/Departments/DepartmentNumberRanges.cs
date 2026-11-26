using System.Globalization;

namespace Helios.Modules.SystemAdmin.Domain.Departments;

/// <summary>
/// Wie die Angaben des Bereichs im Altsystem die Nummernkreise bestimmen. Die Zähler selbst
/// liegen dort in <c>xst_AutoId</c> (je Name ein Zählerstand); hier stehen nur die Namen der
/// Zähler und die festen Startwerte, damit der Nachbau der Nummernvergabe die bestehenden
/// Stände übernehmen und lückenlos fortsetzen kann.
/// </summary>
/// <remarks>
/// Belege: <c>usp_QUOT_NO_GetQuotationNo</c>, <c>usp_ORDE_NO_GetOrderNo</c>,
/// <c>usp_INVO_NO_GetInvoiceNo</c>, <c>usp_PROJ_NO_GetProjectNo</c>. Die Vergabe selbst
/// (kollisionsfreie Folgen) gehört nicht hierher.
/// </remarks>
public static class DepartmentNumberRanges
{
    /// <summary>Erste Offertnummer eines Jahres: Liegt der Zähler unter 1000, setzt ihn das Altsystem auf 1001.</summary>
    public const int FirstQuotationNumber = 1001;

    /// <summary>Auftragsnummer = Nummer des Bereichs × 100'000 + Zählerstand.</summary>
    public const int OrderNumberBlockSize = 100_000;

    /// <summary>Länge, auf die das Altsystem die Abkürzung für die Offertnummer kürzt (<c>nvarchar(46)</c>).</summary>
    public const int QuotationAbbreviationLength = 46;

    /// <summary>
    /// Name des Offert-Zählers: Abkürzung des Bereichs und Jahr, z. B. «ZH2026». Die
    /// Offertnummer ist dieser Name, ein Bindestrich und der Zählerstand («ZH2026-1001»).
    /// Bereiche mit gleicher Abkürzung teilen sich den Zähler.
    /// </summary>
    public static string QuotationCounterName(string? abbreviation, int year)
    {
        var prefix = abbreviation ?? string.Empty;
        if (prefix.Length > QuotationAbbreviationLength)
        {
            prefix = prefix[..QuotationAbbreviationLength];
        }

        return prefix + year.ToString("0000", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Name des Auftrags-Zählers: «ORDER_NO_» und die Nummer des Bereichs, z. B. «ORDER_NO_3».
    /// Bereiche mit gleicher Nummer teilen sich den Zähler. Das Altsystem wandelt die Nummer
    /// in höchstens drei Zeichen; eine grössere Nummer ergibt dort «*».
    /// </summary>
    public static string OrderCounterName(int departmentNumber) =>
        "ORDER_NO_" + (departmentNumber is >= 0 and <= 999
            ? departmentNumber.ToString(CultureInfo.InvariantCulture)
            : "*");

    /// <summary>
    /// Auftragsnummer zu einem Zählerstand: Liegt der Stand unter dem Block des Bereichs, wird
    /// der Block addiert (Bereich 3, Stand 4711 ergibt 304711); sonst gilt der Stand selbst.
    /// </summary>
    public static long OrderNumber(int departmentNumber, int counter)
    {
        var block = (long)departmentNumber * OrderNumberBlockSize;
        return counter < block ? block + counter : counter;
    }

    /// <summary>
    /// Ob das Altsystem für diesen Bereich Rechnungsnummern bilden kann: Es nimmt genau eine
    /// Ziffer der Nummer des Bereichs (<c>CONVERT(nvarchar(1), intDepNumber)</c>); ab 10 ergibt
    /// das «*», und die Umwandlung der Rechnungsnummer in eine Zahl schlägt fehl.
    /// </summary>
    public static bool SupportsInvoiceNumbers(int departmentNumber) => departmentNumber is >= 0 and <= 9;

    /// <summary>
    /// Beginn der Rechnungsnummer: Jahr zweistellig, Monat zweistellig, Nummer des Bereichs
    /// (eine Ziffer) und Nummer der Sparte (ohne Sparte nichts), z. B. «2611» + «3» + «12».
    /// Die Rechnungsnummer ist dieser Beginn und der Zählerstand dreistellig.
    /// </summary>
    public static string InvoiceNumberPrefix(int departmentNumber, int? branchNumber, int year, int month)
    {
        var department = SupportsInvoiceNumbers(departmentNumber)
            ? departmentNumber.ToString(CultureInfo.InvariantCulture)
            : "*";
        var branch = branchNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        return (year % 100).ToString("00", CultureInfo.InvariantCulture)
            + month.ToString("00", CultureInfo.InvariantCulture)
            + department
            + branch;
    }

    /// <summary>Name des Rechnungs-Zählers: «INVOICE_NO» und <see cref="InvoiceNumberPrefix"/>; er beginnt jeden Monat neu bei 1.</summary>
    public static string InvoiceCounterName(int departmentNumber, int? branchNumber, int year, int month) =>
        "INVOICE_NO" + InvoiceNumberPrefix(departmentNumber, branchNumber, year, month);
}
