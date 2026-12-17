namespace Helios.Modules.Warehouse.Application.Wms.Reports;

/// <summary>Schlüssel der Spalten (gleich in allen Listen; Entwurf 8.4: nie «pallets», nie «occupiedBins»).</summary>
public static class WmsReportColumnKeys
{
    /// <summary>«Paletten (Seriennummern)» (L03, L04).</summary>
    public const string SerialPallets = "serialPallets";

    /// <summary>«Paletten (Lagerjournal)» (L05).</summary>
    public const string JournalPallets = "journalPallets";

    /// <summary>«Anzahl Lagerorte» (L04).</summary>
    public const string LocationCount = "locationCount";

    /// <summary>«Anzahl Artikel» (L04).</summary>
    public const string ItemCount = "itemCount";

    /// <summary>Artikelnummer.</summary>
    public const string ItemNumber = "itemNumber";

    /// <summary>Bezeichnung des Kundenartikels.</summary>
    public const string ItemName = "itemName";

    /// <summary>Lagerort (Pfad des Fachs).</summary>
    public const string Location = "location";

    /// <summary>Menge.</summary>
    public const string Quantity = "quantity";

    /// <summary>Davon Seriennummern (L06 bis L09; F-WM-2).</summary>
    public const string SerialCount = "serialCount";

    /// <summary>Lagerbestand, davon Seriennummern (L11; F-WM-2).</summary>
    public const string SerialStock = "serialStock";

    /// <summary>Auslagerungen, davon Seriennummern (L11; F-WM-2).</summary>
    public const string SerialIssued = "serialIssued";

    /// <summary>Seriennummer.</summary>
    public const string SerialNumber = "serialNumber";

    /// <summary>Asset-Nummer.</summary>
    public const string AssetNumber = "assetNumber";

    /// <summary>Zustand der Seriennummer.</summary>
    public const string State = "state";

    /// <summary>Auftragsnummer als Text «150-00123».</summary>
    public const string OrderNumber = "orderNumber";

    /// <summary>Auftragstitel.</summary>
    public const string OrderTitle = "orderTitle";

    /// <summary>Auftrag und Etappe «150-00123-M1».</summary>
    public const string OrderTask = "orderTask";

    /// <summary>Dossier-Nummer als Text wie <c>formatDossierNumber</c>.</summary>
    public const string DossierNumber = "dossierNumber";

    /// <summary>Bezeichnung der Etappe.</summary>
    public const string TaskName = "taskName";

    /// <summary>Datum der Etappe.</summary>
    public const string Date = "date";

    /// <summary>Gebäude (erste Lieferadresse).</summary>
    public const string Building = "building";

    /// <summary>Betrag.</summary>
    public const string Amount = "amount";

    /// <summary>Vorsatz der Schlüssel der Prozessschritte (L01): «step:‹Id›».</summary>
    public const string StepPrefix = "step:";

    /// <summary>Lagerbestand (L11).</summary>
    public const string Stock = "stock";

    /// <summary>Auslagerungen (L11).</summary>
    public const string Issued = "issued";

    /// <summary>Lagerumschlag in Prozent (L11).</summary>
    public const string Turnover = "turnover";

    /// <summary>Art der Journalzeile (L10).</summary>
    public const string Move = "move";

    /// <summary>Bemerkung.</summary>
    public const string Remarks = "remarks";

    /// <summary>Benutzer.</summary>
    public const string User = "user";

    /// <summary>Zeitpunkt.</summary>
    public const string CreatedAt = "createdAt";

    /// <summary>Lagerkunde.</summary>
    public const string Client = "client";

    /// <summary>Masse Breite/Länge/Höhe.</summary>
    public const string Dimensions = "dimensions";

    /// <summary>Farbe.</summary>
    public const string Color = "color";

    /// <summary>Material.</summary>
    public const string Material = "material";

    /// <summary>Reservierte Menge (L16).</summary>
    public const string Reserved = "reserved";

    /// <summary>Raum.</summary>
    public const string Room = "room";

