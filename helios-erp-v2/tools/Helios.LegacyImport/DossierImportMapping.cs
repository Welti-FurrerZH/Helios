using System.Globalization;

namespace Helios.LegacyImport;

// Reine Umsetzungen und Entscheide der Übernahme des Dossiers (Paket D7; Entwurf Dossier,
// Abschnitt 7). Ohne Datenbank und ohne Bericht, damit sie sich einzeln prüfen lassen.

/// <summary>Art einer Zeile aus <c>tblProjectDetail</c> nach <c>intContextType</c>.</summary>
public enum DossierDetailKind
{
    /// <summary>15: Auftrag im Dossier; wird zur Verknüpfung <c>DossierOrder</c>.</summary>
    Order,

    /// <summary>10: Offerte im Dossier; entfällt (D-Dos-03), nur mit <c>tblProject.intQuotationID</c> verglichen.</summary>
    Quotation,

    /// <summary>Jede andere Nummer: im Dossier ohne Bedeutung, nicht übernommen.</summary>
    Other,
}

/// <summary>Zustand eines Datensatzes im Export eines anderen Befehls (z. B. Auftrag in <c>tblOrder.json</c>).</summary>
public enum LegacyRecordState
{
    /// <summary>Der Export liegt nicht vor; der Zustand ist unbekannt.</summary>
    Unknown,

    /// <summary>Im Export, nicht gelöscht, Firma des Mandanten.</summary>
    Active,

    /// <summary>Im Export als gelöscht (<c>dbStatus = 'D'</c>).</summary>
    Deleted,

    /// <summary>Der Export liegt vor, enthält den Schlüssel aber nicht.</summary>
    Absent,

    /// <summary>Im Export, aber einer anderen Firma des Altsystems.</summary>
    OtherCompany,
}

/// <summary>Ein Dossier im neuen System, wie die Übernahme es nachschlägt.</summary>
/// <param name="Id">Id des Dossiers.</param>
/// <param name="LegacyId"><c>intProjectID</c>; <c>null</c> für ein im neuen System angelegtes Dossier.</param>
/// <param name="IsDeleted">Im neuen System gelöscht.</param>
/// <param name="ChecklistId">Dossier-Checkliste.</param>
public sealed record DossierTarget(Guid Id, int? LegacyId, bool IsDeleted, Guid? ChecklistId);

/// <summary>Eine Verknüpfung «Auftrag im Dossier» im neuen System.</summary>
/// <param name="Id">Id der Verknüpfung.</param>
/// <param name="DossierId">Ihr Dossier.</param>
/// <param name="ChecklistId">Auftrags-Checkliste.</param>
/// <param name="IsDeleted">Im neuen System gelöscht.</param>
public sealed record DossierLinkTarget(Guid Id, Guid DossierId, Guid? ChecklistId, bool IsDeleted);

/// <summary>Ein Punkt einer Projektcheckliste im neuen System (auch ein gelöschter).</summary>
/// <param name="Id">Id des Punktes.</param>
/// <param name="ChecklistId">Seine Checkliste.</param>
public sealed record DossierPointTarget(Guid Id, Guid ChecklistId);

/// <summary>Ein übernommener Auftrag, wie <c>dossier-links</c> ihn braucht.</summary>
/// <param name="Id">Id des Auftrags.</param>
/// <param name="IsDeleted">Im neuen System gelöscht.</param>
/// <param name="DossierId">Dossier des Auftrags (<c>OrderEntry.DossierId</c>, die Wahrheit nach Vertrag 1.4).</param>
public sealed record DossierOrderTarget(Guid Id, bool IsDeleted, Guid? DossierId);

/// <summary>Eine noch nicht verknüpfte Verknüpfung, die auf einen Auftrag zeigt.</summary>
/// <param name="LinkId">Id der Verknüpfung.</param>
/// <param name="LegacyId"><c>intProjectDID</c>.</param>
/// <param name="DossierId">Ihr Dossier.</param>
public sealed record DossierLinkCandidate(Guid LinkId, int LegacyId, Guid DossierId);

/// <summary>Auf welcher Ebene ein Schritt liegt und ob er sich übernehmen lässt.</summary>
public enum DossierStepLevelKind
{
    /// <summary>Schritt der Dossier-Checkliste (<c>intProjectDID = 0</c>).</summary>
    Dossier,

