using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Warehouse.Application.Wms.Reports;

// Listen des WMS («Lager-Auswertungen», Paket OL; Entwurf «WMS-Masken» 2.10, 4.9, 8.4). Die 16 Auswertungen ersetzen
// die Excel-Mappen im Ordner XS_Lager (XLS:146-241); jede ruft im Original eine Prozedur der WMS-Datenbank.

/// <summary>Die Auswertungen L01 bis L16 (Mappen des Originals, 2.10).</summary>
public enum WmsReportKind
{
    /// <summary>L01 «Abrechnungsliste» (<c>usp_WMS_ORDE_GetOrderStepsCost</c>).</summary>
    Billing = 1,

    /// <summary>L02 «Anzahl Paletten – Detail» (<c>usp_WMS_WARE_GetPalettePerCustomer</c>, «nein»).</summary>
    PalletsDetail = 2,

    /// <summary>L03 «Anzahl Paletten – Total»: «Paletten (Seriennummern)» heute.</summary>
    PalletsTotal = 3,

    /// <summary>L04 «Anzahl Paletten – Lagerort Total Datum»: Lauf der Bestandshistorie am Stichtag.</summary>
    PalletsByLocationAtDate = 4,

    /// <summary>L05 «Anzahl Paletten – Total Datum»: «Paletten (Lagerjournal)» am Stichtag.</summary>
    PalletsAtDate = 5,

    /// <summary>L06 «Artikel – Anzahl» am Stichtag.</summary>
    ItemCountAtDate = 6,

    /// <summary>L07 «Artikel – Auslagerungen».</summary>
    ItemsIssued = 7,

    /// <summary>L08 «Artikel – Einlagerungen».</summary>
    ItemsReceived = 8,

    /// <summary>L09 «Artikel – Entsorgung».</summary>
    ItemsDisposed = 9,

    /// <summary>L10 «Artikel – Falsche Umbuchungen» (offene Umlagerungen).</summary>
    OpenRelocations = 10,

    /// <summary>L11 «Artikel – Lagerumschlag».</summary>
    Turnover = 11,

    /// <summary>L12 «Artikel – Serien-Nr Auslagerung».</summary>
    SerialsIssued = 12,

    /// <summary>L13 «Artikel – Serien-Nr Status».</summary>
    SerialStatus = 13,

    /// <summary>L14 «Artikel – Serien-Nr».</summary>
    SerialList = 14,

    /// <summary>L15 «Lagerplatz-Information».</summary>
    BinInformation = 15,

    /// <summary>L16 «Reservierte Artikel».</summary>
    ReservedItems = 16,
}

/// <summary>Felder der Filterzeile; jede Auswertung nennt ihre.</summary>
public enum WmsReportFilterField
{
    /// <summary>Lagerkunde (Pflicht).</summary>
    Client = 1,

    /// <summary>«alle Lagerkunden» statt eines Lagerkunden (nur L15).</summary>
    AllClients = 2,

    /// <summary>Stichtag (nicht nach heute).</summary>
    Date = 3,

    /// <summary>Zeitraum von – bis.</summary>
    Period = 4,

    /// <summary>Auftragsnummer (frei).</summary>
    OrderNumber = 5,

    /// <summary>Anzeige alle / mit Auftrag / ohne Auftrag (L13).</summary>
    SerialOrderFilter = 6,

    /// <summary>Distanz des Preismodells (L01; leer = Vorgabe des Lagerkunden).</summary>
    Distance = 7,
}

/// <summary>Anzeige der Seriennummern in L13.</summary>
public enum WmsSerialOrderFilter
{
    /// <summary>Alle.</summary>
    All = 1,

    /// <summary>Letzte Bewegung mit Auftrag.</summary>
    WithOrder = 2,

    /// <summary>Letzte Bewegung ohne Auftrag.</summary>
    WithoutOrder = 3,
}

/// <summary>Art der Werte einer Spalte (Anzeige und Zahlenformat im Excel).</summary>
public enum WmsReportValueKind
{
    /// <summary>Text.</summary>
    Text = 1,

