using System.Globalization;

namespace Helios.Modules.Quotation.Domain.Offers;

/// <summary>
/// Bildung der Offertnummer (Entwurf Offerte 3.7; Altsystem <c>usp_QUOT_NO_GetQuotationNo</c>,
/// Zeilen 34–48): Zählername = Abkürzung des Bereichs und Jahr, Nummer = Zählername, «-» und
/// laufende Nummer ab 1001, z. B. «3002026-1878».
/// </summary>
/// <remarks>
/// Dieselbe Regel steht in <c>DepartmentNumberRanges</c> des Moduls Systemverwaltung; über die
/// Modulgrenze wird sie nicht aufgerufen. Die Vergabe selbst (kollisionsfrei, mit Zähler) leistet
/// <see cref="IOfferNumberAllocator"/>.
/// </remarks>
public static class OfferNumbers
{
    /// <summary>Erste laufende Nummer eines Zählers: Liegt der Stand darunter, gilt 1001.</summary>
    public const int FirstRunningNumber = 1001;

    /// <summary>Länge, auf die das Altsystem die Abkürzung kürzt (<c>nvarchar(46)</c>).</summary>
    public const int AbbreviationMaxLength = 46;

    /// <summary>Länge eines Zählernamens: Abkürzung und vierstelliges Jahr.</summary>
    public const int CounterNameMaxLength = AbbreviationMaxLength + 4;

    /// <summary>
    /// Name des Zählers: Abkürzung des Bereichs (ohne Leerraum am Rand, höchstens 46 Zeichen) und
    /// das vierstellige Jahr, z. B. «ZH2026». Ohne Abkürzung nur das Jahr. Bereiche mit gleicher
    /// Abkürzung teilen sich den Zähler, wie im Altsystem.
    /// </summary>
    public static string CounterName(string? abbreviation, int year)
    {
        if (year is < 1 or > 9999)
        {
            throw new ArgumentOutOfRangeException(nameof(year), year, "Das Jahr muss vierstellig sein.");
        }

        var prefix = (abbreviation ?? string.Empty).Trim();
        if (prefix.Length > AbbreviationMaxLength)
        {
            prefix = prefix[..AbbreviationMaxLength];
        }

        return prefix + year.ToString("0000", CultureInfo.InvariantCulture);
    }

    /// <summary>Die Offertnummer: Zählername, «-» und laufende Nummer, z. B. «ZH2026-1001».</summary>
    public static string Format(string counterName, int running)
    {
        ArgumentNullException.ThrowIfNull(counterName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(running);
        return counterName + "-" + running.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Nummer einer Nachfass-Kopie: Nummer des Originals, «-» und die Folge der Kopie, z. B.
    /// «ZH2026-1001-1» (Altsystem <c>usp_QUOT_RECA_CopyQuotationWithRecalculation</c>, Zeilen 70–82).
    /// </summary>
    public static string FollowUp(string number, int sequence)
    {
        ArgumentNullException.ThrowIfNull(number);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sequence);
        return number + "-" + sequence.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Die laufende Nummer einer Offertnummer dieses Zählers, oder <c>null</c>, wenn die Nummer nicht
    /// genau «Zählername-Ziffern» ist (z. B. eine Nachfass-Kopie «…-1001-1»).
    /// </summary>
    public static int? RunningNumberOf(string number, string counterName)
    {
        ArgumentNullException.ThrowIfNull(number);
        ArgumentNullException.ThrowIfNull(counterName);
        var prefix = counterName + "-";
        if (!number.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = number.AsSpan(prefix.Length);
        if (rest.Length is 0 or > 9)
        {
            return null;
        }

        foreach (var character in rest)
        {
            if (character is < '0' or > '9')
            {
                return null;
            }
        }

        return int.Parse(rest, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Der nächste Stand eines Zählers: das Grösste aus «Zähler + 1», «höchste vergebene laufende
    /// Nummer + 1» und 1001 (Vertrag 5, V-06). Dieselbe Rechnung führt die Datenbank in einer
    /// Anweisung aus; hier steht sie für die Tests und für Vergeber ohne Datenbank.
    /// </summary>
    public static int Next(int? counter, int? highestRunning) =>
        Math.Max(FirstRunningNumber, Math.Max((counter ?? 0) + 1, (highestRunning ?? 0) + 1));
}

/// <summary>
/// Vergibt Offertnummern aus dem Zähler des Mandanten (Tabelle <c>quotation.offer_number_counters</c>,
/// Muster <c>AgencyResourceNumberAllocator</c> im Modul Mitarbeiter).
/// </summary>
public interface IOfferNumberAllocator
{
    /// <summary>
    /// Die nächste Offertnummer für Abkürzung und Jahr, z. B. «ZH2026-1001». Jeder Aufruf liefert
    /// eine andere Nummer, auch wenn zwei Benutzer im selben Augenblick anlegen. Scheitert das
    /// Speichern danach, bleibt die Nummer unbenutzt: Lücken sind möglich, Doppel nicht.
    /// </summary>
    Task<string> NextAsync(string? abbreviation, int year, CancellationToken ct);
}
