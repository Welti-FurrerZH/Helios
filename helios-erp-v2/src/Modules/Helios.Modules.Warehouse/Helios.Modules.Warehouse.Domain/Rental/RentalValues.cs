using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Domain.Rental;

/// <summary>Art eines Mietkontos (Altsystem <c>tblCustRentAccount.intType</c>; Entwurf Mietkonto 3.1).</summary>
public enum RentAccountKind
{
    /// <summary>Art 1 «Miete»: Mietartikel aus dem Lager (Maske «Mietkonto»).</summary>
    Rent = 1,

    /// <summary>Art 2 «Kundenlager»: Lagermiete aus dem Kundenlager.</summary>
    CustomerStorage = 2,
}

/// <summary>Richtung einer Buchung (Typgruppe 1009 «Miete Bewegungstyp»).</summary>
public enum RentMoveType
{
    /// <summary>«Lieferung / Eingang (Lagerhaus)»: erhöht die Menge.</summary>
    Delivery = 1,

    /// <summary>«Rücknahme / Ausgang (Lagerhaus)»: erhöht die Rücknahme.</summary>
    Return = 2,
}

/// <summary>
/// Art einer Journalzeile (neu; ersetzt den Text «Verkauf» als Schalter, A30 Empfehlung 3). Altdaten
/// erhalten sie aus dem Text (Entwurf 7.4, <c>RentLegacyEntryKinds</c>).
/// </summary>
public enum RentEntryKind
{
    Delivery = 1,

    Return = 2,

    /// <summary>«Offener Saldo Verkauf» (R-17).</summary>
    Sale = 3,

    /// <summary>Nachtlauf «Mietkonto automatisch schliessen» (R-47).</summary>
    AutoReturn = 4,

    /// <summary>«Korrekturbuchung» aus den Altdaten.</summary>
    Correction = 5,
}

/// <summary>Herkunft einer Journalzeile (neu).</summary>
public enum RentEntrySource
{
    /// <summary>Übernommen aus dem Altsystem.</summary>
    Legacy = 0,

    /// <summary>Von Hand gebucht (Maske «Mietkonto», Kundenlager).</summary>
    Manual = 1,

    /// <summary>Aus einer Lagerbewegung (<c>IRentLedger</c>).</summary>
    Warehouse = 2,

    /// <summary>Aus einem Nachtlauf.</summary>
    Job = 3,
}

/// <summary>Grund, aus dem eine Position geschlossen ist (neu; Entwurf 3.7).</summary>
public enum RentCloseReason
{
    /// <summary>Im Altsystem geschlossen, ohne erkennbaren Grund.</summary>
    Legacy = 0,

    /// <summary>«Konto schliessen» von Hand.</summary>
    Manual = 1,

    /// <summary>«Offener Saldo Verkauf».</summary>
    Sale = 2,

    /// <summary>Nachtlauf «automatisch schliessen».</summary>
    AutoReturn = 3,

    /// <summary>Abschlussrechnung (Nachmeldung der Rechnung, R-41).</summary>
    FinalInvoice = 4,
}

/// <summary>Saldo-Status der Suche (Typgruppe 1355 «Mietkonto Saldotyp»).</summary>
public enum RentBalanceFilter
{
    /// <summary>«Offene Konti»: Menge ≠ Rücknahme.</summary>
    Open = 1,

    /// <summary>«Geschlossene Konti»: Menge = Rücknahme.</summary>
    Settled = 2,

    /// <summary>«Alle Konti».</summary>
    All = 3,
}

/// <summary>Raster der Mietperioden (R-33).</summary>
public enum RentGridKind
{
    /// <summary>Mietartikel: Halbmonate 1.–15. und 16.–Monatsende, je Zelle 0.5.</summary>
    HalfMonth = 1,

    /// <summary>Lagermiete: Kalendermonate, je Zelle 1.</summary>
    Month = 2,
}

/// <summary>Art eines Eintrags im Mietverlauf (Entwurf 3.4).</summary>
public enum RentHistoryEntryKind
{
    /// <summary>Tagesbestand einer offenen Position (R-51).</summary>
    Balance = 1,

    /// <summary>Einmaliger Verkauf oder automatische Rücknahme (R-52).</summary>
    Sale = 2,
}

