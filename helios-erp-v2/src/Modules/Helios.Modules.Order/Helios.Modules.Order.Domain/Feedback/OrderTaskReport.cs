using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Order.Domain.Feedback;

/// <summary>
/// Eine Ist-Zeile, wie sie die Maske oder eine Schnittstelle liefert (Entwurf Rückmeldung 8.2).
/// </summary>
public sealed record TaskReportResourceData
{
    /// <summary>Id der gespeicherten Zeile; leer = neu.</summary>
    public OrderTaskReportResourceId? Id { get; init; }

    /// <summary>Die Zuteilung, aus der die Zeile vorgeschlagen wurde.</summary>
    public OrderTaskAssignmentId? AssignmentId { get; init; }

    /// <summary>Art der Ressource: <see cref="OrderResourceKinds"/>.</summary>
    public int ResourceKind { get; init; }

    /// <summary>Die Ressource → Modul Mitarbeiter.</summary>
    public Guid ResourceId { get; init; }

    public Guid? FunctionId { get; init; }

    /// <summary>Datum von. Pflicht.</summary>
    public DateOnly DateFrom { get; init; }

    /// <summary>Datum bis; leer oder vor «Datum von» gilt «Datum von» (RF-31).</summary>
    public DateOnly? DateTo { get; init; }

    public TimeOnly? TimeFrom { get; init; }
    public TimeOnly? TimeTo { get; init; }

    /// <summary>Stunden, 0 bis 99999999.99.</summary>
    public decimal HoursWorked { get; init; }

    /// <summary>Kilometer, 0 bis 99999999.99; nur bei Fahrzeugen und Agenturfahrzeugen.</summary>
    public decimal Kilometres { get; init; }

    /// <summary>
    /// Pause in Stunden, 0 bis 99999999.99; <c>null</c> lässt die gespeicherte Pause stehen (eine neue
    /// Zeile hat dann 0). Die Maske sendet immer <c>null</c>; die Pause schreibt nur die Schnittstelle
    /// zum Tablet (Entwurf Rückmeldung 3.4, RF-34; Entwurf XOR 6.2).
    /// </summary>
    public decimal? BreakHours { get; init; }
}

/// <summary>
/// Rückmeldung einer Etappe (Tabelle <c>orders.order_task_reports</c>; Altsystem
/// <c>tblPostOrderTask</c>; Entwurf Rückmeldung 3.3): je Etappe höchstens eine, mit den Ist-Zeilen
/// je Ressource (<see cref="OrderTaskReportResource"/>) und dem Stand gegenüber der Rechnung.
/// </summary>
/// <remarks>
/// Eigenes Aggregat mit eigener Versionsmarke. Die Ist-Zeilen gehören zum Aggregat, werden immer
/// mitgeladen und gemeinsam gespeichert (ein Befehl je Etappe). Damit jede Änderung an den Zeilen
/// die Versionsmarke der Rückmeldung wechselt, zählt <see cref="Revision"/> die Speicherungen
/// (Entwurf 3.2). Den Status von Etappe, Auftrag und Positionen hebt der Befehl (RF-37); die
/// Rückmeldung kennt nur ihren eigenen. Zuschläge und Spesen gibt es nicht (Reg. C-061), eine
/// Freigabe zur Fakturierung ebenfalls nicht (Reg. C-062).
/// </remarks>
public sealed class OrderTaskReport : AuditableEntity<OrderTaskReportId>
{
    public const int DescriptionMaxLength = OrderValues.LongTextMaxLength;

    private readonly List<OrderTaskReportResource> _resources = [];

    private OrderTaskReport(OrderTaskReportId id)
        : base(id)
    {
    }

    private OrderTaskReport()
    {
    }

    /// <summary>Die Etappe (<c>intOrderTaskID</c>); je Etappe höchstens eine nicht gelöschte Rückmeldung.</summary>
    public OrderTaskId TaskId { get; private set; }

    /// <summary>Der Auftrag (<c>intOrderID</c>).</summary>
    public OrderEntryId OrderId { get; private set; }