    /// <summary>Ganze Zahl.</summary>
    Integer = 2,

    /// <summary>Zahl mit zwei Stellen.</summary>
    Decimal = 3,

    /// <summary>Prozent (12.5 = 12.50 %).</summary>
    Percent = 4,

    /// <summary>Datum.</summary>
    Date = 5,

    /// <summary>Datum und Zeit (Ortszeit Zürich).</summary>
    DateTime = 6,
}

/// <summary>Filter einer Auswertung; welche Felder gelten, sagt die Definition.</summary>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="AllClients">Alle Lagerkunden (nur L15).</param>
/// <param name="Date">Stichtag.</param>
/// <param name="From">Zeitraum von.</param>
/// <param name="To">Zeitraum bis.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="SerialOrder">Anzeige in L13; leer = alle.</param>
/// <param name="DistanceId">Distanz des Preismodells (L01).</param>
public sealed record WmsReportFilter(
    Guid? ClientId,
    bool AllClients,
    DateOnly? Date,
    DateOnly? From,
    DateOnly? To,
    int? OrderNumber,
    WmsSerialOrderFilter? SerialOrder,
    Guid? DistanceId);

/// <summary>Spalte einer Auswertung.</summary>
/// <param name="Key">Schlüssel (camelCase; dynamische Spalten «step:‹Id›»).</param>
/// <param name="Header">Spaltenkopf.</param>
/// <param name="Kind">Art der Werte.</param>
/// <param name="WidthChars">Breite in Zeichen.</param>
public sealed record WmsReportColumnDto(string Key, string Header, WmsReportValueKind Kind, int WidthChars);

/// <summary>Definition einer Auswertung (Katalog <see cref="WmsReportCatalog"/>).</summary>
/// <param name="Kind">Art.</param>
/// <param name="Code">«L01» bis «L16».</param>
/// <param name="Title">Titel (Name der Mappe ohne Bindestriche).</param>
/// <param name="LegacyWorkbook">Mappe des Originals (Ordner <c>XS_Lager</c>).</param>
/// <param name="Filters">Felder der Filterzeile.</param>
/// <param name="Columns">Feste Spalten.</param>
/// <param name="HasDynamicColumns">Weitere Spalten je Ergebnis (L01: eine je Prozessschritt).</param>
/// <param name="Description">Kurzbeschreibung für die Maske.</param>
public sealed record WmsReportDefinitionDto(
    WmsReportKind Kind,
    string Code,
    string Title,
    string LegacyWorkbook,
    IReadOnlyList<WmsReportFilterField> Filters,
    IReadOnlyList<WmsReportColumnDto> Columns,
    bool HasDynamicColumns,
    string Description);

/// <summary>Eine Seite einer Auswertung.</summary>
/// <param name="Kind">Art.</param>
/// <param name="Columns">Spalten dieses Ergebnisses (mit dynamischen Spalten).</param>
/// <param name="Rows">Zeilen der Seite; Zellen in der Reihenfolge der Spalten.</param>
/// <param name="TotalCount">Zeilen insgesamt.</param>
/// <param name="Totals">Summenzeile über alle Zeilen; <c>null</c> = keine.</param>
/// <param name="Notes">Hinweise der Liste.</param>
public sealed record WmsReportPageDto(
    WmsReportKind Kind,
    IReadOnlyList<WmsReportColumnDto> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    int TotalCount,
    IReadOnlyList<object?>? Totals,
    IReadOnlyList<string> Notes);

/// <summary>Excel-Datei einer Auswertung.</summary>
/// <param name="Content">Inhalt (.xlsx).</param>
/// <param name="FileName">«‹Mappe›_‹Lagerkunde-Nr›_‹JJJJMMTT›.xlsx».</param>
/// <param name="RowCount">Zeilen der Tabelle (ohne Kopf und Summe).</param>
public sealed record WmsReportFile(byte[] Content, string FileName, int RowCount);

