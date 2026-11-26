using System.Globalization;
using FluentResults;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Tasks;

/// <summary>
/// Regelnamen und Meldungen des Pakets «Etappe» (Entwurf Auftrag 8.3, Paket 4), die Validatoren,
/// Handler und Tests teilen. Regeln der Domäne (<c>order.task.not_editable</c> usw.) stehen bei den
/// Entitäten.
/// </summary>
public static class OrderTaskRules
{
    /// <summary>Etappendatum nach dem Abschlussdatum des Dossiers (Vertrag 2.9).</summary>
    public const string DateAfterClosing = "order.task.date_after_closing";

    /// <summary>R-35: «In Disposition anzeigen» ohne Bedarf.</summary>
    public const string SchedulingRequirementMissing = "order.task.scheduling_requirement_missing";

    /// <summary>R-35: «In Disposition anzeigen» ohne Dispositionsbereich.</summary>
    public const string SchedulingDepartmentMissing = "order.task.scheduling_department_missing";

    /// <summary>Der gewählte Bereich ist kein Dispositionsbereich (<c>X:1274</c>).</summary>
    public const string SchedulingDepartmentInvalid = "order.task.scheduling_department_invalid";

    /// <summary>R-36: Etappe mit Status unter 15 oder über 24.</summary>
    public const string TaskNotEditable = "order.task.not_editable";

    /// <summary>R-37: Etappe ab Status 25.</summary>
    public const string TaskNotDeletable = "order.task.not_deletable";

    /// <summary>Ohne Artikelkatalog braucht jede neue Position die Angaben des Artikels (Entwurf 6.1).</summary>
    public const string ItemSnapshotRequired = "order.position.item_snapshot_required";

    /// <summary>Der Artikel ist nicht aktiv.</summary>
    public const string ItemInactive = "order.position.item_inactive";

    /// <summary>R-08: Gebühren haben keinen Rabatt der Zeile (<c>X:2074-2083</c>).</summary>
    public const string FeeWithoutDiscount = "order.position.fee_without_discount";

    /// <summary>Höchstens so viele Artikel lassen sich in einem Zug einfügen (Vertrag K-6).</summary>
    public const int MaxItemsPerCall = 200;

    /// <summary>Arten der sechs Positionslisten (Liste 1078): 1 Verkauf, 2 Dienstleistung, 3 Miete, 4 Gebühren, 6/7 Pauschalen.</summary>
    public static IReadOnlyList<int> ListGroupTypeNumbers { get; } = [1, 2, 3, 4, 6, 7];

    public const string DateRequiredMessage = "Das Datum der Etappe fehlt.";
    public const string DateToBeforeFromMessage = "«Datum bis» liegt vor «Datum von».";
    public const string DepotTimesIncompleteMessage = "«Depot von» und «Depot bis» gehören zusammen: bitte beide Zeiten eingeben oder beide leeren.";
    public const string CustomerTimesWithoutDepotMessage = "Kundenzeiten gelten nur mit Depot-Zeiten: bitte zuerst «Depot von» und «Depot bis» eingeben.";
    public const string RasterMessage = "Bitte eine Zeit in Viertelstunden eingeben (z. B. 06:30).";
    public const string BreakMessage = "Die Pause muss zwischen 0 und 99'999 Stunden liegen und darf höchstens fünf Nachkommastellen haben.";
    public const string NumberMessage = "Bitte eine Zahl mit höchstens zwei Nachkommastellen eingeben.";
    public const string DiscountMessage = "Der Rabatt muss zwischen 0 und 100 % liegen und darf höchstens zwei Nachkommastellen haben.";
    public const string ItemsRequiredMessage = "Bitte mindestens einen Artikel wählen.";
    public const string TooManyItemsMessage = "Höchstens 200 Artikel lassen sich in einem Zug einfügen.";
    public const string ItemMismatchMessage = "Die Angaben des Artikels gehören zu einem anderen Artikel.";
    public const string AddressKindMessage = "Die Art der Adresse muss offen (0), Ladeadresse (1) oder Abladeadresse (2) sein.";
    public const string RequirementMessage = "Ein Bedarf braucht eine Fähigkeit oder eine Bewilligung.";
    public const string GroupTypeMessage = "Die Art muss eine der Positionslisten sein (1, 2, 3, 4, 6 oder 7).";

    /// <summary>Hat der Wert höchstens <paramref name="scale"/> Nachkommastellen?</summary>
    public static bool HasScale(decimal value, int scale) => decimal.Round(value, scale) == value;

