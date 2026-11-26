using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Project.Domain.DossierOrders;

/// <summary>Eine Verknüpfung, wie die Datenübernahme sie aus <c>tblProjectDetail</c> (Typ 15) liest (Entwurf 7).</summary>
/// <param name="DossierId">Das Dossier (<c>intProjectID</c>).</param>
/// <param name="OrderId">Der Auftrag, falls er schon übernommen ist; sonst <c>null</c>.</param>
/// <param name="OrderLegacyId">Alte Nummer des Auftrags (<c>intDataID</c>), bis die Aufträge übernommen sind.</param>
/// <param name="ChecklistId">Auftrags-Checkliste (<c>intChecklistID</c>); <c>null</c> = keine.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intProjectDID</c>).</param>
public sealed record DossierOrderImportData(
    DossierId DossierId,
    Guid? OrderId,
    int? OrderLegacyId,
    Guid? ChecklistId,
    int LegacyId);

/// <summary>
/// «Auftrag im Dossier» (Altsystem: <c>tblProjectDetail</c> mit Typ 15; Entwurf «Dossier» 3.3): die
/// Verknüpfung eines Auftrags mit seinem Dossier, die die Auftrags-Checkliste und deren Schritte trägt.
/// </summary>
/// <remarks>
/// <para>
/// Welches Dossier ein Auftrag hat, bestimmt allein der Auftrag (<c>OrderEntry.DossierId</c> im
/// Modul Aufträge; Geschäftskern-Vertrag 1.4). Diese Zeile ist davon abgeleitet: Fehlt sie, zeigt
/// das Dossier den Auftrag «ohne Checkliste»; eine Verknüpfung ohne lebenden Auftrag zeigt es nicht.
/// </para>
/// <para>
/// Der Auftrag steht nur als Id da, ohne Fremdschlüssel (anderes Modul, Entwurf 3.8). Die Checkliste
/// liegt im selben Schema, ebenfalls ohne Fremdschlüssel: gelöschte Checklisten bleiben lesbar.
/// Unteraufträge kennt nur der Auftrag; das Dossier bildet den Baum aus dessen Kurzangaben
/// (<see cref="DossierOrderTree"/>).
/// </para>
/// </remarks>
public sealed class DossierOrder : AuditableEntity<DossierOrderId>
{
    private DossierOrder(DossierOrderId id)
        : base(id)
    {
    }

    private DossierOrder()
    {
    }

    /// <summary>Das Dossier, in dem der Auftrag liegt.</summary>
    public DossierId DossierId { get; private set; }

    /// <summary>Der Auftrag (Modul Aufträge); leer nur bei übernommenen Zeilen, deren Auftrag noch fehlt.</summary>
    public Guid? OrderId { get; private set; }

    /// <summary>Nur Übernahme: alte Nummer des Auftrags (<c>intDataID</c>), bis <see cref="OrderId"/> nachgetragen ist.</summary>
    public int? OrderLegacyId { get; private set; }

    /// <summary>Auftrags-Checkliste (gleiches Modul); leer = keine.</summary>
    public Guid? ChecklistId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblProjectDetail.intProjectDID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary><c>true</c> für eine übernommene Verknüpfung, deren Auftrag noch nicht übernommen ist.</summary>
    public bool IsOrderMissing => OrderId is null;

    /// <summary>
    /// Verknüpft einen Auftrag mit seinem Dossier: «Hinzufügen», «Kopieren» und «Checkliste
    /// nachtragen» (R-20, R-21; Vertrag 1.2 S-6). Die Schritte legt der Aufrufer an.
    /// </summary>
    /// <exception cref="BusinessRuleViolationException">Dossier, Auftrag oder Checkliste ist leer.</exception>
    public static DossierOrder Create(DossierOrderId id, DossierId dossierId, Guid orderId, Guid? checklistId)
    {
        EnsureId(id);
        EnsureDossier(dossierId);
        if (orderId == Guid.Empty)
        {
            throw new BusinessRuleViolationException("project.dossier_order.order_invalid", "Der Auftrag ist ungültig.");
        }

        EnsureChecklist(checklistId);
        return new DossierOrder(id)
        {
            DossierId = dossierId,
            OrderId = orderId,
            ChecklistId = checklistId,
        };
    }

