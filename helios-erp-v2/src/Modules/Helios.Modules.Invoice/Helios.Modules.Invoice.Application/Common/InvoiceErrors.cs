using System.Globalization;
using FluentResults;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Invoice.Application.Common;

/// <summary>
/// Fehler der Rechnung für alle Pakete des Moduls. Die Regelnamen des Aggregats stehen in
/// <see cref="InvoiceRules"/>; hier stehen die Fehler der Anwendungsschicht und die Abbildung der
/// Regelverletzungen auf <see cref="Result"/>.
/// </summary>
public static class InvoiceErrors
{
    /// <summary>R-71: «Kein gültiges oder aktives Gutschrifts-Dossier!» (Wortlaut des Originals).</summary>
    public const string DossierInvalidRule = "invoice.invoice.dossier_invalid";

    /// <summary>R-71: «Kein gültiges oder aktives Belastungs-Dossier!».</summary>
    public const string TargetDossierInvalidRule = "invoice.invoice.target_dossier_invalid";

    /// <summary>R-72: Belastungs-Dossier ist bei internem Kunden Pflicht und nur dann zulässig.</summary>
    public const string TargetDossierRule = "invoice.invoice.target_dossier";

    /// <summary>R-02, R-71: Kunde fehlt, ist gelöscht oder gesperrt.</summary>
    public const string CustomerInvalidRule = "invoice.invoice.customer_invalid";

    /// <summary>Recht fehlt.</summary>
    public const string ForbiddenRule = "invoice.invoice.forbidden";

    /// <summary>
    /// Reg. C-093: Das Periodenende liegt weiter in der Zukunft, als ohne Bestätigung verrechnet wird
    /// (Serie und Einzelrechnung mit Mietperioden). Fester Code der Meldung: Die Oberfläche fragt nach und
    /// wiederholt den Aufruf mit «ConfirmAdvanceBilling».
    /// </summary>
    public const string AdvanceBeyondLimitCode = "invoice.rent.advance_beyond_limit";

    /// <summary>Feld der Meldung <see cref="AdvanceBeyondLimit"/>.</summary>
    public const string PeriodEndDateProperty = "PeriodEndDate";

    /// <summary>Feld der Meldung <see cref="AdvanceRentPeriodBeyondLimit"/>.</summary>
    public const string RentPeriodDateToProperty = "DateTo";

    /// <summary>Die Rechnung gibt es nicht (oder nicht mehr).</summary>
    public static NotFoundError NotFound(Guid id) => new("Rechnung", id);

    /// <summary>Der Lauf der Serienfakturierung fehlt.</summary>
    public static NotFoundError SeriesRunNotFound(Guid id) => new("Lauf der Serienfakturierung", id);

    /// <summary>Die Versionsmarke stimmt nicht: Jemand hat die Rechnung inzwischen geändert.</summary>
    public static ConflictError VersionConflict() =>
        new("Die Rechnung wurde inzwischen geändert. Bitte neu laden und die Änderung wiederholen.");

    /// <summary>R-70: Die Rechnung ist abgeschlossen (Status 40 oder 45).</summary>
    public static BusinessRuleError NotEditable() =>
        Rule(InvoiceRules.NotEditable, "Die Rechnung ist abgeschlossen und kann nicht mehr geändert werden. Korrigiert wird mit einer Gutschrift.");

    /// <summary>R-70, R-78: Nur ein Entwurf ist löschbar.</summary>
    public static BusinessRuleError NotDeletable() =>
        Rule(InvoiceRules.NotDeletable, "Die Rechnung ist abgeschlossen und kann nicht gelöscht werden. Korrigiert wird mit einer Gutschrift.");

    /// <summary>R-71: Gutschrifts-Dossier fehlt, ist gelöscht, inaktiv oder abgeschlossen.</summary>
    public static BusinessRuleError DossierInvalid() => Rule(DossierInvalidRule, "Kein gültiges oder aktives Gutschrifts-Dossier!");

