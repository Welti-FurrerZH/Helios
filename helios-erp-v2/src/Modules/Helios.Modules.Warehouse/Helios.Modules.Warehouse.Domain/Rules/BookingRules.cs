using System.Globalization;
using Helios.Modules.Warehouse.Domain.Locations;

namespace Helios.Modules.Warehouse.Domain.Rules;

/// <summary>Reiter der Buchung (Entwurf «Lager» 2.1).</summary>
public enum BookingMode
{
    /// <summary>Einlagern.</summary>
    Store = 1,

    /// <summary>Auslagern.</summary>
    Remove = 2,

    /// <summary>Umlagern.</summary>
    Move = 3,
}

/// <summary>Was die Prüfung einer Buchungszeile wissen muss (vom Aufrufer aus Orten und Beständen gelesen).</summary>
/// <param name="LineNumber">Zeile, ab 1.</param>
/// <param name="Mode">Reiter.</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="Description">Beschreibung.</param>
/// <param name="SourceKind">Art der Quelle; leer ohne Quelle.</param>
/// <param name="SourceUsable">Quelle eingelagert, nicht gelöscht, im Sichtbereich (R-L21).</param>
/// <param name="SourceStock">Bestand des Artikels an der Quelle.</param>
/// <param name="TargetKind">Art des Ziels; leer ohne Ziel.</param>
/// <param name="TargetUsable">Ziel eingelagert, nicht gelöscht, im Sichtbereich (R-L21).</param>
/// <param name="SameLocation">Quelle und Ziel sind derselbe Ort.</param>
public sealed record BookingLineFacts(
    int LineNumber,
    BookingMode Mode,
    Guid? ItemId,
    decimal Quantity,
    string Description,
    StorageLocationKind? SourceKind,
    bool SourceUsable,
    decimal SourceStock,
    StorageLocationKind? TargetKind,
    bool TargetUsable,
    bool SameLocation);

/// <summary>Fehler einer Buchungszeile.</summary>
/// <param name="LineNumber">Zeile.</param>
/// <param name="Rule">Regelname <c>warehouse.booking.*</c>.</param>
/// <param name="Message">Meldung.</param>
public sealed record BookingIssue(int LineNumber, string Rule, string Message);

/// <summary>
/// Prüfung einer Buchungszeile (R-L20 bis R-L22): alle Fehler je Zeile, nicht nur der erste. Im
/// Original brach die Buchung ohne Ziel, mit Menge 0 oder ohne Bestandszeile still ab (F-L03), kürzte
/// eine Überbuchung still auf den Bestand (F-L02) und buchte beim Umlagern ohne Bestand an der
/// Quelle trotzdem am Ziel ein (F-L01).
/// </summary>
public static class BookingLineRules
{
    /// <summary>Die Fehler der Zeile; leer = gültig.</summary>
    public static IReadOnlyList<BookingIssue> Validate(BookingLineFacts line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!Enum.IsDefined(line.Mode))
        {
            throw new ArgumentOutOfRangeException(nameof(line), line.Mode, "Unbekannter Reiter der Buchung.");
        }

        var issues = new List<BookingIssue>();
        void Add(string rule, string message) => issues.Add(new BookingIssue(line.LineNumber, rule, message));

        if (line.ItemId is not { } item || item == Guid.Empty)
        {
            Add(WarehouseRuleNames.BookingItemRequired, "Bitte einen Artikel wählen.");
        }

        var quantityValid = WarehouseValues.IsPositiveQuantity(line.Quantity);
        if (!quantityValid)
        {
            Add(WarehouseRuleNames.BookingQuantityInvalid, "Die Menge muss grösser als 0 sein und darf höchstens zwei Nachkommastellen haben.");
        }

        var description = (line.Description ?? string.Empty).Trim();
        if (description.Length == 0)
        {
            Add(WarehouseRuleNames.BookingDescriptionRequired, "Bitte eine Beschreibung erfassen.");
        }
        else if (description.Length > WarehouseValues.MovementTextMaxLength)
        {
            Add(WarehouseRuleNames.BookingDescriptionRequired, $"Die Beschreibung hat höchstens {WarehouseValues.MovementTextMaxLength} Zeichen.");
        }

        var needsSource = line.Mode is BookingMode.Remove or BookingMode.Move;
        var needsTarget = line.Mode is BookingMode.Store or BookingMode.Move;

