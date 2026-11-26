using System.Globalization;

namespace Helios.Modules.Tablet.Domain.Format;

/// <summary>
/// Eine Zeile einer Feldtabelle (XR-13): Name des Attributs bzw. Kindelements, Quelle (Beschreibung
/// für Vergleich und Bericht), Höchstlänge und der Wert aus dem fertigen Datensatz. Die Reihenfolge
/// der Zeilen ist die Reihenfolge in der Datei (Erhebung an der Ablage, <c>ablage-erhebung.txt</c>).
/// Ein Wert <c>null</c> heisst: das Attribut fehlt; ein leerer Text wird als <c>=""</c> geschrieben.
/// </summary>
/// <typeparam name="T">Der Datensatz.</typeparam>
/// <param name="Name">Name in der Datei.</param>
/// <param name="Source">Herkunft im Nachbau und Befund der Erhebung (keine Werte).</param>
/// <param name="MaxLength">Höchstlänge in Zeichen; <c>null</c> ohne Grenze.</param>
/// <param name="Value">Wert aus dem Datensatz.</param>
public sealed record TabletFieldMap<T>(string Name, string Source, int? MaxLength, Func<T, string?> Value);

/// <summary>Feldtabelle der Wurzel <c>IMPORT</c> (2.3; Reihenfolge der Erhebung).</summary>
public static class ImportRootMapping
{
    /// <summary>Namensraum des Präfixes <c>xsi</c>.</summary>
    public const string XsiNamespace = "http://www.w3.org/2001/XMLSchema-instance";

    /// <summary>Namensraum des Präfixes <c>xsd</c> (schreibt <c>XmlSerializer</c> des Originals mit).</summary>
    public const string XsdNamespace = "http://www.w3.org/2001/XMLSchema";

    /// <summary>
    /// Attribute der Wurzel. Der erste Name trägt das Präfix <c>xsi</c>; die Erhebung zeigt ihn ohne
    /// Präfix. XOR liest die Wurzel nicht (<c>XM:146-150</c>).
    /// </summary>
    public static IReadOnlyList<TabletFieldMap<TabletFileHeader>> Root { get; } =
    [
        new("xsi:noNamespaceSchemaLocation", "fest «import.xsd» (Erhebung: Text bis 10)", null, _ => "import.xsd"),
        new("comp_id", "PortalCompanyId (Erhebung: 8 Ziffern)", null, h => h.CompanyId.ToString(CultureInfo.InvariantCulture)),
        new("loginname", "Geheimnis RootLoginName, Vorgabe leer (XF-01; heute gefüllt)", null, h => h.LoginName ?? string.Empty),
        new("password", "Geheimnis RootPassword, Vorgabe leer (XF-01; heute gefüllt)", null, h => h.Password ?? string.Empty),
        new("version", "fest 1", null, _ => "1"),
    ];
}

/// <summary>
/// Feldtabellen der Auftragsdatei (2.4): <c>ORDER</c>, <c>ORDER_SUPPLEMENT</c>, <c>POSITION</c> in der
/// Reihenfolge der Erhebung. Gegenüber dem Entwurf berichtigt durch die Erhebung: <c>ORDERDATE</c>
/// ohne Uhrzeit (10 Zeichen), <c>VEHICLE_ID</c> ohne führende Nullen, <c>PRINCIPAL_NAME1</c> ohne
/// Kürzung auf 40 (heute bis 255 Zeichen), <c>PICKUP_NOTES</c> und <c>EXTERNALORDER_ID</c> heute immer
/// gefüllt.
/// </summary>
public static class OrderFileMapping
{
    /// <summary>Vorsatz von <c>PRINCIPAL_NAME1</c> beim Gelegenheitsschein.</summary>
    public const string OpportunitySlipPrefix = "nicht Fix, ";

    /// <summary>Marke vor der Uhrzeit in <c>PRINCIPAL_NAME2</c>; XOR liest die fünf Zeichen nach «Zeit: » (<c>XM:610-618</c>).</summary>
    public const string TimeMarker = "Zeit:";

