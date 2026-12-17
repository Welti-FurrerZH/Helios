using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Printing.Ports;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Application.Wms.Printing;

// Druck der WMS-Masken (Teil 2 «Masken und Auswertungen», Paket OD, Entwurf 4.12, 6.4, 8.3). Gebaut wird nur, was
// XS:Lager nachweislich benutzt (C-097): Lieferschein WMS (BLW/clsOrder.cs:1793), Seriennummer-Etikett und Infoblatt
// (RPW/dlgItemSelectPrintlist.cs:57-69, Aktionen 1 und 3), Lagerplatz-Etikette (RPT/LagerortEtikettenWMS.lbl). Das
// Artikelnummer-Etikett ist im Original nicht wählbar (FW-02) und entfällt.

/// <summary>Ein erzeugtes PDF mit Dateiname, Seitenzahl und Hinweisen.</summary>
public sealed record WmsPrintPdf(byte[] Content, string FileName, int PageCount, IReadOnlyList<string> Warnings);

// ---------------------------------------------------------------------------
// Lieferschein WMS
// ---------------------------------------------------------------------------

/// <summary>Variante der Vorlage «Lieferschein WMS» (WR-M51): aus der Maske oder als Bestätigung des Portals (Teil 4).</summary>
public enum WmsDeliveryNoteVariant
{
    /// <summary>Aus der Maske «Auftrag»: «Rüstschein», mit «in Disposition anzeigen» «Lieferschein».</summary>
    DeliveryNote = 1,

    /// <summary>Auftragsbestätigung des Portals.</summary>
    OrderConfirmation = 2,

    /// <summary>Reservationsbestätigung des Portals (Status 14).</summary>
    ReservationConfirmation = 3,

    /// <summary>Änderungsbestätigung des Portals.</summary>
    ChangeConfirmation = 4,
}

/// <summary>Lieferschein WMS einer Etappe drucken (WR-M47 bis WR-M59); mit <paramref name="StoreAtTask"/> an der Etappe ablegen (WR-M57).</summary>
public sealed record PrintWmsDeliveryNote(Guid OrderId, Guid TaskId, bool StoreAtTask) : ICommand<WmsDeliveryNoteResult>;

/// <summary>Ergebnis des Lieferscheins: PDF und Ablage (abgelegt, Dokument, Grund ohne Ablage).</summary>
public sealed record WmsDeliveryNoteResult(WmsPrintPdf Pdf, bool Stored, Guid? DocumentId, string? NotStoredReason);

/// <summary>
/// Quelle des Lieferscheins: Angaben des Auftrags (P-WD1), Texte des Lagerkunden und Zeilen (Teil 1,
/// <see cref="IWmsDeliveryNoteData"/>). Im Entwurf <c>WmsDeliveryNoteSource</c>; der Name ist in Teil 1 schon vergeben.
/// </summary>
public sealed record WmsDeliveryNotePaper(
    WmsTaskPaperFacts Task,
    WmsClientPaperFacts? Client,
    IReadOnlyList<WmsDeliveryNoteLine> Lines,
    string Language);

// ---------------------------------------------------------------------------
// Etiketten und Infoblatt
// ---------------------------------------------------------------------------

/// <summary>Seriennummer-Etiketten der gewählten Seriennummern (WR-M60); mit <paramref name="MarkPrinted"/> danach «gedruckt» setzen.</summary>
public sealed record PrintWmsSerialLabels(IReadOnlyList<Guid> SerialNumberIds, bool MarkPrinted) : ICommand<WmsPrintPdf>;

/// <summary>Lagerplatz-Etiketten des Orts und aller Fächer darunter (WR-M62).</summary>
public sealed record PrintWmsBinLabels(Guid LocationId) : IQuery<WmsPrintPdf>;

/// <summary>Infoblätter der Kundenartikel eines Lagerkunden (WR-M63); «mit Seriennummer» alle (<c>null</c>), ja, nein.</summary>
public sealed record PrintWmsItemInfoSheets(Guid ClientId, Guid? GroupId, Guid? ItemId, bool? WithSerialNumbers) : IQuery<WmsPrintPdf>;

/// <summary>Ein Seriennummer-Etikett.</summary>
public sealed record WmsSerialLabel(string SerialNumber, string ItemNumber, string ItemName, string ClientAbbreviation);

/// <summary>Eine Lagerplatz-Etikette: Platzcode und Ebene (zwei Zeichen nach dem ersten «-» des Fach-Kürzels).</summary>
public sealed record WmsBinLabel(string BinCode, string? Level);

/// <summary>Ein Infoblatt; <paramref name="Picture"/> ist das erste Bild des Kundenartikels (PNG oder JPEG), sonst leer.</summary>
public sealed record WmsInfoSheet(
    string ItemNumber,
    string ClientName,
    string ItemName,
    decimal? LengthCm,
    decimal? WidthCm,
    decimal? HeightCm,
    string Color,
    string Material,
    PrintImage? Picture);