/// <summary>Zustand eines Transfers von Mietartikeln (Entwurf 3.5).</summary>
public enum RentTransferState
{
    /// <summary>Geplant oder in Arbeit.</summary>
    Pending = 0,

    Completed = 1,

    /// <summary>Ein Schritt ist gescheitert; «Fortsetzen» führt die offenen Schritte aus.</summary>
    Interrupted = 2,
}

/// <summary>Zustand eines Schritts (je Quellauftrag) eines Transfers (Entwurf 3.5, 5).</summary>
public enum RentTransferStepState
{
    Open = 0,

    /// <summary>Der neue Auftrag besteht (Schritt 2a).</summary>
    OrderCreated = 1,

    /// <summary>Der neue Auftrag hängt im Zieldossier mit Checkliste (Schritt 2b).</summary>
    Linked = 2,

    /// <summary>Die Positionen sind umgehängt (Schritt 2c).</summary>
    Done = 3,
}

/// <summary>
/// Anzeigekopien des Auftrags an einer Position (V K-3, Entwurf 3.2, R-27): nur für die eigene Suche
/// und Liste. Für die Rechnung gilt nie die Kopie, sondern die Wahrheit des Auftrags (R-30).
/// </summary>
/// <param name="OrderId">Auftrag.</param>
/// <param name="TaskId">Etappe.</param>
/// <param name="PositionId">Auftragsposition (bei der Anlage die der ersten Lieferung).</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="OrderDate">Auftragsdatum.</param>
/// <param name="TaskNumber">«Arbeitsschrittnr.» der Etappe.</param>
/// <param name="DossierId">Dossier des Auftrags.</param>
/// <param name="DossierNumber">Dossiernummer.</param>
/// <param name="DepartmentId">Bereich des Auftrags.</param>
/// <param name="BranchId">Sparte des Auftrags.</param>
/// <param name="SchedulingDepartmentId">Dispositionsbereich der Etappe.</param>
/// <param name="IsOrderDeleted">Der Auftrag ist gelöscht.</param>
public sealed record RentLineReference(
    Guid OrderId,
    Guid TaskId,
    Guid? PositionId,
    int OrderNumber,
    DateOnly OrderDate,
    int TaskNumber,
    Guid? DossierId,
    long? DossierNumber,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? SchedulingDepartmentId,
    bool IsOrderDeleted);

/// <summary>
/// Momentaufnahme des Artikels an einer Position (Entwurf 3.2): Art der Artikelgruppe (Typgruppe 1078),
/// «Lagermiete», «Seriennummer». Nachts nachgeführt.
/// </summary>
public sealed record RentItemSnapshot(Guid ItemId, int GroupTypeNumber, bool IsWarehouseRent, bool HasSerialNumbers)
{
    /// <summary>Raster der Mietperioden: Lagermiete in Monaten, alles andere in Halbmonaten (R-33).</summary>
    public RentGridKind Grid => IsWarehouseRent ? RentGridKind.Month : RentGridKind.HalfMonth;
}

/// <summary>Stellen, Längen und Prüfungen des Mietkontos (Entwurf 3).</summary>
public static class RentalValues
{
    /// <summary>Mengen: <c>numeric(10,2)</c>.</summary>
    public const int QuantityPrecision = 10;

    public const int QuantityScale = 2;

    /// <summary>Grösster Betrag einer Menge in <c>numeric(10,2)</c>.</summary>
    public const decimal QuantityMax = 99_999_999.99m;

    /// <summary>Beträge und Preise: <c>numeric(18,2)</c>.</summary>
    public const int MoneyPrecision = 18;

    public const int MoneyScale = 2;

    /// <summary>
    /// Grösster «Festpreis je Periode» (Reg. C-091). Die Grenze hält auch Festpreis × Periodenzahl einer
    /// Rechnungszeile weit unter <c>numeric(18,2)</c>.
    /// </summary>
    public const decimal FixedPriceMax = 99_999_999.99m;

    /// <summary>Höchstlänge eines neuen Journaltexts. Übernommene Texte (<c>nvarchar(max)</c>) bleiben ungekürzt.</summary>
    public const int TextMaxLength = 1000;

    /// <summary>Höchstlänge von Meldung und Fehler eines Transfers.</summary>
    public const int MessageMaxLength = 1000;

    /// <summary>Höchstlänge des Bezugs einer Projektbuchung.</summary>
    public const int ExportReferenceMaxLength = 100;

