using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Application.Wms.Reports;

/// <summary>
/// Einordnung einer Bewegung für die Listen L06 bis L11 (Zugang, Abgang, Umlagerung, Korrektur). Helios bucht
/// Umlagerungen über zwei Buchungen mit den Journalbewegungen «Ausgang» und «Eingang» (WK WR-46); das Original schrieb
/// dafür die Bewegung 3. Die Art der Buchung trennt deshalb, was die Bewegung allein nicht trennt. Umlagerungen und
/// Korrekturen sind keine Bewegungen der Listen L07 bis L09; Korrekturen ändern nur den Bestand (L06, Bestand in L11).
/// </summary>
public enum WmsFlowClass
{
    /// <summary>Zählt nicht (Erfassen, Angleichen, Umlagerung in einem Schritt, unbekannt).</summary>
    None = 0,

    /// <summary>Einlagerung (frei oder auf Auftrag).</summary>
    Receipt = 1,

    /// <summary>Auslagerung (an den Kunden).</summary>
    Issue = 2,

    /// <summary>Entsorgung.</summary>
    Disposal = 3,

    /// <summary>Umlagerung, Ausgang (Helios).</summary>
    RelocationOut = 4,

    /// <summary>Umlagerung, Eingang (Helios).</summary>
    RelocationIn = 5,

    /// <summary>Umlagerung des Originals (Bewegung 3, eine Seite).</summary>
    LegacyRelocation = 6,

    /// <summary>Korrektur in den Bestand (Angleichung Art 9 «Eingang», Inventur-Zugang eines Mengenartikels).</summary>
    CorrectionIn = 7,

    /// <summary>Korrektur aus dem Bestand (Angleichung Art 9 «Ausgang», Inventur-Abgang eines Mengenartikels).</summary>
    CorrectionOut = 8,
}

/// <summary>Reine Regeln der Listen (Entwurf 4.12; WR-M80 bis WR-M96).</summary>
public static class WmsReportRules
{
    /// <summary>Platzhalter für einen Lagerumschlag ohne Bestand (WR-M91).</summary>
    public const string NoTurnover = "–";

    /// <summary>Teil des Dateinamens, wenn L15 alle Lagerkunden zeigt.</summary>
    public const string AllClientsFilePart = "alle";

    private static readonly CultureInfo Swiss = CultureInfo.GetCultureInfo("de-CH");