    /// <summary>Schritt der Auftrags-Checkliste einer Verknüpfung.</summary>
    Order,

    /// <summary>Das Dossier fehlt im neuen System (im Altsystem gelöscht, nicht übernommen oder verwaist).</summary>
    DossierMissing,

    /// <summary>Das Dossier ist im neuen System gelöscht.</summary>
    DossierDeleted,

    /// <summary>Die Verknüpfung (<c>intProjectDID</c>) fehlt im neuen System.</summary>
    LinkMissing,

    /// <summary>Die Verknüpfung ist im neuen System gelöscht.</summary>
    LinkDeleted,
}

/// <summary>Ebene eines Schritts nach <see cref="DossierLegacyMapping.ResolveStepLevel"/>.</summary>
/// <param name="Kind">Ebene oder Grund, weshalb der Schritt nicht übernommen wird.</param>
/// <param name="DossierId">Dossier, in dem der Schritt liegt (bei einem Schritt eines Auftrags das Dossier der Verknüpfung).</param>
/// <param name="LinkId">Verknüpfung bei einem Schritt eines Auftrags.</param>
/// <param name="ChecklistId">Checkliste der Ebene.</param>
/// <param name="IsProjectMismatch">Schritt eines Auftrags, dessen <c>intProjectID</c> nicht das Dossier der Verknüpfung ist.</param>
public sealed record DossierStepLevel(
    DossierStepLevelKind Kind,
    Guid? DossierId,
    Guid? LinkId,
    Guid? ChecklistId,
    bool IsProjectMismatch)
{
    /// <summary>Der Schritt lässt sich auf dieser Ebene anlegen.</summary>
    public bool CanImport => Kind is DossierStepLevelKind.Dossier or DossierStepLevelKind.Order;
}

/// <summary>
/// Schlüssel «je Punkt höchstens ein Schritt je Ebene» (Entwurf 3.7, eindeutige Indizes von
/// <c>project.dossier_steps</c>): beim Schritt des Dossiers Dossier und Punkt, beim Schritt eines
/// Auftrags Verknüpfung und Punkt.
/// </summary>
public readonly record struct DossierStepKey(Guid DossierId, Guid? LinkId, Guid PointId)
{
    public static DossierStepKey Of(Guid dossierId, Guid? linkId, Guid pointId) =>
        linkId is { } link ? new DossierStepKey(Guid.Empty, link, pointId) : new DossierStepKey(dossierId, null, pointId);
}

/// <summary>Was <c>dossier-links</c> mit einer übernommenen Verknüpfung ohne Auftrag tut.</summary>
public enum DossierOrderLinkAction
{
    /// <summary>Den Auftrag eintragen (<c>DossierOrder.LinkOrder</c>).</summary>
    Link,

    /// <summary>Offen lassen: der Auftrag ist noch nicht übernommen (oder sein Zustand unbekannt).</summary>
    KeepOpen,

    /// <summary>Löschen (F-04): der Auftrag ist im neuen System gelöscht.</summary>
    DeleteOrderDeleted,

    /// <summary>Löschen (F-04): der Auftrag ist im Altsystem gelöscht oder fehlt dort.</summary>
    DeleteOrderMissing,

    /// <summary>Löschen: eine andere Verknüpfung führt denselben Auftrag (je Auftrag eine, Entwurf 3.7).</summary>
    DeleteDuplicate,
}

/// <summary>Was <c>dossier-links</c> mit einem Dossier tut, dessen Offerte noch nicht eingetragen ist.</summary>
public enum DossierQuotationLinkAction
{
    /// <summary>Die Offerte eintragen (<c>Dossier.LinkQuotation</c>).</summary>
    Link,

    /// <summary>Offen lassen: die Offerte ist noch nicht übernommen (z. B. älter als <c>offers --from-year</c>) oder ihr Zustand unbekannt.</summary>
    KeepOpen,

    /// <summary>Die Offerte ist im Altsystem gelöscht; das Dossier bleibt ohne Offerte.</summary>
    LegacyDeleted,

