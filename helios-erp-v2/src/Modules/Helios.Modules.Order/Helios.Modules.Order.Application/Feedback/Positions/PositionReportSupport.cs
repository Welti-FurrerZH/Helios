using System.Globalization;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Application.Feedback.Positions;

/// <summary>
/// Helfer des Pakets «Auftragsdetail» der Rückmeldung (Entwurf Rückmeldung 4.1, 5.1 bis 5.5), soweit
/// sie nicht in <see cref="FeedbackErrors"/> (Paket R1) stehen: Grenzen der Eingabe, Schreibweisen
/// und die Meldungen des Drucks.
/// </summary>
internal static class PositionReportSupport
{
    /// <summary>Regelname: Das Dokument lässt sich nicht darstellen.</summary>
    public const string NotPrintableRule = FeedbackErrors.Prefix + "amortization_report_not_printable";

    public const string ValueMessage = "Bitte eine Zahl von 0 bis 99999999.99 mit höchstens zwei Nachkommastellen eingeben.";

    private static readonly StringComparer _itemText = StringComparer.Create(CultureInfo.GetCultureInfo("de-CH"), ignoreCase: true);

    /// <summary>Vergleich der Artikeltexte für die Sortierung (RF-06): deutsch, ohne Gross-/Kleinschreibung.</summary>
    public static StringComparer ItemText => _itemText;

    public static NotFoundError ItemNotFound(Guid id) => new("Artikel", id);

    /// <summary>«Menge Amort.» und «Preis» (Entwurf 5.3): 0 bis 99999999.99, höchstens zwei Nachkommastellen.</summary>
    public static bool IsValue(decimal value) =>
        value >= 0m && value <= AmortizationRules.MaxUnitPrice && decimal.Round(value, OrderValues.QuantityScale) == value;

    /// <summary>Schreibweise einer Etappe: «300-00001-M2» (<c>usp_ORDE_LL_GetPostOrderDetail.sql:172</c>).</summary>
    public static string TaskLabel(int orderNumber, int taskNumber) =>
        string.Create(CultureInfo.InvariantCulture, $"{OrderNumbering.Format(orderNumber)}-M{taskNumber}");
}