    /// <summary>Auftragstyp.</summary>
    public const string LineType = "lineType";
}

/// <summary>
/// Die 16 Auswertungen (Entwurf 2.10, 4.9, 8.4): Code, Titel (Name der Mappe ohne Bindestriche), Mappe, Filter und
/// Spalten. Spaltenköpfe wie die Mappen mit berichtigten Schreibfehlern («Serien-Nr», «Artikel-Nr»; FW-20, FW-21); das
/// blosse Wort «Paletten» steht nie allein (WK WR-83).
/// </summary>
public static class WmsReportCatalog
{
    /// <summary>Hinweis der Liste L02 (WR-M82).</summary>
    public const string PalletsDetailNote =
        "Detail mit den Zuständen „an Lager“ und „an Lager über Auftrag“; die Zeilenzahl ist nicht die Zahl der Liste „Anzahl Paletten – Total“.";

    /// <summary>Hinweis der Liste L05 (WR-M85).</summary>
    public const string JournalPalletsNote = "Zählt das Lagerjournal und weicht von „Paletten (Seriennummern)“ ab.";

    private const string Folder = "XS_Lager\\";

    private static readonly WmsReportColumnDto ItemNumber = new(WmsReportColumnKeys.ItemNumber, "Artikelnummer", WmsReportValueKind.Text, 18);
    private static readonly WmsReportColumnDto ItemName = new(WmsReportColumnKeys.ItemName, "Artikelbezeichnung", WmsReportValueKind.Text, 40);
    private static readonly WmsReportColumnDto Quantity = new(WmsReportColumnKeys.Quantity, "Menge", WmsReportValueKind.Decimal, 12);
    private static readonly WmsReportColumnDto SerialCount = new(WmsReportColumnKeys.SerialCount, "davon Seriennummern", WmsReportValueKind.Integer, 20);

    private static readonly IReadOnlyList<WmsReportFilterField> ClientOnly = [WmsReportFilterField.Client];
    private static readonly IReadOnlyList<WmsReportFilterField> ClientDate = [WmsReportFilterField.Client, WmsReportFilterField.Date];
    private static readonly IReadOnlyList<WmsReportFilterField> ClientPeriod = [WmsReportFilterField.Client, WmsReportFilterField.Period];