    /// <summary>Die Offerte fehlt im Altsystem oder gehört einer anderen Firma; das Dossier bleibt ohne Offerte.</summary>
    LegacyMissing,
}

/// <summary>
/// Reine Umsetzungen der Altwerte des Dossiers (Entwurf Dossier 7). Daten: 01.01.1900 und früher
/// ist leer, nur das Datum zählt (<see cref="OrderLegacyValues.Date"/>).
/// </summary>
public static class DossierLegacyMapping
{
    /// <summary><c>intContextType</c> einer Verknüpfung mit einem Auftrag.</summary>
    public const int OrderContextType = 15;

    /// <summary><c>intContextType</c> einer Zeile «Offerte im Dossier».</summary>
    public const int QuotationContextType = 10;

    /// <summary>Status, den jedes aktivierte Dossier trägt: 10 «Dossier eröffnet» (Entwurf 3.5).</summary>
    public const int OpenedStatus = 10;

    /// <summary>Abschlussart, die die Maske beim Abschluss immer setzt (<c>PM:1841-1856</c>).</summary>
    public const int MaskClosingType = 3;

    /// <summary>
    /// Prüfangaben einer übernommenen Zeile: Der Änderer trägt immer «altsystem:» davor (wie bei der
    /// Offerte, <c>OfferImportStamps.ModifiedBy</c>). So erkennt ein späterer Lauf die Zeile als
    /// unberührt, auch wenn sie im Altsystem inzwischen wieder geändert wurde oder der Benutzer im
    /// neuen System denselben Namen trägt; eine Änderung im neuen System schreibt den Namen ohne Vorsatz.
    /// </summary>
    public static LegacyStamp ImportStamp(LegacyStamp stamp)
    {
        ArgumentNullException.ThrowIfNull(stamp);
        return stamp.UpdatedBy.StartsWith(LegacyJson.LegacyUserPrefix, StringComparison.Ordinal)
            ? stamp
            : stamp with { UpdatedBy = LegacyJson.LegacyUserPrefix + stamp.UpdatedBy };
    }

    /// <summary>Dossiernummer: leer, 0 und negativ ergeben <c>null</c> (Entwurf 3.2).</summary>
    public static long? Number(long? value) => value is > 0 ? value : null;

    /// <summary>Datum; leer und 01.01.1900 (und früher) ergeben <c>null</c>.</summary>
    public static DateOnly? Date(DateTime? value) => OrderLegacyValues.Date(value);

    /// <summary>
    /// «Erstellungsdatum»: <c>dtmDateFrom</c>; fehlt es, das Erfassungsdatum der Zeile
    /// (<c>dtmCreatedDate</c>), sonst <paramref name="fallback"/> (Tag der Übernahme bzw. der bisherige Wert).
    /// </summary>
    /// <returns>Das Datum und ob es ersetzt wurde.</returns>
    public static (DateOnly Date, bool IsReplaced) CreatedOn(DateTime? dateFrom, DateTime? createdAt, DateOnly fallback)
    {
        if (Date(dateFrom) is { } date)
        {
            return (date, false);
        }

        return (Date(createdAt) ?? fallback, true);
    }

    /// <summary>Art einer Zeile aus <c>tblProjectDetail</c>.</summary>
    public static DossierDetailKind KindOf(int contextType) => contextType switch
    {
        OrderContextType => DossierDetailKind.Order,
        QuotationContextType => DossierDetailKind.Quotation,
        _ => DossierDetailKind.Other,
    };

    /// <summary>
    /// Ein Abschlussdatum mit einer anderen Abschlussart als 3 (Verdacht F-03, Frage C-046). Solche
    /// Dossiers werden mit ihrem Abschlussdatum übernommen und gelten als abgeschlossen (C-046
    /// vorläufig); der Bericht nennt sie.
    /// </summary>
    public static bool IsClosingTypeUnexpected(DateOnly? closingDate, int? closingType) =>
        closingDate is not null && closingType != MaskClosingType;

