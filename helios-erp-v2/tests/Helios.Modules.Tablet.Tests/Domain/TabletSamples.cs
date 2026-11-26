using System.Text;
using Helios.Modules.Tablet.Domain.Format;

namespace Helios.Modules.Tablet.Tests.Domain;

/// <summary>
/// Beispieldaten und die Reihenfolgen der Attribute aus der Erhebung an der Ablage
/// (<c>output/xor-sync/struktur/ablage-erhebung.txt</c>, nur Struktur, keine Werte). Alle Namen und
/// Nummern hier sind erfunden.
/// </summary>
internal static class TabletSamples
{
    public const string ImportRootOrder = "noNamespaceSchemaLocation comp_id loginname password version";

    public const string OrderWithAddress =
        "ORDER_ID ORDERTYPE COMPLETE ORDERDATE TOUR_ID USERGROUP_ID PRINCIPAL_NAME1 PRINCIPAL_NAME2 PRINCIPAL_APP PRINCIPAL_POBOX "
        + "PRINCIPAL_STREET PRINCIPAL_HOUSENUMBER PRINCIPAL_COUNTRY PRINCIPAL_STATE PRINCIPAL_ZIP PRINCIPAL_CITY "
        + "PICKUP_NAME1 PICKUP_NAME2 PICKUP_APP PICKUP_POBOX PICKUP_STREET PICKUP_HOUSENUMBER PICKUP_COUNTRY PICKUP_ZIP PICKUP_STATE PICKUP_CITY "
        + "PICKUP_SIGNER PICKUP_SHORTNAME PICKUP_NOTES PICKUP_LONGITUDE PICKUP_LATITUDE DELIVERY_NAME1 DELIVERY_NAME2 DELIVERY_APP DELIVERY_POBOX "
        + "DELIVERY_STREET DELIVERY_HOUSENUMBER DELIVERY_COUNTRY DELIVERY_ZIP DELIVERY_STATE DELIVERY_CITY DELIVERY_SHORTNAME DELIVERY_NOTES "
        + "LONGITUDE LATITUDE VEHICLE_ID NOTES NEEDSIGN SIGNATURE LASTUSER_ID SIGNER SHORTNAME FREE1 FREE2 EXTERNALORDER_ID COMMISSION_ID "
        + "ADDRESS_ID PICKUP_ID DELIVERY_ID SUBCOMPANY ORDER_FENCE_NAME MAIL";

    public const string OrderWithoutAddress =
        "ORDER_ID ORDERTYPE COMPLETE ORDERDATE TOUR_ID USERGROUP_ID PRINCIPAL_NAME1 PRINCIPAL_NAME2 PRINCIPAL_APP PRINCIPAL_POBOX "
        + "PICKUP_NAME1 PICKUP_NAME2 PICKUP_APP PICKUP_POBOX PICKUP_STREET PICKUP_HOUSENUMBER PICKUP_COUNTRY PICKUP_ZIP PICKUP_STATE PICKUP_CITY "
        + "PICKUP_SIGNER PICKUP_SHORTNAME PICKUP_NOTES PICKUP_LONGITUDE PICKUP_LATITUDE DELIVERY_NAME1 DELIVERY_NAME2 DELIVERY_APP DELIVERY_POBOX "
        + "DELIVERY_STREET DELIVERY_HOUSENUMBER DELIVERY_COUNTRY DELIVERY_ZIP DELIVERY_STATE DELIVERY_CITY DELIVERY_SHORTNAME DELIVERY_NOTES "
        + "LONGITUDE LATITUDE VEHICLE_ID NOTES NEEDSIGN SIGNATURE LASTUSER_ID SIGNER SHORTNAME FREE1 FREE2 EXTERNALORDER_ID COMMISSION_ID "
        + "ADDRESS_ID PICKUP_ID DELIVERY_ID SUBCOMPANY ORDER_FENCE_NAME MAIL";

    public const string SupplementOrder = "ORDER_ID ID VALUE";

    public const string PositionOrder = "ORDER_ID POS_ID POSTYPE_ID ITEM_ID DESCRIPTION1 DESCRIPTION2 UNIT QUANTITY QUANTITY_REAL QUANTITY_GET ORDERNUMBER FREE1 FREE2 NOTES ACTION_TYPE";

