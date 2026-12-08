using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;

/// <summary>
/// Bereiche der Etiketten-Nr. (Entwurf Kundenlager 3.8): Objekte 1 bis 599'999, Kisten ab 600'000
/// (<c>usp_CUST_NewCustRentGoods.sql:40-47</c>).
/// </summary>
public static class LabelNumbers
{
    /// <summary>Erste Etiketten-Nr. einer Kiste.</summary>
    public const int CrateStart = 600_000;

    /// <summary>Bereich der Etiketten-Nr. für Objekte bzw. Kisten (beide Grenzen eingeschlossen).</summary>
    public static (int From, int To) Range(bool isCrate) => isCrate ? (CrateStart, int.MaxValue) : (1, CrateStart - 1);

    /// <summary>Die Nummer liegt im Bereich.</summary>
    public static bool IsInRange(int labelNumber, bool isCrate)
    {
        var (from, to) = Range(isCrate);
        return labelNumber >= from && labelNumber <= to;
    }

    /// <summary>
    /// Die vom Zähler reservierten Etiketten-Nr. <paramref name="first"/> bis <paramref name="first"/> +
    /// <paramref name="count"/> − 1. Liegen sie nicht ganz im Bereich, scheitert der Aufruf mit
    /// <see cref="CustomerStorageRuleNames.LabelRangeExhausted"/>; das Original vergab mit <c>MAX + 1</c> auch Objekt-Nummern
    /// im Kistenbereich (<c>usp_CUST_NewCustRentGoods.sql:40-47</c>).
    /// </summary>
    public static IReadOnlyList<int> Block(long first, int count, bool isCrate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        var (from, to) = Range(isCrate);
        var last = first + count - 1;
        if (first < from || last > to)
        {
            throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.LabelRangeExhausted,
                isCrate
                    ? "Die Etiketten-Nr. der Kisten dieses Kunden sind aufgebraucht."
                    : $"Die Etiketten-Nr. der Objekte dieses Kunden reichen nur bis {to}; bitte Kisten verwenden oder Nummern von Hand vergeben.");
        }

        return Enumerable.Range((int)first, count).ToList();
    }

    /// <summary>Etiketten-Nr. aus der Maske: leer oder 0 = keine; negativ wird abgelehnt.</summary>
    public static int? Normalize(int? labelNumber) =>
        labelNumber switch
        {
            null or 0 => null,
            < 0 => throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.LabelInvalid,
                "Die Etiketten-Nr. darf nicht negativ sein."),
            _ => labelNumber,
        };
}