    /// <summary>
    /// Wer einen Schritt zuletzt gekennzeichnet hat (Entwurf 7): nur bei «erledigt» oder «nicht
    /// benötigt»; Änderungszeit und Änderer, fehlen sie, Erfassungszeit und Erfasser. Ein Benutzer als
    /// alte Nummer («altsystem:17») wird zum Anmeldenamen des übernommenen Benutzers, wie ihn auch das
    /// Abhaken im neuen System festhält; ist er nicht übernommen, bleibt «altsystem:17». Ohne Namen und
    /// ohne Nummer bleibt er leer.
    /// </summary>
    /// <param name="userNames">Anmeldenamen der übernommenen Benutzer nach alter Benutzernummer.</param>
    public static (DateTimeOffset? At, string? By) StepMark(
        bool isDone,
        bool isNotNeeded,
        LegacyStamp stamp,
        IReadOnlyDictionary<int, string>? userNames = null)
    {
        ArgumentNullException.ThrowIfNull(stamp);
        if (!isDone && !isNotNeeded)
        {
            return (null, null);
        }

        if (stamp.UpdatedAt is { } updated)
        {
            return (OrderImportRun.ToOffset(updated), Actor(stamp.UpdatedBy, userNames));
        }

        return stamp.CreatedAt is { } created
            ? (OrderImportRun.ToOffset(created), Actor(stamp.CreatedBy, userNames))
            : (null, null);
    }

    /// <summary>
    /// Ebene eines Schritts (Entwurf 7): mit <c>intProjectDID</c> die Verknüpfung (der Schritt liegt im
    /// Dossier der Verknüpfung, auch wenn <c>intProjectID</c> etwas anderes sagt), sonst das Dossier
    /// nach <c>intProjectID</c>.
    /// </summary>
    public static DossierStepLevel ResolveStepLevel(
        int projectId,
        int projectDetailId,
        IReadOnlyDictionary<int, DossierTarget> dossiersByLegacyId,
        IReadOnlyDictionary<Guid, DossierTarget> dossiersById,
        IReadOnlyDictionary<int, DossierLinkTarget> linksByLegacyId)
    {
        ArgumentNullException.ThrowIfNull(dossiersByLegacyId);
        ArgumentNullException.ThrowIfNull(dossiersById);
        ArgumentNullException.ThrowIfNull(linksByLegacyId);

        if (projectDetailId > 0)
        {
            if (!linksByLegacyId.TryGetValue(projectDetailId, out var link))
            {
                return new DossierStepLevel(DossierStepLevelKind.LinkMissing, null, null, null, false);
            }

            if (link.IsDeleted)
            {
                return new DossierStepLevel(DossierStepLevelKind.LinkDeleted, link.DossierId, link.Id, link.ChecklistId, false);
            }

            if (!dossiersById.TryGetValue(link.DossierId, out var owner))
            {
                return new DossierStepLevel(DossierStepLevelKind.DossierMissing, link.DossierId, link.Id, link.ChecklistId, false);
            }

            if (owner.IsDeleted)
            {
                return new DossierStepLevel(DossierStepLevelKind.DossierDeleted, owner.Id, link.Id, link.ChecklistId, false);
            }

            var mismatch = projectId > 0 && owner.LegacyId != projectId;
            return new DossierStepLevel(DossierStepLevelKind.Order, owner.Id, link.Id, link.ChecklistId, mismatch);
        }

        if (projectId <= 0 || !dossiersByLegacyId.TryGetValue(projectId, out var dossier))
        {
            return new DossierStepLevel(DossierStepLevelKind.DossierMissing, null, null, null, false);
        }

        return dossier.IsDeleted
            ? new DossierStepLevel(DossierStepLevelKind.DossierDeleted, dossier.Id, null, dossier.ChecklistId, false)
            : new DossierStepLevel(DossierStepLevelKind.Dossier, dossier.Id, null, dossier.ChecklistId, false);
    }

