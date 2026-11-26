namespace Helios.Modules.Order.Application.Feedback.Common;

/// <summary>
/// Rechte der Maske «Auftragsdetail rückmelden» (Entwurf Rückmeldung RF-48, A-Rm-14); geprüft auf dem
/// Server mit <c>ICurrentUser.HasPermission</c>, in jedem Handler. Die Rechte der Maske «Auftrag»
/// sind nicht nötig.
/// </summary>
public static class FeedbackPermissions
{
    /// <summary>Berechtigungs-Präfix der Maske (Menüschlüssel <c>PostOrderDetail</c>).</summary>
    public const string Prefix = "order.feedback";

    /// <summary>Rückmeldungen lesen und drucken. Ist-Stunden je Person sind Personendaten (Entwurf 6.5).</summary>
    public const string View = "order.feedback.view";

    /// <summary>Anhaken, ändern, speichern und hinzufügen.</summary>
    public const string Edit = "order.feedback.edit";

    /// <summary>Amortisationszeilen löschen.</summary>
    public const string Delete = "order.feedback.delete";
}
