using System.Globalization;
using FluentResults;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Papers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.PaperLists;

/// <summary>
/// Gemeinsame Prüfungen, Meldungen und Regelnamen (<c>order.paperlists.*</c>) der Masken rund um den
/// Materialschein (Entwurf Materialschein 4.3 bis 4.5).
/// </summary>
internal static class PaperListSupport
{
    public const string Prefix = "order.paperlists.";

    /// <summary>V-04: Keine der gewählten Etappen lässt sich drucken (alle gelöscht, unbekannt oder aus einem fremden Bereich).</summary>
    public const string NothingToPrintRule = Prefix + "nothing_to_print";

    /// <summary>Die Papiere eines Sammeldrucks entstehen nicht in der Zeit, die die Oberfläche wartet.</summary>
    public const string PrintTooSlowRule = Prefix + "print_too_slow";

    public const string DateRequired = "Bitte das Datum (Von) eingeben.";
    public const string DateToBeforeFrom = "Das Datum «bis» darf nicht vor dem Datum (Von) liegen.";
    public const string RangeTooLong = "Der Zeitraum umfasst höchstens 31 Tage.";
    public const string DepartmentRequired = "Bitte einen Dispositionsbereich wählen.";
    public const string ModeInvalid = "Diese Ansicht gibt es nicht.";
    public const string PageInvalid = "Die Seite beginnt bei 1.";
    public const string PageSizeInvalid = "Eine Seite hat 1 bis 100 Zeilen.";
    public const string TooManySaveRows = "Höchstens 500 Zeilen je Speichern; bitte in mehreren Schritten speichern.";
    public const string TaskRequired = "Die Zeile nennt keine Bestellung.";
    public const string TaskTwice = "Eine Bestellung kommt mehrfach vor.";
    public const string NothingSelected = "Bitte mindestens eine Bestellung anhaken.";
    public const string TooManyPrintTasks = "Höchstens 100 Bestellungen je Druck; bitte in mehreren Schritten drucken.";
    public const string CopiesInvalid = "Die Anzahl Kopien liegt zwischen 1 und 50.";

    /// <summary>L-13: Wortlaut des Entwurfs.</summary>
    public const string Truncated = "Mehr als 500 Treffer; bitte einen Bereich wählen";

    /// <summary>L-13: P-2 ist nicht angeschlossen; der Filter «Dossier aktiv» entfällt.</summary>
    public const string DossierFilterDropped =
        "Das Dossier ist nicht angeschlossen; der Filter «Dossier aktiv» entfällt und die Dossier-Nr. fehlt.";

    /// <summary>«Materialschein drucken» ohne P-2: nur die Nummer fehlt.</summary>
    public const string DossierNumbersMissing = "Das Dossier ist nicht angeschlossen; die Dossier-Nr. fehlt.";

    /// <summary>Leerer Schein ohne Artikelstamm (Port <see cref="IEmptySlipItemCatalog"/>).</summary>
    public const string ItemCatalogUnavailable = "Der Artikelstamm ist nicht angeschlossen; der Schein entsteht ohne Materialliste.";