    /// <summary>Attribute des <c>ORDER</c>.</summary>
    public static IReadOnlyList<TabletFieldMap<TabletOrder>> Order { get; } =
    [
        new("ORDER_ID", "ExternalOrderId.Format(Auftrags-Nr., Etappen-Nr.)", ExternalOrderId.MaxLength, o => o.OrderId),
        new("ORDERTYPE", "fest 1", null, _ => "1"),
        new("COMPLETE", "fest 1", null, _ => "1"),
        new("ORDERDATE", "Datum von der Etappe, yyyy-MM-dd (Erhebung: iso-datum, 10 Zeichen)", null, o => TabletText.Date(o.OrderDate)),
        new("TOUR_ID", "leer", null, Empty),
        new("USERGROUP_ID", "leer", null, Empty),
        new("PRINCIPAL_NAME1", "[«nicht Fix, »] Name, Vorname (Debitor-Nr.) der Auftragsadresse; ungekürzt (Erhebung bis 255)", null, o => o.PrincipalName1),
        new("PRINCIPAL_NAME2", "Dossier-Nr. und « Zeit: HH:mm» der Kunden-Zeit von (Erhebung: Text bis 50)", null, o => o.PrincipalName2),
        new("PRINCIPAL_APP", "leer", null, Empty),
        new("PRINCIPAL_POBOX", "leer", null, Empty),
        new("PRINCIPAL_STREET", "Strasse der ersten Ladeadresse (40); fehlt ohne Ladeadresse", 40, o => o.LoadAddress?.Street),
        new("PRINCIPAL_HOUSENUMBER", "leer; fehlt ohne Ladeadresse", null, o => o.LoadAddress is null ? null : string.Empty),
        new("PRINCIPAL_COUNTRY", "Land der Ladeadresse, z. B. CH (Erhebung: Text bis 5); fehlt ohne Ladeadresse", 5, o => o.LoadAddress?.Country),
        new("PRINCIPAL_STATE", "leer; fehlt ohne Ladeadresse", null, o => o.LoadAddress is null ? null : string.Empty),
        new("PRINCIPAL_ZIP", "PLZ der Ladeadresse (10); fehlt ohne Ladeadresse", 10, o => o.LoadAddress?.Zip),
        new("PRINCIPAL_CITY", "Ort der Ladeadresse (40); fehlt ohne Ladeadresse", 40, o => o.LoadAddress?.City),
        new("PICKUP_NAME1", "leer", null, Empty),
        new("PICKUP_NAME2", "leer", null, Empty),
        new("PICKUP_APP", "leer", null, Empty),
        new("PICKUP_POBOX", "leer", null, Empty),
        new("PICKUP_STREET", "leer", null, Empty),
        new("PICKUP_HOUSENUMBER", "leer", null, Empty),
        new("PICKUP_COUNTRY", "leer", null, Empty),
        new("PICKUP_ZIP", "leer", null, Empty),
        new("PICKUP_STATE", "leer", null, Empty),
        new("PICKUP_CITY", "leer", null, Empty),
        new("PICKUP_SIGNER", "leer", null, Empty),
        new("PICKUP_SHORTNAME", "leer", null, Empty),
        new("PICKUP_NOTES", "Dispositionstext der Etappe (Annahme; Erhebung: immer gefüllt, bis 4000)", null, o => o.PickupNotes),
        new("PICKUP_LONGITUDE", "leer", null, Empty),
        new("PICKUP_LATITUDE", "leer", null, Empty),
        new("DELIVERY_NAME1", "leer", null, Empty),
        new("DELIVERY_NAME2", "leer", null, Empty),
        new("DELIVERY_APP", "leer", null, Empty),
        new("DELIVERY_POBOX", "leer", null, Empty),
        new("DELIVERY_STREET", "leer", null, Empty),
        new("DELIVERY_HOUSENUMBER", "leer", null, Empty),
        new("DELIVERY_COUNTRY", "leer", null, Empty),
        new("DELIVERY_ZIP", "leer", null, Empty),
        new("DELIVERY_STATE", "leer", null, Empty),
        new("DELIVERY_CITY", "leer", null, Empty),
        new("DELIVERY_SHORTNAME", "leer", null, Empty),
        new("DELIVERY_NOTES", "leer", null, Empty),
        new("LONGITUDE", "leer", null, Empty),
        new("LATITUDE", "leer", null, Empty),
        new("VEHICLE_ID", "Personalnummer des Teamleiters ohne führende Nullen (Erhebung: 4 bis 9 Ziffern)", null, o => o.LeaderNumber),
        new("NOTES", "OrderNotesComposer (Erhebung: auch über 4000 Zeichen)", null, o => o.Notes),
        new("NEEDSIGN", "fest 1", null, _ => "1"),
        new("SIGNATURE", "leer (Erhebung: heute gefüllt, Inhalt unbekannt; XOR liest es nicht)", null, Empty),
        new("LASTUSER_ID", "leer", null, Empty),
        new("SIGNER", "leer", null, Empty),
        new("SHORTNAME", "leer", null, Empty),
        new("FREE1", "leer", null, Empty),
        new("FREE2", "leer", null, Empty),
        new("EXTERNALORDER_ID", "Name des Sachbearbeiters (XOR: «Ihr Sachbearbeiter», XM:448; Erhebung: Text bis 20)", null, o => o.ExternalOrderRef),
        new("COMMISSION_ID", "Nummer des Dispositionsbereichs (Erhebung: 3 Ziffern)", null, o => o.CommissionId),
        new("ADDRESS_ID", "leer", null, Empty),
        new("PICKUP_ID", "leer", null, Empty),
        new("DELIVERY_ID", "leer", null, Empty),
        new("SUBCOMPANY", "leer", null, Empty),
        new("ORDER_FENCE_NAME", "leer", null, Empty),
        new("MAIL", "E-Mail des Auftragskontakts (Annahme; Erhebung: immer gefüllt)", null, o => o.Mail),
    ];