    /// <summary>
    /// Nur für die Datenübernahme: eine Verknüpfung aus den Altdaten. Der Auftrag darf fehlen, solange
    /// seine alte Nummer bekannt ist (<c>dossier-links</c> trägt ihn nach, <see cref="LinkOrder"/>).
    /// </summary>
    public static DossierOrder Import(DossierOrderId id, DossierOrderImportData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureId(id);
        EnsureDossier(data.DossierId);
        EnsureChecklist(data.ChecklistId);

        if (data.OrderId == Guid.Empty)
        {
            throw new BusinessRuleViolationException("project.dossier_order.order_invalid", "Der Auftrag ist ungültig.");
        }

        if (data.OrderLegacyId is <= 0)
        {
            throw new BusinessRuleViolationException(
                "project.dossier_order.order_legacy_id_invalid",
                "Die alte Nummer des Auftrags ist ungültig.");
        }

        if (data.OrderId is null && data.OrderLegacyId is null)
        {
            throw new BusinessRuleViolationException(
                "project.dossier_order.order_required",
                "Eine Verknüpfung braucht den Auftrag oder seine alte Nummer.");
        }

        if (data.LegacyId <= 0)
        {
            throw new BusinessRuleViolationException(
                "project.dossier_order.legacy_id_invalid",
                "Der Schlüssel des Altsystems ist ungültig.");
        }

        return new DossierOrder(id)
        {
            DossierId = data.DossierId,
            OrderId = data.OrderId,
            OrderLegacyId = data.OrderLegacyId,
            ChecklistId = data.ChecklistId,
            LegacyId = data.LegacyId,
        };
    }

    /// <summary>
    /// Setzt die Auftrags-Checkliste; <c>null</c> = keine. Ob sie zum Dossier passt (R-11), prüft der
    /// Befehl; die Schritte bringt der Dienst der Schritte auf die neue Checkliste.
    /// </summary>
    public void AssignChecklist(Guid? checklistId)
    {
        EnsureChecklist(checklistId);
        ChecklistId = checklistId;
    }

    /// <summary>
    /// «Transfer» (R-23): Die Verknüpfung folgt ihrem Auftrag in ein anderes Dossier. Die Schritte
    /// hängt der Dienst der Schritte um. Dasselbe Dossier erneut ändert nichts.
    /// </summary>
    public void MoveTo(DossierId dossierId)
    {
        EnsureDossier(dossierId);
        DossierId = dossierId;
    }

    /// <summary>
    /// Nur für die Datenübernahme (<c>dossier-links</c>): trägt den Auftrag nach, auf den die alte
    /// Nummer zeigt. Wiederholbar; ein anderer Auftrag als der bereits eingetragene ist ein Fehler.
    /// </summary>
    public void LinkOrder(Guid orderId)
    {
        if (orderId == Guid.Empty)
        {
            throw new BusinessRuleViolationException("project.dossier_order.order_invalid", "Der Auftrag ist ungültig.");
        }

        if (OrderId is { } current && current != orderId)
        {
            throw new BusinessRuleViolationException(
                "project.dossier_order.order_already_linked",
                "Die Verknüpfung führt bereits einen anderen Auftrag.");
        }

        OrderId = orderId;
    }

    private static void EnsureId(DossierOrderId id)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Verknüpfung darf nicht leer sein.", nameof(id));
        }
    }

    private static void EnsureDossier(DossierId dossierId)
    {
        if (dossierId.IsEmpty)
        {
            throw new BusinessRuleViolationException("project.dossier_order.dossier_invalid", "Das Dossier ist ungültig.");
        }
    }

    private static void EnsureChecklist(Guid? checklistId)
    {
        if (checklistId == Guid.Empty)
        {
            throw new BusinessRuleViolationException("project.dossier_order.checklist_invalid", "Die Checkliste ist ungültig.");
        }
    }
}