    /// <summary>Menge oder Faktor: höchstens zwei Stellen und im Betrag höchstens <see cref="OrderValues.QuantityMax"/>.</summary>
    public static bool IsQuantity(decimal value) => HasScale(value, OrderValues.QuantityScale) && Math.Abs(value) <= OrderValues.QuantityMax;

    /// <summary>Preis: höchstens zwei Stellen und im Betrag höchstens <see cref="OrderValues.MoneyMax"/>.</summary>
    public static bool IsMoney(decimal value) => HasScale(value, OrderValues.MoneyScale) && Math.Abs(value) <= OrderValues.MoneyMax;

    /// <summary>Prozent: 0 bis 100 mit höchstens zwei Stellen.</summary>
    public static bool IsPercent(decimal value) => value is >= 0m and <= 100m && HasScale(value, OrderValues.QuantityScale);
}

/// <summary>Gemeinsame Prüfungen und Ladevorgänge der Befehle und Abfragen dieses Pakets.</summary>
internal static class OrderTaskSupport
{
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static NotFoundError OrderNotFound(Guid id) => new("Auftrag", id);

    public static NotFoundError TaskNotFound(Guid id) => new("Etappe", id);

    public static NotFoundError PositionNotFound(Guid id) => new("Position", id);

    public static NotFoundError AddressNotFound(Guid id) => new("Adresse der Etappe", id);

    public static NotFoundError RequirementNotFound(Guid id) => new("Bedarf der Etappe", id);