    /// <summary>
    /// Entscheid für eine übernommene Verknüpfung ohne Auftrag (Entwurf 7, F-04): Gibt es den Auftrag
    /// im neuen System, wird er eingetragen, ausser er ist gelöscht oder eine andere Verknüpfung führt
    /// ihn schon. Fehlt er, wird die Verknüpfung nur gelöscht, wenn der Export des Auftrags sicher
    /// sagt, dass er im Altsystem gelöscht ist oder fehlt; sonst bleibt sie offen.
    /// </summary>
    /// <param name="order">Der Auftrag im neuen System, falls übernommen.</param>
    /// <param name="legacyOrder">Zustand des Auftrags in <c>tblOrder.json</c>.</param>
    /// <param name="isLinkedElsewhere">Eine andere, nicht gelöschte Verknüpfung führt den Auftrag bereits.</param>
    public static DossierOrderLinkAction DecideOrderLink(DossierOrderTarget? order, LegacyRecordState legacyOrder, bool isLinkedElsewhere)
    {
        if (order is not null)
        {
            if (order.IsDeleted)
            {
                return DossierOrderLinkAction.DeleteOrderDeleted;
            }

            return isLinkedElsewhere ? DossierOrderLinkAction.DeleteDuplicate : DossierOrderLinkAction.Link;
        }

        return legacyOrder is LegacyRecordState.Deleted or LegacyRecordState.Absent
            ? DossierOrderLinkAction.DeleteOrderMissing
            : DossierOrderLinkAction.KeepOpen;
    }

    /// <summary>
    /// Welche von mehreren Verknüpfungen desselben Auftrags ihn erhält: die im Dossier des Auftrags
    /// (Wahrheit beim Auftrag, Vertrag 1.4), sonst die mit dem kleinsten alten Schlüssel.
    /// </summary>
    public static DossierLinkCandidate ChooseLink(IReadOnlyCollection<DossierLinkCandidate> candidates, Guid? orderDossierId)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count == 0)
        {
            throw new ArgumentException("Es braucht mindestens eine Verknüpfung.", nameof(candidates));
        }

        return candidates
            .OrderBy(candidate => orderDossierId is { } dossierId && candidate.DossierId == dossierId ? 0 : 1)
            .ThenBy(candidate => candidate.LegacyId)
            .ThenBy(candidate => candidate.LinkId)
            .First();
    }

    /// <summary>Entscheid für ein Dossier mit alter Offertnummer, aber ohne eingetragene Offerte.</summary>
    /// <param name="isOfferImported">Die Offerte ist im neuen System übernommen.</param>
    /// <param name="legacyQuotation">Zustand der Offerte in <c>tblQuotation.json</c>.</param>
    public static DossierQuotationLinkAction DecideQuotationLink(bool isOfferImported, LegacyRecordState legacyQuotation)
    {
        if (isOfferImported)
        {
            return DossierQuotationLinkAction.Link;
        }

        return legacyQuotation switch
        {
            LegacyRecordState.Deleted => DossierQuotationLinkAction.LegacyDeleted,
            LegacyRecordState.Absent or LegacyRecordState.OtherCompany => DossierQuotationLinkAction.LegacyMissing,
            _ => DossierQuotationLinkAction.KeepOpen,
        };
    }

    /// <summary>Zustand eines alten Schlüssels in einem Export; ohne Export <see cref="LegacyRecordState.Unknown"/>.</summary>
    /// <param name="rows">Die Zeilen des Exports nach Schlüssel; <c>null</c>, wenn der Export fehlt.</param>
    /// <param name="legacyId">Der gesuchte Schlüssel.</param>
    /// <param name="legacyCompanyId">Firma des Mandanten im Altsystem.</param>
    public static LegacyRecordState StateOf(IReadOnlyDictionary<int, LegacyKeyRow>? rows, int legacyId, int legacyCompanyId)
    {
        if (rows is null)
        {
            return LegacyRecordState.Unknown;
        }

        if (!rows.TryGetValue(legacyId, out var row))
        {
            return LegacyRecordState.Absent;
        }

        if (row.CompanyId > 0 && row.CompanyId != legacyCompanyId)
        {
            return LegacyRecordState.OtherCompany;
        }

        return row.IsDeleted ? LegacyRecordState.Deleted : LegacyRecordState.Active;
    }

    /// <summary>
    /// Benutzer der Prüfangaben als Name des Schritts: «altsystem:17» über die alte Nummer zum
    /// Anmeldenamen (unbekannt: bleibt so), «altsystem:name» zum Namen; nur die Vorsilbe ergibt <c>null</c>.
    /// </summary>
    private static string? Actor(string? value, IReadOnlyDictionary<int, string>? userNames)
    {
        var actor = value?.Trim() ?? string.Empty;
        if (!actor.StartsWith(LegacyJson.LegacyUserPrefix, StringComparison.Ordinal))
        {
            return actor.Length == 0 ? null : actor;
        }

        var rest = actor[LegacyJson.LegacyUserPrefix.Length..].Trim();
        if (rest.Length == 0)
        {
            return null;
        }

        if (!int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out var legacyUserId))
        {
            return rest;
        }

        return userNames is not null && userNames.TryGetValue(legacyUserId, out var name) && !string.IsNullOrWhiteSpace(name)
            ? name.Trim()
            : actor;
    }
}

