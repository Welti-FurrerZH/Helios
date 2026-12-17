using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms.Devices;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Common;

// Verträge der Scanner-App für die Regeln der Funktionen (S3, S4) und Teil 5 (Entwurf «Scanner-App» 6.2, 8.2).

/// <summary>Ein Scan, wie die App ihn schickt (WR-S23: <paramref name="ScanId"/> vom Gerät).</summary>
/// <param name="ScanId">Kennung des Scans; eine Wiederholung mit derselben Kennung ändert nichts.</param>
/// <param name="Text">Roher Text des Scanners oder der Kamera (vor WR-S10).</param>
/// <param name="Symbology">Angabe des Geräts (z. B. <c>QR_CODE</c>); leer = aus AIM-Kennung oder Muster.</param>
/// <param name="Quantity">Menge nach der Abfrage (Mengenartikel, WR-S22); leer beim ersten Scan.</param>
/// <param name="Confirm">Bestätigte Rückfrage (WR-S33, WR-S34).</param>
/// <param name="SourceLocationId">
/// Gewähltes Quellfach eines Mengenartikels nach der Rückfrage «Aus welchem Fach?» (Fachwahl am Gerät, W6b); leer beim
/// ersten Scan und bei Funktionen ohne Quelle.
/// </param>
public sealed record ScanRequest(
    Guid ScanId,
    string Text,
    string? Symbology,
    decimal? Quantity,
    ScanConfirmation Confirm,
    Guid? SourceLocationId = null);

/// <summary>Neue oder geänderte Zeile, die der Befehl nach der Regel der Funktion in die Liste schreibt.</summary>
/// <param name="Code">Code nach WR-S10 (Seriennummer oder Mengen-Code).</param>
/// <param name="SerialId">Seriennummer bzw. Mengen-Code von Teil 1; leer bei neuen Nummern («Hinzufügen»).</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="IsSerial">Serienartikel (Menge 1).</param>
/// <param name="Quantity">Menge; ein schon gescannter Mengen-Code erhält diese Menge (WR-S21: ersetzt, nicht addiert).</param>
/// <param name="IsForeign">Fremdartikel bestätigt (WR-S34).</param>
/// <param name="OverbookingConfirmed">Überbuchen bestätigt (WR-S33).</param>
/// <param name="SourceLocationId">Quellfach eines Mengenartikels (Fachwahl am Gerät, W6b); leer = ohne Quelle.</param>
/// <param name="SourceCode">Platzcode des Quellfachs für die Anzeige.</param>
public sealed record ScanLinePlan(
    string Code,
    Guid? SerialId,
    Guid ItemId,
    bool IsSerial,
    decimal Quantity,
    bool IsForeign = false,
    bool OverbookingConfirmed = false,
    Guid? SourceLocationId = null,
    string? SourceCode = null);

/// <summary>Fach, das der Befehl als Platz der Liste setzt (WR-S25).</summary>
public sealed record ScanTargetPlan(Guid LocationId, string Code);

/// <summary>
/// Antwort der Regel einer Funktion auf einen Scan (3.7). Eine Regel ändert die Liste entweder selbst (verfolgt, ohne zu
/// speichern) oder gibt <paramref name="Line"/> bzw. <paramref name="Target"/> zurück; dann schreibt der Befehl
/// <c>SubmitScan</c> die Zeile (<see cref="ScanVerdict.Added"/>) bzw. den Platz (<see cref="ScanVerdict.TargetSet"/>).
/// Beides zusammen schadet nicht: Eine schon aufgenommene Kennung des Scans schreibt der Befehl nicht noch einmal.
/// <paramref name="Sources"/> trägt die Fächer der Rückfrage «Aus welchem Fach?» (<see cref="NeedsSource"/>).
/// </summary>
public sealed record ScanDecision(
    ScanVerdict Verdict,
    string? Rule,
    string Message,
    ScanConfirmation Confirmation,
    decimal? SuggestedQuantity,
    ScanLinePlan? Line = null,
    ScanTargetPlan? Target = null,
    IReadOnlyList<ScanSourceDto>? Sources = null)
{
    /// <summary>Aufgenommen.</summary>
    public static ScanDecision Added(string message, ScanLinePlan? line = null) =>
        new(ScanVerdict.Added, null, message, ScanConfirmation.None, null, line);

    /// <summary>Menge nötig (Vorschlag: bisherige Menge des Codes oder 1).</summary>
    public static ScanDecision NeedsQuantity(string message, decimal suggested) =>
        new(ScanVerdict.QuantityRequired, null, message, ScanConfirmation.None, suggested);

    /// <summary>Rückfrage nötig; die App schickt den Scan mit <see cref="ScanRequest.Confirm"/> noch einmal.</summary>
    public static ScanDecision NeedsConfirmation(ScanConfirmation confirmation, string message, decimal? quantity = null) =>
        new(ScanVerdict.ConfirmationRequired, null, message, confirmation, quantity);

    /// <summary>
    /// Rückfrage «Aus welchem Fach?» (Fachwahl am Gerät, W6b): Der Mengenartikel liegt in mehreren Fächern; die App
    /// schickt den Scan mit <see cref="ScanRequest.SourceLocationId"/> noch einmal. Kein Fehler: Antwort wie eine
    /// Rückfrage (<see cref="ScanVerdict.ConfirmationRequired"/> ohne Art der Bestätigung) mit der Regel
    /// <see cref="ScanSourceChoice.Rule"/> und den Fächern.
    /// </summary>
    public static ScanDecision NeedsSource(string message, IReadOnlyList<ScanSourceDto> sources) =>
        new(ScanVerdict.ConfirmationRequired, ScanSourceChoice.Rule, message, ScanConfirmation.None, null, Sources: sources);

    /// <summary>Platz gesetzt.</summary>
    public static ScanDecision TargetSet(string message, ScanTargetPlan? target = null) =>
        new(ScanVerdict.TargetSet, null, message, ScanConfirmation.None, null, null, target);

    /// <summary>Artikel gewählt («Hinzufügen»).</summary>
    public static ScanDecision ItemSelected(string message) =>
        new(ScanVerdict.ItemSelected, null, message, ScanConfirmation.None, null);

    /// <summary>Schon in der Liste (ohne Fehlerton).</summary>
    public static ScanDecision Duplicate(string message) =>
        new(ScanVerdict.Duplicate, ScanRuleNames.SerialDuplicate, message, ScanConfirmation.None, null);

    /// <summary>Abgewiesen mit Regelname (WR-S24).</summary>
    public static ScanDecision Rejected(string rule, string message) =>
        new(ScanVerdict.Rejected, rule, message, ScanConfirmation.None, null);
}

