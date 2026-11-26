namespace Helios.Modules.Order.Application.Feedback.Common;

/// <summary>
/// Einstellungen der Rückmeldung mit ihren Vorgaben (Reg. C-063; Entwurf Rückmeldung A-Rm-11) und die
/// festen Grenzen der Maske. Preisliste und Prozentsatz sind Einstellungen der Firma im Abschnitt
/// <see cref="SectionName"/>, vorbelegt mit den Werten des Originals; der Host liest sie
/// (<c>Integration/Order/Feedback</c>) und gibt sie dem Adapter der Preisfindung bzw. dem Druck.
/// </summary>
public static class FeedbackDefaults
{
    /// <summary>Abschnitt der Konfiguration.</summary>
    public const string SectionName = "Helios:Order:Feedback";

    /// <summary>Schlüssel der internen Preisliste im Abschnitt.</summary>
    public const string InternalPriceListKey = "InternalPriceListLegacyId";

    /// <summary>Schlüssel des Prozentsatzes im Abschnitt.</summary>
    public const string AmortizationPercentKey = "DefaultAmortizationPercent";

    /// <summary>
    /// Interne Preisliste als Schlüssel des Altsystems (RF-04): im Original fest die Nummer 83
    /// (<c>usp_ORDE_GetPostOrderDetail.sql:42-46</c>, «always internal price list»).
    /// </summary>
    public const int InternalPriceListLegacyId = 83;

    /// <summary>Prozentsatz des Drucks «Amortisation Packmaterial» (RF-12): im Original 75 (<c>clsOrder.cs:2641-2646</c>).</summary>
    public const decimal AmortizationPercent = 75m;

    /// <summary>RF-14: höchstens so viele Zeilen je «Anzeigen» (Annahme An-8).</summary>
    public const int MaxSheetRows = 2000;

    /// <summary>Entwurf 5.5: höchstens so viele Zeilen je Druck (Annahme An-7).</summary>
    public const int MaxPrintRows = 5000;

    /// <summary>Entwurf 8.3: höchstens so viele Amortisationszeilen je Speichern.</summary>
    public const int MaxPositionRowsPerSave = 500;

    /// <summary>Entwurf 8.3: höchstens so viele Ist-Zeilen je Etappe und Speichern.</summary>
    public const int MaxResourceRowsPerSave = 200;

    /// <summary>RF-12: Vorgabe «Datum von» des Druckdialogs (01.01.2000).</summary>
    public static DateOnly PrintDateFrom { get; } = new(2000, 1, 1);
}