/// <summary>Ergebnis einer Auswertung (eine Seite der Zeilen, Summen über alle).</summary>
/// <param name="Columns">Spalten.</param>
/// <param name="Rows">Zeilen der verlangten Seite.</param>
/// <param name="TotalCount">Zeilen insgesamt.</param>
/// <param name="Totals">Summenzeile; <c>null</c> = keine.</param>
/// <param name="Notes">Hinweise.</param>
public sealed record WmsReportData(
    IReadOnlyList<WmsReportColumnDto> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    int TotalCount,
    IReadOnlyList<object?>? Totals,
    IReadOnlyList<string> Notes);

/// <summary>
/// Eine Auswertung (Umsetzung je Liste in <c>Infrastructure/Wms/Reports/Lists/L01…L16*.cs</c>). Prüft den Filter
/// (WR-M80), liest ohne Verfolgung und bricht mit <see cref="WmsReportRuleNames.TooManyRows"/> ab, wenn die Liste mehr
/// als <see cref="WmsReportSettings.MaxExportRows"/> Zeilen ergäbe. Rechte prüft der Aufrufer.
/// </summary>
public interface IWmsReport
{
    /// <summary>Art.</summary>
    WmsReportKind Kind { get; }

    /// <summary>Definition aus dem Katalog.</summary>
    WmsReportDefinitionDto Definition { get; }

    /// <summary>Rechnet die Auswertung und gibt die Zeilen <paramref name="skip"/> bis <paramref name="skip"/> + <paramref name="take"/> zurück.</summary>
    Task<Result<WmsReportData>> RunAsync(WmsReportFilter filter, int skip, int take, CancellationToken cancellationToken);
}

/// <summary>Recht der Listen (Masken-Präfix <c>warehouse.wms.reports</c>, WR-M97).</summary>
public static class WmsReportPermissions
{
    /// <summary>Listen anzeigen und als Excel laden (= <see cref="WmsPermissions.ReportsView"/> von Teil 1).</summary>
    public const string View = WmsPermissions.ReportsView;
}

/// <summary>Regelnamen der Fehler (WR-M80).</summary>
public static class WmsReportRuleNames
{
    /// <summary>Lagerkunde fehlt.</summary>
    public const string ClientRequired = "warehouse.wms.reports.client_required";

    /// <summary>Zeitraum oder Stichtag fehlt, «von» nach «bis», Auftragsnummer ungültig.</summary>
    public const string PeriodInvalid = "warehouse.wms.reports.period_invalid";

    /// <summary>Stichtag nach heute.</summary>
    public const string DateInFuture = "warehouse.wms.reports.date_in_future";

    /// <summary>Mehr Zeilen als <see cref="WmsReportSettings.MaxExportRows"/>.</summary>
    public const string TooManyRows = "warehouse.wms.reports.too_many_rows";

    /// <summary>Unbekannte Auswertung.</summary>
    public const string UnknownKind = "warehouse.wms.reports.unknown_kind";
}

/// <summary>
/// Einstellungen der Listen (Abschnitt <c>Helios:Warehouse:Wms:Desk:Reports</c>, Entwurf 3.4). Ohne Eintrag gelten die
/// Vorgaben; die Registrierung der Listen liest den Abschnitt aus der Konfiguration des Hosts und prüft ihn beim Start
/// (<c>WmsReportSettingsReader</c>).
/// </summary>
public sealed record WmsReportSettings
{
    /// <summary>Abschnitt in der Konfiguration.</summary>
    public const string SectionName = "Helios:Warehouse:Wms:Desk:Reports";

    /// <summary>Grösste Seite der Anzeige.</summary>
    public const int MaxPageSize = 1_000;

    /// <summary>Höchste erlaubte Zeilenzahl einer Liste.</summary>
    public const int MaxExportRowsLimit = 1_000_000;

    /// <summary>Kürzeste Frist der SQL-Befehle des Excel-Exports in Sekunden (die Vorgabe von Npgsql).</summary>
    public const int MinExportCommandTimeoutSeconds = 30;