/// <summary>Erkennung eines Scans (WR-S10 bis WR-S15); auch für Teil 5 (Tracking-Seite) und die Lagerinformation.</summary>
public interface IScanClassifier
{
    Task<ScanClass> ClassifyAsync(ScanInput input, ScanContext context, CancellationToken cancellationToken);
}

/// <summary>Roher Scan.</summary>
public sealed record ScanInput(string Text, string? Symbology);

/// <summary>Funktion und, wo bekannt, Lagerkunde (gewählt in «Hinzufügen», der des Auftrags bei 6 und 7).</summary>
public sealed record ScanContext(ScanFunction Function, Guid? ClientId);

/// <summary>Art eines erkannten Scans.</summary>
public enum ScanClassKind
{
    /// <summary>Leer nach der Bereinigung.</summary>
    Empty = 0,

    /// <summary>Lagerplatz (Code 128 oder Muster mit vier Teilen, das auf ein Fach auflöst); siehe <see cref="ScanClass.Location"/>.</summary>
    Location = 1,

    /// <summary>Bekannte Seriennummer bzw. bekannter Mengen-Code von Teil 1; siehe <see cref="ScanClass.CodeInfo"/>.</summary>
    KnownCode = 2,

    /// <summary>Artikelnummer nach einer Artikelnummer-Regel (WR-S12, WR-S13); siehe <see cref="ScanClass.Items"/>.</summary>
    ItemNumber = 3,

    /// <summary>Unbekannter Code (in «Hinzufügen»: neue Seriennummer).</summary>
    UnknownCode = 4,
}

/// <summary>
/// Ergebnis der Erkennung. <see cref="Location"/> ist die Auflösung von Teil 1 (<c>WmsBinRefDto</c>; ohne eindeutiges
/// Fach mit Regelname, WR-S15). <see cref="Items"/> enthält bei <see cref="ScanClassKind.ItemNumber"/> die Kundenartikel
/// des Lagerkunden mit dieser Nummer (leer ohne Lagerkunde oder ohne Treffer).
/// </summary>
public sealed record ScanClass(
    ScanClassKind Kind,
    string Code,
    ScanSymbology? Symbology,
    WmsBinRefDto? Location,
    WmsCodeInfo? CodeInfo,
    string? ItemNumber,
    IReadOnlyList<WmsItemOption> Items)
{
    /// <summary>Der Lagerplatz trifft genau ein Fach.</summary>
    public bool IsResolvedLocation => Kind == ScanClassKind.Location && Location?.LocationId is not null;
}

/// <summary>
/// Regel einer Funktion (S3, S4; Teil 5 kann eine weitere anmelden). Liest über Teil 1 und ändert nur verfolgte
/// Entitäten, ohne zu speichern; der Befehl speichert einmal.
/// </summary>
public interface IScanFunctionPolicy
{
    ScanFunction Function { get; }

    /// <summary>Recht der Funktion (WR-S06; <see cref="WmsScannerPermissions.ForFunction"/>).</summary>
    string Permission { get; }

    /// <summary>
    /// Prüft einen Scan gegen die Liste. Leere Scans, zu lange Codes, Code 39 und Seriennummern, die schon in der Liste
    /// stehen, weist der Befehl schon vorher ab.
    /// </summary>
    Task<ScanDecision> EvaluateAsync(ScanDraft draft, ScanClass scan, ScanRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Bucht die Liste über Teil 1 (alles oder nichts, WR-S27), ohne zu speichern. Mit Meldungen in
    /// <see cref="ScanCompletionDto.Issues"/> oder <see cref="ScanCompletionDto.Booked"/> = <c>false</c> verwirft der
    /// Befehl alle ungespeicherten Änderungen und die Liste bleibt; sonst löscht er die Liste und speichert.
    /// </summary>
    Task<Result<ScanCompletionDto>> CompleteAsync(ScanDraft draft, Guid bookingId, Guid userId, CancellationToken cancellationToken);
}
