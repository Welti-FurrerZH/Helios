namespace Helios.Modules.Employee.Domain.AgencyResources;

/// <summary>
/// Die gemeinsame Nummernfolge der Agentur-Ressourcen. Agenturmitarbeiter und Agenturfahrzeuge
/// teilen sie, wie im Altsystem: Dort lagen beide in <c>tblTempResource</c>, und die Nummer war
/// 8000000 + Schlüssel der Zeile (<c>utr_EMPL_InsTempResource</c>).
/// </summary>
public static class AgencyResourceNumbers
{
    /// <summary>Die Nummern beginnen über diesem Wert; die erste vergebene ist 8000001.</summary>
    public const int Base = 8_000_000;

    /// <summary>
    /// Die Nummer nach der bisher höchsten. <paramref name="highestNumber"/> ist die höchste je
    /// vergebene Nummer über Agenturmitarbeiter und Agenturfahrzeuge zusammen, auch gelöschter.
    /// </summary>
    public static int Next(int highestNumber) => Math.Max(highestNumber, Base) + 1;
}

/// <summary>
/// Vergibt die Nummern der Agenturmitarbeiter und Agenturfahrzeuge des aktuellen Mandanten aus
/// einer einzigen Folge.
/// </summary>
public interface IAgencyResourceNumberAllocator
{
    /// <summary>
    /// Liefert die nächste Nummer: die höchste je vergebene über beide Tabellen (auch gelöschter
    /// Zeilen) plus eins, mindestens 8000001. Jeder Aufruf liefert eine andere Nummer, auch wenn
    /// zwei Benutzer im selben Augenblick anlegen. Scheitert das Speichern danach, bleibt die
    /// Nummer unbenutzt: Die Folge kann Lücken haben, aber keine Nummer kommt zweimal vor.
    /// </summary>
    Task<int> NextAsync(CancellationToken cancellationToken = default);
}