    /// <summary>Höchstlänge der Audit-Namen.</summary>
    public const int AuditUserMaxLength = 100;

    private static readonly TimeZoneInfo _swissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>Die Zeitzone der Firma (<c>Europe/Zurich</c>).</summary>
    public static TimeZoneInfo SwissTime => _swissTime;

    /// <summary>Beginn des Tages (00:00) in Schweizer Zeit als Zeitpunkt.</summary>
    public static DateTimeOffset StartOfSwissDay(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, _swissTime.GetUtcOffset(local));
    }

    /// <summary>Der Kalendertag eines Zeitpunkts in Schweizer Zeit.</summary>
    public static DateOnly SwissDate(DateTimeOffset value) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(value, _swissTime).DateTime);

    /// <summary>Leere Id wird <c>null</c>.</summary>
    public static Guid? OptionalId(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    /// <summary>Pflicht-Id; leer verletzt die Regel <c>warehouse.rent.required.&lt;field&gt;</c>.</summary>
    public static Guid RequiredId(Guid value, string field, string fieldName) =>
        value != Guid.Empty
            ? value
            : throw new BusinessRuleViolationException(RentalRules.RequiredPrefix + field, $"{fieldName} ist ein Pflichtfeld.");

    /// <summary>
    /// R-08: Menge einer Buchung grösser als 0 mit höchstens zwei Nachkommastellen (Original: auch 0
    /// und negative Mengen, F-04).
    /// </summary>
    public static decimal PositiveQuantity(decimal quantity)
    {
        if (quantity <= 0m || decimal.Round(quantity, QuantityScale) != quantity || quantity > QuantityMax)
        {
            throw new BusinessRuleViolationException(
                RentalRules.QuantityInvalid,
                "Die Menge muss grösser als 0 sein und darf höchstens zwei Nachkommastellen haben.");
        }

        return quantity;
    }

    /// <summary>
    /// Reg. C-091: Ein «Festpreis je Periode» ist nicht negativ (0 heisst «ohne Verrechnung»), hat höchstens zwei
    /// Nachkommastellen und ist höchstens <see cref="FixedPriceMax"/>.
    /// </summary>
    public static bool IsValidFixedPrice(decimal value) =>
        value >= 0m && decimal.Round(value, MoneyScale) == value && value <= FixedPriceMax;

    /// <summary>Prüft einen «Festpreis je Periode» nach <see cref="IsValidFixedPrice"/>; sonst Regel <see cref="RentalRules.FixedPriceInvalid"/>.</summary>
    public static decimal FixedPrice(decimal value) =>
        IsValidFixedPrice(value)
            ? value
            : throw new BusinessRuleViolationException(
                RentalRules.FixedPriceInvalid,
                $"Der Festpreis je Periode darf nicht negativ sein, höchstens zwei Nachkommastellen haben und höchstens {FixedPriceMax} betragen.");

    /// <summary>Eine Summe von Mengen muss in <c>numeric(10,2)</c> passen.</summary>
    public static decimal CheckedTotal(decimal total) =>
        Math.Abs(total) <= QuantityMax
            ? total
            : throw new BusinessRuleViolationException(RentalRules.QuantityInvalid, $"Die Menge darf im Betrag nicht grösser als {QuantityMax} sein.");

    /// <summary>Für die Übernahme: auf zwei Stellen gerundet und in den Bereich von <c>numeric(10,2)</c> gekappt, nie eine Ausnahme.</summary>
    public static decimal LenientQuantity(decimal? value)
    {
        var rounded = decimal.Round(value ?? 0m, QuantityScale, MidpointRounding.AwayFromZero);
        return Math.Abs(rounded) <= QuantityMax ? rounded : Math.Sign(rounded) * QuantityMax;
    }

    /// <summary>Pflichttext einer Buchung, ohne Rand, höchstens <see cref="TextMaxLength"/> Zeichen.</summary>
    public static string BookingText(string? text)
    {
        var value = (text ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            throw new BusinessRuleViolationException(RentalRules.RequiredPrefix + "text", "Der Buchungstext ist ein Pflichtfeld.");
        }

        return value.Length <= TextMaxLength
            ? value
            : throw new BusinessRuleViolationException(RentalRules.TextTooLong, $"Der Buchungstext darf höchstens {TextMaxLength} Zeichen lang sein.");
    }

    /// <summary>Text mit Höchstlänge ohne Ausnahme (Meldungen, Fehler).</summary>
    public static string Truncate(string? value, int maxLength)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    /// <summary>Pflicht-Valuta.</summary>
    public static DateOnly RequiredDate(DateOnly value, string fieldName) =>
        value != default
            ? value
            : throw new BusinessRuleViolationException(RentalRules.ValueDateRequired, $"{fieldName} ist ein Pflichtfeld.");

    /// <summary>Das Späteste mehrerer Daten; <c>null</c>, wenn keines gesetzt ist.</summary>
    public static DateOnly? Latest(params DateOnly?[] values)
    {
        DateOnly? latest = null;
        foreach (var value in values)
        {
            if (value is { } day && (latest is null || day > latest))
            {
                latest = day;
            }
        }

        return latest;
    }
}