    /// <summary>Attribute des <c>ORDER_SUPPLEMENT</c>.</summary>
    public static IReadOnlyList<TabletFieldMap<TabletOrderSupplement>> Supplement { get; } =
    [
        new("ORDER_ID", "Kennung der Etappe", ExternalOrderId.MaxLength, s => s.OrderId),
        new("ID", "URL<n> (Erhebung: Text bis 5)", null, s => s.Id),
        new("VALUE", "Adresse des Dokuments (Erhebung: Text bis 100; XR-09)", null, s => s.Value),
    ];

    /// <summary>Attribute der <c>POSITION</c>.</summary>
    public static IReadOnlyList<TabletFieldMap<TabletPosition>> Position { get; } =
    [
        new("ORDER_ID", "Kennung der Etappe", ExternalOrderId.MaxLength, p => p.OrderId),
        new("POS_ID", "laufend ab 1 über alle Arten", null, p => p.PosId.ToString(CultureInfo.InvariantCulture)),
        new("POSTYPE_ID", "3 Fahrzeug, 2 Person, 1 Artikel (in dieser Reihenfolge)", null, p => p.PositionType.ToString(CultureInfo.InvariantCulture)),
        new("ITEM_ID", "Artikel: Artikelschlüssel; Person, Fahrzeug: Schlüssel der Zuteilung (Erhebung: Fahrzeug als Text bis 20)", null, p => p.ItemId),
        new("DESCRIPTION1", "Artikeltext bzw. Funktion und Name", null, p => p.Description1),
        new("DESCRIPTION2", "Person: Personalnummer; Fahrzeug: Fahrzeugschlüssel (Agentur plus 100000); Artikel: leer", null, p => p.Description2),
        new("UNIT", "Einheit (Erhebung: Text bis 5)", null, p => p.Unit),
        new("QUANTITY", "Menge mit Dezimalpunkt ohne nachgestellte Nullen", null, p => TabletText.Decimal(p.Quantity)),
        new("QUANTITY_REAL", "fest 0", null, _ => "0"),
        new("QUANTITY_GET", "fest 0", null, _ => "0"),
        new("ORDERNUMBER", "leer", null, Empty),
        new("FREE1", "Person: Depot-Zeit von HH:mm (Erhebung: Zeit, 5 Zeichen); Fahrzeug: Text", null, p => p.Free1),
        new("FREE2", "Person: Depot-Zeit bis HH:mm; Fahrzeug: Text bis 10", null, p => p.Free2),
        new("NOTES", "Fahrzeug: Vertragsart Intern/Partner/Agentur/Agentur-intern; sonst leer", null, p => p.Notes),
        new("ACTION_TYPE", "fest 0", null, _ => "0"),
    ];