    public static ConflictError Changed(string what) =>
        new($"{what} wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    /// <summary>Lädt den Auftrag; Fehler, wenn es ihn nicht (mehr) gibt.</summary>
    public static async Task<Result<OrderEntry>> LoadOrderAsync(IOrderEntryRepository orders, Guid orderId, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(OrderEntryId.From(orderId), cancellationToken).ConfigureAwait(false);
        return order is null ? Result.Fail<OrderEntry>(OrderNotFound(orderId)) : Result.Ok(order);
    }

    /// <summary>
    /// Lädt den Auftrag und prüft über <see cref="IOrderAccessGuard"/>, dass er sich ändern lässt:
    /// Recht, Dossier nicht gesperrt (R-33), Kunde nicht gesperrt (R-34).
    /// </summary>
    public static async Task<Result<OrderEntry>> LoadEditableOrderAsync(
        IOrderEntryRepository orders,
        IOrderAccessGuard guard,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var loaded = await LoadOrderAsync(orders, orderId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded;
        }

        var editable = await guard.EnsureEditableAsync(loaded.Value, cancellationToken).ConfigureAwait(false);
        return editable.IsFailed ? Result.Fail<OrderEntry>(editable.Errors) : loaded;
    }

    /// <summary>Lädt eine Etappe und prüft, dass sie zum Auftrag gehört.</summary>
    public static async Task<Result<OrderTask>> LoadTaskAsync(IOrderTaskRepository tasks, OrderEntry order, Guid taskId, CancellationToken cancellationToken)
    {
        var task = await tasks.GetByIdAsync(OrderTaskId.From(taskId), cancellationToken).ConfigureAwait(false);
        return task is null || task.OrderId != order.Id
            ? Result.Fail<OrderTask>(TaskNotFound(taskId))
            : Result.Ok(task);
    }

    /// <summary>Lädt eine Etappe, die sich bearbeiten lässt (R-36): Status 15 bis 24.</summary>
    public static async Task<Result<OrderTask>> LoadEditableTaskAsync(IOrderTaskRepository tasks, OrderEntry order, Guid taskId, CancellationToken cancellationToken)
    {
        var loaded = await LoadTaskAsync(tasks, order, taskId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded;
        }

        var editable = EnsureEditable(loaded.Value);
        return editable.IsFailed ? Result.Fail<OrderTask>(editable.Errors) : loaded;
    }

    /// <summary>
    /// R-36: Etappe und Unterlisten sind gesperrt, wenn der Status unter 15 oder über 24 liegt; der
    /// Server lehnt mit Meldung ab (das Original verwarf die Änderung stillschweigend, F-08).
    /// </summary>
    public static Result EnsureEditable(OrderTask task) =>
        task.IsEditable
            ? Result.Ok()
            : Result.Fail(Rule(
                OrderTaskRules.TaskNotEditable,
                string.Create(CultureInfo.InvariantCulture, $"Die Etappe {task.Number} hat den Status {task.Status} und lässt sich nicht mehr ändern.")));

    /// <summary>Vergleicht die Versionsmarke des gelesenen Stands.</summary>
    public static Result EnsureVersion(uint actual, uint expected, string what) =>
        actual == expected ? Result.Ok() : Result.Fail(Changed(what));

    /// <summary>
    /// Vertrag 2.9: Ein Etappendatum nach dem Abschlussdatum des Dossiers wird abgelehnt (Original:
    /// Meldung und Zurücksetzen auf das Abschlussdatum, <c>M:735-753</c>). Ohne Dossier oder ohne
    /// angeschlossenes Dossier gilt die Regel nicht.
    /// </summary>
    public static async Task<Result> EnsureBeforeClosingAsync(
        IDossierDirectory dossiers,
        OrderEntry order,
        DateOnly dateFrom,
        DateOnly? dateTo,
        CancellationToken cancellationToken)
    {
        if (order.DossierId is not { } dossierId || !dossiers.IsAvailable)
        {
            return Result.Ok();
        }

        var dossier = await dossiers.GetAsync(dossierId, cancellationToken).ConfigureAwait(false);
        if (dossier?.ClosingDate is not { } closing)
        {
            return Result.Ok();
        }

        var latest = dateTo is { } to && to > dateFrom ? to : dateFrom;
        return latest <= closing
            ? Result.Ok()
            : Result.Fail(Rule(
                OrderTaskRules.DateAfterClosing,
                $"Das Datum der Etappe liegt nach dem Abschlussdatum des Dossiers ({closing.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)})."));
    }

    /// <summary>
    /// Der Dispositionsbereich muss ein Bereich mit Kennzeichen Dispositionsbereich sein
    /// (<c>X:1274</c>). Ohne angeschlossene Systemverwaltung gilt die Prüfung nicht.
    /// </summary>
    public static async Task<Result> EnsureSchedulingDepartmentAsync(
        IDepartmentDirectory departments,
        Guid? schedulingDepartmentId,
        CancellationToken cancellationToken)
    {
        if (schedulingDepartmentId is not { } departmentId || departmentId == Guid.Empty || !departments.IsAvailable)
        {
            return Result.Ok();
        }

        var department = await departments.GetAsync(departmentId, cancellationToken).ConfigureAwait(false);
        return department is { IsSchedulingDepartment: true }
            ? Result.Ok()
            : Result.Fail(Rule(OrderTaskRules.SchedulingDepartmentInvalid, "Der gewählte Bereich ist kein Dispositionsbereich."));
    }

    /// <summary>
    /// R-35: Eine Etappe mit «In Disposition anzeigen» braucht mindestens einen Bedarf (Fähigkeit oder
    /// Bewilligung) und einen Dispositionsbereich (<c>M:964-1024</c>); beide Gründe werden gemeldet.
    /// </summary>
    public static Result EnsureSchedulingReady(bool showInScheduling, Guid? schedulingDepartmentId, int requirementCount)
    {
        if (!showInScheduling)
        {
            return Result.Ok();
        }

        var errors = new List<IError>();
        if (requirementCount <= 0)
        {
            errors.Add(Rule(
                OrderTaskRules.SchedulingRequirementMissing,
                "«In Disposition anzeigen» verlangt mindestens einen Bedarf (Fähigkeit oder Bewilligung)."));
        }

        if (schedulingDepartmentId is not { } departmentId || departmentId == Guid.Empty)
        {
            errors.Add(Rule(OrderTaskRules.SchedulingDepartmentMissing, "«In Disposition anzeigen» verlangt einen Dispositionsbereich."));
        }

        return errors.Count == 0 ? Result.Ok() : Result.Fail(errors);
    }

    /// <summary>
    /// R-30: bringt die vier Zeiten in die Reihenfolge Depot von ≤ Kunde von ≤ Kunde bis ≤ Depot bis
    /// (<see cref="TaskTimeWindow.NormalizeOptional"/>). Unvollständige Eingaben hat der Validator
    /// vorher abgelehnt, sonst leerte die Funktion sie still.
    /// </summary>
    public static OrderTaskData NormalizeTimes(OrderTaskData data)
    {
        var (depotFrom, depotTo, customerFrom, customerTo) = TaskTimeWindow.NormalizeOptional(
            data.DepotTimeFrom,
            data.DepotTimeTo,
            data.CustomerTimeFrom,
            data.CustomerTimeTo);
        return data with
        {
            DepotTimeFrom = depotFrom,
            DepotTimeTo = depotTo,
            CustomerTimeFrom = customerFrom,
            CustomerTimeTo = customerTo,
        };
    }
}
