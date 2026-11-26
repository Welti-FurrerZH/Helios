using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Feedback.Common;

/// <summary>
/// Fehler der Rückmeldung für die Pakete «Auftragsdetail» und «Arbeitszeiten»: Regelnamen
/// <c>order.feedback.*</c> mit deutschen Meldungen, «nicht gefunden» für Auftrag, Etappe und Zeile,
/// Konflikt bei veraltetem Stand (HTTP 409).
/// </summary>
internal static class FeedbackErrors
{
    public const string Prefix = "order.feedback.";

    /// <summary>RF-01: weder Dossier noch Auftrag.</summary>
    public const string CriteriaRequiredRule = Prefix + "criteria_required";

    /// <summary>RF-01: Etappe ohne Auftrag.</summary>
    public const string TaskNeedsOrderRule = Prefix + "task_needs_order";

    /// <summary>RF-14: zu viele Zeilen je «Anzeigen».</summary>
    public const string TooManyRowsRule = Prefix + "too_many_rows";

    /// <summary>Entwurf 5.5: zu viele Zeilen je Druck.</summary>
    public const string TooManyPrintRowsRule = Prefix + "too_many_print_rows";

    /// <summary>Entwurf 5.3: Die Position hat bereits eine Amortisationszeile.</summary>
    public const string PositionAlreadyReportedRule = Prefix + "position_already_reported";

    /// <summary>RF-02: Die Position ist kein Verkaufs- oder Mietmaterial.</summary>
    public const string PositionNotMaterialRule = Prefix + "position_not_material";

    /// <summary>RF-08: Der Artikel hat nicht die Art 1 oder 3.</summary>
    public const string ItemTypeInvalidRule = Prefix + "item_type_invalid";

    /// <summary>RF-47: Die Etappe liegt ausserhalb von 15 bis 34.</summary>
    public const string TaskNotReportableRule = Prefix + "task_not_reportable";

    /// <summary>RF-45: Die Rückmeldung ist verrechnet.</summary>
    public const string ReportLockedRule = Prefix + "report_locked";

    /// <summary>RF-45: Die Ist-Zeile ist verrechnet oder an den Lohn übertragen.</summary>
    public const string RowLockedRule = Prefix + "resource_locked";

    /// <summary>RF-31: Die Ressource gibt es nicht, oder sie ist nicht aktiv und der Etappe nicht zugeteilt.</summary>
    public const string ResourceUnknownRule = Prefix + "resource_unknown";

    /// <summary>RF-12: Prozentsatz ausserhalb von 0 bis 100.</summary>
    public const string PercentInvalidRule = Prefix + "percent_invalid";

    /// <summary>RF-48: prüft ein Recht der Maske; ohne Recht HTTP 403.</summary>
    public static Result EnsurePermission(ICurrentUser currentUser, string permission)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));
    }

    public static NotFoundError OrderNotFound(Guid id) => new("Auftrag", id);

    public static NotFoundError OrderNumberNotFound(int orderNumber) => new("Auftrag", orderNumber);

    public static NotFoundError TaskNotFound(Guid id) => new("Etappe", id);

    public static NotFoundError TaskNumberNotFound(int orderNumber, int taskNumber) => new("Etappe", $"{orderNumber}-M{taskNumber}");

    public static NotFoundError PositionNotFound(Guid id) => new("Position", id);

    public static NotFoundError PositionReportNotFound(Guid id) => new("Amortisationszeile", id);

    public static NotFoundError TaskReportNotFound(Guid id) => new("Rückmeldung", id);

    public static NotFoundError ResourceRowNotFound(Guid id) => new("Ist-Zeile", id);

    /// <summary>Veralteter Stand (HTTP 409); die Maske bietet «Aktuellen Stand laden».</summary>
    public static ConflictError Changed(string what) =>
        new($"{what} wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    /// <summary>Entwurf 8.3: Die Maske kennt noch keine Rückmeldung, inzwischen gibt es eine (HTTP 409).</summary>
    public static ConflictError AlreadyReported() =>
        new("Die Etappe wurde inzwischen von jemand anderem oder von der Schnittstelle rückgemeldet. Bitte neu laden.");

    /// <summary>Eine Regel <c>order.feedback.*</c> mit Meldung (HTTP 422).</summary>
    public static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    /// <summary>Eine Regelverletzung der Domäne als Fehler der Anwendung.</summary>
    public static BusinessRuleError From(DomainException exception) => BusinessRuleError.FromException(exception);

    public static BusinessRuleError CriteriaRequired() =>
        Rule(CriteriaRequiredRule, "Bitte Dossier oder Auftrags-Nr. angeben.");

    public static BusinessRuleError TaskNeedsOrder() =>
        Rule(TaskNeedsOrderRule, "Die Etappe wirkt nur zusammen mit der Auftrags-Nr.");

    public static BusinessRuleError TooManyRows() =>
        Rule(TooManyRowsRule, "Zu viele Zeilen. Bitte Auftrag oder Etappe angeben.");

    public static BusinessRuleError TooManyPrintRows() =>
        Rule(TooManyPrintRowsRule, "Zu viele Zeilen für den Druck. Bitte eingrenzen.");

    /// <summary>Entwurf 5.3: Die Meldung nennt Auftrag, Etappe und Artikel.</summary>
    public static BusinessRuleError PositionAlreadyReported(int orderNumber, int taskNumber, string itemName) =>
        Rule(PositionAlreadyReportedRule, $"{Where(orderNumber, taskNumber, itemName)}: Die Position ist bereits rückgemeldet.");

    public static BusinessRuleError PositionNotMaterial(int orderNumber, int taskNumber, string itemName) =>
        Rule(PositionNotMaterialRule, $"{Where(orderNumber, taskNumber, itemName)}: Rückgemeldet werden nur Verkaufs- und Mietartikel ohne Lagermiete.");

    public static BusinessRuleError ItemTypeInvalid() =>
        Rule(ItemTypeInvalidRule, "Hinzufügen lassen sich nur Artikel der Arten Verkauf und Miete.");

    public static BusinessRuleError TaskNotReportable() =>
        Rule(TaskNotReportableRule, "Die Etappe kann in ihrem Status nicht rückgemeldet werden.");

    public static BusinessRuleError ReportLocked() =>
        Rule(ReportLockedRule, "Die Rückmeldung ist verrechnet und kann nicht mehr geändert werden.");

    public static BusinessRuleError RowLocked() =>
        Rule(RowLockedRule, "Eine verrechnete oder an den Lohn übertragene Ist-Zeile kann weder geändert noch gelöscht werden.");

    public static BusinessRuleError ResourceUnknown() =>
        Rule(ResourceUnknownRule, "Der Mitarbeiter bzw. das Fahrzeug ist nicht vorhanden oder nicht aktiv.");

    public static BusinessRuleError PercentInvalid() =>
        Rule(PercentInvalidRule, "Der Prozentsatz muss zwischen 0 und 100 liegen.");

    /// <summary>«Auftrag-M-Etappe, Artikel», z. B. «30000001-M2, Karton».</summary>
    public static string Where(int orderNumber, int taskNumber, string? itemName) =>
        string.IsNullOrWhiteSpace(itemName)
            ? $"{orderNumber}-M{taskNumber}"
            : $"{orderNumber}-M{taskNumber}, {itemName.Trim()}";
}
