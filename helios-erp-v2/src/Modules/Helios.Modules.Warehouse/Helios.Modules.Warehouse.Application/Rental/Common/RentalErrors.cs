using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Rental.Common;

/// <summary>
/// Fehler des Mietkontos für alle Pakete des Bereichs (Entwurf Mietkonto 8.3). Die Regelnamen der Aggregate
/// stehen in <see cref="RentalRules"/>; hier stehen die Regeln der Anwendungsschicht und die Abbildung auf
/// Fehler mit Regelname (Metadatum <see cref="BusinessRuleError.RuleMetadataKey"/>).
/// </summary>
public static class RentalErrors
{
    /// <summary>R-05, R-07: Position geschlossen.</summary>
    public const string LineClosedRule = RentalRules.LineClosed;

    /// <summary>R-08: Menge ungültig.</summary>
    public const string QuantityInvalidRule = RentalRules.QuantityInvalid;

    /// <summary>R-08: Rücknahme über den Saldo.</summary>
    public const string QuantityExceedsBalanceRule = RentalRules.QuantityExceedsBalance;

    /// <summary>R-11, R-14: Saldo 0.</summary>
    public const string BalanceZeroRule = RentalRules.BalanceZero;

    /// <summary>Reg. C-091: «Festpreis je Periode» ungültig.</summary>
    public const string FixedPriceInvalidRule = RentalRules.FixedPriceInvalid;

    /// <summary>R-15: kein Verkaufsartikel zum Mietartikel.</summary>
    public const string NoSaleItemRule = "warehouse.rent.no_sale_item";

    /// <summary>R-15: mehr als ein Verkaufsartikel zum Mietartikel.</summary>
    public const string SaleItemAmbiguousRule = "warehouse.rent.sale_item_ambiguous";

    /// <summary>R-25: mehr Zeilen gewählt als erlaubt (Einstellung <c>MaxSelection</c>).</summary>
    public const string SelectionTooLargeRule = "warehouse.rent.selection_too_large";

    /// <summary>R-63: Bereich von Quelle und Ziel verschieden.</summary>
    public const string TransferDepartmentMismatchRule = "warehouse.rent.transfer_department_mismatch";

    /// <summary>R-63: Ziel-Dossier nicht offen oder gesperrt.</summary>
    public const string TransferTargetLockedRule = "warehouse.rent.transfer_target_locked";

    /// <summary>R-63: keine offene Position in der Quelle.</summary>
    public const string TransferNothingOpenRule = RentalRules.TransferNothingOpen;

    /// <summary>R-63: Ziel gleich Quelle.</summary>
    public const string TransferSameDossierRule = RentalRules.TransferSameDossier;

    /// <summary>R-03: Rest einer Rücknahme ohne passende Position.</summary>
    public const string ReturnWithoutLineRule = "warehouse.rent.return_without_line";

    /// <summary>R-01, R-02: Lieferung ohne Etappe oder Auftragsposition.</summary>
    public const string DeliveryReferenceMissingRule = "warehouse.rent.delivery_reference_missing";

    /// <summary>Die Position des Mietkontos fehlt.</summary>
    public static NotFoundError LineNotFound(Guid id) => new("Position des Mietkontos", id);

    /// <summary>Das Mietkonto fehlt.</summary>
    public static NotFoundError AccountNotFound(Guid id) => new("Mietkonto", id);

    /// <summary>Der Transfer fehlt.</summary>
    public static NotFoundError TransferNotFound(Guid id) => new("Transfer Mietartikel", id);

    /// <summary>Die Versionsmarke stimmt nicht: Jemand hat die Position inzwischen geändert (R-10, R-13).</summary>
    public static ConflictError VersionConflict() =>
        new("Die Position des Mietkontos wurde inzwischen geändert. Bitte neu laden und die Aktion wiederholen.");

    /// <summary>R-15: kein Verkaufsartikel.</summary>
    public static BusinessRuleError NoSaleItem() =>
        Rule(NoSaleItemRule, "Zu diesem Mietartikel gibt es keinen Verkaufsartikel (4. Artikelnummer).");

    /// <summary>R-15: mehrere Verkaufsartikel.</summary>
    public static BusinessRuleError SaleItemAmbiguous() =>
        Rule(SaleItemAmbiguousRule, "Zu diesem Mietartikel gibt es mehr als einen Verkaufsartikel (4. Artikelnummer).");

    /// <summary>R-25: zu viele gewählte Zeilen.</summary>
    public static BusinessRuleError SelectionTooLarge(int max) =>
        Rule(SelectionTooLargeRule, $"Es können höchstens {max} Zeilen auf einmal geladen werden.");

    /// <summary>R-63: Bereich verschieden (Original: tut nichts und meldet «0 Artikel», F-13).</summary>
    public static BusinessRuleError TransferDepartmentMismatch() =>
        Rule(TransferDepartmentMismatchRule, "Quelle und Ziel gehören zu verschiedenen Bereichen.");

    /// <summary>R-63: Ziel nicht offen oder gesperrt.</summary>
    public static BusinessRuleError TransferTargetLocked() =>
        Rule(TransferTargetLockedRule, "Das Ziel-Dossier ist nicht offen oder gesperrt.");

    /// <summary>R-63: nichts offen.</summary>
    public static BusinessRuleError TransferNothingOpen() =>
        Rule(TransferNothingOpenRule, "Im Quell-Dossier gibt es keine offene Mietposition.");

    /// <summary>R-63: Ziel gleich Quelle.</summary>
    public static BusinessRuleError TransferSameDossier() =>
        Rule(TransferSameDossierRule, "Ziel und Quelle sind dasselbe Dossier.");

    /// <summary>R-03: Rest ohne Position.</summary>
    public static BusinessRuleError ReturnWithoutLine(decimal rest) =>
        Rule(ReturnWithoutLineRule, $"Für eine Rücknahme von {rest} gibt es keine offene Position im Mietkonto.");

    /// <summary>R-01, R-02: Lieferung ohne Etappe oder Auftragsposition.</summary>
    public static BusinessRuleError DeliveryReferenceMissing() =>
        Rule(DeliveryReferenceMissingRule, "Eine Lieferung ins Mietkonto braucht Etappe und Auftragsposition.");

    /// <summary>Bildet eine Regelverletzung der Aggregate auf einen Fehler ab; der Regelname steht in den Metadaten.</summary>
    public static BusinessRuleError FromException(DomainException exception) => BusinessRuleError.FromException(exception);

    /// <summary>Ein Fehler mit Regelname, damit die Oberfläche ihn einer Aktion zuordnen kann.</summary>
    public static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }
}
