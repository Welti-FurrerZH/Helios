using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Common;

/// <summary>Fehler des WMS (Regelnamen <c>wms.&lt;teil&gt;.&lt;regel&gt;</c>, <see cref="WmsRuleNames"/>).</summary>
public static class WmsErrors
{
    /// <summary>Fehler mit Regelname.</summary>
    public static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    /// <summary>Fehler aus einer Regel der Domäne (mit Regelname).</summary>
    public static BusinessRuleError FromException(DomainException exception) => BusinessRuleError.FromException(exception);

    /// <summary>Der Lagerkunde fehlt oder ist gelöscht.</summary>
    public static NotFoundError ClientNotFound(Guid id) => new("Lagerkunde", id);

    /// <summary>Der Kundenartikel fehlt oder ist gelöscht.</summary>
    public static NotFoundError ItemNotFound(Guid id) => new("Kundenartikel", id);

    /// <summary>Die Seriennummer fehlt oder ist gelöscht.</summary>
    public static NotFoundError SerialNotFound(Guid id) => new("Seriennummer", id);

    /// <summary>Der Lagerauftrag fehlt oder ist gelöscht.</summary>
    public static NotFoundError OrderNotFound(Guid id) => new("Lagerauftrag", id);

    /// <summary>Das Preismodell fehlt oder ist gelöscht.</summary>
    public static NotFoundError PriceModelNotFound(Guid id) => new("Preismodell", id);

    /// <summary>Ein Eintrag fehlt oder ist gelöscht.</summary>
    public static NotFoundError NotFound(string entity, Guid id) => new(entity, id);

    /// <summary>Gleichzeitige Änderung (Versionsmarke).</summary>
    public static ConflictError ConcurrentChange() =>
        new("Der Eintrag wurde gleichzeitig geändert. Bitte neu laden und wiederholen.");
}