/// <summary>Format eines Etiketts in Millimetern.</summary>
public sealed record WmsLabelSize(double WidthMm, double HeightMm);

/// <summary>
/// Einstellungen des Drucks (Abschnitt <c>Helios:Warehouse:Wms:Desk</c>, Entwurf 3.4; die Schlüssel <c>Reports:*</c> liest
/// OL in <c>WmsReportSettings</c>). Ohne Eintrag gelten die Vorgaben.
/// </summary>
/// <param name="SerialLabel">Seriennummer-Etikett (Vorgabe 100 × 50 mm, Annahme F-WM-1).</param>
/// <param name="BinLabel">Lagerplatz-Etikette (200 × 65 mm, <c>RPT/LagerortEtikettenWMS.lbl:495-496</c>).</param>
/// <param name="MaxLabelsPerPrint">Höchstens so viele Etiketten oder Infoblätter je Druck (WR-M65).</param>
/// <param name="StoreDeliveryNoteByDefault">Vorgabe «an der Etappe ablegen» (WR-M57).</param>
public sealed record WmsDeskSettings(WmsLabelSize SerialLabel, WmsLabelSize BinLabel, int MaxLabelsPerPrint, bool StoreDeliveryNoteByDefault)
{
    /// <summary>Abschnitt in der Konfiguration.</summary>
    public const string SectionName = "Helios:Warehouse:Wms:Desk";

    /// <summary>Kleinste Kante eines Etiketts (Grenze des Drucks: Seite mindestens 50 mm).</summary>
    public const double MinLabelMm = 50;

    /// <summary>Grösste Kante eines Etiketts.</summary>
    public const double MaxLabelMm = 420;

    /// <summary>Höchster einstellbarer Wert von <see cref="MaxLabelsPerPrint"/>.</summary>
    public const int MaxLabelsPerPrintLimit = 10_000;

    /// <summary>Die Vorgaben.</summary>
    public static WmsDeskSettings Default { get; } = new(new WmsLabelSize(100, 50), new WmsLabelSize(200, 65), 2_000, true);
}

/// <summary>Rechte des Drucks (WR-M97; Zeichenketten, kein Verweis auf das Modul Auftrag).</summary>
public static class WmsPrintPermissions
{
    /// <summary>Lieferschein WMS: Recht der Maske «Auftrag».</summary>
    public const string DeliveryNote = "order.orders.view";

    /// <summary>Etiketten und Infoblatt aus «Kundenartikel».</summary>
    public const string ItemsView = "warehouse.wms.items.view";

    /// <summary>«Gedruckt» setzen.</summary>
    public const string ItemsEdit = "warehouse.wms.items.edit";

    /// <summary>Lagerplatz-Etiketten.</summary>
    public const string StockView = "warehouse.stock.view";
}

/// <summary>Regelnamen der Fehler des Drucks.</summary>
public static class WmsPrintRuleNames
{
    /// <summary>Mehr Etiketten als <see cref="WmsDeskSettings.MaxLabelsPerPrint"/> (WR-M65).</summary>
    public const string TooManyLabels = "warehouse.wms.print.too_many_labels";

    /// <summary>Kein Fach mit vollständigem Platzcode (WR-M62).</summary>
    public const string NoBinsWithCode = "warehouse.wms.print.no_bins_with_code";

    /// <summary>Die Etappe gehört zu keinem Lagerauftrag des Auftrags (WR-M47).</summary>
    public const string TaskNotWms = "warehouse.wms.print.task_not_wms";

    /// <summary>Das Dokument lässt sich nicht drucken (Grenzen des Drucks, Bild, Zusammenfügen).</summary>
    public const string NotPrintable = "warehouse.wms.print.not_printable";

    /// <summary>Keine Etiketten: Alle gewählten Einträge sind nicht druckbar.</summary>
    public const string NothingToPrint = "warehouse.wms.print.nothing_to_print";

    /// <summary>Die Teile ergäben zusammen ein PDF über der Grenze des Zusammenfügens (50 MB).</summary>
    public const string TooLarge = "warehouse.wms.print.too_large";
}

/// <summary>Was der Druck kann (Oberfläche, <c>V</c> M-7).</summary>
public sealed record GetWmsDeskCapabilities : IQuery<WmsDeskCapabilitiesDto>;

/// <summary>
/// Fähigkeiten: Angaben des Auftrags für den Lieferschein (P-WD1), Dokumentablage (sonst Ersatz-Ablage von Teil 1),
/// Angaben des Auftrags für die Listen (Port von Teil 1), Vorgabe «an der Etappe ablegen».
/// </summary>
public sealed record WmsDeskCapabilitiesDto(bool PaperSource, bool DocumentArchive, bool OrderFacts, bool StoreDeliveryNoteByDefault);
