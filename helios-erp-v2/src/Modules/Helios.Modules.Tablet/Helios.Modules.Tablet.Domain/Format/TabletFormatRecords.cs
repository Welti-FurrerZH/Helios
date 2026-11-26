using System.Text;

namespace Helios.Modules.Tablet.Domain.Format;

// Fertige Datensätze der Hindateien (Entwurf 8.2). Alle Texte sind bereits gebildet; der Schreiber
// (ImportXmlWriter) wählt nur noch Attribute nach den Feldtabellen (XR-13) und schreibt Bytes.

/// <summary>Art einer Hindatei (Spalte <c>file_kind</c>, Entwurf 3.2).</summary>
public static class TabletFileKinds
{
    /// <summary>Auftrag (<c>Import_…</c>).</summary>
    public const int Order = 1;

    /// <summary>Mitarbeiterliste (<c>Userlist_…</c>).</summary>
    public const int Users = 2;

    /// <summary>Fahrzeugliste (<c>Vehicle_…</c>).</summary>
    public const int Vehicles = 3;

    /// <summary>Artikelliste (<c>Itemlist_…</c>).</summary>
    public const int Items = 4;

    /// <summary><c>true</c> für eine der vier Arten.</summary>
    public static bool IsValid(int fileKind) => fileKind is Order or Users or Vehicles or Items;

    /// <summary><c>true</c> für die drei Stammdatenlisten.</summary>
    public static bool IsMasterData(int fileKind) => fileKind is Users or Vehicles or Items;
}

/// <summary>Art einer Position (<c>POSTYPE_ID</c>).</summary>
public static class TabletPositionTypes
{
    /// <summary>Artikel (Material).</summary>
    public const int Item = 1;

    /// <summary>Person.</summary>
    public const int Person = 2;

    /// <summary>Fahrzeug.</summary>
    public const int Vehicle = 3;

    /// <summary><c>true</c> für eine der drei Arten.</summary>
    public static bool IsValid(int positionType) => positionType is Item or Person or Vehicle;
}

/// <summary>
/// Attribute der Wurzel <c>IMPORT</c> (2.3). XOR liest sie nicht; Benutzername und Passwort des
/// früheren Portals bleiben leer, ausser sie sind im Geheimnisspeicher gesetzt (XF-01).
/// </summary>
/// <param name="CompanyId"><c>comp_id</c> (<c>PortalCompanyId</c>).</param>
/// <param name="LoginName"><c>loginname</c>; Vorgabe leer.</param>
/// <param name="Password"><c>password</c>; Vorgabe leer. Erscheint nie in einem Text.</param>
public sealed record TabletFileHeader(uint CompanyId, string LoginName, string Password)
{
    /// <summary>Wurzel mit leeren Zugangsdaten (Vorgabe, XF-01).</summary>
    public static TabletFileHeader WithoutCredentials(uint companyId) => new(companyId, string.Empty, string.Empty);

    private bool PrintMembers(StringBuilder builder)
    {
        // Zugangsdaten erscheinen nie in einem Text (Protokoll, Fehlermeldung).
        builder.Append("CompanyId = ").Append(CompanyId)
            .Append(", LoginName = ").Append(string.IsNullOrEmpty(LoginName) ? "(leer)" : "***")
            .Append(", Password = ").Append(string.IsNullOrEmpty(Password) ? "(leer)" : "***");
        return true;
    }
}

/// <summary>Ein <c>ORDER</c> der Auftragsdatei (2.4). Leere Texte werden als <c>=""</c> geschrieben.</summary>
/// <param name="OrderId"><c>ORDER_ID</c> (<see cref="ExternalOrderId"/>).</param>
/// <param name="OrderDate"><c>ORDERDATE</c>: «Datum von» der Etappe, geschrieben als <c>yyyy-MM-dd</c>.</param>
/// <param name="PrincipalName1"><c>PRINCIPAL_NAME1</c> (<see cref="OrderFileMapping.PrincipalName1"/>).</param>
/// <param name="PrincipalName2"><c>PRINCIPAL_NAME2</c> (<see cref="OrderFileMapping.PrincipalName2"/>).</param>
/// <param name="LoadAddress">Erste Ladeadresse der Etappe; ohne sie fehlen die sechs Attribute <c>PRINCIPAL_STREET</c> bis <c>PRINCIPAL_CITY</c>.</param>
/// <param name="LeaderNumber"><c>VEHICLE_ID</c>: Personalnummer des Teamleiters, ohne führende Nullen.</param>
/// <param name="Notes"><c>NOTES</c> (<see cref="Notes.OrderNotesComposer"/>).</param>
/// <param name="CommissionId"><c>COMMISSION_ID</c>: Nummer des Dispositionsbereichs.</param>
/// <param name="ExternalOrderRef"><c>EXTERNALORDER_ID</c>: in XOR «Ihr Sachbearbeiter» (Name).</param>
/// <param name="Mail"><c>MAIL</c>: Zusatzfeld RTEXT2 in XOR.</param>
/// <param name="PickupNotes"><c>PICKUP_NOTES</c>: Dispositionstext des Teilauftrags in XOR.</param>
public sealed record TabletOrder(
    string OrderId,
    DateOnly OrderDate,
    string PrincipalName1,
    string PrincipalName2,
    TabletPrincipalAddress? LoadAddress,
    string LeaderNumber,
    string Notes,
    string CommissionId,
    string ExternalOrderRef,
    string Mail,
    string PickupNotes);