    public const string UserOrder = "USER_ID FIRSTNAME LASTNAME COUNTRY LOGINNAME PW USERGROUP_ID EMPLOYEE_NUMBER LANG_ID ENABLED COMMISSION_BASE";

    public const string VehicleOrder = "VEHICLE_ID NAME SIGN VEHICLETYPE_ID VEHICLESTATUS_ID USERGROUP_ID NOTE";

    public const string ItemChildren = "ExtKeyArtikel Fahrzeugkennung Artikelnummer Bezeichnung Mengeneinheit Typ Gruppe";

    public const string OrderId = "300-00017-A2";

    public static TabletFileHeader Header => TabletFileHeader.WithoutCredentials(10_000_001);

    public static TabletOrder Order(bool withAddress = true, string notes = "Dossier-Nr.: 4711\r\nAuftrags-Nr.: 300-00017-A2") => new(
        OrderId,
        new DateOnly(2026, 11, 27),
        OrderFileMapping.PrincipalName1("Muster", "Hans", "12345", isOpportunitySlip: false),
        OrderFileMapping.PrincipalName2("4711", new TimeOnly(8, 30)),
        withAddress ? new TabletPrincipalAddress("Bahnhofstrasse 1", "8000", "Zürich", "CH") : null,
        "123456",
        notes,
        "300",
        "Sachbearbeiterin",
        "kontakt@example.invalid",
        "Bemerkung der Disposition");

    public static IReadOnlyList<TabletPosition> Positions() =>
    [
        new(OrderId, 1, TabletPositionTypes.Vehicle, "55501", "17 LKW", "17", "Std", 1m, "LKW gross", "ZH 1", VehicleFileMapping.Internal),
        new(OrderId, 2, TabletPositionTypes.Vehicle, "55502", "Agenturwagen", "100004", "Std", 1m, "", "", UserFileMapping.Agency),
        new(OrderId, 3, TabletPositionTypes.Person, "55503", "Chauffeur Muster, Hans", "123456", "Std", 1m, "07:00", "16:30", ""),
        new(OrderId, 4, TabletPositionTypes.Person, "55504", "Packer Beispiel, Eva", "234567", "Std", 1m, "07:00", "16:30", ""),
        new(OrderId, 5, TabletPositionTypes.Item, "901", "Umzugskarton (M)", "", "Stk", 12m, "", "", ""),
        new(OrderId, 6, TabletPositionTypes.Item, "902", "Packpapier (V)", "", "kg", 1.5m, "", "", ""),
    ];

    public static TabletOrderFile OrderFile(bool withAddress = true) =>
        new(Order(withAddress), [new TabletOrderSupplement(OrderId, "URL1", "https://dokumente.example.invalid/1")], Positions());

    public static IReadOnlyList<TabletUser> Users() =>
    [
        new("123456", "Hans", "Muster", "300", "Festangestellter", true),
        new("234567", "Eva", "Beispiel", "300", "Taglöhner", true),
        new("345678", "Agentur Nord", "Kurz", "301", UserFileMapping.Agency, false),
    ];

    public static IReadOnlyList<TabletVehicle> Vehicles() =>
    [
        new("17", VehicleFileMapping.Name(17, "LKW gross"), "ZH 1", "Lastwagen", "300", VehicleFileMapping.Internal),
        new("4", VehicleFileMapping.Name(4, "Agenturwagen"), "", "Lieferwagen", "301", UserFileMapping.Agency),
    ];

    public static IReadOnlyList<TabletItem> Items() =>
    [
        new("901", "1001", ItemFileMapping.Description("Umzugskarton", 3), "Stk", "Miete"),
        new("902", "1002", ItemFileMapping.Description("Packpapier", 1), "kg", "Verkauf"),
    ];

    public static string Text(byte[] bytes) => new UTF8Encoding(false).GetString(bytes);

    /// <summary>Eine Rückdatei wie XOR sie schreibt (UTF-8 mit Kennung, CR LF).</summary>
    public static byte[] ReturnFile(string body, bool withBom = true)
    {
        var text = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<EXPORT comp_id=\"10000001\" version=\"1\">\r\n" + body + "\r\n</EXPORT>";
        var bytes = Encoding.UTF8.GetBytes(text);
        return withBom ? [0xEF, 0xBB, 0xBF, .. bytes] : bytes;
    }
}
