using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Common;

/// <summary>Fehler des Lagers (Regelnamen <c>warehouse.&lt;bereich&gt;.&lt;regel&gt;</c>, <see cref="WarehouseRuleNames"/>).</summary>
public static class WarehouseErrors
{
    /// <summary>Der Ort fehlt oder ist gelöscht.</summary>
    public static NotFoundError LocationNotFound(Guid id) => new("Lagerort", id);

    /// <summary>Der Inventurlauf fehlt oder ist gelöscht.</summary>
    public static NotFoundError InventoryRunNotFound(Guid id) => new("Inventur", id);

    /// <summary>Der Ort liegt ausserhalb des Sichtbereichs (R-L05).</summary>
    public static BusinessRuleError NotVisible() =>
        Rule(WarehouseRuleNames.LocationNotVisible, "Dieser Lagerort gehört zu einem Lagerhaus eines anderen Bereichs.");

    /// <summary>Der Artikel steht nicht zur Verfügung (Artikelstamm nicht angeschlossen oder unbekannt).</summary>
    public static BusinessRuleError ItemUnavailable() =>
        Rule(WarehouseRuleNames.BookingItemUnavailable, "Artikel nicht verfügbar.");

    /// <summary>R-L36: gleichzeitige Änderung derselben Bestandszeile.</summary>
    public static ConflictError ConcurrentChange() =>
        new("Bestand wurde gleichzeitig geändert. Bitte neu laden und die Buchung wiederholen.");

    /// <summary>Die Liste ergäbe zu viele Zeilen.</summary>
    public static BusinessRuleError ListTooManyRows(int maxRows) =>
        Rule(WarehouseRuleNames.ListTooManyRows, $"Die Liste ergäbe mehr als {maxRows} Zeilen. Bitte Zeitraum oder Filter einschränken.");

    /// <summary>Fehler aus einer Regel der Domäne (mit Regelname).</summary>
    public static BusinessRuleError FromException(DomainException exception) => BusinessRuleError.FromException(exception);

    /// <summary>Fehler mit Regelname.</summary>
    public static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }
}
