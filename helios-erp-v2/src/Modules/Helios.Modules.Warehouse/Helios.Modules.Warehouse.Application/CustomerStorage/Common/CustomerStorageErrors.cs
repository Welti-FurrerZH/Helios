using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Common;

/// <summary>
/// Fehler des Kundenlagers mit deutschen Meldungen (Entwurf Kundenlager 8.2; Regelnamen
/// <see cref="CustomerStorageRuleNames"/>: <c>warehouse.customerstorage.‹regel›</c>, <c>warehouse.goods.‹regel›</c>,
/// <c>warehouse.goodscorrections.‹regel›</c>).
/// </summary>
public static class CustomerStorageErrors
{
    /// <summary>Das Gut fehlt oder ist gelöscht.</summary>
    public static NotFoundError GoodNotFound(Guid id) => new("Gut", id);

    /// <summary>Die Journalzeile fehlt.</summary>
    public static NotFoundError JournalEntryNotFound(Guid id) => new("Journalzeile", id);

    /// <summary>Die Lagermiete-Zeile fehlt.</summary>
    public static NotFoundError LineNotFound(Guid id) => new("Lagermiete-Zeile", id);

    /// <summary>Der Auftrag fehlt oder ist gelöscht.</summary>
    public static NotFoundError OrderNotFound(Guid id) => new("Auftrag", id);

    /// <summary>Gleichzeitige Änderung (Versionsmarke).</summary>
    public static ConflictError ConcurrentChange() =>
        new("Die Daten wurden inzwischen geändert. Bitte neu laden und die Änderung wiederholen.");

    /// <summary>R-KL-21: Für ein Gut fehlt der Lagerort («Etikett 12 – Sofa»).</summary>
    public static BusinessRuleError LocationRequired(IReadOnlyCollection<string> goods)
    {
        ArgumentNullException.ThrowIfNull(goods);
        return Rule(
            CustomerStorageRuleNames.LocationRequired,
            $"Bei einem oder mehreren Gütern wurde kein Lagerort angegeben: {string.Join(", ", goods)}.");
    }

    /// <summary>R-KL-01 bis R-KL-03: Der Lagerort ist für Güter nicht wählbar oder nicht sichtbar.</summary>
    public static BusinessRuleError LocationNotSelectable(string path) =>
        Rule(
            CustomerStorageRuleNames.LocationNotSelectable,
            string.IsNullOrWhiteSpace(path)
                ? "Der Lagerort ist für Güter nicht wählbar."
                : $"Der Lagerort «{path}» ist für Güter nicht wählbar (Fach, Container oder Liftvan im Lager und im eigenen Bereich).");

    /// <summary>R-KL-26: Das Gut gehört nicht dem Kunden des Auftrags.</summary>
    public static BusinessRuleError GoodOfOtherCustomer(string caption) =>
        Rule(CustomerStorageRuleNames.GoodOfOtherCustomer, $"Das Gut gehört nicht dem Kunden des Auftrags ({caption}).");

    /// <summary>5.1: Der Auftrag hat keine Lagermiete-Position.</summary>
    public static BusinessRuleError NoWarehouseRentPositions() =>
        Rule(CustomerStorageRuleNames.NoWarehouseRentPositions, "Der Auftrag hat keine Position der Art «Lagermiete».");

    /// <summary>5.1: Die Suche ergäbe zu viele Treffer.</summary>
    public static BusinessRuleError TooManyHits(int max) =>
        Rule(CustomerStorageRuleNames.TooManyHits, $"Die Suche ergäbe mehr als {max} Treffer. Bitte die Suche einschränken.");

    /// <summary>R-KL-32, R-KL-33: «Eintrag ist gesperrt!».</summary>
    public static BusinessRuleError GoodLocked(string caption) =>
        Rule(CustomerStorageRuleNames.GoodLocked, $"Eintrag ist gesperrt! Das Gut hat Bestand an Lager ({caption}).");

    /// <summary>A-KL-16: Die Etiketten-Nr. ist beim Kunden schon vergeben.</summary>
    public static BusinessRuleError LabelInUse(int labelNumber) =>
        Rule(CustomerStorageRuleNames.LabelInUse, $"Die Etiketten-Nr. {labelNumber} ist bei diesem Kunden schon vergeben.");

    /// <summary>R-KL-30: 1 bis 1000 neue Güter.</summary>
    public static BusinessRuleError CountInvalid() =>
        Rule(CustomerStorageRuleNames.CountInvalid, $"Bitte 1 bis {CustomerStorageValues.MaxNewGoods} neue Güter angeben.");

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