    /// <summary>
    /// Lagerumschlag in Prozent (WR-M91): Auslagerungen ÷ Bestand × 100, kaufmännisch auf zwei Stellen; ohne Bestand
    /// <c>null</c> (das Original teilte durch 0, FW-17).
    /// </summary>
    public static decimal? Turnover(decimal stock, decimal issued) =>
        stock == 0m ? null : Math.Round(issued / stock * 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Offene Umlagerung (WR-M90): ungerade Zahl der Umlagerungsbuchungen einer Seriennummer
    /// (<c>usp_WMS_WARE_GetWrongRelocation.sql:26-36</c>) oder Zustand 7 «Umlagerung».
    /// </summary>
    public static bool HasOpenRelocation(int relocationEntries, int status) =>
        relocationEntries % 2 != 0 || status == (int)SerialState.InTransit;

    /// <summary>
    /// Einordnung einer Zeile des Seriennummer-Journals. Mit bekannter Buchung (Helios) nach deren Art; sonst
    /// (übernommene Zeilen) wie die Prozeduren des Originals: Bewegung 1 mit Zustand 1 oder 2 = Einlagerung, Bewegung 2
    /// mit Zustand 3 = Auslagerung, mit Zustand 4 = Entsorgung, Bewegung 3 = Umlagerung
    /// (<c>usp_WMS_ITEM_GetItemMoveIn.sql</c>, <c>…MoveOut.sql</c>, <c>…MoveOutRemoval.sql</c>). Die Angleichung an den
    /// Bestand (Art 9, WR-97, C-097 Q-WK-8) ist eine Korrektur: «Eingang» +1, «Ausgang» −1 im Bestand, aber weder
    /// Ein- noch Auslagerung noch Entsorgung.
    /// </summary>
    public static WmsFlowClass ClassifySerialJournal(SerialMove move, SerialState state, WmsBookingKind? bookingKind) =>
        bookingKind switch
        {
            WmsBookingKind.AlignStock => move switch
            {
                SerialMove.Inbound => WmsFlowClass.CorrectionIn,
                SerialMove.Outbound => WmsFlowClass.CorrectionOut,
                _ => WmsFlowClass.None,
            },
            { } kind => OfBooking(kind),
            null => move switch
            {
                SerialMove.Inbound when state is SerialState.InStock or SerialState.InStockReturned => WmsFlowClass.Receipt,
                SerialMove.Outbound when state == SerialState.Issued => WmsFlowClass.Issue,
                SerialMove.Outbound when state == SerialState.Disposed => WmsFlowClass.Disposal,
                SerialMove.Relocation => WmsFlowClass.LegacyRelocation,
                _ => WmsFlowClass.None,
            },
        };

    /// <summary>
    /// Einordnung einer Lagerbewegung eines Mengenartikels. Mit bekannter WMS-Buchung nach deren Art; eine Korrektur aus
    /// der Inventur (Herkunft 3, R-L44) zählt nur im Bestand; sonst Zugang = Einlagerung, Abgang = Auslagerung, ausser die
    /// Bewegung ist eine übernommene einseitige Umlagerung (Text «Umlagerung Ausgang» bzw. «Umlagerung Eingang», WK
    /// A-WK-05); Umlagerung mit Quelle und Ziel zählt nicht.
    /// </summary>
    public static WmsFlowClass ClassifyMovement(
        StockMovementKind kind,
        WmsBookingKind? bookingKind,
        bool relocationOutText,
        bool relocationInText,
        bool inventoryCorrection = false)
    {
        if (bookingKind is { } booking)
        {
            return OfBooking(booking);
        }

        if (inventoryCorrection)
        {
            return kind switch
            {
                StockMovementKind.Inbound => WmsFlowClass.CorrectionIn,
                StockMovementKind.Outbound => WmsFlowClass.CorrectionOut,
                _ => WmsFlowClass.None,
            };
        }

        return kind switch
        {
            StockMovementKind.Inbound => relocationInText ? WmsFlowClass.RelocationIn : WmsFlowClass.Receipt,
            StockMovementKind.Outbound => relocationOutText ? WmsFlowClass.RelocationOut : WmsFlowClass.Issue,
            _ => WmsFlowClass.None,
        };
    }

    /// <summary>
    /// Wirkung einer Journalzeile einer Seriennummer auf den Bestand am Stichtag (WR-M86, WR-M91): Einlagerung und
    /// Korrektur hinein +1, Auslagerung, Entsorgung und Korrektur hinaus −1. Umlagerungen ändern den Bestand je
    /// Kundenartikel nicht: die des Originals (Bewegung 3) wie dort (<c>usp_WMS_WARE_GetPalettePerCustomerDate.sql:46-96</c>),
    /// die zwei Schritte von Helios ebenso, damit ein Stück in offener Umlagerung (Zustand 7) weiter zählt.
    /// </summary>
    public static int SerialStockDelta(WmsFlowClass flow) => flow switch
    {
        WmsFlowClass.Receipt or WmsFlowClass.CorrectionIn => 1,
        WmsFlowClass.Issue or WmsFlowClass.Disposal or WmsFlowClass.CorrectionOut => -1,
        _ => 0,
    };

    /// <summary>
    /// Wirkung einer Lagerbewegung auf den Bestand je Kundenartikel: Zugang +, Abgang −, Umlagerung mit Quelle und Ziel 0;
    /// die Seiten einer Umlagerung in zwei Schritten (WMS-Buchung oder Text, A-WK-05) ebenfalls 0, wie bei den
    /// Seriennummern (<see cref="SerialStockDelta"/>).
    /// </summary>
    public static decimal MovementStockDelta(StockMovementKind kind, decimal quantity, WmsFlowClass flow = WmsFlowClass.None) =>
        flow is WmsFlowClass.RelocationOut or WmsFlowClass.RelocationIn
            ? 0m
            : kind switch
            {
                StockMovementKind.Inbound => quantity,
                StockMovementKind.Outbound => -quantity,
                _ => 0m,
            };

    /// <summary>
    /// Prüft den Filter (WR-M80) gegen die Felder der Auswertung und gibt ihn bereinigt zurück: Lagerkunde Pflicht (ausser
    /// L15 mit «alle»), Stichtag vorhanden und nicht nach heute, Zeitraum vorhanden mit «von» ≤ «bis», Auftragsnummer &gt; 0,
    /// Anzeige ohne Wahl = alle. Felder, die die Auswertung nicht kennt, werden geleert.
    /// </summary>
    public static Result<WmsReportFilter> ValidateFilter(WmsReportDefinitionDto definition, WmsReportFilter? filter, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var input = filter ?? new WmsReportFilter(null, false, null, null, null, null, null, null);
        bool Has(WmsReportFilterField field) => definition.Filters.Contains(field);

        var allClients = Has(WmsReportFilterField.AllClients) && input.AllClients;
        var clientId = input.ClientId is { } id && id != Guid.Empty ? id : (Guid?)null;
        if (!allClients && clientId is null)
        {
            return Fail(WmsReportRuleNames.ClientRequired, "Bitte einen Lagerkunden wählen.");
        }

        DateOnly? date = null;
        if (Has(WmsReportFilterField.Date))
        {
            if (input.Date is not { } stichtag || stichtag == default)
            {
                return Fail(WmsReportRuleNames.PeriodInvalid, "Bitte einen Stichtag wählen.");
            }

            if (stichtag > today)
            {
                return Fail(WmsReportRuleNames.DateInFuture, "Der Stichtag liegt nach heute.");
            }

            date = stichtag;
        }

        DateOnly? from = null;
        DateOnly? to = null;
        if (Has(WmsReportFilterField.Period))
        {
            if (input.From is not { } von || input.To is not { } bis || von == default || bis == default)
            {
                return Fail(WmsReportRuleNames.PeriodInvalid, "Bitte den Zeitraum (von und bis) wählen.");
            }

            if (von > bis)
            {
                return Fail(WmsReportRuleNames.PeriodInvalid, "«von» liegt nach «bis».");
            }

            (from, to) = (von, bis);
        }

        int? orderNumber = null;
        if (Has(WmsReportFilterField.OrderNumber) && input.OrderNumber is { } number && number != 0)
        {
            if (number < 0)
            {
                return Fail(WmsReportRuleNames.PeriodInvalid, "Die Auftragsnummer ist ungültig.");
            }

            orderNumber = number;
        }

        var serialOrder = Has(WmsReportFilterField.SerialOrderFilter)
            ? input.SerialOrder is { } show && Enum.IsDefined(show) ? show : WmsSerialOrderFilter.All
            : (WmsSerialOrderFilter?)null;
        var distanceId = Has(WmsReportFilterField.Distance) && input.DistanceId is { } distance && distance != Guid.Empty ? distance : (Guid?)null;

        return Result.Ok(new WmsReportFilter(allClients ? null : clientId, allClients, date, from, to, orderNumber, serialOrder, distanceId));
    }

    /// <summary>
    /// Dateiname «‹Mappe›_‹Lagerkunde-Nr›_‹JJJJMMTT›.xlsx» (WR-M80): Mappe ohne Ordner und Endung; ohne Lagerkunden
    /// (L15 «alle») «alle».
    /// </summary>
    public static string FileName(WmsReportDefinitionDto definition, int? clientNumber, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var workbook = definition.LegacyWorkbook;
        var slash = workbook.LastIndexOfAny(['\\', '/']);
        workbook = slash >= 0 ? workbook[(slash + 1)..] : workbook;
        var dot = workbook.LastIndexOf('.');
        workbook = dot > 0 ? workbook[..dot] : workbook;
        var client = clientNumber is { } number ? number.ToString(CultureInfo.InvariantCulture) : AllClientsFilePart;
        return string.Create(CultureInfo.InvariantCulture, $"{workbook}_{client}_{today:yyyyMMdd}.xlsx");
    }

    /// <summary>Zeile «Filter» der Excel-Datei (ohne Lagerkunde): Stichtag, Zeitraum, Auftrag, Anzeige, Distanz.</summary>
    public static string FilterText(WmsReportFilter filter, string? distanceName = null)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var parts = new List<string>();
        if (filter.Date is { } date)
        {
            parts.Add("Stichtag " + date.ToString("dd.MM.yyyy", Swiss));
        }

        if (filter.From is { } from && filter.To is { } to)
        {
            parts.Add($"Zeitraum {from.ToString("dd.MM.yyyy", Swiss)} – {to.ToString("dd.MM.yyyy", Swiss)}");
        }

        if (filter.OrderNumber is { } order)
        {
            parts.Add("Auftrag " + OrderNumber(order));
        }

        if (filter.SerialOrder is { } show)
        {
            parts.Add("Anzeige " + show switch
            {
                WmsSerialOrderFilter.WithOrder => "mit Auftrag",
                WmsSerialOrderFilter.WithoutOrder => "ohne Auftrag",
                _ => "alle",
            });
        }

        if (filter.DistanceId is not null)
        {
            parts.Add("Distanz " + (string.IsNullOrWhiteSpace(distanceName) ? "gewählt" : distanceName.Trim()));
        }

        return parts.Count == 0 ? "Filter: keiner" : "Filter: " + string.Join(", ", parts);
    }