    /// <summary>Längste Frist der SQL-Befehle des Excel-Exports in Sekunden (die längste Frist der Oberfläche, <c>maxApiTimeoutMs</c>).</summary>
    public const int MaxExportCommandTimeoutSeconds = 3_600;

    /// <summary>Die Vorgaben.</summary>
    public static WmsReportSettings Default { get; } = new();

    /// <summary>Höchstens so viele Zeilen zeigt und exportiert eine Liste; darüber «Bitte Filter einschränken».</summary>
    public int MaxExportRows { get; init; } = 100_000;

    /// <summary>Zeilen je Seite der Anzeige.</summary>
    public int PageSize { get; init; } = 100;

    /// <summary>
    /// Frist jedes SQL-Befehls des Excel-Exports in Sekunden (Abgleich N K8): Vorgabe 600 = die Frist, die die Maske
    /// «Lager-Auswertungen» auf den Export wartet (<c>wmsReportTimeoutMs</c>). Die Seite der Anzeige bleibt bei der
    /// Frist des Hosts (Npgsql: 30 s). Zulässig <see cref="MinExportCommandTimeoutSeconds"/> bis
    /// <see cref="MaxExportCommandTimeoutSeconds"/>.
    /// </summary>
    public int ExportCommandTimeoutSeconds { get; init; } = 600;
}

/// <summary>Die Definitionen aller Auswertungen.</summary>
public sealed record ListWmsReports : IQuery<IReadOnlyList<WmsReportDefinitionDto>>;

/// <summary>Eine Seite einer Auswertung (Anzeige auf dem Server geblättert).</summary>
/// <param name="Kind">Auswertung.</param>
/// <param name="Filter">Filter.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite; 0 = Vorgabe.</param>
public sealed record GetWmsReport(WmsReportKind Kind, WmsReportFilter Filter, int Page, int PageSize) : IQuery<WmsReportPageDto>;

/// <summary>Die ganze Auswertung als Excel-Datei (über <c>ISpreadsheetWriter</c>).</summary>
/// <param name="Kind">Auswertung.</param>
/// <param name="Filter">Filter.</param>
public sealed record ExportWmsReport(WmsReportKind Kind, WmsReportFilter Filter) : IQuery<WmsReportFile>;

/// <summary>
/// Lagerkunden zur Wahl in der Filterzeile: Jede Mappe ruft ihre Prozedur mit dem Lagerkunden als erstem Parameter
/// (Entwurf 2.10, <c>XLS:146-241</c>). Recht nur das der Listen (WR-M97), nicht das Leserecht der Maske «Lagerkunde»;
/// Sichtbereich wie die Listen (WR-M99); nicht gelöschte, nach Nummer, höchstens <see cref="MaxClients"/>.
/// </summary>
public sealed record ListWmsReportClients : IQuery<IReadOnlyList<WmsReportClientOptionDto>>
{
    /// <summary>Höchstens so viele Lagerkunden in der Auswahl.</summary>
    public const int MaxClients = 2_000;
}

/// <summary>Lagerkunde der Filterzeile.</summary>
/// <param name="Id">Lagerkunde.</param>
/// <param name="Number">Lagerkunden-Nr.</param>
/// <param name="Abbreviation">Kürzel.</param>
/// <param name="Name">Name.</param>
/// <param name="IsActive">Aktiv.</param>
public sealed record WmsReportClientOptionDto(Guid Id, int Number, string Abbreviation, string Name, bool IsActive);

/// <summary>Lesen der Lagerkunden für die Filterzeile (Umsetzung in der Infrastruktur, nur lesend).</summary>
public interface IWmsReportClients
{
    /// <summary>Nicht gelöschte Lagerkunden nach Nummer; <paramref name="visible"/> <c>null</c> = alle; höchstens <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<WmsReportClientOptionDto>> ListAsync(IReadOnlySet<Guid>? visible, int limit, CancellationToken cancellationToken);
}
