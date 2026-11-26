namespace Helios.Modules.Order.Application.Common;

/// <summary>Rechte der Maske «Auftrag» (Entwurf Auftrag 8.2); geprüft auf dem Server mit <c>ICurrentUser.HasPermission</c>.</summary>
public static class OrderPermissions
{
    /// <summary>Aufträge lesen.</summary>
    public const string View = "order.orders.view";

    /// <summary>Aufträge anlegen und ändern, samt Etappen, Positionen, Adressen, Bedarf und Zuteilungen.</summary>
    public const string Edit = "order.orders.edit";

    /// <summary>Aufträge und Etappen löschen.</summary>
    public const string Delete = "order.orders.delete";

    /// <summary>
    /// «Disponieren» in der Auftragsmaske (Entwurf 5.6). Im Original nur für die Rollen 1 und 37
    /// sichtbar; wer es im neuen System darf, ist offen (Frage 4, Reg. C-049).
    /// </summary>
    public const string Schedule = "order.orders.schedule";
}