        var sourceOk = !needsSource || CheckSource(line, quantityValid, Add);
        if (needsTarget)
        {
            if (line.TargetKind is not { } targetKind)
            {
                Add(WarehouseRuleNames.BookingTargetRequired, "Bitte ein Ziel wählen.");
            }
            else if (!LocationRules.IsStockLocation(targetKind) || !line.TargetUsable)
            {
                Add(WarehouseRuleNames.BookingTargetInvalid, "Ziel ist ein Fach, Container oder Liftvan im Lager und in Ihrem Bereich.");
            }
        }

        if (line.Mode == BookingMode.Move && sourceOk && line.TargetKind is not null && line.SameLocation)
        {
            Add(WarehouseRuleNames.BookingSameLocation, "Quelle und Ziel müssen verschieden sein.");
        }

        return issues;
    }

    private static bool CheckSource(BookingLineFacts line, bool quantityValid, Action<string, string> add)
    {
        if (line.SourceKind is not { } sourceKind)
        {
            add(WarehouseRuleNames.BookingSourceRequired, "Bitte eine Quelle wählen.");
            return false;
        }

        if (!LocationRules.IsStockLocation(sourceKind) || !line.SourceUsable)
        {
            add(WarehouseRuleNames.BookingSourceInvalid, "Quelle ist ein Fach, Container oder Liftvan im Lager und in Ihrem Bereich.");
            return false;
        }

        if (line.SourceStock <= 0m)
        {
            add(WarehouseRuleNames.BookingSourceWithoutStock, "An der Quelle liegt kein Bestand dieses Artikels.");
            return false;
        }

        if (quantityValid && line.Quantity > line.SourceStock)
        {
            add(
                WarehouseRuleNames.BookingInsufficientStock,
                $"An der Quelle liegen nur {WarehouseValues.FormatQuantity(line.SourceStock)}; {WarehouseValues.FormatQuantity(line.Quantity)} lassen sich nicht auslagern.");
            return false;
        }

        return true;
    }
}

/// <summary>Zeile einer Auslagerung auf Auftrag.</summary>
/// <param name="LineNumber">Zeile.</param>
/// <param name="PositionId">Auftragsposition.</param>
/// <param name="PositionItemId">Artikel der Position.</param>
/// <param name="ItemId">Ausgelagerter Artikel (anderer = Ersatz, R-L30).</param>
/// <param name="Quantity">Menge &gt; 0.</param>
public sealed record IssueLine(int LineNumber, Guid PositionId, Guid PositionItemId, Guid ItemId, decimal Quantity);

/// <summary>Was der Auftrag je Position erhält.</summary>
/// <param name="PositionId">Auftragsposition.</param>
/// <param name="SubstituteItemId">Ersatzartikel; leer bei gleichem Artikel.</param>
/// <param name="Quantity">Summe der Zeilen.</param>
/// <param name="LineNumbers">Die zusammengefassten Zeilen.</param>
public sealed record PositionIssue(Guid PositionId, Guid? SubstituteItemId, decimal Quantity, IReadOnlyList<int> LineNumbers);

/// <summary>
/// R-L29, R-L30: Mehrere Zeilen derselben Position und desselben Artikels (aus mehreren Quellen)
/// werden auf der Position summiert; das Original legte je weitere Zeile eine neue Position an
/// (F-L11 bis F-L13). Ein anderer Artikel als der der Position ist ein Ersatz.
/// </summary>
public static class IssueConsolidation
{
    /// <summary>Je Position und Artikel eine Meldung, in der Reihenfolge der ersten Zeile.</summary>
    public static IReadOnlyList<PositionIssue> Consolidate(IReadOnlyList<IssueLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines
            .Where(line => line.PositionId != Guid.Empty && line.Quantity > 0m)
            .GroupBy(line => (line.PositionId, line.ItemId))
            .Select(group =>
            {
                var first = group.First();
                return new PositionIssue(
                    first.PositionId,
                    first.ItemId != first.PositionItemId ? first.ItemId : null,
                    group.Sum(line => line.Quantity),
                    [.. group.Select(line => line.LineNumber)]);
            })
            .OrderBy(issue => issue.LineNumbers[0])
            .ToList();
    }
}

/// <summary>Verkaufsposition, deren gelieferte Menge eine Rücknahme mindern kann.</summary>
/// <param name="PositionId">Auftragsposition.</param>
/// <param name="TaskNumber">Etappennummer (Reihenfolge).</param>
/// <param name="DeliveredQuantity">Gelieferte Menge.</param>
/// <param name="Status">Positionsstatus (ab 35 verrechnet).</param>
public sealed record ReturnCandidate(Guid PositionId, int TaskNumber, decimal DeliveredQuantity, int Status);