    /// <summary>
    /// Status (<c>intStatus</c>): 30 rückgemeldet; 35, 40 und 45 setzt die Rechnung. Der Wert 25 des
    /// Originals kommt nur im Vorschlag vor und wird nie gespeichert.
    /// </summary>
    public int Status { get; private set; } = OrderStatusRules.Reported;

    /// <summary>
    /// Von der Rechnung ohne Eingabe angelegt (Original: Text «automatisch rückgemeldet»). Wird
    /// <c>false</c>, sobald jemand Ist-Zeilen speichert.
    /// </summary>
    public bool IsAutomatic { get; private set; }

    /// <summary>Beschreibung (<c>strDescription</c>), reiner Text; Vorgabe ist die Bezeichnung der Etappe (RF-40).</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Abschrift von «Datum von» der Etappe; die Rechnung überschreibt es mit ihrem Leistungsdatum.</summary>
    public DateOnly DateFrom { get; private set; }

    public DateOnly? DateTo { get; private set; }

    /// <summary>Abschrift der Kunden-Zeit der Etappe.</summary>
    public TimeOnly? TimeFrom { get; private set; }

    public TimeOnly? TimeTo { get; private set; }

    /// <summary>Zähler der Speicherungen der Ist-Zeilen (Entwurf 3.2).</summary>
    public int Revision { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblPostOrderTask.intPostOrderTaskID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die Ist-Zeilen (immer mitgeladen, nur nicht gelöschte).</summary>
    public IReadOnlyCollection<OrderTaskReportResource> Resources => _resources.AsReadOnly();

    /// <summary>RF-45: verrechnet (Status ab 35) und damit als Ganzes nur noch lesbar.</summary>
    public bool IsLocked => TaskReportRules.IsReportLocked(Status);

    /// <summary>Mindestens eine nicht gelöschte Ist-Zeile.</summary>
    public bool HasReportedRows => _resources.Exists(row => !row.IsDeleted);

    /// <summary>
    /// Legt die Rückmeldung einer Etappe an: Status 30, Datum und Kunden-Zeit als Abschrift der
    /// Etappe (<c>usp_ORDE_InitPostOrder.sql:357-362</c>).
    /// </summary>
    /// <param name="id">Id der Rückmeldung.</param>
    /// <param name="task">Die Etappe.</param>
    /// <param name="description">Beschreibung; ohne Angabe (<c>null</c>) die Bezeichnung der Etappe.</param>
    /// <param name="isAutomatic">Von der Rechnung ohne Eingabe angelegt.</param>
    /// <param name="legacyId">Schlüssel im Altsystem, nur bei der Datenübernahme.</param>
    public static OrderTaskReport Create(OrderTaskReportId id, OrderTask task, string? description, bool isAutomatic, int? legacyId = null)
    {
        ArgumentNullException.ThrowIfNull(task);
        return CreateImported(
            id,
            task.Id,
            task.OrderId,
            OrderStatusRules.Reported,
            isAutomatic,
            description ?? task.Name,
            task.DateFrom,
            task.DateTo,
            task.CustomerTimeFrom,
            task.CustomerTimeTo,
            legacyId);
    }

    /// <summary>
    /// Datenübernahme ohne geladene Etappe: alle Felder aus dem Altsystem (Entwurf 7). Der Status muss
    /// 30, 35, 40 oder 45 sein (jeden anderen Wert setzt die Übernahme vorher auf 30).
    /// </summary>
    public static OrderTaskReport CreateImported(
        OrderTaskReportId id,
        OrderTaskId taskId,
        OrderEntryId orderId,
        int status,
        bool isAutomatic,
        string? description,
        DateOnly dateFrom,
        DateOnly? dateTo,
        TimeOnly? timeFrom,
        TimeOnly? timeTo,
        int? legacyId)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Rückmeldung darf nicht leer sein.", nameof(id));
        }

        if (taskId.IsEmpty)
        {
            throw new ArgumentException("Die Rückmeldung braucht eine Etappe.", nameof(taskId));
        }

        if (orderId.IsEmpty)
        {
            throw new ArgumentException("Die Rückmeldung braucht einen Auftrag.", nameof(orderId));
        }