    /// <summary>
    /// <c>PRINCIPAL_NAME1</c> wie <c>usp_ORDE_LL_InitOrderTaskAll</c> (149-159): beim Gelegenheitsschein
    /// «nicht Fix, », dann «Name, Vorname (Debitor-Nr.)».
    /// </summary>
    public static string PrincipalName1(string name, string firstName, string customerNumber, bool isOpportunitySlip)
    {
        var prefix = isOpportunitySlip ? OpportunitySlipPrefix : string.Empty;
        return string.Concat(prefix, name ?? string.Empty, ", ", firstName ?? string.Empty, " (", customerNumber ?? string.Empty, ")");
    }

    /// <summary>
    /// <c>PRINCIPAL_NAME2</c>: Dossier-Nr., bei bekannter Kunden-Zeit « Zeit: HH:mm». Ohne Zeit fehlt
    /// die Marke ganz: XOR schneidet fünf Zeichen nach «Zeit: » aus und bräche an einem zu kurzen Text
    /// die ganze Datei ab (<c>XM:610-618</c>).
    /// </summary>
    public static string PrincipalName2(string dossierNumber, TimeOnly? customerTimeFrom)
    {
        var dossier = dossierNumber ?? string.Empty;
        return customerTimeFrom is { } time
            ? string.Concat(dossier, " ", TimeMarker, " ", TabletText.Time(time))
            : dossier;
    }

    private static string? Empty<T>(T _) => string.Empty;
}

/// <summary>Feldtabelle der Mitarbeiterliste (2.5; Reihenfolge der Erhebung).</summary>
public static class UserFileMapping
{
    /// <summary>Text von <c>COMMISSION_BASE</c> für Agenturmitarbeiter.</summary>
    public const string Agency = "Agentur";

    /// <summary>Text von <c>COMMISSION_BASE</c> für interne Agenturmitarbeiter.</summary>
    public const string AgencyInternal = "Agentur-intern";

    /// <summary>Attribute des <c>USER</c>.</summary>
    public static IReadOnlyList<TabletFieldMap<TabletUser>> User { get; } =
    [
        new("USER_ID", "Personalnummer bzw. Nummer des Agenturmitarbeiters ohne führende Nullen", null, u => u.UserId),
        new("FIRSTNAME", "Vorname; Agentur: Name der Agentur (40)", 40, u => u.FirstName),
        new("LASTNAME", "Nachname (40)", 40, u => u.LastName),
        new("COUNTRY", "fest CH", null, _ => "CH"),
        new("LOGINNAME", "Personalnummer", null, u => u.UserId),
        new("PW", "leer (XF-02; heute gefüllt, XOR liest es nicht)", null, _ => string.Empty),
        new("USERGROUP_ID", "Nummer des Bereichs (Erhebung: 3 Ziffern)", null, u => u.UserGroupId),
        new("EMPLOYEE_NUMBER", "Personalnummer", null, u => u.UserId),
        new("LANG_ID", "fest DE", null, _ => "DE"),
        new("ENABLED", "1 aktiv, sonst 0", null, u => u.Enabled ? "1" : "0"),
        new("COMMISSION_BASE", "Art des Mitarbeiters als Text bzw. Agentur/Agentur-intern (Erhebung: Text bis 20)", null, u => u.CommissionBase),
    ];

    /// <summary>
    /// <c>COMMISSION_BASE</c>: bei Agenturmitarbeitern «Agentur» bzw. «Agentur-intern», sonst der Text der
    /// Art des Mitarbeiters (Typ 1012). XOR leitet daraus den Personaltyp ab (<c>XM:1292-1317</c>).
    /// </summary>
    public static string CommissionBase(bool isAgencyEmployee, bool isInternalAgency, string? employeeTypeText) =>
        isAgencyEmployee ? (isInternalAgency ? AgencyInternal : Agency) : employeeTypeText ?? string.Empty;
}

/// <summary>Feldtabelle der Fahrzeugliste (2.5; Reihenfolge der Erhebung).</summary>
public static class VehicleFileMapping
{
    /// <summary>Fahrzeugnummer, die ein Partnerfahrzeug kennzeichnet (Original).</summary>
    public const int PartnerVehicleNumber = 99999;