/// <summary>Adresse des Auftraggebers in XOR: die erste Ladeadresse der Etappe.</summary>
/// <param name="Street"><c>PRINCIPAL_STREET</c>.</param>
/// <param name="Zip"><c>PRINCIPAL_ZIP</c>.</param>
/// <param name="City"><c>PRINCIPAL_CITY</c>.</param>
/// <param name="Country"><c>PRINCIPAL_COUNTRY</c>, z. B. «CH».</param>
public sealed record TabletPrincipalAddress(string Street, string Zip, string City, string Country);

/// <summary>Ein <c>ORDER_SUPPLEMENT</c> (Dokument zum Herunterladen, XR-09).</summary>
public sealed record TabletOrderSupplement(string OrderId, string Id, string Value);

/// <summary>Eine <c>POSITION</c> der Auftragsdatei (2.4).</summary>
/// <param name="OrderId"><c>ORDER_ID</c>.</param>
/// <param name="PosId"><c>POS_ID</c>: laufend über alle Arten ab 1.</param>
/// <param name="PositionType"><c>POSTYPE_ID</c> (<see cref="TabletPositionTypes"/>).</param>
/// <param name="ItemId"><c>ITEM_ID</c>: Artikelschlüssel bzw. Schlüssel der Zuteilung; ohne Punkt.</param>
/// <param name="Description1"><c>DESCRIPTION1</c>.</param>
/// <param name="Description2"><c>DESCRIPTION2</c>: Personalnummer bzw. Fahrzeugschlüssel (Agentur plus 100000).</param>
/// <param name="Unit"><c>UNIT</c>.</param>
/// <param name="Quantity"><c>QUANTITY</c>.</param>
/// <param name="Free1"><c>FREE1</c>, z. B. Depot-Zeit von «HH:mm».</param>
/// <param name="Free2"><c>FREE2</c>.</param>
/// <param name="Notes"><c>NOTES</c>: bei Fahrzeugen die Vertragsart.</param>
public sealed record TabletPosition(
    string OrderId,
    int PosId,
    int PositionType,
    string ItemId,
    string Description1,
    string Description2,
    string Unit,
    decimal Quantity,
    string Free1,
    string Free2,
    string Notes);

/// <summary>Ein Auftrag mit seinen Zusätzen und Positionen; eine Datei je Etappe (XR-07).</summary>
public sealed record TabletOrderFile(
    TabletOrder Order,
    IReadOnlyList<TabletOrderSupplement> Supplements,
    IReadOnlyList<TabletPosition> Positions);

/// <summary>Ein <c>USER</c> der Mitarbeiterliste (2.5).</summary>
/// <param name="UserId"><c>USER_ID</c>: Personalnummer ohne führende Nullen.</param>
/// <param name="FirstName"><c>FIRSTNAME</c>; Agentur: Name der Agentur.</param>
/// <param name="LastName"><c>LASTNAME</c>.</param>
/// <param name="UserGroupId"><c>USERGROUP_ID</c>: Nummer des Bereichs.</param>
/// <param name="CommissionBase"><c>COMMISSION_BASE</c> (<see cref="UserFileMapping.CommissionBase"/>).</param>
/// <param name="Enabled"><c>ENABLED</c>: 1 aktiv, sonst 0.</param>
public sealed record TabletUser(string UserId, string FirstName, string LastName, string UserGroupId, string CommissionBase, bool Enabled);

/// <summary>Ein <c>VEHICLE</c> der Fahrzeugliste (2.5).</summary>
/// <param name="VehicleId"><c>VEHICLE_ID</c>: Fahrzeugschlüssel, Agenturfahrzeug ohne 100000.</param>
/// <param name="Name"><c>NAME</c>: Nummer, Leerzeichen, Bezeichnung.</param>
/// <param name="Sign"><c>SIGN</c>: Kontrollschild.</param>
/// <param name="VehicleTypeId"><c>VEHICLETYPE_ID</c>: Name der Funktion; ohne Wert übergeht XOR das Fahrzeug.</param>
/// <param name="UserGroupId"><c>USERGROUP_ID</c>: Nummer des Bereichs.</param>
/// <param name="Note"><c>NOTE</c>: Vertragsart (<see cref="VehicleFileMapping.ContractKind"/>).</param>
public sealed record TabletVehicle(string VehicleId, string Name, string Sign, string VehicleTypeId, string UserGroupId, string Note);

/// <summary>Ein <c>Artikelstamm</c> der Artikelliste (2.5).</summary>
/// <param name="ExternalKey"><c>ExtKeyArtikel</c>: Artikelschlüssel (4.4); Artikelnummer in XOR.</param>
/// <param name="Number"><c>Artikelnummer</c>.</param>
/// <param name="Description"><c>Bezeichnung</c> (<see cref="ItemFileMapping.Description"/>).</param>
/// <param name="Unit"><c>Mengeneinheit</c>.</param>
/// <param name="Group"><c>Gruppe</c>.</param>
public sealed record TabletItem(string ExternalKey, string Number, string Description, string Unit, string Group);