        if (dateFrom == default)
        {
            throw new BusinessRuleViolationException(TaskReportRules.DateFromRequiredRule, "Das Datum der Rückmeldung fehlt.");
        }

        var report = new OrderTaskReport(id)
        {
            TaskId = taskId,
            OrderId = orderId,
            Status = CheckStatus(status),
            IsAutomatic = isAutomatic,
            DateFrom = dateFrom,
            DateTo = dateTo,
            TimeFrom = timeFrom,
            TimeTo = timeTo,
            LegacyId = legacyId,
        };
        report.Description = CleanDescription(description);
        return report;
    }

    /// <summary>Ändert die Beschreibung (reiner Text, höchstens 4000 Zeichen; RF-40). Gesperrt nach RF-45.</summary>
    public void SetDescription(string? description)
    {
        var clean = CleanDescription(description);
        if (clean == Description)
        {
            return;
        }

        EnsureNotLocked();
        Description = clean;
    }

    /// <summary>
    /// Gleicht die Ist-Zeilen mit <paramref name="rows"/> ab; entweder gilt alles oder nichts.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>RF-33: Eine Zeile zählt mit Stunden &gt; 0 <b>oder</b> Kilometern &gt; 0; andere Zeilen
    /// fallen stillschweigend weg (berichtigt F-Rm-04: Das Original verlangt Stunden und verliert
    /// Fahrzeuge mit Kilometern ohne Stunden). Bleibt keine Zeile, werden die vorhandenen entfernt.</item>
    /// <item>RF-31: Ressource und «Datum von» sind Pflicht, «Datum bis» nie vor «Datum von»,
    /// Stunden und Kilometer von 0 bis 99999999.99, Kilometer nur bei Fahrzeugen.</item>
    /// <item>RF-36: Dieselbe Ressource (Art und Id) am selben «Datum von» nur einmal (berichtigt
    /// F-Rm-07: Mitarbeiter und Fahrzeug mit gleichem Schlüssel verdrängen sich nicht).</item>
    /// <item>RF-39: Abgleich je Zeile nach Id statt «alles löschen und neu schreiben»; Rechnungsbezug,
    /// Kennzeichen des Lohns und Herkunft einer bestehenden Zeile bleiben, die Pause auch, solange
    /// die Zeile keine nennt (<see cref="TaskReportResourceData.BreakHours"/> = <c>null</c>; berichtigt
    /// F-Rm-05). Eine Zeile ohne Id, die eine wegfallende Zeile derselben Ressource am selben Tag
    /// trifft, ändert diese. Wechselt eine Zeile die Ressource, gilt sie als neue Zeile.</item>
    /// <item>RF-45: Eine verrechnete Rückmeldung ist gesperrt. Eine verrechnete oder an den Lohn
    /// übertragene Zeile muss unverändert mitkommen; sie zu ändern oder wegzulassen wird abgelehnt.</item>
    /// </list>
    /// Erhöht <see cref="Revision"/>; setzt <see cref="IsAutomatic"/> auf <c>false</c>, sobald
    /// mindestens eine Zeile bleibt.
    /// </remarks>
    /// <param name="rows">Alle Zeilen der Etappe, wie die Maske oder die Schnittstelle sie liefert.</param>
    /// <param name="origin">Herkunft neuer Zeilen: <see cref="FeedbackOrigins"/>.</param>
    /// <returns>Die neu angelegten Zeilen (für das Nachführen der Zuteilung, RF-38).</returns>
    public IReadOnlyList<OrderTaskReportResource> ApplyResources(IReadOnlyList<TaskReportResourceData> rows, int origin)
    {
        ArgumentNullException.ThrowIfNull(rows);
        EnsureNotLocked();
        if (!FeedbackOrigins.IsValid(origin))
        {
            throw new BusinessRuleViolationException(TaskReportRules.OriginInvalidRule, "Die Herkunft der Ist-Zeile ist ungültig.");
        }

        // 1. Prüfen und einteilen, ohne etwas zu ändern.
        var existing = _resources.Where(row => !row.IsDeleted).ToDictionary(row => row.Id);
        var mentioned = new HashSet<OrderTaskReportResourceId>();
        var kept = new HashSet<OrderTaskReportResourceId>();
        var changes = new List<(OrderTaskReportResource Row, TaskReportResourceData Clean)>();
        var additions = new List<TaskReportResourceData>();
        var keys = new HashSet<(int Kind, Guid ResourceId, DateOnly DateFrom)>();

        foreach (var raw in rows)
        {
            if (raw is null)
            {
                throw new ArgumentException("Die Liste der Ist-Zeilen enthält eine leere Zeile.", nameof(rows));
            }

            OrderTaskReportResource? current = null;
            if (raw.Id is { } rowId)
            {
                if (!existing.TryGetValue(rowId, out current))
                {
                    throw new BusinessRuleViolationException(
                        TaskReportRules.RowNotFoundRule,
                        "Eine Ist-Zeile gehört nicht zu dieser Rückmeldung oder wurde inzwischen gelöscht.");
                }

                if (!mentioned.Add(rowId))
                {
                    throw new BusinessRuleViolationException(TaskReportRules.RowTwiceRule, "Dieselbe Ist-Zeile wurde zweimal übergeben.");
                }
            }

            if (current is { IsLocked: true })
            {
                // RF-45: Die Zeile bleibt, wie sie ist; sie darf nur unverändert mitkommen.
                if (!current.Matches(TaskReportRules.Normalize(raw, isImport: true)))
                {
                    throw LockedRow();
                }

                kept.Add(current.Id);
                AddKey(keys, current.ResourceKind, current.ResourceId, current.DateFrom);
                continue;
            }

            // RF-31 (Grenzen) vor RF-33: Eine negative Eingabe wird abgelehnt, nicht stillschweigend verworfen.
            var hours = TaskReportRules.Amount(raw.HoursWorked, TaskReportRules.HoursInvalidRule, "Die Stunden");
            var kilometres = TaskReportRules.Amount(raw.Kilometres, TaskReportRules.KilometresInvalidRule, "Die Kilometer");
            if (!TaskReportRules.CountsAsReported(hours, kilometres))
            {
                continue;
            }

            // Die Pause (nur die Schnittstelle nennt sie) wird hier geprüft, damit nichts halb geändert wird.
            var clean = TaskReportRules.Normalize(raw) with
            {
                BreakHours = raw.BreakHours is { } breakHours
                    ? TaskReportRules.Amount(breakHours, TaskReportRules.BreakInvalidRule, "Die Pause")
                    : null,
            };
            AddKey(keys, clean.ResourceKind, clean.ResourceId, clean.DateFrom);

            if (current is not null && current.ResourceKind == clean.ResourceKind && current.ResourceId == clean.ResourceId)
            {
                kept.Add(current.Id);
                changes.Add((current, clean));
            }
            else
            {
                additions.Add(clean);
            }
        }

        var removals = existing.Values.Where(row => !kept.Contains(row.Id)).ToList();
        if (removals.Exists(row => row.IsLocked))
        {
            throw LockedRow();
        }

        // 2. Ändern, entfernen, anlegen.
        foreach (var (row, clean) in changes)
        {
            row.Change(clean);
        }

        var created = new List<OrderTaskReportResource>();
        foreach (var clean in additions)
        {
            var adopted = removals.Find(row =>
                row.ResourceKind == clean.ResourceKind && row.ResourceId == clean.ResourceId && row.DateFrom == clean.DateFrom);
            if (adopted is not null)
            {
                removals.Remove(adopted);
                adopted.Change(clean);
                continue;
            }

            var added = OrderTaskReportResource.Create(OrderTaskReportResourceId.New(), Id, TaskId, clean with { Id = null }, origin);
            _resources.Add(added);
            created.Add(added);
        }

        foreach (var row in removals)
        {
            _resources.Remove(row);
        }

        Revision++;
        if (HasReportedRows)
        {
            IsAutomatic = false;
        }

        return created;
    }

    /// <summary>
    /// Hängt eine Zeile der Datenübernahme oder einer Schnittstelle an
    /// (<see cref="OrderTaskReportResource.CreateImported"/>): samt Pause, Rechnungsbezug und
    /// Kennzeichen des Lohns, ohne die Regeln der Maske. Geprüft werden nur die Zugehörigkeit und
    /// RF-36 (dieselbe Ressource am selben «Datum von» nur einmal). Zählt nicht als Speicherung der
    /// Maske: <see cref="Revision"/> und <see cref="IsAutomatic"/> bleiben.
    /// </summary>
    public void AttachImported(OrderTaskReportResource row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.ReportId != Id || row.TaskId != TaskId)
        {
            throw new ArgumentException("Die Ist-Zeile gehört zu einer anderen Rückmeldung.", nameof(row));
        }

        if (_resources.Exists(other => other.Id == row.Id))
        {
            return;
        }

        if (_resources.Exists(other =>
                !other.IsDeleted
                && other.ResourceKind == row.ResourceKind
                && other.ResourceId == row.ResourceId
                && other.DateFrom == row.DateFrom))
        {
            throw new BusinessRuleViolationException(
                TaskReportRules.DuplicateResourceRule,
                $"Dieselbe Ressource ist am {row.DateFrom:dd.MM.yyyy} mehr als einmal rückgemeldet.");
        }

        _resources.Add(row);
    }

    /// <summary>
    /// Hebt den Status: Er steigt, sinkt aber nie (<c>neu = max(alt, ziel)</c>). Zulässig sind 30, 35,
    /// 40 und 45.
    /// </summary>
    public void RaiseStatus(int status) => Status = OrderStatusRules.Raise(Status, CheckStatus(status));

    /// <summary>
    /// Die Rechnung wurde gelöscht: zurück auf 30 (<c>usp_INVO_DeleteInvoice.sql:122-126</c>). Ohne
    /// Wirkung, wenn die Rückmeldung nicht verrechnet ist. Den Rechnungsbezug der Ist-Zeilen löst der
    /// Aufrufer je Zeile (<see cref="OrderTaskReportResource.SetInvoice"/>).
    /// </summary>
    public void ResetToReported()
    {
        if (OrderStatusRules.CanResetToReported(Status))
        {
            Status = OrderStatusRules.Reported;
        }
    }

    /// <summary>
    /// Die Rechnung überschreibt «Datum von» mit ihrem Leistungsdatum
    /// (<c>usp_INVO_SaveInvoice.sql:933-940</c>).
    /// </summary>
    public void SetServiceDate(DateOnly date)
    {
        if (date == default)
        {
            throw new BusinessRuleViolationException(TaskReportRules.DateFromRequiredRule, "Das Leistungsdatum fehlt.");
        }

        DateFrom = date;
    }

    private static string CleanDescription(string? description) =>
        OrderValues.PlainText(description, DescriptionMaxLength, TaskReportRules.DescriptionTooLongRule, "Die Beschreibung");

    private static int CheckStatus(int status) =>
        status is OrderStatusRules.Reported or OrderStatusRules.InvoiceCaptured or OrderStatusRules.InvoiceClosed or OrderStatusRules.InvoiceTransferred
            ? status
            : throw new BusinessRuleViolationException(
                TaskReportRules.StatusInvalidRule,
                "Der Status einer Rückmeldung muss 30, 35, 40 oder 45 sein.");

    private static void AddKey(HashSet<(int Kind, Guid ResourceId, DateOnly DateFrom)> keys, int kind, Guid resourceId, DateOnly dateFrom)
    {
        if (!keys.Add((kind, resourceId, dateFrom)))
        {
            throw new BusinessRuleViolationException(
                TaskReportRules.DuplicateResourceRule,
                $"Dieselbe Ressource ist am {dateFrom:dd.MM.yyyy} mehr als einmal rückgemeldet.");
        }
    }

    private static BusinessRuleViolationException LockedRow() => new(
        TaskReportRules.RowLockedRule,
        "Eine verrechnete oder an den Lohn übertragene Ist-Zeile kann weder geändert noch gelöscht werden.");

    private void EnsureNotLocked()
    {
        if (IsLocked)
        {
            throw new BusinessRuleViolationException(
                TaskReportRules.ReportLockedRule,
                "Die Rückmeldung ist verrechnet und kann nicht mehr geändert werden.");
        }
    }
}