    /// <summary>R-01: prüft ein Recht der Maske; ohne Recht HTTP 403.</summary>
    public static Result EnsurePermission(ICurrentUser currentUser, string permission)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));
    }

    /// <summary>R-04: Administrator der Systemverwaltung.</summary>
    public static bool IsAdministrator(ICurrentUser currentUser) =>
        currentUser.HasPermission(OrderAdministratorPermission.Key);

    /// <summary>R-02: die Ansicht Standort (Änderungsrecht der Maske und der Tafel).</summary>
    public static bool CanSetLocation(ICurrentUser currentUser) =>
        currentUser.HasPermission(PaperListPermissions.MaterialSlipsEdit)
        && currentUser.HasPermission(PaperListPermissions.SetLocation);

    /// <summary>R-02: verlangt die beiden Rechte der Ansicht Standort; nennt das erste fehlende.</summary>
    public static Result EnsureLocationView(ICurrentUser currentUser)
    {
        var edit = EnsurePermission(currentUser, PaperListPermissions.MaterialSlipsEdit);
        return edit.IsFailed ? edit : EnsurePermission(currentUser, PaperListPermissions.SetLocation);
    }

    /// <summary>Eine gesetzte Id; die leere Id gilt als «keine».</summary>
    public static Guid? Id(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    /// <summary>Kennung einer Etappe in Hinweisen: «305-00012-M1» (Nummer des Materialscheins).</summary>
    public static string Label(int orderNumber, int taskNumber) =>
        MaterialSlipRules.SlipNumber(OrderNumbering.Format(orderNumber), taskNumber);

    /// <summary>
    /// Kennung einer Etappe in den Hinweisen eines Sammeldrucks, so wie die Liste der Maske sie zeigt
    /// (Entwurf Materialschein, Begriffe): beim Auftragsschein «305-00012-A1»
    /// (<c>usp_ORDE_GetOrderPaperList.sql:66</c>), bei den Materialscheinen «305-00012-M1»
    /// (<c>usp_WARE_GetOrderTaskDeliveryNoteList.sql:46</c>).
    /// </summary>
    /// <param name="kind">Das Papier des Sammeldrucks.</param>
    /// <param name="orderNumber">Die Auftragsnummer als Zahl.</param>
    /// <param name="taskNumber">Die Nummer der Etappe.</param>
    public static string Label(OrderPaperKind kind, int orderNumber, int taskNumber) =>
        kind == OrderPaperKind.OrderSlip
            ? string.Create(CultureInfo.InvariantCulture, $"{OrderNumbering.Format(orderNumber)}-A{taskNumber}")
            : Label(orderNumber, taskNumber);

    /// <summary>Der Bereich des angemeldeten Benutzers; <c>null</c> ohne Benutzer, ohne Bereich oder ohne Systemverwaltung.</summary>
    public static async Task<Guid?> OwnDepartmentAsync(IPaperListUsers users, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
        {
            return null;
        }

        return Id(await users.GetDepartmentIdAsync(userId.Value, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// L-12: der Bereich, auf den der Server die Maske «Auftragsscheine drucken» festlegt. <c>null</c>
    /// für Administratoren und wenn der eigene Bereich nicht bekannt ist (dann entscheidet das Recht).
    /// </summary>
    public static async Task<Guid?> FixedDepartmentAsync(IPaperListUsers users, ICurrentUser currentUser, CancellationToken cancellationToken) =>
        IsAdministrator(currentUser) ? null : await OwnDepartmentAsync(users, currentUser, cancellationToken).ConfigureAwait(false);

    /// <summary>Hinweis auf übergangene Etappen (V-04, L-04): gelöscht oder unbekannt.</summary>
    public static string MissingTasks(int count) => count == 1
        ? "Eine Bestellung gibt es nicht mehr (gelöscht oder unbekannt); sie wurde übergangen."
        : string.Create(CultureInfo.InvariantCulture, $"{count} Bestellungen gibt es nicht mehr (gelöscht oder unbekannt); sie wurden übergangen.");
}

/// <summary>
/// Sammelt die Hinweise eines Sammelbefehls und fasst gleiche Texte zusammen: Ein Hinweis, der für
/// alle Papiere gilt, steht einmal ohne Kennung; sonst steht die Kennung der Etappen davor
/// («305-00012-M1: …», höchstens <see cref="MaxLabels"/>, dann «und n weitere»). Die Liste endet nach
/// <see cref="MaxEntries"/> Einträgen, damit die Kopfzeile <c>X-Helios-Warnings</c> klein bleibt.
/// </summary>
internal sealed class PaperWarningList
{
    public const int MaxEntries = 30;
    public const int MaxLabels = 3;

    private readonly List<string> _general = [];
    private readonly List<(string Text, List<string> Labels)> _groups = [];
    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);

    /// <summary>Ein Hinweis ohne Etappe.</summary>
    public void AddGeneral(string text)
    {
        if (!string.IsNullOrWhiteSpace(text) && !_general.Contains(text, StringComparer.Ordinal))
        {
            _general.Add(text);
        }
    }

    /// <summary>Ein Hinweis zu einer Etappe.</summary>
    public void Add(string label, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (!_index.TryGetValue(text, out var position))
        {
            position = _groups.Count;
            _index[text] = position;
            _groups.Add((text, []));
        }

        var labels = _groups[position].Labels;
        if (!labels.Contains(label, StringComparer.Ordinal))
        {
            labels.Add(label);
        }
    }

    /// <summary>Die Hinweise in der Reihenfolge ihres ersten Auftretens.</summary>
    /// <param name="paperCount">Anzahl Papiere des Befehls; bei einem Papier entfällt die Kennung.</param>
    public IReadOnlyList<string> ToList(int paperCount)
    {
        var all = new List<string>(_general);
        foreach (var (text, labels) in _groups)
        {
            all.Add(paperCount <= 1 || labels.Count >= paperCount ? text : $"{Join(labels)}: {text}");
        }

        if (all.Count <= MaxEntries)
        {
            return all;
        }

        var kept = all.Take(MaxEntries - 1).ToList();
        kept.Add(string.Create(CultureInfo.InvariantCulture, $"Dazu {all.Count - kept.Count} weitere Hinweise."));
        return kept;
    }

    private static string Join(List<string> labels) => labels.Count <= MaxLabels
        ? string.Join(", ", labels)
        : string.Create(CultureInfo.InvariantCulture, $"{string.Join(", ", labels.Take(MaxLabels))} und {labels.Count - MaxLabels} weitere");
}
