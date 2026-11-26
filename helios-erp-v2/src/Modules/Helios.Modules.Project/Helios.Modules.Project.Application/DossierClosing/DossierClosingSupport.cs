using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Application.DossierClosing;

/// <summary>Wer ein Abschlussdatum setzen oder ändern darf (R-29, A-Dos-08).</summary>
/// <param name="MaySet">Ein erstes Abschlussdatum setzen.</param>
/// <param name="MayChange">Ein bestehendes Abschlussdatum ändern oder entfernen.</param>
internal readonly record struct DossierClosingRights(bool MaySet, bool MayChange)
{
    /// <summary>Das Recht für ein Dossier mit oder ohne Abschlussdatum.</summary>
    public bool MayModify(bool hasClosingDate) => hasClosingDate ? MayChange : MaySet;
}

/// <summary>Gemeinsames der Abfragen und Befehle des Abschlusses.</summary>
internal static class DossierClosingSupport
{
    public const string InactiveRule = "project.dossier.closing_inactive";
    public const string FactsIncompleteRule = "project.dossier.closing_facts_incomplete";
    public const string OpenRentItemsRule = "project.dossier.closing_open_rent_items";
    public const string BeforeEarliestRule = "project.dossier.closing_before_earliest";

    /// <summary>
    /// Die Rechte des angemeldeten Benutzers: <c>close</c> für das erste Datum, <c>changeclosing</c>
    /// für jede spätere Änderung; das Kennzeichen «Kann Kunde sperren» erlaubt beides (R-29). Feste
    /// Firmen- und Rollennummern wie im Original gibt es nicht (F-14, A-Dos-08).
    /// </summary>
    /// <remarks>
    /// Das Kennzeichen wird nur gelesen, wenn ein Recht fehlt. Ist der Benutzer-Port nicht
    /// angeschlossen, zählt es nicht: Dann gelten allein die Rechte.
    /// </remarks>
    public static async Task<DossierClosingRights> RightsAsync(
        ICurrentUser currentUser,
        IDossierUserReader users,
        CancellationToken cancellationToken)
    {
        var maySet = currentUser.HasPermission(DossierPermissions.Close);
        var mayChange = currentUser.HasPermission(DossierPermissions.ChangeClosing);
        if (maySet && mayChange)
        {
            return new DossierClosingRights(true, true);
        }

        if (users.IsAvailable && currentUser.Id is { IsEmpty: false } ownId
            && await users.FindAsync(ownId.Value, cancellationToken) is { CanLockCustomers: true, IsSelectable: true })
        {
            return new DossierClosingRights(true, true);
        }

        return new DossierClosingRights(maySet, mayChange);
    }
}