/// <summary>Aufteilung einer Rücknahme auf Verkaufspositionen.</summary>
/// <param name="Deltas">Änderung der gelieferten Menge je Position (negativ).</param>
/// <param name="Unallocated">Rest, der keiner Position zugeordnet werden konnte (Hinweis).</param>
public sealed record ReturnAllocation(IReadOnlyList<(Guid PositionId, decimal Delta)> Deltas, decimal Unallocated);

/// <summary>
/// R-L33: Die Rücknahme eines Verkaufsartikels mindert die gelieferte Menge der Verkaufspositionen
/// nach Etappennummer, je höchstens bis 0; Positionen ab Status 35 werden übersprungen. Das Original
/// setzte die gelieferte Menge bei 0 auf die Rücknahmemenge, minderte zweimal und las die falsche
/// Position (F-L08).
/// </summary>
public static class SalesReturnAllocation
{
    /// <summary>Erster verrechneter Positionsstatus.</summary>
    public const int InvoicedStatus = 35;

    /// <summary>Teilt die Menge (&gt; 0) auf.</summary>
    public static ReturnAllocation Allocate(decimal quantity, IReadOnlyList<ReturnCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (quantity <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "Die Rücknahme braucht eine Menge grösser als 0.");
        }

        var rest = quantity;
        var deltas = new List<(Guid PositionId, decimal Delta)>();
        var ordered = candidates
            .Select((candidate, index) => (Candidate: candidate, Index: index))
            .OrderBy(entry => entry.Candidate.TaskNumber)
            .ThenBy(entry => entry.Index)
            .Select(entry => entry.Candidate);
        foreach (var candidate in ordered)
        {
            if (rest <= 0m)
            {
                break;
            }

            if (candidate.Status >= InvoicedStatus || candidate.DeliveredQuantity <= 0m)
            {
                continue;
            }

            var take = Math.Min(rest, candidate.DeliveredQuantity);
            deltas.Add((candidate.PositionId, -take));
            rest -= take;
        }

        return new ReturnAllocation(deltas, rest);
    }
}

/// <summary>Ort mit Bestand des Artikels als möglicher Vorschlag.</summary>
/// <param name="LocationId">Der Ort.</param>
/// <param name="Path">Pfad (R-L10).</param>
/// <param name="Quantity">Bestand des Artikels.</param>
public sealed record SourceCandidate(StorageLocationId LocationId, string Path, decimal Quantity);

/// <summary>
/// R-L32: Vorschlag eines Orts: der mit der grössten Menge, bei Gleichstand der Pfad alphabetisch;
/// im Original zufällig (<c>TOP 1</c> ohne Sortierung, F-L29).
/// </summary>
public static class SourceSuggestion
{
    private static readonly StringComparer _pathOrder = StringComparer.Create(CultureInfo.GetCultureInfo("de-CH"), ignoreCase: true);

    /// <summary>Der Vorschlag; <c>null</c> ohne Ort mit Bestand.</summary>
    public static SourceCandidate? Pick(IReadOnlyList<SourceCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        SourceCandidate? best = null;
        foreach (var candidate in candidates)
        {
            if (candidate.Quantity <= 0m)
            {
                continue;
            }

            if (best is null || IsBetter(candidate, best))
            {
                best = candidate;
            }
        }

        return best;
    }

    private static bool IsBetter(SourceCandidate candidate, SourceCandidate best)
    {
        if (candidate.Quantity != best.Quantity)
        {
            return candidate.Quantity > best.Quantity;
        }

        var byPath = _pathOrder.Compare(candidate.Path ?? string.Empty, best.Path ?? string.Empty);
        return byPath != 0 ? byPath < 0 : candidate.LocationId.Value.CompareTo(best.LocationId.Value) < 0;
    }
}

/// <summary>R-L25: Vorbelegte Beschreibung einer Buchung «‹Reiter›: ‹Datum Zeit›, ‹Benutzer›».</summary>
public static class BookingDescription
{
    /// <summary>Die Beschreibung (Original <c>@PageName: @DateTime, @User</c>).</summary>
    /// <param name="mode">Reiter.</param>
    /// <param name="at">Zeitpunkt in der Ortszeit des Benutzers.</param>
    /// <param name="userName">Name des Benutzers.</param>
    public static string Format(BookingMode mode, DateTimeOffset at, string? userName)
    {
        var page = mode switch
        {
            BookingMode.Store => "Artikel einlagern",
            BookingMode.Remove => "Artikel auslagern",
            BookingMode.Move => "Artikel umlagern",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unbekannter Reiter der Buchung."),
        };
        var text = $"{page}: {at.ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture)}, {(userName ?? string.Empty).Trim()}";
        return WarehouseValues.Truncate(text.TrimEnd(' ', ','), WarehouseValues.MovementTextMaxLength);
    }
}