    /// <summary>Status jedes Fahrzeugs (2018 fest).</summary>
    public const string VehicleStatus = "100_OK";

    /// <summary>Vertragsart intern.</summary>
    public const string Internal = "Intern";

    /// <summary>Vertragsart Partner.</summary>
    public const string Partner = "Partner";

    /// <summary>Attribute des <c>VEHICLE</c>.</summary>
    public static IReadOnlyList<TabletFieldMap<TabletVehicle>> Vehicle { get; } =
    [
        new("VEHICLE_ID", "Fahrzeugschlüssel (4.4), Agenturfahrzeug ohne 100000 (Erhebung: bis 4 Ziffern)", null, v => v.VehicleId),
        new("NAME", "Nummer, Leerzeichen, Bezeichnung (Erhebung: Text bis 50)", null, v => v.Name),
        new("SIGN", "Kontrollschild", null, v => v.Sign),
        new("VEHICLETYPE_ID", "Name der Funktion des Fahrzeugs; ohne Wert übergeht XOR das Fahrzeug", null, v => v.VehicleTypeId),
        new("VEHICLESTATUS_ID", "fest 100_OK", null, _ => VehicleStatus),
        new("USERGROUP_ID", "Nummer des Bereichs", null, v => v.UserGroupId),
        new("NOTE", "Vertragsart Intern/Partner/Agentur/Agentur-intern", null, v => v.Note),
    ];

    /// <summary>
    /// Vertragsart (<c>NOTE</c> der Liste, <c>NOTES</c> der Fahrzeugposition): Agenturfahrzeug «Agentur»
    /// bzw. «Agentur-intern», Fahrzeugnummer 99999 «Partner», sonst «Intern».
    /// </summary>
    public static string ContractKind(bool isAgencyVehicle, bool isInternalAgency, int vehicleNumber) =>
        isAgencyVehicle
            ? (isInternalAgency ? UserFileMapping.AgencyInternal : UserFileMapping.Agency)
            : vehicleNumber == PartnerVehicleNumber ? Partner : Internal;

    /// <summary><c>NAME</c>: Nummer, Leerzeichen, Bezeichnung (Agentur: Nummer und Name).</summary>
    public static string Name(int number, string description) =>
        string.Concat(number.ToString(CultureInfo.InvariantCulture), " ", description ?? string.Empty).TrimEnd();
}

/// <summary>Feldtabelle der Artikelliste (2.5): Kindelemente je <c>Artikelstamm</c> in dieser Reihenfolge.</summary>
public static class ItemFileMapping
{
    /// <summary>Typ jedes Artikels (XOR: «ARTICLE» ergibt Art A).</summary>
    public const string ArticleType = "ARTICLE";

    /// <summary>Kindelemente des <c>Artikelstamm</c>.</summary>
    public static IReadOnlyList<TabletFieldMap<TabletItem>> Item { get; } =
    [
        new("ExtKeyArtikel", "Artikelschlüssel (4.4); Artikelnummer in XOR", null, i => i.ExternalKey),
        new("Fahrzeugkennung", "leer", null, _ => string.Empty),
        new("Artikelnummer", "Artikelnummer", null, i => i.Number),
        new("Bezeichnung", "Artikeltext Deutsch mit « (V)» bzw. « (M)»", null, i => i.Description),
        new("Mengeneinheit", "Text der Einheit (Erhebung: Text bis 10)", null, i => i.Unit),
        new("Typ", "fest ARTICLE", null, _ => ArticleType),
        new("Gruppe", "Gruppe des Artikels (Annahme; Erhebung: immer gefüllt, Text bis 10)", null, i => i.Group),
    ];

    /// <summary>
    /// <c>Bezeichnung</c> wie <c>usp_ITEM_GetItemListWithoutWarehouse</c> (78-86): Text, bei Gruppentyp 1
    /// « (V)», bei 3 « (M)».
    /// </summary>
    public static string Description(string text, int groupTypeNumber) =>
        string.Concat(text ?? string.Empty, groupTypeNumber switch
        {
            1 => " (V)",
            3 => " (M)",
            _ => string.Empty,
        });
}