    private static readonly IReadOnlyList<WmsReportDefinitionDto> Definitions =
    [
        new(
            WmsReportKind.Billing, "L01", "Abrechnungsliste", Folder + "Abrechnungsliste.xlsx",
            [WmsReportFilterField.Client, WmsReportFilterField.Period, WmsReportFilterField.Distance],
            [
                new(WmsReportColumnKeys.OrderTask, "Auftrag", WmsReportValueKind.Text, 14),
                new(WmsReportColumnKeys.OrderTitle, "Titel", WmsReportValueKind.Text, 40),
                new(WmsReportColumnKeys.Building, "Gebäude", WmsReportValueKind.Text, 30),
                new(WmsReportColumnKeys.Date, "Datum", WmsReportValueKind.Date, 12),
                new(WmsReportColumnKeys.Amount, "Betrag", WmsReportValueKind.Decimal, 14),
            ],
            true,
            "Etappen des Lagerkunden im Zeitraum («in Disposition anzeigen»), je Prozessschritt die Menge, dazu der Betrag nach dem Preismodell."),
        new(
            WmsReportKind.PalletsDetail, "L02", "Anzahl Paletten – Detail", Folder + "Anzahl-Paletten-Detail.xlsx",
            ClientOnly,
            [ItemNumber, ItemName, new(WmsReportColumnKeys.Location, "Lagerort", WmsReportValueKind.Text, 40), new(WmsReportColumnKeys.Quantity, "Menge", WmsReportValueKind.Integer, 10)],
            false,
            "Seriennummern „an Lager“ und „an Lager über Auftrag“ je Kundenartikel und Fach, ohne Zubehör."),
        new(
            WmsReportKind.PalletsTotal, "L03", "Anzahl Paletten – Total", Folder + "Anzahl-Paletten-Total.xlsx",
            ClientOnly,
            [new(WmsReportColumnKeys.SerialPallets, "Paletten (Seriennummern)", WmsReportValueKind.Integer, 24)],
            false,
            "„Paletten (Seriennummern)“ auf den heutigen Stand, gezählt wie der Nachtlauf."),
        new(
            WmsReportKind.PalletsByLocationAtDate, "L04", "Anzahl Paletten – Lagerort Total Datum", Folder + "Anzahl-Paletten-Lagerort-Total-Datum.xlsx",
            ClientDate,
            [
                new(WmsReportColumnKeys.LocationCount, "Anzahl Lagerorte", WmsReportValueKind.Integer, 16),
                new(WmsReportColumnKeys.SerialPallets, "Paletten (Seriennummern)", WmsReportValueKind.Integer, 24),
                new(WmsReportColumnKeys.ItemCount, "Anzahl Artikel", WmsReportValueKind.Integer, 16),
            ],
            false,
            "Lauf der Bestandshistorie am Stichtag."),
        new(
            WmsReportKind.PalletsAtDate, "L05", "Anzahl Paletten – Total Datum", Folder + "Anzahl-Paletten-Total-Datum.xlsx",
            ClientDate,
            [new(WmsReportColumnKeys.JournalPallets, "Paletten (Lagerjournal)", WmsReportValueKind.Integer, 24)],
            false,
            "„Paletten (Lagerjournal)“ am Ende des Stichtags aus den Bewegungen."),
        new(
            WmsReportKind.ItemCountAtDate, "L06", "Artikel – Anzahl", Folder + "Artikel-Anzahl.xlsx",
            ClientDate,
            [ItemNumber, ItemName, Quantity, SerialCount],
            false,
            "Bestand je Kundenartikel am Ende des Stichtags, ohne Zubehör."),
        new(
            WmsReportKind.ItemsIssued, "L07", "Artikel – Auslagerungen", Folder + "Artikel-Auslagerungen.xlsx",
            ClientPeriod,
            [ItemNumber, ItemName, Quantity, SerialCount],
            false,
            "Auslagerungen und Entsorgungen im Zeitraum je Kundenartikel, ohne Zubehör."),
        new(
            WmsReportKind.ItemsReceived, "L08", "Artikel – Einlagerungen", Folder + "Artikel-Einlagerungen.xlsx",
            ClientPeriod,
            [ItemNumber, ItemName, Quantity, SerialCount],
            false,
            "Einlagerungen im Zeitraum je Kundenartikel, ohne Zubehör."),
        new(
            WmsReportKind.ItemsDisposed, "L09", "Artikel – Entsorgung", Folder + "Artikel-Entsorgung.xlsx",
            ClientPeriod,
            [ItemNumber, ItemName, Quantity, SerialCount],
            false,
            "Entsorgungen im Zeitraum je Kundenartikel, ohne Zubehör."),
        new(
            WmsReportKind.OpenRelocations, "L10", "Artikel – Falsche Umbuchungen", Folder + "Artikel-FalscheUmbuchungen.xlsx",
            ClientOnly,
            [
                new(WmsReportColumnKeys.SerialNumber, "Serien-Nr", WmsReportValueKind.Text, 20),
                new(WmsReportColumnKeys.ItemNumber, "Artikel-Nr", WmsReportValueKind.Text, 18),
                new(WmsReportColumnKeys.ItemName, "Artikelbezeichnung", WmsReportValueKind.Text, 36),
                new(WmsReportColumnKeys.OrderTask, "Auftrag", WmsReportValueKind.Text, 14),
                new(WmsReportColumnKeys.Location, "Lagerort", WmsReportValueKind.Text, 36),
                new(WmsReportColumnKeys.Move, "Art", WmsReportValueKind.Text, 12),
                new(WmsReportColumnKeys.State, "Zustand", WmsReportValueKind.Text, 16),
                new(WmsReportColumnKeys.Remarks, "Bemerkung", WmsReportValueKind.Text, 30),
                new(WmsReportColumnKeys.User, "Benutzer", WmsReportValueKind.Text, 20),
                new(WmsReportColumnKeys.CreatedAt, "Zeitpunkt", WmsReportValueKind.DateTime, 18),
            ],
            false,
            "Seriennummern mit offener Umlagerung (ungerade Zahl Umlagerungsbuchungen oder Zustand „Umlagerung“) mit allen Journalzeilen."),
        new(
            WmsReportKind.Turnover, "L11", "Artikel – Lagerumschlag", Folder + "Artikel-Lagerumschlag.xlsx",
            ClientPeriod,
            [
                ItemNumber,
                ItemName,
                new(WmsReportColumnKeys.Stock, "Lagerbestand", WmsReportValueKind.Decimal, 14),
                new(WmsReportColumnKeys.SerialStock, "Bestand davon Seriennummern", WmsReportValueKind.Decimal, 28),
                new(WmsReportColumnKeys.Issued, "Auslagerungen", WmsReportValueKind.Decimal, 14),
                new(WmsReportColumnKeys.SerialIssued, "Auslagerungen davon Seriennummern", WmsReportValueKind.Decimal, 34),
                new(WmsReportColumnKeys.Turnover, "Lagerumschlag (%)", WmsReportValueKind.Percent, 18),
            ],
            false,
            "Bestand am Tag vor „von“, Auslagerungen im Zeitraum und Umschlag = Auslagerungen ÷ Bestand × 100."),
        new(
            WmsReportKind.SerialsIssued, "L12", "Artikel – Serien-Nr Auslagerung", Folder + "Artikel-Serien-Nr-Auslagerung.xlsx",
            [WmsReportFilterField.Client, WmsReportFilterField.Period, WmsReportFilterField.OrderNumber],
            [
                new(WmsReportColumnKeys.DossierNumber, "Dossier-Nr", WmsReportValueKind.Text, 14),
                new(WmsReportColumnKeys.OrderNumber, "Auftrag-Nr", WmsReportValueKind.Text, 12),
                new(WmsReportColumnKeys.TaskName, "Bezeichnung", WmsReportValueKind.Text, 30),
                new(WmsReportColumnKeys.Date, "Datum", WmsReportValueKind.Date, 12),
                new(WmsReportColumnKeys.ItemName, "Artikel", WmsReportValueKind.Text, 36),
                new(WmsReportColumnKeys.ItemNumber, "Artikel-Nr", WmsReportValueKind.Text, 18),
                new(WmsReportColumnKeys.SerialNumber, "Serien-Nr", WmsReportValueKind.Text, 20),
                new(WmsReportColumnKeys.AssetNumber, "Asset-Nr", WmsReportValueKind.Text, 16),
            ],
            false,
            "Auslagerungen der Seriennummern auf Auftrag mit Etappendatum im Zeitraum."),
        new(
            WmsReportKind.SerialStatus, "L13", "Artikel – Serien-Nr Status", Folder + "Artikel-Serien-Nr-Status.xlsx",
            [WmsReportFilterField.Client, WmsReportFilterField.OrderNumber, WmsReportFilterField.SerialOrderFilter],
            [
                new(WmsReportColumnKeys.ItemName, "Artikel", WmsReportValueKind.Text, 36),
                new(WmsReportColumnKeys.ItemNumber, "Artikel-Nr", WmsReportValueKind.Text, 18),
                new(WmsReportColumnKeys.SerialNumber, "Serien-Nr", WmsReportValueKind.Text, 20),
                new(WmsReportColumnKeys.AssetNumber, "Asset-Nr", WmsReportValueKind.Text, 16),
                new(WmsReportColumnKeys.State, "Status", WmsReportValueKind.Text, 18),
                new(WmsReportColumnKeys.OrderNumber, "Auftrag", WmsReportValueKind.Text, 12),
                new(WmsReportColumnKeys.TaskName, "Bezeichnung", WmsReportValueKind.Text, 30),
                new(WmsReportColumnKeys.Date, "Datum", WmsReportValueKind.Date, 12),
            ],
            false,
            "Je Seriennummer die letzte Ein- oder Auslagerung."),
        new(
            WmsReportKind.SerialList, "L14", "Artikel – Serien-Nr", Folder + "Artikel-Serien-Nr.xlsx",
            ClientOnly,
            [
                ItemNumber,
                ItemName,
                new(WmsReportColumnKeys.SerialNumber, "Serien-Nr.", WmsReportValueKind.Text, 20),
                new(WmsReportColumnKeys.State, "Status", WmsReportValueKind.Text, 18),
                Quantity,
            ],
            false,
            "Alle Seriennummern (Menge 1) und die Mengenartikel mit Bestand."),
        new(
            WmsReportKind.BinInformation, "L15", "Lagerplatz-Information", Folder + "Lagerplatz-Information.xlsx",
            [WmsReportFilterField.Client, WmsReportFilterField.AllClients],
            [
                new(WmsReportColumnKeys.Location, "Lagerort", WmsReportValueKind.Text, 36),
                new(WmsReportColumnKeys.ItemNumber, "Artikel-Nr", WmsReportValueKind.Text, 18),
                new(WmsReportColumnKeys.SerialNumber, "Serien-Nr.", WmsReportValueKind.Text, 20),
                new(WmsReportColumnKeys.ItemName, "Bezeichnung", WmsReportValueKind.Text, 36),
                new(WmsReportColumnKeys.Client, "Lagerkunde", WmsReportValueKind.Text, 28),
                new(WmsReportColumnKeys.Dimensions, "b/l/h", WmsReportValueKind.Text, 16),
                new(WmsReportColumnKeys.Color, "Farbe", WmsReportValueKind.Text, 14),
                new(WmsReportColumnKeys.Material, "Material", WmsReportValueKind.Text, 14),
            ],
            false,
            "Seriennummern an Lager mit Fach; ein Lagerkunde oder alle."),
        new(
            WmsReportKind.ReservedItems, "L16", "Reservierte Artikel", Folder + "Reservierte-Artikel.xlsx",
            ClientOnly,
            [
                new(WmsReportColumnKeys.OrderNumber, "Auftrags-Nr.", WmsReportValueKind.Text, 12),
                new(WmsReportColumnKeys.OrderTitle, "Auftragstitel", WmsReportValueKind.Text, 36),
                new(WmsReportColumnKeys.ItemNumber, "Artikel-Nr.", WmsReportValueKind.Text, 18),
                new(WmsReportColumnKeys.ItemName, "Artikel", WmsReportValueKind.Text, 36),
                new(WmsReportColumnKeys.Reserved, "Reservierte Menge", WmsReportValueKind.Decimal, 18),
                new(WmsReportColumnKeys.Room, "Raum", WmsReportValueKind.Text, 16),
                new(WmsReportColumnKeys.LineType, "Auftragstyp", WmsReportValueKind.Text, 18),
            ],
            false,
            "Offene Auslagerungs-Zeilen (Menge minus Liefermenge) nicht abgeschlossener, nicht gelöschter Aufträge."),
    ];

    private static readonly IReadOnlyDictionary<WmsReportKind, WmsReportDefinitionDto> ByKind = Definitions.ToDictionary(definition => definition.Kind);

    /// <summary>Alle Definitionen in der Reihenfolge L01 bis L16.</summary>
    public static IReadOnlyList<WmsReportDefinitionDto> All => Definitions;

    /// <summary>Die Definition; <c>null</c> bei einer unbekannten Art.</summary>
    public static WmsReportDefinitionDto? Find(WmsReportKind kind) => ByKind.GetValueOrDefault(kind);

    /// <summary>Die Definition einer bekannten Art.</summary>
    public static WmsReportDefinitionDto Get(WmsReportKind kind) =>
        Find(kind) ?? throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Auswertung des WMS.");
}