    /// <summary>Fehler «zu viele Zeilen» (WR-M80) mit der Grenze in Schweizer Schreibweise.</summary>
    public static BusinessRuleError TooManyRows(int maxRows) =>
        WarehouseErrors.Rule(
            WmsReportRuleNames.TooManyRows,
            string.Create(CultureInfo.InvariantCulture, $"Die Liste ergäbe mehr als {maxRows:#,0} Zeilen. Bitte Filter einschränken.").Replace(",", "'", StringComparison.Ordinal));

    /// <summary>
    /// Fehler «zu viele Etappen» (L12): das Verzeichnis der Lageraufträge liest höchstens
    /// <paramref name="maxTasks"/> Etappen je Zeitraum; wer die Grenze erreicht, bekäme eine unvollständige Liste.
    /// </summary>
    public static BusinessRuleError TooManyTasks(int maxTasks) =>
        WarehouseErrors.Rule(
            WmsReportRuleNames.TooManyRows,
            string.Create(CultureInfo.InvariantCulture, $"Der Zeitraum umfasst {maxTasks:#,0} oder mehr Etappen. Bitte Filter einschränken.").Replace(",", "'", StringComparison.Ordinal));

    /// <summary>Beginn des Tages in Zürich als Zeitpunkt (für Journalzeilen, deren Zeitpunkt in UTC steht).</summary>
    public static DateTimeOffset DayStart(DateOnly date, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>Text der Journalbewegung (L10).</summary>
    public static string MoveText(SerialMove move) => move switch
    {
        SerialMove.Captured => "erfasst",
        SerialMove.Inbound => "Eingang",
        SerialMove.Outbound => "Ausgang",
        SerialMove.Relocation => "Umlagerung",
        _ => string.Empty,
    };

    /// <summary>Auftragsnummer «150-00123» (wie die Oberfläche, <c>formatOrderNumber</c>); leer ohne Nummer.</summary>
    public static string OrderNumber(int orderNumber) => Helios.Modules.Warehouse.Application.Bookings.BookingFormat.OrderNumber(orderNumber);

    /// <summary>
    /// Dossier-Nummer wie die Oberfläche (<c>formatDossierNumber</c>): bis fünf Stellen unverändert, sonst
    /// «ddd.jj.mm.nnn» ohne leere Teile («202.63.03» für sieben Stellen); leer ohne Nummer.
    /// </summary>
    public static string DossierNumber(long? number)
    {
        if (number is not { } value || value <= 0)
        {
            return string.Empty;
        }

        var text = value.ToString(CultureInfo.InvariantCulture);
        if (text.Length <= 5)
        {
            return text;
        }

        string Slice(int start, int end) => start >= text.Length ? string.Empty : text[start..Math.Min(end, text.Length)];
        return string.Join('.', new[] { Slice(0, 3), Slice(3, 5), Slice(5, 7), Slice(7, text.Length) }.Where(part => part.Length > 0));
    }

    /// <summary>Auftrag und Etappe «150-00123-M1» (wie die Buchungstexte, R-L27).</summary>
    public static string OrderTask(int orderNumber, int taskNumber) => Helios.Modules.Warehouse.Application.Bookings.BookingFormat.OrderTask(orderNumber, taskNumber);

    /// <summary>
    /// Menge je Etappe und Prozessschritt (L01, WR-M81): Σ grösser von bestellt und geliefert über die Zeilen, deren
    /// Auftragsart den Schritt hat und für deren Kategorie bei der Distanz ein Preis erfasst ist – wie das Original, das
    /// die Menge nur mit einer Preiszeile einträgt (<c>usp_WMS_ORDE_GetOrderStepsCost.sql:120-160</c>). Die Distanz
    /// bestimmt die Regel von Teil 1 (<see cref="WmsPriceRules.Distance"/>).
    /// </summary>
    public static IReadOnlyDictionary<(Guid TaskId, Guid StepId), decimal> StepQuantities(
        IReadOnlyList<StepCostLineFact> lines,
        PriceModelFacts model,
        Guid? defaultDistanceId)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(model);
        var distance = WmsPriceRules.Distance(defaultDistanceId, model.Distances);
        var result = new Dictionary<(Guid TaskId, Guid StepId), decimal>();
        if (distance is not { } distanceId)
        {
            return result;
        }

        var priced = model.Prices.Where(price => price.DistanceId == distanceId).Select(price => (price.CategoryId, price.StepId)).ToHashSet();
        foreach (var line in lines)
        {
            if (line.CategoryId is not { } category)
            {
                continue;
            }

            var quantity = Math.Max(line.Quantity, line.DeliveredQuantity);
            foreach (var step in model.StepGroups.Where(group => group.LineTypeNumber == line.LineTypeNumber).Select(group => group.StepId).Distinct())
            {
                if (priced.Contains((category, step)))
                {
                    result[(line.TaskId, step)] = result.GetValueOrDefault((line.TaskId, step)) + quantity;
                }
            }
        }

        return result;
    }

    /// <summary>Masse «Breite/Länge/Höhe» wie das Original (<c>usp_WMS_WARE_GetBinInfoAll.sql:68</c>), ohne nutzlose Nullen.</summary>
    public static string Dimensions(decimal width, decimal length, decimal height) =>
        string.Create(CultureInfo.InvariantCulture, $"{width:0.##}/{length:0.##}/{height:0.##}");

    private static WmsFlowClass OfBooking(WmsBookingKind kind) => kind switch
    {
        WmsBookingKind.Store or WmsBookingKind.ReceiveForOrder => WmsFlowClass.Receipt,
        WmsBookingKind.IssueForOrder => WmsFlowClass.Issue,
        WmsBookingKind.Dispose => WmsFlowClass.Disposal,
        WmsBookingKind.RelocateOut => WmsFlowClass.RelocationOut,
        WmsBookingKind.RelocateIn => WmsFlowClass.RelocationIn,
        _ => WmsFlowClass.None,
    };

    private static Result<WmsReportFilter> Fail(string rule, string message) => Result.Fail<WmsReportFilter>(WarehouseErrors.Rule(rule, message));
}