/// <summary>
/// Namen der Regeln, die die Aggregate des Mietkontos selbst durchsetzen
/// (<see cref="BusinessRuleViolationException.Rule"/>). Die Anwendungsschicht bildet sie auf Fehler ab
/// (<c>RentalErrors</c>).
/// </summary>
public static class RentalRules
{
    /// <summary>R-05, R-07, R-14, R-KL-17: Auf eine geschlossene Position wird nicht gebucht (Original ohne Meldung, F-03).</summary>
    public const string LineClosed = "warehouse.rent.line_closed";

    /// <summary>R-12, R-KL-18: «Konto öffnen» nur bei geschlossener Position.</summary>
    public const string LineNotClosed = "warehouse.rent.line_not_closed";

    /// <summary>R-08: Menge grösser als 0 mit höchstens zwei Nachkommastellen (F-04).</summary>
    public const string QuantityInvalid = "warehouse.rent.quantity_invalid";

    /// <summary>R-08, R-KL-14: Rücknahme über den Saldo (Original: still gekürzt, F-04).</summary>
    public const string QuantityExceedsBalance = "warehouse.rent.quantity_exceeds_balance";

    /// <summary>R-14, R-47: Verkauf und automatische Rücknahme nur bei Saldo grösser als 0 (F-06, F-11).</summary>
    public const string BalanceZero = "warehouse.rent.balance_zero";

    /// <summary>R-09: Valuta ist Pflicht.</summary>
    public const string ValueDateRequired = "warehouse.rent.value_date_required";

    /// <summary>Buchungstext zu lang.</summary>
    public const string TextTooLong = "warehouse.rent.text_too_long";

    /// <summary>Reg. C-091: «Festpreis je Periode» negativ, mit mehr als zwei Nachkommastellen oder zu gross.</summary>
    public const string FixedPriceInvalid = "warehouse.rent.fixed_price_invalid";

    /// <summary>R-04: Dieselbe Journalzeile (Id) besteht schon.</summary>
    public const string EntryDuplicate = "warehouse.rent.entry_duplicate";

    /// <summary>Die Journalzeile gehört nicht zur Position oder ist nicht geladen.</summary>
    public const string EntryUnknown = "warehouse.rent.entry_unknown";

    /// <summary>Auftrag, Etappe oder Artikel passen nicht zur Position.</summary>
    public const string ReferenceMismatch = "warehouse.rent.reference_mismatch";

    /// <summary>R-50, R-53: Der Lauf des Mietverlaufs ist beendet.</summary>
    public const string HistoryRunFinished = "warehouse.rent.history_run_finished";

    /// <summary>R-54: Schlüssel der Projektbuchung doppelt.</summary>
    public const string HistoryKeyDuplicate = "warehouse.rent.history_key_duplicate";

    /// <summary>R-63: Ziel gleich Quelle.</summary>
    public const string TransferSameDossier = "warehouse.rent.transfer_same_dossier";

    /// <summary>R-63: keine offene Position.</summary>
    public const string TransferNothingOpen = "warehouse.rent.transfer_nothing_open";

    /// <summary>Der Transfer lässt diesen Schritt in seinem Zustand nicht zu.</summary>
    public const string TransferState = "warehouse.rent.transfer_state";

    /// <summary>Pflichtfeld fehlt; der Name des Felds folgt nach dem Punkt.</summary>
    public const string RequiredPrefix = "warehouse.rent.required.";
}
