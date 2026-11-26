using Helios.Modules.Order.Application.Feedback.Common;

namespace Helios.Api.Integration.Order.Feedback;

/// <summary>
/// Einstellungen der Firma für die Rückmeldung aus dem Abschnitt <c>Helios:Order:Feedback</c>
/// (Entwurf Rückmeldung 6.2, A-Rm-11; Reg. C-063): die interne Preisliste der Amortisation und der
/// Prozentsatz des Drucks «Amortisation Packmaterial», vorbelegt mit den Werten des Originals
/// (<c>usp_ORDE_GetPostOrderDetail.sql:46</c>: Preisliste 83; <c>clsOrder.cs:2646</c>: 75 Prozent).
/// Gelesen und geprüft von <see cref="OrderFeedbackConfiguration"/>.
/// </summary>
public sealed class OrderFeedbackOptions
{
    /// <summary>Name des Abschnitts in der Konfiguration.</summary>
    public const string SectionName = FeedbackDefaults.SectionName;

    /// <summary>Schlüssel der internen Preisliste.</summary>
    public const string InternalPriceListKey = FeedbackDefaults.InternalPriceListKey;

    /// <summary>Schlüssel des Prozentsatzes.</summary>
    public const string DefaultPercentKey = FeedbackDefaults.AmortizationPercentKey;

    /// <summary>Interne Preisliste als Schlüssel des Altsystems (RF-04).</summary>
    public int InternalPriceListLegacyId { get; init; } = FeedbackDefaults.InternalPriceListLegacyId;

    /// <summary>Vorgabe des Prozentsatzes im Druckdialog (RF-12), 0 bis 100.</summary>
    public decimal DefaultAmortizationPercent { get; init; } = FeedbackDefaults.AmortizationPercent;
}