/// <summary>Wie eine Dossiernummer bei der Übernahme gilt (Entwurf 7).</summary>
public enum DossierNumberUse
{
    /// <summary>Die Nummer gehört diesem Dossier regulär.</summary>
    Regular,

    /// <summary>Ein Dossier mit kleinerem Schlüssel (im Export oder schon übernommen) trägt dieselbe Nummer.</summary>
    Duplicate,

    /// <summary>Ein im neuen System angelegtes Dossier trägt dieselbe Nummer.</summary>
    TakenInNewSystem,
}

/// <summary>Eine Dossiernummer, die im Export mehrfach vorkommt: die alten Schlüssel aufsteigend.</summary>
/// <param name="LegacyIds">Das erste Dossier behält die Nummer regulär, die übrigen gelten als mehrdeutig.</param>
public sealed record DossierNumberDuplicate(IReadOnlyList<int> LegacyIds);

/// <summary>
/// Vergabe der Dossiernummern bei der Übernahme (Entwurf 7): Eine mehrfach vorkommende Nummer behält
/// das Dossier mit dem kleinsten Schlüssel regulär, die übrigen erhalten <c>IsNumberAmbiguous</c>.
/// Regulär belegte Nummern im neuen System (nicht gelöscht, nicht mehrdeutig) gehen vor; so bleibt
/// der eindeutige Index auf <c>(tenant_id, number)</c> unverletzt.
/// </summary>
public sealed class DossierNumberBook
{
    private readonly Dictionary<long, int?> _holders = new();
    private readonly Dictionary<long, SortedSet<int>> _export = new();

    /// <param name="regularHolders">Regulär belegte Nummern im neuen System mit dem alten Schlüssel ihres Dossiers (<c>null</c> = im neuen System angelegt).</param>
    public DossierNumberBook(IEnumerable<(long Number, int? LegacyId)> regularHolders)
    {
        ArgumentNullException.ThrowIfNull(regularHolders);
        foreach (var (number, legacyId) in regularHolders)
        {
            _holders.TryAdd(number, legacyId);
        }
    }

    /// <summary>Erster Durchgang: merkt eine Nummer eines nicht gelöschten Dossiers des Exports vor.</summary>
    public void NoteExport(int legacyId, long number)
    {
        if (!_export.TryGetValue(number, out var ids))
        {
            ids = [];
            _export[number] = ids;
        }

        ids.Add(legacyId);
    }

    /// <summary>Wie die Nummer für das Dossier mit dem alten Schlüssel <paramref name="legacyId"/> gilt.</summary>
    public DossierNumberUse UseOf(int legacyId, long number)
    {
        if (_holders.TryGetValue(number, out var holder))
        {
            if (holder is null)
            {
                return DossierNumberUse.TakenInNewSystem;
            }

            return holder == legacyId ? DossierNumberUse.Regular : DossierNumberUse.Duplicate;
        }

        return _export.TryGetValue(number, out var ids) && ids.Min != legacyId
            ? DossierNumberUse.Duplicate
            : DossierNumberUse.Regular;
    }

    /// <summary>Vermerkt eine regulär vergebene Nummer (nach dem Anlegen).</summary>
    public void UseRegular(int legacyId, long number) => _holders.TryAdd(number, legacyId);

    /// <summary>Die im Export mehrfach vorkommenden Nummern, nach dem ersten Schlüssel sortiert.</summary>
    public IReadOnlyList<DossierNumberDuplicate> Duplicates() =>
        _export.Values
            .Where(ids => ids.Count > 1)
            .Select(ids => new DossierNumberDuplicate([.. ids]))
            .OrderBy(duplicate => duplicate.LegacyIds[0])
            .ToList();
}
