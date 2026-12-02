using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Common;

/// <summary>
/// Rechte des Kundenlagers (Entwurf Kundenlager 4.7); geprüft im Handler über <see cref="ICurrentUser.HasPermission"/>.
/// Eigener Name neben <see cref="WarehousePermissions"/> des Lagers.
/// </summary>
public static class CustomerStoragePermissions
{
    /// <summary>Präfix der Maske «Kundenlager» (<c>CustomerWarehouse</c>).</summary>
    public const string StoragePrefix = "warehouse.customerstorage";

    /// <summary>Kundenlager suchen, ansehen, drucken.</summary>
    public const string StorageView = StoragePrefix + ".view";

    /// <summary>Konto eröffnen, Buchungen, Auswahl, Speichern, Teilauslagerung, Konto schliessen und öffnen.</summary>
    public const string StorageEdit = StoragePrefix + ".edit";

    /// <summary>Präfix der Maske «Güter» (<c>CustomerGoods</c>).</summary>
    public const string GoodsPrefix = "warehouse.goods";

    /// <summary>Güter ansehen und drucken.</summary>
    public const string GoodsView = GoodsPrefix + ".view";

    /// <summary>Güter anlegen, ändern, transferieren.</summary>
    public const string GoodsEdit = GoodsPrefix + ".edit";

    /// <summary>Güter löschen.</summary>
    public const string GoodsDelete = GoodsPrefix + ".delete";

    /// <summary>Präfix der Maske «Kunden-Güter Buchungen korrigieren» (<c>CustomerGoodsCorrBooking</c>).</summary>
    public const string CorrectionsPrefix = "warehouse.goodscorrections";

    /// <summary>Korrektur laden.</summary>
    public const string CorrectionsView = CorrectionsPrefix + ".view";

    /// <summary>Korrektur speichern.</summary>
    public const string CorrectionsEdit = CorrectionsPrefix + ".edit";

    /// <summary>Administrator: alle Bereiche (A-KL-12).</summary>
    public const string Administrator = WarehousePermissions.Administrator;

    /// <summary>Verlangt das Recht.</summary>
    public static Result EnsurePermission(ICurrentUser user, string permission) => WarehousePermissions.EnsurePermission(user, permission);
}