    /// <summary>R-71: Belastungs-Dossier fehlt, ist gelöscht, inaktiv oder abgeschlossen.</summary>
    public static BusinessRuleError TargetDossierInvalid() => Rule(TargetDossierInvalidRule, "Kein gültiges oder aktives Belastungs-Dossier!");

    /// <summary>
    /// Reg. C-093: Periodenende über der Grenze der Vorausfakturierung ohne Bestätigung. Eine
    /// Validierungsmeldung (HTTP 400) zum Feld «PeriodEndDate» mit dem Code <see cref="AdvanceBeyondLimitCode"/>,
    /// auch als Regel in den Metadaten.
    /// </summary>
    /// <param name="periodEnd">Das verlangte Periodenende.</param>
    /// <param name="latest">Spätestes Periodenende ohne Bestätigung.</param>
    /// <param name="months">Grenze in Monaten (die Konstante steht bei der Regel).</param>
    public static ValidationError AdvanceBeyondLimit(DateOnly periodEnd, DateOnly latest, int months)
    {
        var error = new ValidationError(
            PeriodEndDateProperty,
            string.Create(
                CultureInfo.InvariantCulture,
                $"Das Periodenende {periodEnd.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)} liegt mehr als {months} Monate in der Zukunft (ohne Bestätigung bis {latest.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}). Verrechnet wird nur nach ausdrücklicher Bestätigung."),
            periodEnd,
            AdvanceBeyondLimitCode);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, AdvanceBeyondLimitCode);
        return error;
    }

    /// <summary>
    /// Reg. C-093: Das «bis» einer angekreuzten Mietperiode (in der Serie das geänderte «Datum (Bis)» einer
    /// Mietzeile) liegt über der Grenze der Vorausfakturierung, ohne Bestätigung. Derselbe Code wie
    /// <see cref="AdvanceBeyondLimit"/>, damit die Oberfläche gleich nachfragt; das Feld ist «DateTo».
    /// </summary>
    /// <param name="orderNumber">Auftrag der Rechnung; <c>null</c>, wenn die Meldung keinen nennen soll.</param>
    /// <param name="dateTo">Das späteste «bis» der Mietperioden.</param>
    /// <param name="latest">Spätestes «bis» ohne Bestätigung.</param>
    /// <param name="months">Grenze in Monaten (die Konstante steht bei der Regel).</param>
    public static ValidationError AdvanceRentPeriodBeyondLimit(int? orderNumber, DateOnly dateTo, DateOnly latest, int months)
    {
        var order = orderNumber is { } number ? string.Create(CultureInfo.InvariantCulture, $"Auftrag {number}: ") : string.Empty;
        var error = new ValidationError(
            RentPeriodDateToProperty,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{order}Eine Mietperiode endet am {dateTo.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)} («Datum (Bis)»), mehr als {months} Monate in der Zukunft (ohne Bestätigung bis {latest.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}). Verrechnet wird nur nach ausdrücklicher Bestätigung."),
            dateTo,
            AdvanceBeyondLimitCode);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, AdvanceBeyondLimitCode);
        return error;
    }

    /// <summary>R-74: Gründe aus dem Aggregat, die das Abschliessen verhindern.</summary>
    public static IReadOnlyList<IError> FromObstacles(IEnumerable<InvoiceFinalizeObstacle> obstacles)
    {
        ArgumentNullException.ThrowIfNull(obstacles);
        return [.. obstacles.Select(obstacle => (IError)Rule(obstacle.Rule, obstacle.Message))];
    }

    /// <summary>Bildet eine Regelverletzung des Aggregats auf einen Fehler ab; der Regelname steht in den Metadaten (<c>rule</c>).</summary>
    public static BusinessRuleError FromException(DomainException exception) => BusinessRuleError.FromException(exception);

    /// <summary>Ein Fehler mit Regelname (Metadaten <c>rule</c>), damit die Oberfläche ihn einem Feld oder einer Aktion zuordnen kann.</summary>
    public static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }
}
