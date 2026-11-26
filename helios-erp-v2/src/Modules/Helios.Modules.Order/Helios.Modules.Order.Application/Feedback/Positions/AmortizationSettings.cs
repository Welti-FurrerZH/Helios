using Helios.Modules.Order.Application.Feedback.Common;

namespace Helios.Modules.Order.Application.Feedback.Positions;

/// <summary>
/// Einstellungen der Firma für die Amortisation, soweit das Modul sie braucht (Reg. C-063; Entwurf
/// Rückmeldung A-Rm-11). Der Host liest sie aus <c>Helios:Order:Feedback</c>
/// (<c>Integration/Order/Feedback/OrderFeedbackConfiguration.cs</c>) und ersetzt die Vorgabe; die
/// interne Preisliste kennt nur der Adapter der Preisfindung.
/// </summary>
/// <param name="DefaultPercent">Vorgabe des Prozentsatzes im Druck «Amortisation Packmaterial», 0 bis 100.</param>
public sealed record AmortizationSettings(decimal DefaultPercent)
{
    /// <summary>Die Vorgaben des Originals (<see cref="FeedbackDefaults.AmortizationPercent"/>: 75 Prozent).</summary>
    public static AmortizationSettings Original { get; } = new(FeedbackDefaults.AmortizationPercent);
}
